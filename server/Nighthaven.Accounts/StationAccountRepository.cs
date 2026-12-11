using System.Text;
using MySqlConnector;

namespace Nighthaven.Accounts;

public sealed class ActiveStationIdentity(byte[] accountId, uint stationId, string credentialStamp)
{
    public ReadOnlyMemory<byte> AccountId { get; } = accountId;
    public uint StationId { get; } = stationId;
    private string CredentialStamp { get; } = credentialStamp;

    public bool Matches(ActiveStationIdentity? other) => other is not null && StationId == other.StationId &&
        CredentialStamp == other.CredentialStamp && AccountId.Span.SequenceEqual(other.AccountId.Span);

    internal bool MatchesCredential(string stamp) => stamp == CredentialStamp;
}

public sealed class StationAccountRepository(SharedAccountRepository reader, SharedAccountRepository? writer = null)
{
    public async Task CheckAsync(CancellationToken stopping)
    {
        await CheckReaderAsync(stopping);
        await using var writeConnection = await GetWriter().OpenVerifiedAsync(stopping);
    }

    public async Task CheckReaderAsync(CancellationToken stopping)
    {
        await using var readConnection = await reader.OpenVerifiedAsync(stopping);
        await using var command = new MySqlCommand("""
            SELECT a.account_id, c.password_hash, s.station_id
            FROM accounts AS a JOIN account_credentials AS c USING (account_id)
            JOIN station_account_ids AS s USING (account_id) LIMIT 0
            """, readConnection);
        await command.ExecuteScalarAsync(stopping);
    }

    public async Task<uint?> AuthenticateAsync(string username, ReadOnlyMemory<char> password, CancellationToken stopping)
    {
        return (await AuthenticateIdentityAsync(username, password, stopping))?.StationId;
    }

    public async Task<ActiveStationIdentity?> AuthenticateIdentityAsync(string username, ReadOnlyMemory<char> password,
        CancellationToken stopping)
    {
        var verified = await reader.AuthenticateVerifiedAsync(username, password, stopping);
        if (verified is null) return null;

        var active = await ReadActiveIdentityAsync(username, stopping);
        return active is not null && active.AccountId.Span.SequenceEqual(verified.Id) &&
            active.MatchesCredential(verified.CredentialStamp) ? active : null;
    }

    public async Task<ActiveStationIdentity?> ReadActiveIdentityAsync(string username, CancellationToken stopping)
    {
        await using var connection = await reader.OpenVerifiedAsync(stopping);
        await using var command = new MySqlCommand("""
            SELECT a.account_id, s.station_id, c.password_hash
            FROM station_account_ids AS s JOIN accounts AS a USING (account_id)
            JOIN account_credentials AS c USING (account_id)
            WHERE a.username = @username AND a.enabled = TRUE
            """, connection);
        command.Parameters.Add("@username", MySqlDbType.VarChar, 64).Value = username;
        await using var result = await command.ExecuteReaderAsync(stopping);
        if (!await result.ReadAsync(stopping)) return null;

        var accountId = result.GetFieldValue<byte[]>(0);
        var stationId = result.GetUInt32(1);
        var verifier = result.GetString(2);
        return accountId.Length is >= 1 and <= 128 && stationId != 0 && Argon2idPassword.IsSupported(verifier)
            ? new ActiveStationIdentity(accountId, stationId, VerifiedSharedAccount.Stamp(verifier)) : null;
    }

    public async Task<uint> RegisterAsync(string username, ReadOnlyMemory<char> password, CancellationToken stopping)
    {
        stopping.ThrowIfCancellationRequested();
        var verifier = Argon2idPassword.Hash(password.Span);
        var accountId = Encoding.ASCII.GetBytes(Guid.NewGuid().ToString("D"));
        await using var connection = await GetWriter().OpenVerifiedAsync(stopping);
        await using var transaction = await connection.BeginTransactionAsync(stopping);

        await using var account = new MySqlCommand("""
            INSERT INTO accounts (account_id, username, enabled) VALUES (@id, @username, TRUE)
            """, connection, transaction);
        account.Parameters.Add("@id", MySqlDbType.VarBinary, 128).Value = accountId;
        account.Parameters.AddWithValue("@username", username);
        await account.ExecuteNonQueryAsync(stopping);

        await using var credentials = new MySqlCommand("""
            INSERT INTO account_credentials (account_id, password_hash) VALUES (@id, @verifier)
            """, connection, transaction);
        credentials.Parameters.Add("@id", MySqlDbType.VarBinary, 128).Value = accountId;
        credentials.Parameters.AddWithValue("@verifier", verifier);
        await credentials.ExecuteNonQueryAsync(stopping);

        await using var mapping = new MySqlCommand("INSERT INTO station_account_ids (account_id) VALUES (@id)", connection, transaction);
        mapping.Parameters.Add("@id", MySqlDbType.VarBinary, 128).Value = accountId;
        await mapping.ExecuteNonQueryAsync(stopping);
        if (mapping.LastInsertedId is < 1 or > uint.MaxValue)
        {
            throw new InvalidOperationException("The database did not assign a valid Station ID.");
        }

        await transaction.CommitAsync(stopping);
        return (uint)mapping.LastInsertedId;
    }

    private SharedAccountRepository GetWriter() => writer ?? throw new InvalidOperationException("No Station writer is configured.");
}
