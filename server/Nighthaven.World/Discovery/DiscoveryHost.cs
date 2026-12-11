using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Authentication;
using System.Security.Cryptography;
using MySqlConnector;
using Nighthaven.Accounts;
using Nighthaven.World.Configuration;
using Nighthaven.World.Hosting;

namespace Nighthaven.World.Discovery;

internal sealed class DiscoveryHost(Socket lobby, Socket selected, DiscoverySession session,
    StationAccountRepository accounts, WorldCharacters characters) : IDisposable
{
    public static DiscoveryHost Open(WorldConfiguration world, int lobbyPort, Action<string, string>? reportEntry = null,
        NativeSlashCommands? nativeCommands = null, GmAuthorizationRepository? gmAuthority = null,
        Action<string, string>? reportCreation = null)
    {
        if (world.WorldId != "grease_monkey" || world.Profile != "testing" ||
            world.AdvertisedName is not ("Grease-Monkey" or "Grease Monkey") ||
            world.Database.Host != "127.0.0.1" ||
            world.Database.Name != "nighthaven_test" || world.Database.User != "grease_monkey_world")
        {
            throw new DevelopmentHostException("Discovery requires the Grease-Monkey testing world and its local database account.");
        }
        var address = world.Listener.Address;
        ClientEndpoint.Validate(address);
        if (lobbyPort == world.Listener.Port)
        {
            throw new ArgumentException("Choose distinct discovery lobby and selected-world UDP ports.");
        }
        var accountUuid = ReadUuid(Environment.GetEnvironmentVariable("NIGHTHAVEN_STATION_DB_UUID"));
        var worldUuidText = Environment.GetEnvironmentVariable("NIGHTHAVEN_DISCOVERY_WORLD_DB_UUID");
        var worldUuid = worldUuidText is null ? accountUuid : ReadUuid(worldUuidText);
        var accountPortText = Environment.GetEnvironmentVariable("NIGHTHAVEN_STATION_DB_PORT") ?? "3306";
        if (!uint.TryParse(accountPortText, NumberStyles.None, CultureInfo.InvariantCulture, out var accountPort) ||
            accountPort is < 1 or > 65535)
        {
            throw new DevelopmentHostException("Configure the Station MySQL loopback port before starting discovery.");
        }
        if (nativeCommands?.GmEnabled == true && gmAuthority?.MatchesServer(accountUuid, accountPort) != true)
        {
            throw new DevelopmentHostException("Native GM authority must use the same MySQL UUID and port as Station accounts.");
        }

        var settings = new MySqlConnectionStringBuilder
        {
            Server = "127.0.0.1",
            Pooling = false,
            ConnectionTimeout = 2,
            DefaultCommandTimeout = 2,
            AllowLoadLocalInfile = false,
            AllowPublicKeyRetrieval = false,
            AutoEnlist = false,
            ServerRedirectionMode = MySqlServerRedirectionMode.Disabled
        };
        Configure(settings, accountPort, "nighthaven_accounts", "nighthaven_accounts_reader",
            "NIGHTHAVEN_STATION_READER_PASSWORD", "NIGHTHAVEN_STATION_DB_CA");
        var accounts = new StationAccountRepository(new SharedAccountRepository(settings, accountUuid));
        Configure(settings, (uint)world.Database.Port, world.Database.Name, world.Database.User, world.Database.PasswordEnv,
            "NIGHTHAVEN_DISCOVERY_WORLD_DB_CA");
        var characters = new WorldCharacters(settings, worldUuid, world.WorldId, world.Creation.RosterPages);
        var clock = TimeProvider.System;
        var rehearsalPath = Path.Combine(world.Logging.Directory, EntryRehearsalSettings.FileName);
        var cityStaffPath = Path.Combine(world.Logging.Directory, StaticWorldNpcCatalog.FileName);
        var coachTravel = world.CoachTravel;
        var session = new DiscoverySession(address, DiscoveryProtocol.WorldList(world.AdvertisedName, address, world.Listener.Port),
            accounts.AuthenticateIdentityAsync, accounts.ReadActiveIdentityAsync, characters.ListAsync, clock,
            new LegacyCharacterCreation(characters, world.Creation, reportCreation).HandleAsync, characters.FindAsync, reportEntry,
            () => EntryRehearsalSettings.Read(rehearsalPath, reportEntry),
            EntryRehearsalPosition.Create(world.Logging.Directory, clock), new WorldPositionStore(characters),
            () => StaticWorldNpcCatalog.WithReserved(StaticWorldNpcCatalog.Read(cityStaffPath, reportEntry),
                coachTravel?.Placements), nativeCommands, characters.DeleteAsync,
            world.Creation.RosterPages, world.Creation.ClientPager, new WorldGuildChat(characters).ReadAsync,
            coachTravel is null ? null :
                (owner, id) => new CoachTrip(coachTravel, new CoachLedgerStore(characters), owner, id),
            characters.SaveAppearanceAsync);

        Socket? lobby = null;
        try
        {
            lobby = Bind(address, lobbyPort);
            return new DiscoveryHost(lobby, Bind(address, world.Listener.Port), session, accounts, characters);
        }
        catch (SocketException)
        {
            lobby?.Dispose();
            throw new DevelopmentHostException("Discovery could not bind the designated client address and UDP ports.");
        }
        catch
        {
            lobby?.Dispose();
            throw;
        }
    }

    public async Task CheckAsync(CancellationToken stopping)
    {
        await CheckDatabaseAsync(accounts.CheckReaderAsync, "Station reader", stopping);
        await CheckDatabaseAsync(characters.CheckAsync, "Grease-Monkey roster", stopping);
    }

    public async Task RunAsync(CancellationToken stopping)
    {
        try
        {
            await RunSocketsAsync(lobby, selected, session, stopping);
        }
        catch (SocketException)
        {
            throw new DevelopmentHostException("Discovery lost access to one of its UDP sockets.");
        }
    }

    public void Dispose()
    {
        selected.Dispose();
        lobby.Dispose();
    }

    public static async Task RunAsync(WorldConfiguration world, int lobbyPort, bool stopOnInputClose)
    {
        if (world.NativeCommands is { Enabled: true } or { ObserveChat: true })
        {
            throw new DevelopmentHostException("Native command rehearsal requires --run-world with managed UDP discovery.");
        }
        if (stopOnInputClose && !Console.IsInputRedirected)
        {
            throw new ArgumentException("--stop-on-stdin-close requires redirected input.");
        }

        using var stopping = new CancellationTokenSource();
        ConsoleCancelEventHandler cancel = (_, eventArgs) =>
        {
            eventArgs.Cancel = true;
            stopping.Cancel();
        };
        Console.CancelKeyPress += cancel;
        using var terminate = OperatingSystem.IsWindows() ? null :
            PosixSignalRegistration.Create(PosixSignal.SIGTERM, context =>
            {
                context.Cancel = true;
                stopping.Cancel();
            });
        try
        {
            using var host = Open(world, lobbyPort);
            await host.CheckAsync(stopping.Token);
            Console.WriteLine($"Discovery ready on {world.Listener.Address} UDP {lobbyPort} and {world.Listener.Port}.");
            if (stopOnInputClose) _ = Task.Run(() => StopOnInputAsync(stopping));
            await host.RunAsync(stopping.Token);
        }
        catch (OperationCanceledException) when (stopping.IsCancellationRequested)
        {
        }
        finally
        {
            Console.CancelKeyPress -= cancel;
        }
    }

    internal static async Task RunSocketsAsync(Socket lobby, Socket selected, DiscoverySession session, CancellationToken stopping)
    {
        using var stopPumps = CancellationTokenSource.CreateLinkedTokenSource(stopping);
        using var gate = new SemaphoreSlim(1, 1);
        var lobbyTask = PumpAsync(lobby, false, session, gate, stopPumps.Token);
        var selectedTask = PumpAsync(selected, true, session, gate, stopPumps.Token);
        var scheduledTask = PumpScheduledAsync(selected, session, gate, stopPumps.Token);
        await Task.WhenAny(lobbyTask, selectedTask, scheduledTask);
        await stopPumps.CancelAsync();
        await Task.WhenAll(lobbyTask, selectedTask, scheduledTask);
    }

    private static async Task PumpAsync(Socket socket, bool isWorld, DiscoverySession session, SemaphoreSlim gate,
        CancellationToken stopping)
    {
        var buffer = new byte[DiscoveryProtocol.MaximumDatagramLength + 1];
        var endpoint = new IPEndPoint(IPAddress.Any, 0);
        while (!stopping.IsCancellationRequested)
        {
            SocketReceiveFromResult received;
            try
            {
                received = await socket.ReceiveFromAsync(buffer.AsMemory(), SocketFlags.None, endpoint, stopping);
            }
            catch (SocketException error) when (error.SocketErrorCode is SocketError.MessageSize or SocketError.ConnectionReset)
            {
                continue;
            }
            if (received.ReceivedBytes > DiscoveryProtocol.MaximumDatagramLength) continue;

            await gate.WaitAsync(stopping);
            try
            {
                var replies = await session.ProcessRepliesAsync(isWorld, (IPEndPoint)received.RemoteEndPoint,
                    buffer.AsMemory(0, received.ReceivedBytes), stopping);
                foreach (var reply in replies) await SendAsync(socket, received.RemoteEndPoint, reply, stopping);
            }
            catch (Exception error) when (error is FormatException or CryptographicException || DatabaseFailure(error))
            {
                continue;
            }
            finally
            {
                gate.Release();
            }
        }
    }

    private static async Task PumpScheduledAsync(Socket socket, DiscoverySession session, SemaphoreSlim gate,
        CancellationToken stopping)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(250));
        while (await timer.WaitForNextTickAsync(stopping))
        {
            await gate.WaitAsync(stopping);
            try
            {
                foreach (var (peer, reply) in await session.GetScheduledRepliesAsync(stopping))
                {
                    await SendAsync(socket, peer, reply, stopping);
                }
            }
            catch (Exception error) when (DatabaseFailure(error))
            {
                // Leave the next retry to the timer. No packets are sent after a failed identity lookup.
            }
            finally
            {
                gate.Release();
            }
        }
    }

    private static async Task SendAsync(Socket socket, EndPoint peer, byte[] reply, CancellationToken stopping)
    {
        try { await socket.SendToAsync(reply.AsMemory(), SocketFlags.None, peer, stopping); }
        catch (SocketException error) when (error.SocketErrorCode is SocketError.ConnectionReset or SocketError.ConnectionRefused) { }
    }

    internal static Socket Bind(IPAddress address, int port)
    {
        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp) { ExclusiveAddressUse = true };
        try
        {
            socket.Bind(new IPEndPoint(address, port));
            return socket;
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    private static async Task StopOnInputAsync(CancellationTokenSource stopping)
    {
        try
        {
            while (await Console.In.ReadLineAsync(stopping.Token) is { } line)
            {
                if (line.Equals("stop", StringComparison.Ordinal)) break;
            }
            await stopping.CancelAsync();
        }
        catch (OperationCanceledException) when (stopping.IsCancellationRequested) { }
        catch (IOException) { await stopping.CancelAsync(); }
        catch (ObjectDisposedException) { }
    }

    private static Guid ReadUuid(string? value) =>
        Guid.TryParseExact(value, "D", out var uuid) && uuid != Guid.Empty
            ? uuid : throw new DevelopmentHostException("Configure the verified MySQL server UUID before starting discovery.");

    private static void Configure(MySqlConnectionStringBuilder settings, uint port, string schema, string user,
        string passwordVariable, string caVariable)
    {
        if (Environment.GetEnvironmentVariable(passwordVariable) is not { Length: > 0 } password)
        {
            throw new DevelopmentHostException($"Set {passwordVariable} before starting discovery.");
        }
        var ca = Environment.GetEnvironmentVariable(caVariable);
        settings.Port = port;
        settings.Database = schema;
        settings.UserID = user;
        settings.Password = password;
        settings.SslMode = string.IsNullOrEmpty(ca) ? MySqlSslMode.Required : MySqlSslMode.VerifyFull;
        settings.SslCa = ca ?? "";
    }

    private static async Task CheckDatabaseAsync(Func<CancellationToken, Task> check, string name, CancellationToken stopping)
    {
        try
        {
            await check(stopping);
        }
        catch (MySqlException error)
        {
            throw new DevelopmentHostException($"Discovery could not verify the {name} database (MySQL {error.Number}).");
        }
        catch (Exception error) when (DatabaseFailure(error))
        {
            throw new DevelopmentHostException($"Discovery could not verify the {name} database.");
        }
    }

    internal static bool DatabaseFailure(Exception error) => error is MySqlException or InvalidOperationException or IOException or
        TimeoutException or AuthenticationException or InvalidCastException or OverflowException;
}
