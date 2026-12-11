using System.Buffers.Text;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using MySqlConnector;
using Nighthaven.Accounts;

if (args.Length != 2 || !uint.TryParse(args[0], NumberStyles.None, CultureInfo.InvariantCulture, out var port) ||
    port is < 1 or > 65535 || !Guid.TryParseExact(args[1], "D", out var serverUuid) || serverUuid == Guid.Empty)
{
    Console.Error.WriteLine("FAIL Expected a disposable MySQL port and server UUID.");
    return 2;
}

// This synthetic fixture was generated independently with PHP 8.4's password_hash.
const string vectorPassword = "Synthetic enrollment fixture 19456";
const string vector = "$argon2id$v=19$m=19456,t=2,p=1$WllSL2txU2Q1bW15RzFKTQ$BypvCgGuUH4A1GoN4EowpGQRFSl6rs5nV3eJB3JUKHc";
const string firstPassword = "Synthetic papér lantern 42";
const string retryPassword = "Synthetic alternate enrollment 43";
var primaryId = Convert.FromHexString("0080FF31000000000000000000000001");
var concurrentId = Convert.FromHexString("0080FF31000000000000000000000002");
var rollbackId = Convert.FromHexString("0080FF31000000000000000000000003");

var passed = 0;
var currentCheck = "initializing disposable account checks";
try
{
    Check("Independent PHP Argon2id fixture verifies",
        Argon2idPassword.Verify(vectorPassword, vector));
    Check("The fixture rejects a different password",
        !Argon2idPassword.Verify(firstPassword, vector));
    var firstVerifier = Argon2idPassword.Hash(firstPassword);
    var secondVerifier = Argon2idPassword.Hash(firstPassword);
    Check("Fresh salts produce distinct valid verifiers",
        firstVerifier != secondVerifier &&
        Argon2idPassword.Verify(firstPassword, firstVerifier) &&
        Argon2idPassword.Verify(firstPassword, secondVerifier));
    Check("Malformed and unsupported PHC profiles are rejected",
        !Argon2idPassword.Verify(vectorPassword, "$argon2id$broken") &&
        !Argon2idPassword.Verify(vectorPassword, vector.Replace("m=19456", "m=19457", StringComparison.Ordinal)) &&
        !Argon2idPassword.Verify(vectorPassword, string.Concat(vector, new string('A', 1024))));

    var readerSettings = Settings("nha_reader_fixture", "NIGHTHAVEN_ACCOUNTS_SMOKE_READER_PASSWORD");
    var writerSettings = Settings("nha_writer_fixture", "NIGHTHAVEN_ACCOUNTS_SMOKE_WRITER_PASSWORD");
    var limitedSettings = Settings("nha_limited_fixture", "NIGHTHAVEN_ACCOUNTS_SMOKE_LIMITED_PASSWORD");
    var reader = new SharedAccountRepository(readerSettings, serverUuid);
    var writer = new SharedAccountRepository(writerSettings, serverUuid);
    var limited = new SharedAccountRepository(limitedSettings, serverUuid);
    var wrongTarget = new SharedAccountRepository(writerSettings, Guid.NewGuid());

    currentCheck = "rejected account states";
    Check("Unknown, unprovisioned, malformed, and disabled accounts are rejected",
        await reader.AuthenticateAsync("absent_fixture", vectorPassword.AsMemory()) is null &&
        await reader.AuthenticateAsync("primary_fixture", firstPassword.AsMemory()) is null &&
        await reader.AuthenticateAsync("malformed_fixture", vectorPassword.AsMemory()) is null &&
        await reader.AuthenticateAsync("disabled_fixture", vectorPassword.AsMemory()) is null &&
        await reader.AuthenticateAsync("no_verifier_fixture", vectorPassword.AsMemory()) is null);

    currentCheck = "wrong MySQL identity";
    Check("An unexpected MySQL UUID prevents authentication and enrollment",
        await Rejected<AccountDatabaseIdentityException>(() =>
            wrongTarget.AuthenticateAsync("primary_fixture", firstPassword.AsMemory())) &&
        await Rejected<AccountDatabaseIdentityException>(() => wrongTarget.EnrollAsync(primaryId, firstPassword.AsMemory())) &&
        await ReadEnrollmentState(primaryId) == "0:0");

    currentCheck = "read-only database user";
    Check("The authentication reader cannot enroll a player",
        await PermissionDenied(() => reader.EnrollAsync(rollbackId, firstPassword.AsMemory()), "UPDATE") &&
        await ReadEnrollmentState(rollbackId) == "0:0");

    currentCheck = "failed verifier insertion";
    Check("A denied verifier insertion rolls back account activation",
        await PermissionDenied(() => limited.EnrollAsync(rollbackId, firstPassword.AsMemory()), "INSERT") &&
        await ReadEnrollmentState(rollbackId) == "0:0");

    currentCheck = "initial account enrollment";
    Check("Initial enrollment activates the account with one verifier",
        await writer.EnrollAsync(primaryId, firstPassword.AsMemory()) &&
        await ReadEnrollmentState(primaryId) == "1:1");

    currentCheck = "valid player authentication";
    var authenticatedId = await reader.AuthenticateAsync("PRIMARY_FIXTURE", firstPassword.AsMemory());
    Check("Case-insensitive login returns the exact stored binary account ID",
        authenticatedId is not null && authenticatedId.AsSpan().SequenceEqual(primaryId));
    Check("An active account rejects the wrong password",
        await reader.AuthenticateAsync("primary_fixture", retryPassword.AsMemory()) is null);

    currentCheck = "isolated development directory handoff";
    var deniedSettings = new MySqlConnectionStringBuilder(readerSettings.ConnectionString) { Password = Guid.NewGuid().ToString("N") };
    await CheckDevelopmentHandoff(reader, wrongTarget, new SharedAccountRepository(deniedSettings, serverUuid));

    currentCheck = "repeated initial account enrollment";
    Check("A second enrollment cannot replace an existing verifier",
        !await writer.EnrollAsync(primaryId, retryPassword.AsMemory()) &&
        await reader.AuthenticateAsync("primary_fixture", firstPassword.AsMemory()) is not null &&
        await reader.AuthenticateAsync("primary_fixture", retryPassword.AsMemory()) is null);

    currentCheck = "concurrent initial account enrollment";
    using var start = new ManualResetEventSlim(false);
    var attempts = new[] { firstPassword, retryPassword }.Select(password => Task.Run(async () =>
    {
        start.Wait(TimeSpan.FromSeconds(10));
        return await writer.EnrollAsync(concurrentId, password.AsMemory());
    })).ToArray();
    start.Set();
    var outcomes = await Task.WhenAll(attempts);
    var concurrentWinner = outcomes[0] ? firstPassword : retryPassword;
    var concurrentLoser = outcomes[0] ? retryPassword : firstPassword;
    Check("Concurrent initial enrollments establish one active verifier",
        outcomes.Count(succeeded => succeeded) == 1 &&
        await ReadEnrollmentState(concurrentId) == "1:1" &&
        await reader.AuthenticateAsync("concurrent_fixture", concurrentWinner.AsMemory()) is not null &&
        await reader.AuthenticateAsync("concurrent_fixture", concurrentLoser.AsMemory()) is null);

    currentCheck = "account disable after authentication";
    await using (var connection = await OpenWriter())
    {
        await using var command = new MySqlCommand(
            "UPDATE accounts SET enabled = FALSE WHERE account_id = @id", connection);
        command.Parameters.Add("@id", MySqlDbType.VarBinary, 128).Value = primaryId;
        if (await command.ExecuteNonQueryAsync() != 1)
        {
            throw new InvalidOperationException();
        }
    }
    Check("Disabling an enrolled account stops login and bars initial reenrollment",
        await reader.AuthenticateAsync("primary_fixture", firstPassword.AsMemory()) is null &&
        !await writer.EnrollAsync(primaryId, retryPassword.AsMemory()) &&
        await ReadEnrollmentState(primaryId) == "0:1");

    Console.WriteLine($"{passed} shared account authentication checks passed.");
    return 0;

    async Task<MySqlConnection> OpenWriter()
    {
        var connection = new MySqlConnection(writerSettings.ConnectionString);
        try
        {
            await connection.OpenAsync();
            await using var guard = new MySqlCommand("SELECT @@GLOBAL.server_uuid", connection);
            if (await guard.ExecuteScalarAsync() is not string actual || !Guid.TryParse(actual, out var parsed) ||
                parsed != serverUuid)
            {
                throw new InvalidOperationException();
            }
            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    async Task<string?> ReadEnrollmentState(byte[] id)
    {
        await using var connection = await OpenWriter();
        await using var command = new MySqlCommand("""
            SELECT CONCAT(a.enabled, ':', EXISTS(SELECT 1 FROM account_credentials AS c WHERE c.account_id = a.account_id))
            FROM accounts AS a WHERE a.account_id = @id
            """, connection);
        command.Parameters.Add("@id", MySqlDbType.VarBinary, 128).Value = id;
        return await command.ExecuteScalarAsync() as string;
    }
}
catch (MySqlException exception)
{
    Console.Error.WriteLine($"FAIL {currentCheck} (MySQL error {exception.Number}).");
    return 1;
}
catch (Exception exception)
{
    Console.Error.WriteLine($"FAIL {currentCheck} ({exception.GetType().Name}).");
    return 1;
}

MySqlConnectionStringBuilder Settings(string user, string passwordEnvironment)
{
    var password = Environment.GetEnvironmentVariable(passwordEnvironment);
    if (string.IsNullOrEmpty(password))
    {
        throw new InvalidOperationException();
    }
    return new MySqlConnectionStringBuilder
    {
        Server = "127.0.0.1",
        Port = port,
        Database = "nighthaven_accounts",
        UserID = user,
        Password = password,
        SslMode = MySqlSslMode.Required,
        Pooling = false
    };
}

void Check(string label, bool passedCheck)
{
    currentCheck = label;
    if (!passedCheck)
    {
        throw new InvalidOperationException();
    }
    passed++;
    Console.WriteLine($"PASS {label}");
}

async Task CheckDevelopmentHandoff(
    SharedAccountRepository reader, SharedAccountRepository wrongTarget, SharedAccountRepository deniedLogin)
{
    const string worldId = "nighthaven_dev";
    const string worldPath = $"/internal/worlds/{worldId}";
    var directoryPort = int.Parse(Environment.GetEnvironmentVariable("NIGHTHAVEN_ACCOUNTS_SMOKE_DIRECTORY_PORT")!,
        CultureInfo.InvariantCulture);
    var loginToken = Environment.GetEnvironmentVariable("NIGHTHAVEN_ACCOUNTS_SMOKE_LOGIN_TOKEN")!;
    var worldToken = Environment.GetEnvironmentVariable("NIGHTHAVEN_ACCOUNTS_SMOKE_WORLD_TOKEN")!;
    var instance = Guid.NewGuid().ToString("D");
    using var http = new HttpClient(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false })
    {
        BaseAddress = new UriBuilder(Uri.UriSchemeHttp, "127.0.0.1", directoryPort).Uri,
        Timeout = TimeSpan.FromSeconds(2)
    };
    using var login = new DevelopmentAccountLogin(reader, directoryPort, loginToken);
    using var wrongDatabaseLogin = new DevelopmentAccountLogin(wrongTarget, directoryPort, loginToken);
    using var deniedDatabaseLogin = new DevelopmentAccountLogin(deniedLogin, directoryPort, loginToken);

    // No lease exists here. A directory call with the wrong password would fail with HTTP 503.
    Check("Rejected credentials produce no handoff even while the world is unavailable",
        await login.LoginAsync(worldId, "primary_fixture", retryPassword.AsMemory()) is null);
    Check("A failed database identity check prevents handoff",
        await Rejected<AccountDatabaseIdentityException>(() =>
            wrongDatabaseLogin.LoginAsync(worldId, "primary_fixture", firstPassword.AsMemory())));
    Check("MySQL access denial prevents handoff",
        await Rejected<MySqlException>(() => deniedDatabaseLogin.LoginAsync(worldId, "primary_fixture", firstPassword.AsMemory())));

    using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
    while (true)
    {
        try
        {
            using var response = await http.GetAsync("/internal/worlds", deadline.Token);
            response.EnsureSuccessStatusCode();
            break;
        }
        catch (HttpRequestException)
        {
            await Task.Delay(100, deadline.Token);
        }
    }

    Check("Valid credentials cannot get a handoff for an unregistered world instance",
        await Rejected<DevelopmentHandoffException>(() => login.LoginAsync(worldId, "primary_fixture", firstPassword.AsMemory())));

    using var register = WorldRequest(worldPath);
    register.Headers.Add("X-Nighthaven-Listener", "127.0.0.1:11071");
    using var registration = await http.SendAsync(register);
    Check("The development world registers for handoff", registration.StatusCode == HttpStatusCode.NoContent);

    var grant = await login.LoginAsync(worldId, "PRIMARY_FIXTURE", firstPassword.AsMemory());
    Check("A verified MySQL account receives a ten-second handoff", grant?.ExpiresInSeconds == 10);
    using var redeem = RedeemRequest(grant!.Token);
    using var accepted = await http.SendAsync(redeem);
    using var body = JsonDocument.Parse(await accepted.Content.ReadAsByteArrayAsync());
    Check("World handoff redemption recovers the exact binary MySQL account ID",
        accepted.StatusCode == HttpStatusCode.OK && accepted.Headers.CacheControl?.NoStore == true &&
        Base64Url.DecodeFromChars(body.RootElement.GetProperty("account_ref_base64url").GetString()).AsSpan().SequenceEqual(primaryId));
    using var replay = RedeemRequest(grant.Token);
    using var replayed = await http.SendAsync(replay);
    Check("The verified account handoff cannot be replayed", replayed.StatusCode == HttpStatusCode.NotFound);

    HttpRequestMessage WorldRequest(string path)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", worldToken);
        request.Headers.Add("X-Nighthaven-Instance", instance);
        return request;
    }

    HttpRequestMessage RedeemRequest(string token)
    {
        var request = WorldRequest($"{worldPath}/handoffs/redeem");
        request.Headers.Add("X-Nighthaven-Handoff", token);
        return request;
    }
}

static async Task<bool> Rejected<TException>(Func<Task> operation) where TException : Exception
{
    try
    {
        await operation();
        return false;
    }
    catch (TException)
    {
        return true;
    }
}

static async Task<bool> PermissionDenied(Func<Task> operation, string command)
{
    try
    {
        await operation();
        return false;
    }
    catch (MySqlException exception) when (exception.Number is 1142 or 1143 &&
        exception.Message.Contains($"{command} command denied", StringComparison.OrdinalIgnoreCase))
    {
        return true;
    }
}
