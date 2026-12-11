using MySqlConnector;

namespace Nighthaven.World.Discovery;

internal sealed class WorldPositionStore(WorldCharacters characters)
{
    internal sealed record Entry(int CharacterId, ulong Revision, WorldEntryProfile.Spawn? Position);

    internal async Task<Entry?> OpenAsync(ReadOnlyMemory<byte> accountId, int characterId, CancellationToken stopping)
    {
        await using var connection = await characters.OpenAsync(stopping);
        await using var exists = new MySqlCommand("""
            SELECT EXISTS(SELECT 1 FROM information_schema.TABLES
                WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'character_positions')
            """, connection);
        if (!Convert.ToBoolean(await exists.ExecuteScalarAsync(stopping))) return null;

        await using var transaction = await connection.BeginTransactionAsync(stopping);
        await using var begin = new MySqlCommand("""
            INSERT INTO character_positions (character_id, session_revision)
            SELECT character_id, 1 FROM characters WHERE character_id = @id AND account_ref = @owner
            ON DUPLICATE KEY UPDATE session_revision = character_positions.session_revision + 1
            """, connection, transaction);
        AddOwner(begin, accountId, characterId);
        if (await begin.ExecuteNonQueryAsync(stopping) == 0) return null;

        await using var load = new MySqlCommand("""
            SELECT p.session_revision, p.world_index, p.position_x, p.position_y, p.position_z, p.heading
            FROM character_positions p JOIN characters c USING (character_id)
            WHERE p.character_id = @id AND c.account_ref = @owner
            """, connection, transaction);
        AddOwner(load, accountId, characterId);
        Entry result;
        await using (var row = await load.ExecuteReaderAsync(stopping))
        {
            if (!await row.ReadAsync(stopping)) return null;
            var position = row.IsDBNull(1) ? null :
                new WorldEntryProfile.Spawn(row.GetByte(1), (float)row.GetDouble(2), (float)row.GetDouble(3),
                    (float)row.GetDouble(4), (float)row.GetDouble(5));
            result = new Entry(characterId, row.GetUInt64(0), position);
        }
        await transaction.CommitAsync(stopping);
        return result;
    }

    internal async Task<bool> SaveAsync(ReadOnlyMemory<byte> accountId, Entry entry, WorldEntryProfile.Spawn position,
        CancellationToken stopping)
    {
        await using var connection = await characters.OpenAsync(stopping);
        await using var command = new MySqlCommand("""
            UPDATE character_positions p JOIN characters c USING (character_id)
            SET p.world_index = @world, p.position_x = @x, p.position_y = @y, p.position_z = @z,
                p.heading = @heading, p.saved_at_utc = UTC_TIMESTAMP(6)
            WHERE p.character_id = @id AND c.account_ref = @owner AND p.session_revision = @revision
            """, connection);
        AddOwner(command, accountId, entry.CharacterId);
        command.Parameters.AddWithValue("@revision", entry.Revision);
        command.Parameters.AddWithValue("@world", position.World);
        command.Parameters.AddWithValue("@x", (double)position.X);
        command.Parameters.AddWithValue("@y", (double)position.Y);
        command.Parameters.AddWithValue("@z", (double)position.Z);
        command.Parameters.AddWithValue("@heading", (double)position.Heading);
        return await command.ExecuteNonQueryAsync(stopping) != 0;
    }

    private static void AddOwner(MySqlCommand command, ReadOnlyMemory<byte> accountId, int characterId)
    {
        command.Parameters.Add("@id", MySqlDbType.Int32).Value = characterId;
        command.Parameters.Add("@owner", MySqlDbType.VarBinary, 128).Value = accountId.ToArray();
    }
}
