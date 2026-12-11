using System.Data;
using System.Security.Cryptography;
using MySqlConnector;
using Nighthaven.World.Configuration;
using static Nighthaven.World.Discovery.DiscoveryProtocol;

namespace Nighthaven.World.Discovery;

internal readonly record struct CharacterCommandReply(byte[] Payload, int? Page = null);

internal sealed class LegacyCharacterCreation(WorldCharacters world, CreationSettings policy,
    Action<string, string>? reportCreation)
{
    internal const string Fields = """
        client_level,client_race_id,client_class_id,client_gender_id,client_hair_color_id,
        client_hair_length_id,client_hair_style_id,client_face_id,client_variant_id,
        creation_strength_points,creation_stamina_points,creation_agility_points,creation_dexterity_points,
        creation_wisdom_points,creation_intelligence_points,creation_charisma_points
        """;
    private static readonly string[] Races = ["human", "elf", "dark_elf", "gnome", "dwarf", "troll", "barbarian", "halfling", "erudite", "ogre"];
    private static readonly string[] Classes = ["warrior", "ranger", "paladin", "shadowknight", "monk", "bard", "rogue", "druid",
        "shaman", "cleric", "magician", "necromancer", "enchanter", "wizard", "alchemist"];
    private static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
        { "admin", "administrator", "moderator", "server", "system", "nighthaven", "greasemonkey", "gamemaster" };

    public async Task<CharacterCommandReply> HandleAsync(ReadOnlyMemory<byte> accountId, ReadOnlyMemory<byte> message, bool hasPager,
        CancellationToken stopping)
    {
        try
        {
            if (U16(message.Span) == 0x0012)
            {
                if (message.Length is not (2 or 4)) return new([0x2e, 0]);
                await using var connection = await world.OpenAsync(stopping);
                for (var attempt = 0; attempt < 8; attempt++)
                {
                    var name = "Aven" + string.Concat(Enumerable.Range(0, 5).Select(_ => (char)('a' + RandomNumberGenerator.GetInt32(26))));
                    await using var check = new MySqlCommand("SELECT 1 FROM characters WHERE LOWER(character_name)=LOWER(@name) LIMIT 1", connection);
                    check.Parameters.AddWithValue("@name", name);
                    if (await check.ExecuteScalarAsync(stopping) is not null) continue;
                    using var response = new MemoryStream();
                    Write16(response, 0x0012);
                    Write32(response, (uint)name.Length);
                    response.Write(System.Text.Encoding.ASCII.GetBytes(name));
                    return new(response.ToArray());
                }
                return new([0x2e, 0]);
            }

            var (nameInput, fields, stats) = CharacterRoster.Decode(message[2..].ToArray());
            if (Reserved.Contains(nameInput) || nameInput.StartsWith("gm", StringComparison.OrdinalIgnoreCase))
                return Reject("name_reserved", 0x65);
            var race = Races[fields[1]];
            var @class = Classes[fields[2]];
            var origin = fields[8] switch { 1 => "east", 2 => "west", _ => "default" };
            if (policy.Policy != "original_plus_allowlist" || !policy.ExperimentalAllowlist.Any(tuple =>
                tuple.Race == race && tuple.Class == @class && (tuple.Origin == origin || tuple.Origin == "default")))
                return Reject("creation_policy_rejected");
            return await CreateAsync(accountId, nameInput, race, @class, fields, stats, hasPager, stopping);
        }
        catch (MySqlException error) when (error.Number == 1062) { return Reject("name_unavailable", 0x2f); }
        catch (FormatException) { return Reject("invalid_creation_or_roster_data"); }
        catch (Exception error) when (DiscoveryHost.DatabaseFailure(error))
        {
            return Reject("database_operation_failed", status: "unavailable");
        }
    }

    private CharacterCommandReply Reject(string reason, byte opcode = 0x2e, string status = "ignored")
    {
        reportCreation?.Invoke(status, reason);
        return new([opcode, 0]);
    }

    private async Task<CharacterCommandReply> CreateAsync(ReadOnlyMemory<byte> accountId, string name, string race, string @class,
        int[] fields, int[] stats, bool hasPager, CancellationToken stopping)
    {
        // The connection is unpooled. Closing it releases the lock even on cancellation.
        await using var connection = await world.OpenAsync(stopping);
        await using var gate = new MySqlCommand(WorldCharacters.MutationLock, connection);
        if (Convert.ToInt32(await gate.ExecuteScalarAsync(stopping)) != 1)
            return Reject("roster_busy", status: "unavailable");
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.RepeatableRead, stopping);
        var capacity = hasPager ? world.RosterCapacity : CharacterRoster.MaximumSlots;
        var rows = await ReadRowsAsync(connection, transaction, accountId, capacity, stopping);
        var payload = CharacterRoster.EncodeCreation(name, fields, stats);
        var existing = rows.FindIndex(row => row.Creation!.AsSpan().SequenceEqual(payload));
        if (existing >= 0) return RosterReply(rows, existing, hasPager);

        await using var duplicate = new MySqlCommand("SELECT 1 FROM characters WHERE LOWER(character_name)=LOWER(@name) LIMIT 1", connection, transaction);
        duplicate.Parameters.AddWithValue("@name", name);
        if (await duplicate.ExecuteScalarAsync(stopping) is not null) return Reject("name_unavailable", 0x2f);
        if (rows.Count >= capacity) return Reject("roster_full");

        var values = fields.Concat(stats).ToArray();
        var placeholders = string.Join(',', Enumerable.Range(0, values.Length).Select(index => $"@v{index}"));
        await using var insert = new MySqlCommand($"""
            INSERT INTO characters (account_ref, character_name, race_key, class_key, {Fields})
            VALUES (@account, @name, @race, @class, {placeholders})
            """, connection, transaction);
        insert.Parameters.Add("@account", MySqlDbType.VarBinary, 128).Value = accountId.ToArray();
        insert.Parameters.AddWithValue("@name", name);
        insert.Parameters.AddWithValue("@race", race);
        insert.Parameters.AddWithValue("@class", @class);
        for (var i = 0; i < values.Length; i++) insert.Parameters.AddWithValue($"@v{i}", values[i]);
        await insert.ExecuteNonQueryAsync(stopping);
        var roster = RosterReply(await ReadRowsAsync(connection, transaction, accountId, capacity, stopping), rows.Count, hasPager);
        await transaction.CommitAsync(stopping);
        return roster;
    }

    private static CharacterCommandReply RosterReply(List<CharacterRoster.Row> rows, int slot, bool hasPager)
    {
        var page = slot / CharacterRoster.MaximumSlots;
        return new(CharacterRoster.EncodePage(rows, page), hasPager ? page : null);
    }

    public static async Task<List<CharacterRoster.Row>> ReadRowsAsync(MySqlConnection connection, MySqlTransaction transaction,
        ReadOnlyMemory<byte> accountId, int limit, CancellationToken stopping)
    {
        await using var command = new MySqlCommand($"""
            SELECT character_id,character_name,{Fields} FROM characters
            WHERE account_ref=@account ORDER BY character_id LIMIT @limit
            """, connection, transaction);
        command.Parameters.Add("@account", MySqlDbType.VarBinary, 128).Value = accountId.ToArray();
        command.Parameters.AddWithValue("@limit", limit);
        var rows = new List<CharacterRoster.Row>();
        await using var reader = await command.ExecuteReaderAsync(stopping);
        while (await reader.ReadAsync(stopping))
        {
            var id = reader.GetInt64(0);
            var name = reader.GetString(1);
            var values = new int[16];
            for (var i = 0; i < values.Length; i++)
            {
                if (reader.IsDBNull(i + 2)) throw new FormatException();
                values[i] = reader.GetInt32(i + 2);
            }
            if (id is < 1 or > int.MaxValue) throw new FormatException();
            rows.Add(new((int)id, name, CharacterRoster.EncodeCreation(name, values.AsSpan(0, 9), values.AsSpan(9))));
        }
        return rows;
    }
}
