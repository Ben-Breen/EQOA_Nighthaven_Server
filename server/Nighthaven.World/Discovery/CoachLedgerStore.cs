using MySqlConnector;

namespace Nighthaven.World.Discovery;

internal interface ICoachLedger
{
    Task<HashSet<string>> ReadAsync(ReadOnlyMemory<byte> owner, int characterId, CancellationToken stopping);
    Task<bool> SignAsync(ReadOnlyMemory<byte> owner, int characterId, string stopId, CancellationToken stopping);
    Task<bool> SignAllAsync(ReadOnlyMemory<byte> owner, int characterId, IReadOnlyList<string> stopIds, CancellationToken stopping);
}

internal sealed class CoachLedgerStore(WorldCharacters characters) : ICoachLedger
{
    public async Task<HashSet<string>> ReadAsync(ReadOnlyMemory<byte> owner, int characterId, CancellationToken stopping)
    {
        await using var connection = await characters.OpenAsync(stopping);
        await using var command = new MySqlCommand("""
            SELECT l.stop_id FROM character_coach_registrations l
            WHERE l.account_ref = @owner
              AND EXISTS (SELECT 1 FROM characters c WHERE c.character_id = @id AND c.account_ref = @owner)
            """, connection);
        AddCharacter(command, owner, characterId);
        await using var reader = await command.ExecuteReaderAsync(stopping);
        var stops = new HashSet<string>(StringComparer.Ordinal);
        while (await reader.ReadAsync(stopping)) stops.Add(reader.GetString(0));
        return stops;
    }

    public Task<bool> SignAsync(ReadOnlyMemory<byte> owner, int characterId, string stopId, CancellationToken stopping) =>
        SignAllAsync(owner, characterId, [stopId], stopping);

    public async Task<bool> SignAllAsync(ReadOnlyMemory<byte> owner, int characterId,
        IReadOnlyList<string> stopIds, CancellationToken stopping)
    {
        await using var connection = await characters.OpenAsync(stopping);
        await using var transaction = await connection.BeginTransactionAsync(stopping);
        await using var owned = new MySqlCommand("""
            SELECT character_id FROM characters WHERE character_id = @id AND account_ref = @owner FOR SHARE
            """, connection, transaction);
        AddCharacter(owned, owner, characterId);
        if (await owned.ExecuteScalarAsync(stopping) is null) return false;

        await using var command = new MySqlCommand("""
            INSERT INTO character_coach_registrations (account_ref, stop_id, registered_at_utc)
            SELECT account_ref, @stop, UTC_TIMESTAMP(6) FROM characters WHERE character_id = @id AND account_ref = @owner
            """, connection, transaction);
        AddCharacter(command, owner, characterId);
        var stop = command.Parameters.Add("@stop", MySqlDbType.VarChar, 32);
        foreach (var stopId in stopIds)
        {
            stop.Value = stopId;
            try
            {
                if (await command.ExecuteNonQueryAsync(stopping) != 1) return false;
            }
            catch (MySqlException error) when (error.ErrorCode == MySqlErrorCode.DuplicateKeyEntry)
            {
                // This account already signed the stop. Preserve its original timestamp.
            }
        }
        await transaction.CommitAsync(stopping);
        return true;
    }

    private static void AddCharacter(MySqlCommand command, ReadOnlyMemory<byte> owner, int characterId)
    {
        command.Parameters.AddWithValue("@id", characterId);
        command.Parameters.Add("@owner", MySqlDbType.VarBinary, 128).Value = owner.ToArray();
    }
}
