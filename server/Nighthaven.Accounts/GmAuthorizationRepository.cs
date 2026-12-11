using MySqlConnector;

namespace Nighthaven.Accounts;

public sealed record GmAuthorization(string Role, ulong Version, string[] Capabilities);

public sealed class GmAuthorizationRepository(SharedAccountRepository accounts)
{
    public bool MatchesServer(Guid uuid, uint port) => accounts.MatchesServer(uuid, port);

    public async Task<GmAuthorization?> ReadActiveAsync(byte[] accountId, string worldId, CancellationToken cancellationToken)
    {
        await using var connection = await accounts.OpenVerifiedAsync(cancellationToken);
        await using var command = new MySqlCommand("""
            SELECT role, authorization_version, capability
            FROM active_gm_authorizations
            WHERE account_id = @id AND world_id = @world
            ORDER BY capability LIMIT 65
            """, connection);
        command.Parameters.Add("@id", MySqlDbType.VarBinary, 128).Value = accountId;
        command.Parameters.Add("@world", MySqlDbType.VarChar, 32).Value = worldId;
        await using var rows = await command.ExecuteReaderAsync(cancellationToken);
        string? role = null;
        ulong version = 0;
        var capabilities = new List<string>();
        while (await rows.ReadAsync(cancellationToken))
        {
            var nextRole = rows.GetString(0);
            var nextVersion = rows.GetUInt64(1);
            var capability = rows.GetString(2);
            if (!ValidCode(nextRole) || !ValidCode(capability) || nextVersion == 0 || capabilities.Count == 64 ||
                (role is not null && (role != nextRole || version != nextVersion)))
            {
                throw new InvalidOperationException("The staff authority returned an invalid capability record.");
            }
            role = nextRole;
            version = nextVersion;
            capabilities.Add(capability);
        }

        return role is null ? null : new GmAuthorization(role, version, capabilities.ToArray());
    }

    private static bool ValidCode(string value) => value is { Length: > 0 and <= 64 } &&
        value.All(character => char.IsAsciiLetterLower(character) || char.IsAsciiDigit(character) || character is '_' or '.');
}
