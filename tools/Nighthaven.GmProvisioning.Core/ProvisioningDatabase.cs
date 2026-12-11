using System.Data;
using System.Globalization;
using MySqlConnector;

namespace Nighthaven.GmProvisioning;

internal sealed class ProvisioningDatabase(
    MySqlConnectionStringBuilder settings, Guid serverUuid, Func<string> readSecret) : IAsyncDisposable, IDisposable
{
    private MySqlConnection? session;

    public string Target => $"{settings.Server}:{settings.Port}/{settings.Database} ({serverUuid:D})";

    public static ProvisioningDatabase FromEnvironment(Func<string> promptForPassword)
    {
        var profile = new ProvisioningConnectionProfile(
            RequireSetting("NIGHTHAVEN_GM_DB_HOST"),
            Environment.GetEnvironmentVariable("NIGHTHAVEN_GM_DB_PORT") ?? "3306",
            RequireSetting("NIGHTHAVEN_GM_DB_USER"),
            RequireSetting("NIGHTHAVEN_GM_DB_CA"),
            RequireSetting("NIGHTHAVEN_GM_DB_SERVER_UUID"),
            Environment.GetEnvironmentVariable("NIGHTHAVEN_GM_DB_CLIENT_PFX"));
        var useCertificate = !string.IsNullOrWhiteSpace(profile.Certificate);
        if (useCertificate && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("NIGHTHAVEN_GM_DB_PASSWORD")))
        {
            throw new ProvisioningConfigurationException("Clear NIGHTHAVEN_GM_DB_PASSWORD when using a client certificate.");
        }
        return FromProfile(profile, () => useCertificate
            ? Environment.GetEnvironmentVariable("NIGHTHAVEN_GM_DB_CLIENT_PFX_PASSWORD") ?? ""
            : Environment.GetEnvironmentVariable("NIGHTHAVEN_GM_DB_PASSWORD") ?? promptForPassword());
    }

    public static ProvisioningDatabase FromProfile(ProvisioningConnectionProfile profile, Func<string> readSecret)
    {
        var (port, serverUuid) = ValidateProfile(profile);
        var settings = new MySqlConnectionStringBuilder
        {
            Server = profile.Host,
            Port = port,
            Database = "nighthaven_accounts",
            UserID = profile.User,
            SslMode = MySqlSslMode.VerifyFull,
            SslCa = profile.Ca,
            ServerRedirectionMode = MySqlServerRedirectionMode.Disabled,
            AllowLoadLocalInfile = false,
            AllowPublicKeyRetrieval = false,
            AutoEnlist = false,
            Pooling = false,
            ConnectionTimeout = 5,
            DefaultCommandTimeout = 10
        };
        if (!string.IsNullOrWhiteSpace(profile.Certificate)) settings.CertificateFile = profile.Certificate;
        return new ProvisioningDatabase(settings, serverUuid, readSecret);
    }

    internal static (uint Port, Guid ServerUuid) ValidateProfile(ProvisioningConnectionProfile profile)
    {
        if (Uri.CheckHostName(profile.Host) == UriHostNameType.Unknown)
        {
            throw new ProvisioningConfigurationException("Enter one MySQL host name or address for NIGHTHAVEN_GM_DB_HOST.");
        }
        if (!Guid.TryParseExact(profile.ServerUuid, "D", out var serverUuid) || serverUuid == Guid.Empty)
        {
            throw new ProvisioningConfigurationException("NIGHTHAVEN_GM_DB_SERVER_UUID must be a MySQL server UUID.");
        }
        if (!uint.TryParse(profile.Port, NumberStyles.None, CultureInfo.InvariantCulture, out var port) || port is < 1 or > 65535)
        {
            throw new ProvisioningConfigurationException("NIGHTHAVEN_GM_DB_PORT must be a port from 1 through 65535.");
        }
        if (string.IsNullOrWhiteSpace(profile.User) || string.IsNullOrWhiteSpace(profile.Ca))
        {
            throw new ProvisioningConfigurationException("Enter the MySQL operator username and the trusted CA file.");
        }
        return (port, serverUuid);
    }

    public async Task VerifyConnectionAsync()
    {
        if (session is not null) return;
        var connection = await OpenSessionAsync();
        try
        {
            await using var command = new MySqlCommand("SELECT @@GLOBAL.server_uuid", connection);
            if (!Guid.TryParseExact(await command.ExecuteScalarAsync() as string, "D", out var actualServer) ||
                actualServer != serverUuid)
            {
                throw new ProvisioningConfigurationException("The MySQL server UUID did not match the configured target.");
            }
            session = connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    public async Task<ProvisioningReceipt> ProvisionAsync(Guid requestId, bool create, string username,
        string world, string approval, string? verifier, Action beforeSubmit) =>
        await CallAsync("""
            CALL provision_verified_gm(@server, @request, @operation, @username, @world, @approval, @verifier)
            """, requestId, command =>
        {
            command.Parameters.AddWithValue("@operation", create ? "create" : "grant");
            command.Parameters.AddWithValue("@username", username);
            command.Parameters.AddWithValue("@world", world);
            command.Parameters.AddWithValue("@approval", approval);
            command.Parameters.AddWithValue("@verifier", verifier);
        }, beforeSubmit) ?? throw new IOException("Account authority returned no provisioning receipt.");

    public Task<ProvisioningReceipt?> ReadReceiptAsync(Guid requestId) =>
        CallAsync("CALL get_gm_provisioning_receipt(@server, @request)", requestId);

    private async Task<ProvisioningReceipt?> CallAsync(string sql, Guid requestId,
        Action<MySqlCommand>? bind = null, Action? beforeSubmit = null)
    {
        session ??= await OpenSessionAsync();
        await using var command = new MySqlCommand(sql, session);
        command.Parameters.AddWithValue("@server", serverUuid.ToString("D"));
        command.Parameters.Add("@request", MySqlDbType.VarBinary, 16).Value = Convert.FromHexString(requestId.ToString("N"));
        bind?.Invoke(command);

        beforeSubmit?.Invoke();
        await using var reader = await command.ExecuteReaderAsync(CommandBehavior.SingleRow);
        if (!await reader.ReadAsync())
        {
            return null;
        }
        var outcome = reader.GetString(0);
        var accountId = reader.GetString(1);
        var world = reader.GetString(2);
        if (outcome is not ("granted" or "created" or "already_verified") ||
            accountId.Length is < 2 or > 256 || !accountId.All(Uri.IsHexDigit) ||
            world is not ("nighthaven" or "grease_monkey"))
        {
            throw new IOException("Account authority returned an invalid receipt.");
        }
        return new ProvisioningReceipt(outcome, accountId, world);
    }

    private async Task<MySqlConnection> OpenSessionAsync()
    {
        MySqlConnection connection;
        try
        {
            if (string.IsNullOrEmpty(settings.CertificateFile)) settings.Password = readSecret();
            else settings.CertificatePassword = readSecret();
            connection = new MySqlConnection(settings.ConnectionString);
        }
        finally
        {
            settings.Password = "";
            settings.CertificatePassword = "";
        }
        try
        {
            await connection.OpenAsync();
            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    public ValueTask DisposeAsync() => session?.DisposeAsync() ?? ValueTask.CompletedTask;
    public void Dispose() => session?.Dispose();

    private static string RequireSetting(string name)
    {
        var value = Environment.GetEnvironmentVariable(name);
        return !string.IsNullOrWhiteSpace(value)
            ? value
            : throw new ProvisioningConfigurationException($"Set {name} for the private account server.");
    }
}

internal sealed record ProvisioningConnectionProfile(string Host, string Port, string User, string Ca,
    string ServerUuid, string? Certificate = null);

internal sealed record ProvisioningReceipt(string Outcome, string AccountId, string WorldId);

internal sealed class ProvisioningConfigurationException(string message) : Exception(message);
