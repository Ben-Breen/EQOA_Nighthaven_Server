using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using MySqlConnector;
using Nighthaven.Accounts;
using Nighthaven.Diagnostics;

const string usage = "Usage: nighthaven-accounts enroll | verify | handoff <world-id> <directory-port>";

if (args is ["--help"])
{
    Console.WriteLine(usage);
    return 0;
}

var handoff = args is ["handoff", _, _];
if (!handoff && args is not (["enroll"] or ["verify"]))
{
    Console.Error.WriteLine(usage);
    return 2;
}

if (Console.IsInputRedirected || (handoff && Console.IsOutputRedirected))
{
    Console.Error.WriteLine("A private interactive terminal is required for account prompts.");
    return 2;
}

try
{
    OperationsConsole.WriteBanner("Accounts");
    var settings = ReadDatabaseSettings(out var serverUuid);
    var repository = new SharedAccountRepository(settings, serverUuid);
    if (args[0] == "enroll")
    {
        return await EnrollAsync(repository, settings, serverUuid);
    }

    if (handoff)
    {
        if (!int.TryParse(args[2], NumberStyles.None, CultureInfo.InvariantCulture, out var directoryPort) ||
            directoryPort is < 1 or > 65535)
        {
            throw new AccountInputException("Enter a development directory port from 1 through 65535.");
        }

        using var login = new DevelopmentAccountLogin(repository, directoryPort,
            RequiredSetting("NIGHTHAVEN_DEVELOPMENT_LOGIN_TOKEN"));
        return await VerifyAsync(repository, login, args[1]);
    }

    return await VerifyAsync(repository);
}
catch (AccountInputException error)
{
    Console.Error.WriteLine(error.Message);
    return 2;
}
catch (AccountDatabaseIdentityException)
{
    Console.Error.WriteLine("The MySQL server identity did not match the configured account store.");
    return 1;
}
catch (DevelopmentHandoffException error)
{
    Console.Error.WriteLine(error.Message);
    return 1;
}
catch (OperationCanceledException)
{
    Console.Error.WriteLine("Account operation cancelled.");
    return 1;
}
catch (MySqlException error)
{
    Console.Error.WriteLine("Account database operation failed.");
    Console.Error.WriteLine($"MySQL error number: {error.Number}");
    Console.Error.WriteLine($"SQL state: {error.SqlState}");

    return 1;
}
catch (Exception error) when (
    error is IOException or InvalidOperationException or CryptographicException)
{
    Console.Error.WriteLine("Account operation failed.");
    Console.Error.WriteLine($"Exception type: {error.GetType().FullName}");
    Console.Error.WriteLine($"Stack trace: {error.StackTrace}");

    return 1;
}
catch (ArgumentException)
{
    Console.Error.WriteLine("The supplied account information or development directory settings are invalid.");
    return 2;
}

static MySqlConnectionStringBuilder ReadDatabaseSettings(out Guid serverUuid)
{
    var host = Environment.GetEnvironmentVariable("NIGHTHAVEN_ACCOUNTS_DB_HOST") ?? "127.0.0.1";
    if (host.Equals("localhost", StringComparison.OrdinalIgnoreCase))
    {
        host = "127.0.0.1";
    }
    if (!IPAddress.TryParse(host, out var address) || !IPAddress.IsLoopback(address))
    {
        throw new AccountInputException("NIGHTHAVEN_ACCOUNTS_DB_HOST must be a loopback address or localhost.");
    }

    var portValue = Environment.GetEnvironmentVariable("NIGHTHAVEN_ACCOUNTS_DB_PORT") ?? "3306";
    if (!uint.TryParse(portValue, NumberStyles.None, CultureInfo.InvariantCulture, out var port) || port is < 1 or > 65535)
    {
        throw new AccountInputException("NIGHTHAVEN_ACCOUNTS_DB_PORT must be a port from 1 through 65535.");
    }

    var uuidValue = RequiredSetting("NIGHTHAVEN_ACCOUNTS_DB_SERVER_UUID");
    if (!Guid.TryParseExact(uuidValue, "D", out serverUuid) || serverUuid == Guid.Empty)
    {
        throw new AccountInputException("NIGHTHAVEN_ACCOUNTS_DB_SERVER_UUID must be the expected MySQL server UUID.");
    }

    return new MySqlConnectionStringBuilder
    {
        Server = address.ToString(),
        Port = port,
        Database = "nighthaven_accounts",
        UserID = RequiredSetting("NIGHTHAVEN_ACCOUNTS_DB_USER"),
        Password = Environment.GetEnvironmentVariable("NIGHTHAVEN_ACCOUNTS_DB_PASSWORD") ?? ReadDatabasePassword(),
        SslMode = MySqlSslMode.Required,
        Pooling = false,
        ConnectionTimeout = 5,
        DefaultCommandTimeout = 10
    };
}

static string RequiredSetting(string name)
{
    var value = Environment.GetEnvironmentVariable(name);
    return string.IsNullOrWhiteSpace(value) ? throw new AccountInputException($"Set {name}.") : value;
}

static string ReadDatabasePassword()
{
    Span<char> password = stackalloc char[512];
    try
    {
        var length = ReadSecret("MySQL password", password);
        return new string(password[..length]);
    }
    finally
    {
        password.Clear();
    }
}

static async Task<int> EnrollAsync(SharedAccountRepository repository, MySqlConnectionStringBuilder settings, Guid serverUuid)
{
    var hexadecimal = ReadLine("Account ID (hexadecimal)").Trim();
    if (hexadecimal.Length is < 2 or > 256 || hexadecimal.Length % 2 != 0 || !hexadecimal.All(Uri.IsHexDigit))
    {
        throw new AccountInputException("Enter the full account ID as 2–256 hexadecimal characters in byte pairs.");
    }
    var accountId = Convert.FromHexString(hexadecimal);

    Console.WriteLine($"Account store: {settings.Server}:{settings.Port}/{settings.Database} ({serverUuid:D})");
    if (ReadLine("Enroll the selected account on this server? (yes/no)") != "yes")
    {
        throw new OperationCanceledException();
    }

    var password = new char[128];
    var confirmation = new char[128];
    try
    {
        var length = ReadSecret("Initial account password (15–128 characters)", password);
        if (length < 15)
        {
            throw new AccountInputException("Use at least 15 characters for an initial account password.");
        }

        var confirmationLength = ReadSecret("Confirm initial account password", confirmation);
        if (!password.AsSpan(0, length).SequenceEqual(confirmation.AsSpan(0, confirmationLength)))
        {
            throw new AccountInputException("Passwords differ.");
        }
        confirmation.AsSpan().Clear();

        if (await repository.EnrollAsync(accountId, password.AsMemory(0, length)))
        {
            Console.WriteLine("Account enrolled.");
            return 0;
        }

        Console.Error.WriteLine("Account is unavailable for initial enrollment.");
        return 1;
    }
    finally
    {
        password.AsSpan().Clear();
        confirmation.AsSpan().Clear();
        CryptographicOperations.ZeroMemory(accountId);
    }
}

static async Task<int> VerifyAsync(SharedAccountRepository repository, DevelopmentAccountLogin? login = null, string worldId = "")
{
    var username = ReadLine("Account username");
    if (string.IsNullOrWhiteSpace(username) || username.EnumerateRunes().Count() > 64 || username.Any(char.IsControl))
    {
        throw new AccountInputException("Enter an account username of up to 64 characters.");
    }

    var password = new char[128];
    try
    {
        var length = ReadSecret("Account password", password);
        if (login is not null)
        {
            var grant = await login.LoginAsync(worldId, username, password.AsMemory(0, length));
            if (grant is null)
            {
                Console.Error.WriteLine("Account credentials rejected.");
                return 1;
            }

            Console.WriteLine($"Single-use handoff (valid for up to {grant.ExpiresInSeconds} seconds): {grant.Token}");
            return 0;
        }

        var accountId = await repository.AuthenticateAsync(username, password.AsMemory(0, length));
        if (accountId is null)
        {
            Console.Error.WriteLine("Account credentials rejected.");
            return 1;
        }

        CryptographicOperations.ZeroMemory(accountId);
        Console.WriteLine("Account credentials accepted.");
        return 0;
    }
    finally
    {
        password.AsSpan().Clear();
    }
}

static string ReadLine(string prompt)
{
    Console.Write($"{prompt}: ");
    return Console.ReadLine() ?? throw new OperationCanceledException();
}

static int ReadSecret(string prompt, Span<char> buffer)
{
    buffer.Clear();
    Console.Write($"{prompt}: ");
    var length = 0;
    var overflow = 0;
    while (true)
    {
        var key = Console.ReadKey(intercept: true);
        switch (key.Key)
        {
            case ConsoleKey.Enter:
                Console.WriteLine();
                if (overflow > 0)
                {
                    throw new AccountInputException($"Password exceeds the limit of {buffer.Length} characters.");
                }
                return length;
            case ConsoleKey.Escape:
                Console.WriteLine();
                throw new OperationCanceledException();
            case ConsoleKey.Backspace when overflow > 0:
                overflow--;
                Console.Write("\b \b");
                break;
            case ConsoleKey.Backspace when length > 0:
                buffer[--length] = '\0';
                Console.Write("\b \b");
                break;
            default:
                if (!char.IsControl(key.KeyChar))
                {
                    Console.Write('*');
                    if (length == buffer.Length)
                    {
                        overflow++;
                    }
                    else
                    {
                        buffer[length++] = key.KeyChar;
                    }
                }
                break;
        }
    }
}

internal sealed class AccountInputException(string message) : Exception(message);
