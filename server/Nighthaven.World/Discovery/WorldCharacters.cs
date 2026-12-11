using System.Data;
using MySqlConnector;

namespace Nighthaven.World.Discovery;

internal sealed class WorldCharacters(MySqlConnectionStringBuilder settings, Guid serverUuid, string worldId, int rosterPages)
{
    internal int RosterCapacity => rosterPages * CharacterRoster.MaximumSlots;
    public async Task CheckAsync(CancellationToken stopping)
    {
        await using var connection = await OpenAsync(stopping);
        _ = await HasCreationMetadataAsync(connection, null, stopping);
        await using var command = new MySqlCommand("SELECT character_id, account_ref FROM characters LIMIT 0", connection);
        await command.ExecuteScalarAsync(stopping);
    }

    internal const string MutationLock = "SELECT GET_LOCK('nighthaven_test_nds_character_create', 1)";

    public async Task<byte[]?> ListAsync(ReadOnlyMemory<byte> accountId, int page, CancellationToken stopping)
    {
        await using var connection = await OpenAsync(stopping);
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.RepeatableRead, true, stopping);
        var rows = await ReadRosterAsync(connection, transaction, accountId, stopping);
        return rows is null ? null : CharacterRoster.EncodePage(rows, page);
    }

    public async Task<CharacterRoster.Row?> FindAsync(ReadOnlyMemory<byte> accountId, int id, CancellationToken stopping)
    {
        await using var connection = await OpenAsync(stopping);
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.RepeatableRead, true, stopping);
        var rows = await ReadRosterAsync(connection, transaction, accountId, stopping);
        return rows?.Find(row => row.Id == id);
    }

    internal async Task<CharacterRoster.Row?> SaveAppearanceAsync(ReadOnlyMemory<byte> accountId,
        CharacterRoster.Row current, CharacterAppearance requested, CancellationToken stopping)
    {
        var original = current.Creation ?? throw new FormatException();
        var (name, fields, stats) = CharacterRoster.Decode(original);
        var prior = CharacterAppearance.FromFields(fields);
        if (prior == requested) return current;
        if (!requested.IsValid) throw new FormatException();
        requested.Apply(fields);
        var replacement = CharacterRoster.EncodeCreation(name, fields, stats);

        await using var connection = await OpenAsync(stopping);
        var legacy = await UsesLegacyCreationColumnsAsync(connection, null, stopping);
        await using var update = new MySqlCommand(legacy ? """
            UPDATE characters
            SET client_hair_color_id=@next_color, client_hair_length_id=@next_length,
                client_hair_style_id=@next_style, client_face_id=@next_face
            WHERE character_id=@id AND account_ref=@account
                AND client_hair_color_id=@prior_color AND client_hair_length_id=@prior_length
                AND client_hair_style_id=@prior_style AND client_face_id=@prior_face
            """ : """
            UPDATE character_creation_v4 AS m JOIN characters AS c ON c.character_id=m.character_id
            SET m.creation_payload=@replacement
            WHERE c.character_id=@id AND c.account_ref=@account AND m.creation_payload=@original
            """, connection);
        update.Parameters.AddWithValue("@id", current.Id);
        update.Parameters.Add("@account", MySqlDbType.VarBinary, 128).Value = accountId.ToArray();
        if (legacy)
        {
            AddAppearance(update, "next", requested);
            AddAppearance(update, "prior", prior);
        }
        else
        {
            update.Parameters.Add("@replacement", MySqlDbType.VarBinary, 128).Value = replacement;
            update.Parameters.Add("@original", MySqlDbType.VarBinary, 128).Value = original;
        }

        return await update.ExecuteNonQueryAsync(stopping) == 1
            ? current with { Creation = replacement } : null;
    }

    private static void AddAppearance(MySqlCommand command, string prefix, CharacterAppearance value)
    {
        command.Parameters.AddWithValue($"@{prefix}_color", value.HairColor);
        command.Parameters.AddWithValue($"@{prefix}_length", value.HairLength);
        command.Parameters.AddWithValue($"@{prefix}_style", value.HairStyle);
        command.Parameters.AddWithValue($"@{prefix}_face", value.Face);
    }

    public async Task<byte[]?> DeleteAsync(ReadOnlyMemory<byte> accountId, int id, int page, CancellationToken stopping)
    {
        await using var connection = await OpenAsync(stopping);
        // Creation and deletion use the same connection-scoped lock. The connection is unpooled.
        await using var gate = new MySqlCommand(MutationLock, connection);
        if (Convert.ToInt32(await gate.ExecuteScalarAsync(stopping)) != 1) return null;
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.RepeatableRead, stopping);
        var hasCreationMetadata = await HasCreationMetadataAsync(connection, transaction, stopping);
        await using var owner = new MySqlCommand("""
            SELECT character_id FROM characters WHERE character_id = @id AND account_ref = @account FOR UPDATE
            """, connection, transaction);
        owner.Parameters.AddWithValue("@id", id);
        owner.Parameters.Add("@account", MySqlDbType.VarBinary, 128).Value = accountId.ToArray();
        if (await owner.ExecuteScalarAsync(stopping) is not null)
        {
            // Earlier split schemas may store creation metadata without a cascading foreign key.
            if (hasCreationMetadata)
            {
                await using var metadata = new MySqlCommand("""
                    SELECT 1 FROM character_creation_v4 WHERE character_id = @id FOR UPDATE
                    """, connection, transaction);
                metadata.Parameters.AddWithValue("@id", id);
                if (await metadata.ExecuteScalarAsync(stopping) is not null)
                {
                    metadata.CommandText = "DELETE FROM character_creation_v4 WHERE character_id = @id";
                    if (await metadata.ExecuteNonQueryAsync(stopping) != 1) return null;
                }
            }
            owner.CommandText = "DELETE FROM characters WHERE character_id = @id AND account_ref = @account";
            if (await owner.ExecuteNonQueryAsync(stopping) != 1) return null;
        }

        var rows = await ReadRosterAsync(connection, transaction, accountId, stopping);
        if (rows is null) return null;
        var roster = CharacterRoster.EncodePage(rows, page);
        await transaction.CommitAsync(stopping);
        return roster;
    }

    private async Task<List<CharacterRoster.Row>?> ReadRosterAsync(MySqlConnection connection,
        MySqlTransaction transaction, ReadOnlyMemory<byte> accountId, CancellationToken stopping)
    {
        var hasCreationMetadata = await HasCreationMetadataAsync(connection, transaction, stopping);
        await using var ownership = new MySqlCommand("""
            SELECT EXISTS(SELECT 1 FROM characters WHERE account_ref IS NULL OR OCTET_LENGTH(account_ref) = 0),
                   EXISTS(SELECT 1 FROM characters WHERE account_ref = @account)
            """, connection, transaction);
        ownership.Parameters.Add("@account", MySqlDbType.VarBinary, 128).Value = accountId.ToArray();
        await using (var result = await ownership.ExecuteReaderAsync(stopping))
        {
            if (!await result.ReadAsync(stopping) || result.GetBoolean(0)) return null;
            if (!result.GetBoolean(1)) return [];
        }
        if (await UsesLegacyCreationColumnsAsync(connection, transaction, stopping))
        {
            return await LegacyCharacterCreation.ReadRowsAsync(connection, transaction, accountId, RosterCapacity + 1, stopping);
        }
        if (!hasCreationMetadata) return null;

        await using var roster = new MySqlCommand("""
            SELECT c.character_id, c.display_name, OCTET_LENGTH(m.creation_payload),
                   CASE WHEN OCTET_LENGTH(m.creation_payload) BETWEEN 41 AND 128 THEN m.creation_payload END
            FROM characters AS c
            LEFT JOIN character_creation_v4 AS m USING (character_id)
            WHERE c.account_ref = @account
            ORDER BY c.character_id LIMIT @limit
            """, connection, transaction);
        roster.Parameters.Add("@account", MySqlDbType.VarBinary, 128).Value = accountId.ToArray();
        roster.Parameters.AddWithValue("@limit", RosterCapacity + 1);
        var rows = new List<CharacterRoster.Row>();
        var ids = new HashSet<int>();
        await using var reader = await roster.ExecuteReaderAsync(stopping);
        while (await reader.ReadAsync(stopping))
        {
            var id = reader.GetInt64(0);
            if (id is < 1 or > int.MaxValue || reader.IsDBNull(1) || reader.IsDBNull(2) ||
                reader.IsDBNull(3) || reader.GetInt64(2) is < 41 or > 128 || !ids.Add((int)id))
            {
                return null;
            }
            rows.Add(new CharacterRoster.Row((int)id, reader.GetString(1), reader.GetFieldValue<byte[]>(3)));
        }
        return rows;
    }

    private static async Task<bool> UsesLegacyCreationColumnsAsync(MySqlConnection connection,
        MySqlTransaction? transaction, CancellationToken stopping)
    {
        var columns = LegacyCharacterCreation.Fields.Split(',', StringSplitOptions.TrimEntries);
        var names = string.Join(',', columns.Select(column => $"'{column}'"));
        await using var layout = new MySqlCommand($"""
            SELECT COUNT(*) FROM information_schema.COLUMNS
            WHERE TABLE_SCHEMA=DATABASE() AND TABLE_NAME='characters' AND COLUMN_NAME IN ({names})
            """, connection, transaction);
        return Convert.ToInt32(await layout.ExecuteScalarAsync(stopping)) == columns.Length;
    }

    internal async Task<MySqlConnection> OpenAsync(CancellationToken stopping)
    {
        var connection = new MySqlConnection(settings.ConnectionString);
        try
        {
            await connection.OpenAsync(stopping);
            await using var command = new MySqlCommand("""
                SELECT DATABASE(), @@GLOBAL.server_uuid, CURRENT_USER(), world_id, schema_version
                FROM world_metadata WHERE singleton_id = 1
                """, connection);
            await using var result = await command.ExecuteReaderAsync(stopping);
            if (!await result.ReadAsync(stopping) || result.GetString(0) != settings.Database ||
                !Guid.TryParseExact(result.GetString(1), "D", out var foundUuid) || foundUuid != serverUuid ||
                !result.GetString(2).AsSpan().StartsWith(settings.UserID + "@", StringComparison.Ordinal) ||
                result.GetString(3) != worldId || result.GetInt32(4) != 1)
            {
                throw new InvalidOperationException("Unexpected discovery world database identity.");
            }
            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    private static async Task<bool> HasCreationMetadataAsync(MySqlConnection connection, MySqlTransaction? transaction,
        CancellationToken stopping)
    {
        await using var command = new MySqlCommand("""
            SELECT EXISTS(
                SELECT 1 FROM information_schema.COLUMNS AS c
                JOIN information_schema.TABLES AS t USING (TABLE_SCHEMA, TABLE_NAME)
                WHERE c.TABLE_SCHEMA = DATABASE() AND c.TABLE_NAME = 'characters' AND c.COLUMN_NAME = 'account_ref'
                    AND c.DATA_TYPE = 'varbinary' AND c.CHARACTER_MAXIMUM_LENGTH = 128 AND t.ENGINE = 'InnoDB'
            ), (
                SELECT COUNT(*) FROM information_schema.COLUMNS AS c
                JOIN information_schema.TABLES AS t USING (TABLE_SCHEMA, TABLE_NAME)
                WHERE c.TABLE_SCHEMA = DATABASE() AND t.ENGINE = 'InnoDB'
                    AND ((c.TABLE_NAME = 'characters' AND c.COLUMN_NAME = 'display_name')
                    OR (c.TABLE_NAME = 'character_creation_v4' AND c.COLUMN_NAME IN ('character_id', 'creation_payload')))
            )
            """, connection, transaction);
        await using var result = await command.ExecuteReaderAsync(stopping);
        if (!await result.ReadAsync(stopping) || !result.GetBoolean(0))
        {
            throw new InvalidOperationException("Discovery requires InnoDB characters with account_ref VARBINARY(128).");
        }
        return result.GetInt32(1) == 3;
    }
}
