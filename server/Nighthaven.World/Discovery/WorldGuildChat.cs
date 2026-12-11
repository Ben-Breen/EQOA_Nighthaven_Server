using MySqlConnector;

namespace Nighthaven.World.Discovery;

internal sealed record GuildChatRoster(ulong Id, string Name, string MessageOfTheDay, IReadOnlySet<int> Members);

internal sealed class WorldGuildChat(WorldCharacters characters)
{
    internal async Task<GuildChatRoster?> ReadAsync(int characterId, CancellationToken stopping)
    {
        try
        {
            await using var connection = await characters.OpenAsync(stopping);
            await using var command = new MySqlCommand("""
                SELECT g.guild_id, g.guild_name, g.message_of_the_day, audience.character_id
                FROM guild_chat_members AS sender
                JOIN guild_chat_guilds AS g ON g.guild_id = sender.guild_id
                JOIN guild_chat_members AS audience ON audience.guild_id = sender.guild_id
                WHERE sender.character_id = @character
                """, connection);
            command.Parameters.Add("@character", MySqlDbType.Int32).Value = characterId;
            await using var rows = await command.ExecuteReaderAsync(stopping);
            if (!await rows.ReadAsync(stopping)) return null;

            var members = new HashSet<int>();
            var result = new GuildChatRoster(rows.GetUInt64(0), rows.GetString(1), rows.GetString(2), members);
            do
            {
                var id = rows.GetUInt64(3);
                if (id is > 0 and <= int.MaxValue) members.Add((int)id);
            } while (await rows.ReadAsync(stopping));
            return result;
        }
        catch (Exception error) when (DiscoveryHost.DatabaseFailure(error))
        {
            // Guild membership is optional on a testing schema and fails closed if unavailable.
            return null;
        }
    }
}
