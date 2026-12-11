using System.Data;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using MySqlConnector;

namespace Nighthaven.Accounts;

public sealed class AccountDatabaseIdentityException(string message) : InvalidOperationException(message);

internal sealed record VerifiedSharedAccount(byte[] Id, string CredentialStamp)
{
    public static string Stamp(string verifier) => Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
}

public sealed class SharedAccountRepository
{
    private const string AccountSchema = "nighthaven_accounts";
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private readonly string connectionString;
    private readonly Guid expectedServerUuid;
    private readonly uint expectedServerPort;
    private readonly string expectedUser;

    public SharedAccountRepository(MySqlConnectionStringBuilder settings, Guid expectedServerUuid)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (settings.Database != AccountSchema || expectedServerUuid == Guid.Empty ||
            string.IsNullOrWhiteSpace(settings.UserID) ||
            settings.ConnectionProtocol != MySqlConnectionProtocol.Sockets ||
            Uri.CheckHostName(settings.Server) == UriHostNameType.Unknown)
        {
            throw new AccountDatabaseIdentityException("Select the shared account schema and one verified MySQL server.");
        }

        var loopback = string.Equals(settings.Server, "localhost", StringComparison.OrdinalIgnoreCase) ||
            IPAddress.TryParse(settings.Server, out var address) && IPAddress.IsLoopback(address);
        if (settings.SslMode != MySqlSslMode.VerifyFull && !(loopback && settings.SslMode == MySqlSslMode.Required))
        {
            throw new AccountDatabaseIdentityException("Use identity-verified MySQL TLS or a TLS-protected loopback connection.");
        }

        var connectionSettings = new MySqlConnectionStringBuilder(settings.ConnectionString)
        {
            ServerRedirectionMode = MySqlServerRedirectionMode.Disabled,
            AllowLoadLocalInfile = false,
            AllowPublicKeyRetrieval = false,
            AutoEnlist = false
        };
        if (settings.SslMode == MySqlSslMode.Required &&
            string.Equals(settings.Server, "localhost", StringComparison.OrdinalIgnoreCase))
        {
            connectionSettings.Server = IPAddress.Loopback.ToString();
        }
        connectionString = connectionSettings.ConnectionString;
        this.expectedServerUuid = expectedServerUuid;
        expectedServerPort = settings.Port;
        expectedUser = connectionSettings.UserID;
    }

    internal bool MatchesServer(Guid uuid, uint port) => expectedServerUuid == uuid && expectedServerPort == port;

    public async Task<bool> EnrollAsync(ReadOnlyMemory<byte> accountId, ReadOnlyMemory<char> password,
        CancellationToken cancellationToken = default)
    {
        if (accountId.Length is < 1 or > 128)
        {
            throw new ArgumentException("Invalid account reference length.", nameof(accountId));
        }

        if (password.Length is < 15 or > 128)
        {
            throw new ArgumentException("Use a password of 15 to 128 characters.", nameof(password));
        }

        var id = accountId.ToArray();
        await using var connection = await OpenVerifiedAsync(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        var verifier = Argon2idPassword.Hash(password.Span);
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);

        // Updating the account first serializes competing enrollments. The
        // credential insert and activation become visible in the same commit.
        await using var activate = new MySqlCommand("""
            UPDATE accounts SET enabled = TRUE, updated_at_utc = UTC_TIMESTAMP(6)
            WHERE account_id = @id AND enabled = FALSE
              AND NOT EXISTS (SELECT 1 FROM account_credentials WHERE account_id = @id)
            """, connection, transaction);
        BindAccountId(activate, id);
        if (await activate.ExecuteNonQueryAsync(cancellationToken) != 1)
        {
            return false;
        }

        await using var insert = new MySqlCommand("""
            INSERT INTO account_credentials (account_id, password_hash) VALUES (@id, @verifier)
            """, connection, transaction);
        BindAccountId(insert, id);
        insert.Parameters.Add("@verifier", MySqlDbType.VarChar, 512).Value = verifier;
        if (await insert.ExecuteNonQueryAsync(cancellationToken) != 1)
        {
            return false;
        }

        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task<byte[]?> AuthenticateAsync(string username, ReadOnlyMemory<char> password,
        CancellationToken cancellationToken = default) =>
        (await AuthenticateVerifiedAsync(username, password, cancellationToken))?.Id;

    internal async Task<VerifiedSharedAccount?> AuthenticateVerifiedAsync(string username, ReadOnlyMemory<char> password,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(username);
        if (!IsSupportedUsername(username) || password.Length is < 1 or > 128)
        {
            return null;
        }

        await using var connection = await OpenVerifiedAsync(cancellationToken);
        await using var lookup = new MySqlCommand("""
            SELECT a.account_id, c.password_hash
            FROM accounts AS a
            INNER JOIN account_credentials AS c ON c.account_id = a.account_id
            WHERE a.username = @username AND a.enabled = TRUE
            """, connection);
        lookup.Parameters.AddWithValue("@username", username);

        byte[]? id = null;
        string? verifier = null;
        await using (var reader = await lookup.ExecuteReaderAsync(CommandBehavior.SingleRow, cancellationToken))
        {
            if (await reader.ReadAsync(cancellationToken))
            {
                id = reader.GetFieldValue<byte[]>(0);
                verifier = reader.GetString(1);
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        var recognized = verifier is not null && Argon2idPassword.IsSupported(verifier);
        // Absent and unusable credentials still take one bounded verification.
        if (!Argon2idPassword.Verify(password.Span, recognized ? verifier : Argon2idPassword.DummyVerifier) ||
            !recognized || id is null)
        {
            return null;
        }

        // A password or status change while hashing invalidates the earlier read.
        await using var confirm = new MySqlCommand("""
            SELECT EXISTS (
                SELECT 1 FROM accounts AS a
                INNER JOIN account_credentials AS c ON c.account_id = a.account_id
                WHERE a.account_id = @id AND a.username = @username AND a.enabled = TRUE
                  AND CAST(c.password_hash AS BINARY) = CAST(@verifier AS BINARY)
            )
            """, connection);
        BindAccountId(confirm, id);
        confirm.Parameters.AddWithValue("@username", username);
        confirm.Parameters.Add("@verifier", MySqlDbType.VarChar, 512).Value = verifier;
        return Convert.ToInt32(await confirm.ExecuteScalarAsync(cancellationToken)) == 1
            ? new VerifiedSharedAccount(id, VerifiedSharedAccount.Stamp(verifier!)) : null;
    }

    internal async Task<MySqlConnection> OpenVerifiedAsync(CancellationToken cancellationToken)
    {
        var connection = new MySqlConnection(connectionString);
        try
        {
            await connection.OpenAsync(cancellationToken);
            await using var command = new MySqlCommand("SELECT DATABASE(), @@GLOBAL.server_uuid, CURRENT_USER()", connection);
            await using var reader = await command.ExecuteReaderAsync(CommandBehavior.SingleRow, cancellationToken);
            if (!await reader.ReadAsync(cancellationToken) || reader.IsDBNull(0) ||
                reader.GetString(0) != AccountSchema || reader.IsDBNull(1) ||
                !Guid.TryParseExact(reader.GetString(1), "D", out var uuid) || uuid != expectedServerUuid)
            {
                throw new AccountDatabaseIdentityException("MySQL server or shared account schema identity did not match.");
            }

            var user = reader.GetString(2);
            var separator = user.LastIndexOf('@');
            if (separator < 0 || !user.AsSpan(0, separator).Equals(expectedUser, StringComparison.Ordinal))
            {
                throw new AccountDatabaseIdentityException("The active MySQL account did not match the configured database user.");
            }

            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    private static void BindAccountId(MySqlCommand command, byte[] accountId) =>
        command.Parameters.Add("@id", MySqlDbType.VarBinary, 128).Value = accountId;

    public static bool IsSupportedUsername(string? username)
    {
        if (string.IsNullOrWhiteSpace(username) || username.Length > 128)
        {
            return false;
        }

        try
        {
            // Check for invalid UTF-16 before the provider encodes the name.
            _ = StrictUtf8.GetByteCount(username);
        }
        catch (EncoderFallbackException)
        {
            return false;
        }

        var length = 0;
        foreach (var symbol in username.EnumerateRunes())
        {
            if (++length > 64 || Rune.IsControl(symbol))
            {
                return false;
            }
        }

        return true;
    }
}
