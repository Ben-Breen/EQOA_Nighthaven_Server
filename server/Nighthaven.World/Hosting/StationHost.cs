using System.Buffers.Binary;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MySqlConnector;
using Nighthaven.Accounts;

namespace Nighthaven.World.Hosting;

internal static class StationHost
{
    // The private Station v2 prototype supplies these legacy compatibility bytes.
    private static readonly byte[] Hello = Convert.FromHexString(
        "00000028000000043CBDB313D09203B7417E90123E32C2EAB3C8D6C386DBFC6C1D2927F5B0B8B2CF");
    private static readonly byte[] LegacyDesKey = Convert.FromHexString("DFC2046B4983FD6B");
    private static readonly TimeSpan IdleTimeout = TimeSpan.FromMinutes(5);

    public static async Task RunAsync(int port, IPAddress clientAddress)
    {
        var health = ManagedChildHealth.Load(port);
        var accounts = ReadAccounts();
        if (!await CheckDatabaseAsync(accounts, CancellationToken.None))
        {
            throw new DevelopmentHostException("Station could not verify its account database, roles or Station ID schema.");
        }

        using var listener = new TcpListener(clientAddress, port) { ExclusiveAddressUse = true };
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions { Args = [] });
        builder.Logging.ClearProviders();
        builder.Services.AddRouting();
        builder.WebHost.UseKestrelCore().ConfigureKestrel(options =>
        {
            options.AddServerHeader = false;
            options.Limits.MaxRequestBodySize = 0;
            options.Listen(IPAddress.Loopback, health.Port, endpoint => endpoint.Protocols = HttpProtocols.Http1);
        });

        await using var app = builder.Build();
        var stopping = app.Lifetime.ApplicationStopping;
        var ready = 0;
        app.MapGet("/health/ready", (HttpContext context) =>
            health.Report(context, Volatile.Read(ref ready) == 1 && !stopping.IsCancellationRequested));
        try
        {
            listener.Start(8);
            await app.StartAsync(stopping);
        }
        catch (Exception error) when (error is IOException or SocketException)
        {
            throw new DevelopmentHostException("Station could not bind its client or loopback health listener.");
        }

        Volatile.Write(ref ready, 1);
        ManagedChildHealth.WatchInput(app.Lifetime);
        var monitoring = MonitorAsync();
        using var slots = new SemaphoreSlim(8);
        using var limiter = new FixedWindowRateLimiter(new FixedWindowRateLimiterOptions
        {
            PermitLimit = 24, Window = TimeSpan.FromMinutes(1), QueueLimit = 0, AutoReplenishment = true
        });
        var clients = new List<Task>();
        try
        {
            while (!stopping.IsCancellationRequested)
            {
                var client = await listener.AcceptTcpClientAsync(stopping);
                if (client.Client.RemoteEndPoint is not IPEndPoint peer ||
                    !ClientEndpoint.IsLocalPeer(clientAddress, peer.Address) || !slots.Wait(0))
                {
                    client.Dispose();
                    continue;
                }
                clients.RemoveAll(task => task.IsCompletedSuccessfully);
                clients.Add(HandleClientAsync(client, accounts, limiter, slots, stopping));
            }
        }
        catch (OperationCanceledException) when (stopping.IsCancellationRequested)
        {
        }
        catch (SocketException)
        {
            throw new DevelopmentHostException("Station lost its client TCP listener.");
        }
        finally
        {
            app.Lifetime.StopApplication();
            listener.Stop();
            await Task.WhenAll(clients.Append(monitoring));
            await app.StopAsync();
        }

        async Task MonitorAsync()
        {
            try
            {
                using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5));
                while (await timer.WaitForNextTickAsync(stopping))
                {
                    Volatile.Write(ref ready, await CheckDatabaseAsync(accounts, stopping) ? 1 : 0);
                }
            }
            catch (OperationCanceledException) when (stopping.IsCancellationRequested)
            {
            }
        }
    }

    private static StationAccountRepository ReadAccounts()
    {
        var dbPort = Environment.GetEnvironmentVariable("NIGHTHAVEN_STATION_DB_PORT") ?? "3306";
        if (!uint.TryParse(dbPort, NumberStyles.None, CultureInfo.InvariantCulture, out var port) || port is < 1 or > 65535 ||
            !Guid.TryParseExact(Environment.GetEnvironmentVariable("NIGHTHAVEN_STATION_DB_UUID"), "D", out var uuid) || uuid == Guid.Empty)
        {
            throw new DevelopmentHostException("Configure Station's verified MySQL server UUID and loopback port.");
        }

        var ca = Environment.GetEnvironmentVariable("NIGHTHAVEN_STATION_DB_CA");
        var reader = ReadRole("nighthaven_accounts_reader", "NIGHTHAVEN_STATION_READER_PASSWORD");
        var writer = ReadRole("nighthaven_accounts_register", "NIGHTHAVEN_STATION_REGISTER_PASSWORD");
        return new StationAccountRepository(reader, writer);

        SharedAccountRepository ReadRole(string user, string variable)
        {
            if (Environment.GetEnvironmentVariable(variable) is not { Length: > 0 } password)
            {
                throw new DevelopmentHostException("Configure both Station MySQL role passwords before startup.");
            }
            return new SharedAccountRepository(new MySqlConnectionStringBuilder
            {
                Server = "127.0.0.1", Port = port, Database = "nighthaven_accounts", UserID = user, Password = password,
                SslMode = string.IsNullOrEmpty(ca) ? MySqlSslMode.Required : MySqlSslMode.VerifyFull,
                SslCa = ca ?? "", Pooling = false, ConnectionTimeout = 2, DefaultCommandTimeout = 2
            }, uuid);
        }
    }

    private static async Task<bool> CheckDatabaseAsync(StationAccountRepository accounts, CancellationToken stopping)
    {
        try
        {
            await accounts.CheckAsync(stopping);
            return true;
        }
        catch (Exception error) when (error is MySqlException or InvalidOperationException or IOException or TimeoutException or AuthenticationException)
        {
            return false;
        }
    }

    private static async Task HandleClientAsync(TcpClient client, StationAccountRepository accounts,
        RateLimiter limiter, SemaphoreSlim slots, CancellationToken stopping)
    {
        using (client)
        {
            try
            {
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(stopping);
                var stream = client.GetStream();
                deadline.CancelAfter(IdleTimeout);
                await stream.WriteAsync(Hello, deadline.Token);
                var header = new byte[8];
                while (true)
                {
                    deadline.CancelAfter(IdleTimeout);
                    await stream.ReadExactlyAsync(header, deadline.Token);
                    var length = BinaryPrimitives.ReadUInt32BigEndian(header);
                    var opcode = BinaryPrimitives.ReadUInt32BigEndian(header.AsSpan(4));
                    if ((opcode, length) is not ((0x24, 148) or (0x38, 476)))
                    {
                        break;
                    }

                    var body = new byte[length - header.Length];
                    await stream.ReadExactlyAsync(body, deadline.Token);
                    using var permit = limiter.AttemptAcquire();
                    var response = permit.IsAcquired ? await ReplyAsync(accounts, opcode, body, deadline.Token) : Rejection(opcode);
                    await stream.WriteAsync(response, deadline.Token);
                }
            }
            catch (Exception error) when (error is IOException or SocketException or OperationCanceledException)
            {
                // Closed and timed-out client connections do not affect readiness.
            }
            finally
            {
                slots.Release();
            }
        }
    }

    private static async Task<byte[]> ReplyAsync(StationAccountRepository accounts, uint opcode, byte[] body, CancellationToken stopping)
    {
        var register = opcode == 0x38;
        var userOffset = register ? 4 : 8;
        var password = new char[32];
        var clear = new byte[32];
        try
        {
            var username = ReadUsername(body.AsSpan(userOffset, 32));
            using var cipher = DES.Create();
            cipher.Key = LegacyDesKey;
            cipher.DecryptCbc(body.AsSpan(userOffset + 32, 32), LegacyDesKey, clear, PaddingMode.None);
            var size = Array.IndexOf(clear, (byte)0);
            if (username is null || size < 1 || clear.AsSpan(0, size).ContainsAnyExceptInRange((byte)0x20, (byte)0x7e))
            {
                return Rejection(opcode);
            }
            Encoding.ASCII.GetChars(clear.AsSpan(0, size), password);
            if (!register)
            {
                return Login(await accounts.AuthenticateAsync(username, password.AsMemory(0, size), stopping));
            }
            if (username.Length is < 3 or > 16 || !username.All(c => char.IsAsciiLetterOrDigit(c) || c == '_') ||
                size < 15 || !IsRegistrationPassword(password.AsSpan(0, size)))
            {
                return Registration(false, "Use a valid account name and 15 to 31 letters or numbers.");
            }
            await accounts.RegisterAsync(username, password.AsMemory(0, size), stopping);
            return Registration(true);
        }
        catch (MySqlException error) when (register && error.Number == 1062)
        {
            return Registration(false, "Account already exists.");
        }
        catch (Exception error) when (error is MySqlException or InvalidOperationException or IOException or TimeoutException or
            CryptographicException or AuthenticationException)
        {
            return Rejection(opcode);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(clear);
            password.AsSpan().Clear();
        }
    }

    private static string? ReadUsername(ReadOnlySpan<byte> field)
    {
        var terminator = field.IndexOf((byte)0);
        var value = terminator < 0 ? field : field[..terminator];
        return value.IsEmpty || value.ContainsAnyExceptInRange((byte)0x20, (byte)0x7e) ? null : Encoding.ASCII.GetString(value);
    }

    private static bool IsRegistrationPassword(ReadOnlySpan<char> value)
    {
        foreach (var character in value)
        {
            if (!char.IsAsciiLetterOrDigit(character)) return false;
        }
        return true;
    }

    private static byte[] Rejection(uint opcode) => opcode == 0x38 ? Registration(false, "Registration unavailable.") : Login(null);

    private static byte[] Registration(bool accepted, string message = "")
    {
        var response = new byte[276];
        BinaryPrimitives.WriteUInt32BigEndian(response, (uint)response.Length);
        BinaryPrimitives.WriteUInt32BigEndian(response.AsSpan(4), 0x29);
        BinaryPrimitives.WriteUInt32BigEndian(response.AsSpan(12), accepted ? 1u : 0u);
        Encoding.ASCII.GetBytes(message, response.AsSpan(20));
        return response;
    }

    private static byte[] Login(uint? id)
    {
        var response = new byte[168];
        BinaryPrimitives.WriteUInt32BigEndian(response, (uint)response.Length);
        BinaryPrimitives.WriteUInt32BigEndian(response.AsSpan(4), 0x25);
        BinaryPrimitives.WriteUInt32BigEndian(response.AsSpan(8), id.HasValue ? 0u : 1u);
        BinaryPrimitives.WriteUInt32BigEndian(response.AsSpan(80), id.GetValueOrDefault());
        BinaryPrimitives.WriteUInt32BigEndian(response.AsSpan(84), id.HasValue ? 3u : 4u);
        BinaryPrimitives.WriteUInt32BigEndian(response.AsSpan(88), 0x001E7F4F);
        BinaryPrimitives.WriteUInt32BigEndian(response.AsSpan(92), 0x001E7F4F);
        "EQOA_SESSION_OK!"u8.CopyTo(response.AsSpan(96));
        response.AsSpan(160).Fill(0xff);
        return response;
    }
}
