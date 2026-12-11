using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using MySqlConnector;
using Nighthaven.Accounts;
using Nighthaven.World.Configuration;

namespace Nighthaven.World.Hosting;

internal sealed class OperatorAuthentication(
    int port, X509Certificate2 serverCertificate, IReadOnlyDictionary<string, OperatorIdentity> operators,
    GmAuthorizationRepository? gmAuthority, bool webAuthnEnabled = false, OperatorDeveloperSettings? developerConsole = null) : IDisposable
{
    public int Port => port;
    public X509Certificate2 ServerCertificate => serverCertificate;
    public GmAuthorizationRepository? GmAuthority => gmAuthority;
    public bool WebAuthnEnabled => webAuthnEnabled;
    internal OperatorDeveloperSettings? DeveloperConsole => developerConsole;
    internal bool HasAccountReference(byte[] account) =>
        operators.Values.Any(entry => entry.AccountReference is { } reference && reference.AsSpan().SequenceEqual(account));

    public static OperatorAuthentication Load(string path, int worldHealthPort, int? directoryPort)
    {
        var root = ConfigurationDocument.Read(path);
        root.Only("method", "port", "server_certificate", "password_env", "operators", "gm_authority", "webauthn", "developer_console");
        if (root.Require("method").Scalar().Value != "piv_mtls" ||
            !int.TryParse(root.Require("port").Scalar().Value, NumberStyles.None, CultureInfo.InvariantCulture, out var port) ||
            port is < 1 or > 65535 || port == worldHealthPort || port == directoryPort)
        {
            throw root.Location.Error("Operator authentication requires piv_mtls and a separate loopback port.");
        }

        var passwordVariable = root.Require("password_env").Scalar().Value;
        if (!passwordVariable.StartsWith("NIGHTHAVEN_", StringComparison.Ordinal) ||
            !passwordVariable.All(c => char.IsAsciiLetterUpper(c) || char.IsAsciiDigit(c) || c == '_') ||
            Environment.GetEnvironmentVariable(passwordVariable) is not { Length: > 0 } password)
        {
            throw root.Location.Error("Supply the operator server certificate password through its configured environment variable.");
        }

        var operators = new Dictionary<string, OperatorIdentity>(StringComparer.OrdinalIgnoreCase);
        var entries = root.Require("operators").List();
        if (entries.Count is < 1 or > 64)
        {
            throw root.Location.Error("Configure one to 64 operator certificates.");
        }
        foreach (var entry in entries)
        {
            var row = entry.Map();
            row.Only("id", "certificate_sha256", "account_ref", "developer");
            var id = row.Require("id").Scalar().Value;
            var hash = row.Require("certificate_sha256").Scalar().Value;
            var account = row.Get("account_ref")?.Scalar().Value;
            var developer = ReadBoolean(row.Get("developer"), defaultValue: false);
            if (id.Length is < 1 or > 64 || !id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_') ||
                hash.Length != 64 || !hash.All(Uri.IsHexDigit) ||
                (account is not null && (account.Length is < 2 or > 256 || (account.Length & 1) != 0 || !account.All(Uri.IsHexDigit))) ||
                !operators.TryAdd(hash, new OperatorIdentity(id, account is null ? null : Convert.FromHexString(account), developer)))
            {
                throw row.Location.Error("Configure a valid operator ID, a unique certificate fingerprint and a valid optional account reference.");
            }
        }

        var gmAuthority = root.Get("gm_authority") is { } configuration ? ReadGmAuthority(configuration.Map()) : null;
        var webAuthn = root.Get("webauthn")?.Scalar().Value switch
        {
            null or "false" => false,
            "true" => true,
            _ => throw root.Location.Error("Set webauthn to true or false.")
        };
        var developerSettings = ReadDeveloperConsole(root.Get("developer_console"));

        try
        {
            var certificatePath = Path.GetFullPath(root.Require("server_certificate").Scalar().Value, Path.GetDirectoryName(path)!);
            // Windows TLS needs access to the loaded key through Schannel.
            var flags = OperatingSystem.IsWindows() ? X509KeyStorageFlags.UserKeySet : X509KeyStorageFlags.EphemeralKeySet;
            var certificate = X509CertificateLoader.LoadPkcs12FromFile(certificatePath, password, flags);
            if (!certificate.HasPrivateKey || !IsValidNow(certificate))
            {
                certificate.Dispose();
                throw root.Location.Error("The operator HTTPS certificate needs a valid private key and current dates.");
            }
            return new OperatorAuthentication(port, certificate, operators, gmAuthority, webAuthn, developerSettings);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or CryptographicException)
        {
            throw root.Location.Error("The operator HTTPS certificate could not be loaded.");
        }
    }

    private static OperatorDeveloperSettings? ReadDeveloperConsole(ConfigValue? setting)
    {
        if (setting is ConfigMap options)
        {
            options.Only("enabled", "api_discovery", "diagnostics");
            var enabled = ReadBoolean(options.Get("enabled"), defaultValue: false);
            var discovery = ReadBoolean(options.Get("api_discovery"), defaultValue: true);
            var diagnostics = ReadBoolean(options.Get("diagnostics"), defaultValue: true);
            return enabled ? new OperatorDeveloperSettings(discovery, diagnostics) : null;
        }
        return ReadBoolean(setting, defaultValue: false) ? new OperatorDeveloperSettings(true, true) : null;
    }

    private static bool ReadBoolean(ConfigValue? value, bool defaultValue) => value?.Scalar().Value switch
    {
        null => defaultValue,
        "true" => true,
        "false" => false,
        _ => throw value.Location.Error("Expected true or false.")
    };

    public OperatorIdentity? FindOperator(X509Certificate2? certificate)
    {
        // TLS proves possession. The configured leaf pin is the trust anchor for this local endpoint.
        if (certificate is null || !IsValidNow(certificate) ||
            !certificate.Extensions.OfType<X509EnhancedKeyUsageExtension>().Any(extension =>
                extension.EnhancedKeyUsages.Cast<Oid>().Any(oid => oid.Value == "1.3.6.1.5.5.7.3.2")))
        {
            return null;
        }
        return operators.GetValueOrDefault(certificate.GetCertHashString(HashAlgorithmName.SHA256));
    }

    private static bool IsValidNow(X509Certificate2 certificate)
    {
        var now = DateTime.UtcNow;
        return now >= certificate.NotBefore.ToUniversalTime() && now <= certificate.NotAfter.ToUniversalTime();
    }

    private static GmAuthorizationRepository ReadGmAuthority(ConfigMap map)
    {
        map.Only("port", "user", "server_uuid", "password_env", "ca");
        var user = map.Require("user").Scalar().Value;
        var variable = map.Require("password_env").Scalar().Value;
        if (!Guid.TryParseExact(map.Require("server_uuid").Scalar().Value, "D", out var uuid) || uuid == Guid.Empty ||
            !uint.TryParse(map.Require("port").Scalar().Value, NumberStyles.None, CultureInfo.InvariantCulture, out var port) ||
            port is < 1 or > 65535 || user.Length is < 1 or > 32 ||
            !user.All(c => char.IsAsciiLetterOrDigit(c) || c == '_') || !variable.StartsWith("NIGHTHAVEN_", StringComparison.Ordinal) ||
            !variable.All(c => char.IsAsciiLetterUpper(c) || char.IsAsciiDigit(c) || c == '_') ||
            Environment.GetEnvironmentVariable(variable) is not { Length: > 0 } password)
        {
            throw map.Location.Error("Configure the world GM authority with a verified MySQL UUID, reader and secret.");
        }

        var ca = map.Get("ca")?.Scalar().Value;
        return new GmAuthorizationRepository(new SharedAccountRepository(new MySqlConnectionStringBuilder
        {
            Server = "127.0.0.1", Port = port, Database = "nighthaven_accounts", UserID = user, Password = password,
            SslMode = ca is null ? MySqlSslMode.Required : MySqlSslMode.VerifyFull, SslCa = ca ?? "",
            Pooling = false, ConnectionTimeout = 2, DefaultCommandTimeout = 2
        }, uuid));
    }

    public void Dispose() => serverCertificate.Dispose();
}

internal sealed record OperatorIdentity(string Id, byte[]? AccountReference, bool Developer = false);
internal sealed record OperatorDeveloperSettings(bool ApiDiscovery, bool Diagnostics);
