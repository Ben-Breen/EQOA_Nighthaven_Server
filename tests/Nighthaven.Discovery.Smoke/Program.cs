using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Nighthaven.Accounts;
using Nighthaven.World.Configuration;
using Nighthaven.World.Discovery;
using Nighthaven.World.Hosting;

const uint lobbyInstance = 1234;
const uint worldInstance = 4567;
const ushort lobbyEndpoint = 0xfffe;
const ushort worldEndpoint = 0x4e48;
const ushort lobbyClientId = 0x1111;
const ushort worldClientId = 0x2222;

if (args is ["--shared-ip-capacity"])
{
    await VerifySharedIpCapacity(clearLobby: true);
    await VerifySharedIpCapacity(clearLobby: false);
    return;
}
if (args is ["--session-resilience", "packet-loss-reordering" or "extended-idle-resume"])
{
    await VerifySessionResilience(args[1]);
    return;
}
if (args is ["--coach-store-fixture", var coachDatabasePort, var coachDatabaseUuid])
{
    await CoachFixture.RunDatabaseAsync(uint.Parse(coachDatabasePort), Guid.Parse(coachDatabaseUuid));
    return;
}
if (args is ["--fixture-verifier"])
{
    var secret = Console.ReadLine();
    if (secret is not { Length: 32 } || !secret.All(char.IsAsciiHexDigit))
        throw new InvalidOperationException("Expected a generated disposable fixture password.");
    Console.WriteLine(Argon2idPassword.Hash(secret));
    return;
}

if (args is ["--database-fixture", var lobbyPortText, var worldPortText, var expectedCharacterCountText])
{
    var fixturePassword = Environment.GetEnvironmentVariable("NIGHTHAVEN_DISCOVERY_TEST_PASSWORD")
        ?? throw new InvalidOperationException("Missing test fixture password.");
    var fixtureUsername = Environment.GetEnvironmentVariable("NIGHTHAVEN_DISCOVERY_TEST_USERNAME") ?? "LabUser";
    if (expectedCharacterCountText == "disconnect-recovery")
    {
        await VerifyDisconnectRecovery(int.Parse(lobbyPortText), int.Parse(worldPortText), fixturePassword, fixtureUsername);
        return;
    }
    if (expectedCharacterCountText == "appearance-save")
    {
        await VerifyAppearancePersistence(int.Parse(lobbyPortText), int.Parse(worldPortText), fixturePassword, fixtureUsername);
        return;
    }
    if (expectedCharacterCountText == "native-gm")
    {
        var marker = Environment.GetEnvironmentVariable("NIGHTHAVEN_DISCOVERY_TEST_NATIVE_APPROVAL")
            ?? throw new InvalidOperationException("Missing disposable approval path.");
        await VerifyManagedNativeDuty(int.Parse(lobbyPortText), int.Parse(worldPortText), fixturePassword, fixtureUsername, marker);
        return;
    }
    if (expectedCharacterCountText == "guild-chat")
    {
        using var guildLobby = Connect(int.Parse(lobbyPortText));
        using var guildWorld = Connect(int.Parse(worldPortText));
        var member = await JoinChatWorld(guildLobby, guildWorld, int.Parse(worldPortText), fixtureUsername, fixturePassword, 19, 0, 0xc0);
        Check(ReadChatText(await ReadChat(member, 0x0468), 3) == "Test Guild", "MySQL membership opens the native guild channel.");
        await SendChat(member, GuildChat("Hello guild"));
        Check(ReadChatText(await ReadChat(member, 0x0468), 7).EndsWith(": Hello guild", StringComparison.Ordinal),
            "The managed world resolves a database-backed guild and echoes native guild chat.");
        return;
    }
    if (expectedCharacterCountText is "spawn-reload" or "logout-save")
    {
        var logDirectory = Environment.GetEnvironmentVariable("NIGHTHAVEN_DISCOVERY_TEST_REHEARSAL_DIR")
            ?? throw new InvalidOperationException("Missing disposable rehearsal directory.");
        await VerifySpawnReload(int.Parse(lobbyPortText), int.Parse(worldPortText), fixturePassword, fixtureUsername, logDirectory,
            expectedCharacterCountText == "logout-save");
        return;
    }
    using var fixtureLobby = Connect(int.Parse(lobbyPortText));
    if (expectedCharacterCountText is "create-boundary" or "character-pages" or "pager-empty-page" or "delete-denied" or "delete-split")
    {
        using var characterWorld = Connect(int.Parse(worldPortText));
        await Handshake(fixtureLobby, characterWorld, fixturePassword, int.Parse(worldPortText), fixtureUsername);
        await VerifyCharacterRoster(characterWorld, expectedCharacterCountText);
        return;
    }
    if (expectedCharacterCountText == "unavailable")
    {
        var start = Startup(lobbyClientId, lobbyEndpoint, lobbyInstance, 0x0904, fixturePassword, username: fixtureUsername);
        Check(await Exchange(fixtureLobby, start, 3000) is null, "Unavailable MySQL suppresses discovery login replies.");
        return;
    }
    var create = expectedCharacterCountText == "create";
    var expectedCharacterCount = create ? (byte)1 : byte.Parse(expectedCharacterCountText);
    using var fixtureWorld = Connect(int.Parse(worldPortText));
    await Handshake(fixtureLobby, fixtureWorld, fixturePassword, int.Parse(worldPortText), fixtureUsername);
    if (expectedCharacterCount == byte.MaxValue)
    {
        await Deny(fixtureWorld, Ack(worldClientId, worldEndpoint, worldInstance, 2),
            "Incompatible MySQL inventory suppresses the roster reply.");
        return;
    }
    var fixtureList = await RequireReply(fixtureWorld, Ack(worldClientId, worldEndpoint, worldInstance, 2));
    var body = DiscoveryProtocol.Parse(fixtureList).Body.Span;
    Check(body[11] == 0xfb && body.Slice(15, 3).SequenceEqual(new byte[] { 0x2c, 0, (byte)(expectedCharacterCount * 2) }),
        "Verified MySQL character roster matches the fixture.");
    if (create)
    {
        var creation = CharacterRoster.EncodeCreation("TestMonk", [1, 3, 4, 0, 2, 1, 3, 1, 0], [3, 4, 2, 1, 0, 0, 0]);
        var request = new byte[] { 0x2b, 0 }.Concat(creation).ToArray();
        var packet = Ack(worldClientId, worldEndpoint, worldInstance, 3, DiscoveryProtocol.Reliable(3, request));
        var reply = await RequireReply(fixtureWorld, packet);
        Check(DiscoveryProtocol.Parse(reply).Body.Span.Slice(15, 3).SequenceEqual(new byte[] { 0x2c, 0, 4 }),
            "The world returns the updated two-character roster after creation.");
        Check((await RequireReply(fixtureWorld, packet)).AsSpan().SequenceEqual(reply), "A repeated datagram replays the committed roster.");
        var retry = Ack(worldClientId, worldEndpoint, worldInstance, 4, DiscoveryProtocol.Reliable(4, request));
        var retried = await RequireReply(fixtureWorld, retry);
        Check(DiscoveryProtocol.Parse(retried).Body.Span.Slice(15, 3).SequenceEqual(new byte[] { 0x2c, 0, 4 }),
            "An identical creation on a new reliable sequence keeps just one row.");
        await VerifyWorldEntry(fixtureWorld);
    }
    return;
}
if (args.Length != 0) throw new ArgumentException("Expected a supported discovery fixture mode.");

await CoachFixture.RunAsync();
await VerifyCoachUdp();
await NativeCommandFixture.RunAsync();
const string password = "synthetic-discovery-password";
var clock = new TestClock();
var staff = LoadCityStaffFixture();
var identity = new ActiveStationIdentity("fixture-account"u8.ToArray(), 7, "fixture-verifier");
ActiveStationIdentity? current = identity;
var roster = 0;
var listReads = 0;
var authenticationReads = 0;
var nativeEvents = new System.Collections.Concurrent.ConcurrentQueue<string>();
var native = new NativeSlashCommands("grease_monkey",
    new(true, true, false, true, new(), 0, new Dictionary<string, NativeCommandRule>()),
    new CityStaffRuntime(Path.Combine(Path.GetTempPath(), $"fixture-{Guid.NewGuid():N}")),
    null, null, null, clock, (_, reason) => nativeEvents.Enqueue(reason));
using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(20));
using var lobbySocket = DiscoveryHost.Bind(IPAddress.Loopback, 0);
using var selectedSocket = DiscoveryHost.Bind(IPAddress.Loopback, 0);
var selectedPort = LocalPort(selectedSocket);
var lobbyPort = LocalPort(lobbySocket);
var session = new DiscoverySession(IPAddress.Loopback, DiscoveryProtocol.WorldList("Grease-Monkey", IPAddress.Loopback, selectedPort),
    (username, secret, _) =>
    {
        authenticationReads++;
        return Task.FromResult(username == "LabUser" && secret.Span.SequenceEqual(password) ? current : null);
    },
    (username, _) => Task.FromResult(username == "LabUser" ? current : null),
    (account, page, _) =>
    {
        Check(account.Span.SequenceEqual("fixture-account"u8), "Roster receives only the authenticated binary account ID.", false);
        listReads++;
        if (page == 4) return Task.FromResult<byte[]?>(CharacterRoster.Encode([]));
        return Task.FromResult<byte[]?>(roster switch
        {
            1 => CharacterRoster.Encode([]),
            2 => CharacterRoster.Encode([new(19, "Gnomeling", Creation())]),
            _ => null
        });
    }, clock, findCharacter: (account, id, _) =>
    {
        Check(account.Span.SequenceEqual("fixture-account"u8), "Entry resolves the authenticated binary account ID.", false);
        return Task.FromResult<CharacterRoster.Row?>(id == 19 && roster == 2 ? new(19, "Gnomeling", Creation()) : null);
    }, readCityStaff: () => staff, nativeCommands: native, rosterPages: 5);

var listening = DiscoveryHost.RunSocketsAsync(lobbySocket, selectedSocket, session, stop.Token);
try
{
    using var lobby = Connect(lobbyPort);
    using var selected = Connect(selectedPort);
    using var secondSelected = Connect(selectedPort);
    Check(lobbySocket.ExclusiveAddressUse && selectedSocket.ExclusiveAddressUse, "Both sockets require exclusive ownership.");
    try
    {
        using var conflict = DiscoveryHost.Bind(IPAddress.Loopback, selectedPort);
        throw new InvalidOperationException("A second listener bound the selected-world port.");
    }
    catch (SocketException) { }
    Console.WriteLine("PASS  A second socket cannot bind the selected-world port.");

    var lobbyStart = Startup(lobbyClientId, lobbyEndpoint, lobbyInstance, 0x0904, password);
    var worldStart = Startup(worldClientId, worldEndpoint, worldInstance, 1, password);
    var clientAddress = IPAddress.Parse("192.168.11.24");
    var privateOffer = DiscoveryProtocol.WorldList("Grease-Monkey", clientAddress, selectedPort);
    Check(privateOffer.AsSpan(7 + "Grease-Monkey".Length * 2 + 5, 4).SequenceEqual(new byte[] { 24, 11, 168, 192 }),
        "The world offer encodes the configured private client address in wire order.");
    var privateReads = 0;
    var privateSession = new DiscoverySession(clientAddress, privateOffer, (_, _, _) =>
    {
        privateReads++;
        return Task.FromResult<ActiveStationIdentity?>(identity);
    }, (_, _) => Task.FromResult<ActiveStationIdentity?>(identity), (_, _, _) => Task.FromResult<byte[]?>(null), clock);
    Check(await privateSession.ProcessAsync(false, new IPEndPoint(IPAddress.Parse("192.168.11.25"), 12345), lobbyStart, stop.Token) is null &&
        privateReads == 0, "Discovery rejects another LAN host before authentication.");
    Check(await privateSession.ProcessAsync(false, new IPEndPoint(clientAddress, 12345), lobbyStart, stop.Token) is not null &&
        privateReads == 1, "Discovery accepts the same host on the private address.");
    var badCrc = lobbyStart.ToArray();
    badCrc[^1] ^= 1;
    await Deny(lobby, badCrc, "Corrupt CRC is rejected.");
    await Deny(lobby, new byte[2000], "Oversized datagram is rejected and the socket stays usable.");
    await Deny(lobby, Startup(lobbyClientId, lobbyEndpoint, lobbyInstance, 0x0904, password, 0x14), "Unsupported version is rejected.");
    Check(authenticationReads == 0, "Malformed packets fail before credential checks.");
    await Deny(lobby, Startup(lobbyClientId, lobbyEndpoint, lobbyInstance, 0x0904, "wrong"), "Wrong lobby credentials are rejected.");
    await Deny(selected, worldStart, "A selected-world start requires an authenticated lobby offer.");
    await Deny(lobby, Ack(lobbyClientId, lobbyEndpoint, lobbyInstance, 1), "An acknowledgement alone cannot create an offer.");

    var lobbyReply = await RequireReply(lobby, lobbyStart);
    Check(lobbyReply.Length == 35 && DiscoveryProtocol.Parse(lobbyReply).Body.Span.EndsWith(
        Convert.FromHexString("FB060100000012000000")), "Lobby version reply matches the v4 wire fixture.");
    await Deny(lobby, Ack(lobbyClientId, lobbyEndpoint, lobbyInstance + 1, 1), "A foreign acknowledgement instance cannot create an offer.");
    await Deny(selected, worldStart, "Lobby credentials alone do not bypass the version acknowledgement.");
    var lobbyAck = Ack(lobbyClientId, lobbyEndpoint, lobbyInstance, 1);
    var offer = await RequireReply(lobby, lobbyAck);
    AssertOffer(offer, selectedPort);
    var duplicateOffer = await RequireReply(lobby, lobbyAck);
    Check(offer.AsSpan().SequenceEqual(duplicateOffer), "Duplicate acknowledgement retransmits the same offer.");
    await Deny(selected, Startup(worldClientId, 0x1000, worldInstance, 1, password), "The selected socket rejects an unrelated wire endpoint.");
    await Deny(selected, Startup(worldClientId, worldEndpoint, worldInstance, 1, "wrong"), "Wrong selected-world credentials cannot spend the offer.");
    var worldReply = await RequireReply(selected, worldStart);
    var duplicateWorldReply = await RequireReply(selected, worldStart);
    Check(worldReply.AsSpan().SequenceEqual(duplicateWorldReply), "Duplicate selected startup retransmits its existing version reply.");
    await Deny(secondSelected, worldStart, "The offer is single-use after a verified selected-world start.");
    await Deny(selected, Ack(worldClientId, worldEndpoint, worldInstance, 2), "The roster is gated by the initialization stage.");
    var init = await RequireReply(selected, Ack(worldClientId, worldEndpoint, worldInstance, 1));
    Check(DiscoveryProtocol.Parse(init).Body.Span.EndsWith(Convert.FromHexString("FB060200D107FFFFFFFF")),
        "Selected initialization reply matches the v4 wire fixture.");
    var rosterAck = Ack(worldClientId, worldEndpoint, worldInstance, 2);
    await Deny(selected, rosterAck, "An unavailable roster does not become a fabricated empty list.");
    Check(listReads == 1, "The selected initialization acknowledgement triggers the roster check once.");
    roster = 1;
    var empty = await RequireReply(selected, rosterAck);
    Check(DiscoveryProtocol.Parse(empty).Body.Span.EndsWith(Convert.FromHexString("FB0303002C0000")),
        "A verified empty roster is encoded as v4 opcode 0x002C.");
    var duplicateEmpty = await RequireReply(selected, rosterAck);
    Check(empty.AsSpan().SequenceEqual(duplicateEmpty) && listReads == 2,
        "Duplicate roster acknowledgement retransmits the same response without a fresh roster read.");

    var application = Convert.FromHexString("200400FB0203003412");
    await Deny(selected, Packet(worldClientId, worldEndpoint, 0x7000, worldInstance, application),
        "Unsupported application commands receive no acknowledgement.");
    var keepalive = Convert.FromHexString("200400F901030000");
    var keepaliveReply = await RequireReply(selected, Packet(worldClientId, worldEndpoint, 0x7000, worldInstance, keepalive));
    Check(DiscoveryProtocol.Parse(keepaliveReply).Body.Span.Slice(7, 4).SequenceEqual(Convert.FromHexString("04000300")),
        "A valid keepalive advances the client sequence after an unsupported request was ignored.");
    clock.Advance(TimeSpan.FromMinutes(4));
    var fullMask = Convert.FromHexString("80808080808080808001");
    var extendedAck = Packet(worldClientId, worldEndpoint, 0x7000, worldInstance,
        [0x0f, 5, 0, 3, 0, .. fullMask, 3, 0, .. fullMask, 0xf9, 1, 4, 0, 0]);
    var ackReply = await RequireReply(selected, extendedAck);
    Check(DiscoveryProtocol.Parse(ackReply).Body.Span.Slice(7, 4).SequenceEqual(Convert.FromHexString("05000400")),
        "The roster conversation acknowledges frames with full 64-bit masks and flag 0x20 clear.");
    clock.Advance(TimeSpan.FromMinutes(2));
    var configuredLimit = await RequireReply(selected, Ack(worldClientId, worldEndpoint, worldInstance, 3,
        DiscoveryProtocol.Reliable(5, [0x02, 0x7f]), arrival: 6));
    Check(DiscoveryProtocol.Parse(configuredLimit).Body.Span.EndsWith(new byte[] { 0x02, 0x7f, 5 }),
        "An active roster remains usable past five minutes and returns its configured page limit.");
    var fifthPage = await RequireReply(selected, Ack(worldClientId, worldEndpoint, worldInstance, 4,
        DiscoveryProtocol.Reliable(6, [0x01, 0x7f, 4]), arrival: 7));
    Check(DiscoveryProtocol.Parse(fifthPage).Body.Span.EndsWith(new byte[] { 0x2c, 0, 0 }),
        "The agreed fifth page is reachable and can be empty.");

    current = new ActiveStationIdentity("fixture-account"u8.ToArray(), 7, "rotated-verifier");
    await Deny(selected, worldStart, "A rotated credential invalidates cached startup replies.");
    await Deny(selected, rosterAck, "A rotated credential invalidates established selected-world conversations.");
    current = identity;
    using var nextLobby = Connect(lobbyPort);
    using var nextWorld = Connect(selectedPort);
    await RequireReply(nextLobby, lobbyStart);
    await RequireReply(nextLobby, lobbyAck);
    clock.Advance(TimeSpan.FromMinutes(5) + TimeSpan.FromSeconds(1));
    await Deny(nextWorld, worldStart, "Expired offers cannot authorize world selection.");

    using (var idleLobby = Connect(lobbyPort))
    using (var idleWorld = Connect(selectedPort))
    {
        await Handshake(idleLobby, idleWorld, password, selectedPort);
        await RequireReply(idleWorld, rosterAck);
        clock.Advance(TimeSpan.FromMinutes(4));
        await Deny(idleWorld, Packet(worldClientId, worldEndpoint, 0x7000, worldInstance, application),
            "An unsupported request on an idle roster is ignored.");
        clock.Advance(TimeSpan.FromMinutes(1) + TimeSpan.FromSeconds(1));
        await Deny(idleWorld, Ack(worldClientId, worldEndpoint, worldInstance, 3, DiscoveryProtocol.Reliable(1, [0x01, 0x7f, 4])),
            "An idle roster still expires despite an unsupported request.");
    }

    roster = 2;
    await Handshake(nextLobby, nextWorld, password, selectedPort);
    var populated = await RequireReply(nextWorld, rosterAck);
    var detailedRoster = Convert.FromHexString(
        "2C000209000000476E6F6D656C696E6726D5D39CE60A06060200000000FFFFFFFF00000000000000000000000000000000FFFFFFFFFFFF000000000000");
    Check(DiscoveryProtocol.Parse(populated).Body.Span.EndsWith(detailedRoster),
        "A real compatible row matches the v4 populated-roster wire fixture.");
    try
    {
        _ = CharacterRoster.Encode([new(19, "Another", Creation())]);
        throw new InvalidOperationException("Expected incompatible row refusal.");
    }
    catch (FormatException) { }
    Console.WriteLine("PASS  Incompatible persisted character identity is rejected.");
    roster = 0;
    var firstEntry = Ack(worldClientId, worldEndpoint, worldInstance, 3, EntryRequest(19, 1));
    await Deny(nextWorld, firstEntry, "Entry rechecks whether the listed character still belongs to the account.");
    roster = 2;
    var firstReceipt = DiscoveryProtocol.Parse(await RequireReply(nextWorld, firstEntry));
    Check(firstReceipt.Body.Length == 11 && DiscoveryProtocol.ParseAck(firstReceipt).Guaranteed == 1,
        "A first action at the observed world-entry sequence one is accepted.");
    var firstHandoff = ParseWorldReply(await ReceiveReply(nextWorld));
    Check(firstHandoff.Flags == 0x86000, "A fresh character selection starts a new world conversation.");
    for (var i = 1; i < 15; i++) await ReceiveReply(nextWorld);
    var implicitReset = SuccessorAck(firstHandoff.Instance, firstHandoff.Entity, 1, 15, 7, predecessorReset: 0x53000);
    var resumed = ParseWorldReply(await RequireReply(nextWorld, implicitReset));
    Check(resumed.Flags == 0x6000 && resumed.Instance == firstHandoff.Instance &&
        Read16(resumed.Body.AsSpan(resumed.Body[4] == 255 ? 7 : 5)) == 8,
        "An implicit predecessor reset with a successor ACK also resumes at the first missing frame.");
    for (var i = 8; i < 15; i++) await ReceiveReply(nextWorld);
    await VerifyCityStaff(nextWorld, firstHandoff.Instance, firstHandoff.Entity);
    await VerifyNativeChat(nextWorld, firstHandoff.Instance, firstHandoff.Entity, clock);
    Check(nativeEvents.ToArray().SequenceEqual(new[] { "native_literal_slash_observed", "native_text_alias_observed" }),
        "The evidence log records only fixed probe classifications and disregards a retransmitted request.");
}
finally
{
    await stop.CancelAsync();
    try { await listening; }
    catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
}

await VerifyWorldChat();

static async Task VerifyWorldChat()
{
    var clock = new TestClock();
    var names = new[] { "Alara", "Borin", "Ciela", "Doran" };
    var identities = names.Select((name, index) => (name, new ActiveStationIdentity([(byte)(11 + index)], 1, "chat-fixture")))
        .ToDictionary(pair => pair.name, pair => pair.Item2, StringComparer.Ordinal);
    var rows = names.Select((name, index) => new CharacterRoster.Row(11 + index, name,
        CharacterRoster.EncodeCreation(name, [1, index == 3 ? 9 : 3, 4, 0, 0, 0, 0, 0, 0], [0, 0, 0, 0, 0, 0, 0])))
        .ToDictionary(row => row.Id);
    var guild = new GuildChatRoster(1, "Test Guild", "Welcome", new HashSet<int> { 11, 14 });
    using var lobby = DiscoveryHost.Bind(IPAddress.Loopback, 0);
    using var world = DiscoveryHost.Bind(IPAddress.Loopback, 0);
    using var stopping = new CancellationTokenSource(TimeSpan.FromSeconds(25));
    var temp = Directory.CreateTempSubdirectory("nighthaven-chat-gm-");
    var duty = new GmDutyCommands("grease_monkey", new GmCommandAudit(temp.FullName), clock, new(30, 30, 30));
    var grant = new GmAuthorization("game_master", 1, ["gm.duty", "gm.display"]);
    var native = new NativeSlashCommands("grease_monkey", new(true, false, true, true, new(), 0, new Dictionary<string, NativeCommandRule>()),
        new CityStaffRuntime(temp.FullName), duty, (id, _, _) => Task.FromResult<GmAuthorization?>(id.AsSpan().SequenceEqual(new byte[] { 11 })
            ? grant : null), _ => true, clock, null);
    var service = new DiscoverySession(IPAddress.Loopback, DiscoveryProtocol.WorldList("Grease-Monkey", IPAddress.Loopback, LocalPort(world)),
        (username, _, _) => Task.FromResult(identities.GetValueOrDefault(username)),
        (username, _) => Task.FromResult(identities.GetValueOrDefault(username)),
        (id, _, _) => Task.FromResult<byte[]?>(CharacterRoster.Encode([rows[id.Span[0]]])),
        clock, findCharacter: (account, id, _) => Task.FromResult(account.Span[0] == id ? rows.GetValueOrDefault(id) : null),
        nativeCommands: native, readGuildChat: (id, _) => Task.FromResult(guild.Members.Contains(id) ? guild : null));
    var server = DiscoveryHost.RunSocketsAsync(lobby, world, service, stopping.Token);
    using var alara = Connect(LocalPort(world));
    using var borin = Connect(LocalPort(world));
    using var ciela = Connect(LocalPort(world));
    using var doran = Connect(LocalPort(world));
    try
    {
        var a = await Join(alara, 11, 0, 0xc0);
        var b = await Join(borin, 12, 0, 0xc1);
        var c = await Join(ciela, 13, 0, 0xc4);
        var d = await Join(doran, 14, 1, 0xc0);
        Check(ReadChatText(await ReadChat(a, 0x0468), 3) == "Test Guild" &&
            ReadChatText(await ReadChat(d, 0x0468), 3) == "Test Guild", "Only guild members load the native guild channel.");

        var original = await Send(a, NativeCommandFixture.Chat("Ready", d.Entity));
        await ExpectText(0x0a7b, 2, "Alara says: Ready", a, b);
        await a.Socket.SendAsync(original);
        await Silence(a, b, c, d);
        Check(true, "Say stays local and a duplicated reliable command does not broadcast twice.");

        await Send(a, [0x0e, 0, 3], ChannelChat(0x0c01, 2, "Over here"), [0x0e, 0, 0]);
        await ExpectText(0x0a7b, 2, "Alara shouts: Over here", a, b, c, d);
        Check(true, "Shout reaches distant players on the same map and players on another map.");

        await Send(d, new byte[] { 1, 0x0c, 1, 0 });
        var muteReceipt = ParseWorldReply(await ReceiveReply(d.Socket));
        Check(muteReceipt.Body.Length == 7 && Read16(muteReceipt.Body.AsSpan(5)) == d.ClientFrame,
            "The world acknowledges the Shout mute before the next broadcast.", false);
        await Send(a, [0x0e, 0, 3], NativeCommandFixture.Chat("Again"), [0x0e, 0, 0]);
        await ExpectText(0x0a7b, 2, "Alara shouts: Again", a, b, c);
        await Silence(d);
        await Send(d, ChannelChat(0x0c01, 2, "From the other map"));
        await ExpectText(0x0a7b, 2, "Doran shouts: From the other map", a, b, c, d);
        Check(true, "Global Shout honors incoming mute and echoes the sender's own message.");

        await Send(a, GuildChat("Guild only"));
        await ExpectText(0x0468, 7, "[Guild] Alara: Guild only", a, d);
        await Silence(b, c);
        await Send(b, GuildChat("Forged guild chat"));
        await ExpectText(0x0a7b, 2, "Guild chat is unavailable for this character.", b);
        await Silence(a, c, d);
        guild = guild with { Members = new HashSet<int> { 11 } };
        await Send(a, GuildChat("After removal"));
        await ExpectText(0x0468, 7, "[Guild] Alara: After removal", a);
        await Silence(b, c, d);
        Check(true, "Guild chat crosses map boundaries only for current members and rejects forged guild traffic.");

        await Send(a, NativeCommandFixture.Chat("/tell dOrAn Private message"));
        var replyName = await ReadChat(d, 0x07a3);
        Check(replyName.AsSpan(6).SequenceEqual("Alara"u8), "Tell sets the recipient's native Reply target.");
        await ExpectText(0x0a7b, 2, "Alara tells you: Private message", d);
        await ExpectText(0x0a7b, 2, "You tell Doran: Private message", a);
        await Silence(b, c);
        await Send(d, NativeCommandFixture.Chat("/t Alara Reply"));
        _ = await ReadChat(a, 0x07a3);
        await ExpectText(0x0a7b, 2, "Doran tells you: Reply", a);
        await ExpectText(0x0a7b, 2, "You tell Alara: Reply", d);
        await Send(a, NativeCommandFixture.Chat("/tell Missing Anyone there"));
        await ExpectText(0x0a7b, 2, "That character is unavailable for tells.", a);
        await Silence(b, c, d);
        Check(true, "Tells and replies remain private, resolve names without case sensitivity, and report offline recipients.");

        await Send(a, NativeCommandFixture.Chat("!help"));
        await ExpectText(0x0a7b, 2, "/help", a);
        await Silence(b, c, d);
        Check(true, "Native commands share reliable delivery and stay private when other players are online.");

        await Send(b, NativeCommandFixture.Chat("/gm display blue"));
        await ExpectText(0x0a7b, 2, "You are not authorized for that GM command on this world.", b);
        await Send(a, NativeCommandFixture.Chat("/gm duty on"));
        var request = ReadChatText(await ReadChat(a, 0x0a7b), 2);
        var reference = Regex.Match(request, @"\b[0-9A-F]{8}\b");
        Check(reference.Success && duty.ApproveNative("fixture", "fixture", "0B", reference.Value, 1, false, () => true).Status == 200,
            "The staff display fixture starts approved in-game duty.", false);
        await Send(a, NativeCommandFixture.Chat("/gm display blue"));
        Check(HasStaffDisplay(await ReadChat(a, 0x0a7b), GmDisplayMode.Blue, "[GM]Alara"),
            "The approved nameplate update reaches only the requesting client.");
        await Silence(b, c, d);

        await Send(a, NativeCommandFixture.Chat("Staff here"));
        await ExpectText(0x0a7b, 2, "[GM]Alara says: Staff here", a, b);
        await Send(a, ChannelChat(0x0c01, 2, "Across the map"));
        await ExpectText(0x0a7b, 2, "[GM]Alara shouts: Across the map", a, b, c);
        await Send(a, GuildChat("Guild message"));
        await ExpectText(0x0468, 7, "[Guild] [GM]Alara: Guild message", a);
        await Send(a, NativeCommandFixture.Chat("/tell dOrAn Staff tell"));
        Check((await ReadChat(d, 0x07a3)).AsSpan(6).SequenceEqual("Alara"u8),
            "Reply routing uses the unadorned character name.", false);
        await ExpectText(0x0a7b, 2, "[GM]Alara tells you: Staff tell", d);
        await ExpectText(0x0a7b, 2, "You tell Doran: Staff tell", a);
        Check(true, "Staff is tagged in Say, Shout, Guild, and Tell without changing the character's Reply target.");

        clock.Advance(TimeSpan.FromSeconds(31));
        Check(HasStaffDisplay(await ReadChat(a, 0x0a7b), GmDisplayMode.Off, ""),
            "Duty expiry removes the nameplate on an idle game connection.");
        await Send(a, NativeCommandFixture.Chat("Off duty"));
        await ExpectText(0x0a7b, 2, "Alara says: Off duty", a, b);
    }
    finally
    {
        await stopping.CancelAsync();
        try { await server; }
        catch (OperationCanceledException) when (stopping.IsCancellationRequested) { }
        temp.Delete(recursive: true);
    }

    async Task<ChatProbe> Join(UdpClient socket, int id, byte map, byte x)
    {
        using var lobbyClient = Connect(LocalPort(lobby));
        return await JoinChatWorld(lobbyClient, socket, LocalPort(world), rows[id].Name, "ChatFixture123", id, map, x);
    }

    async Task<byte[]> Send(ChatProbe probe, params byte[][] messages)
    {
        clock.Advance(TimeSpan.FromMilliseconds(260));
        return await SendChat(probe, messages);
    }
}

static async Task VerifyCoachUdp()
{
    using var stopping = new CancellationTokenSource(TimeSpan.FromSeconds(12));
    using var lobby = DiscoveryHost.Bind(IPAddress.Loopback, 0);
    using var world = DiscoveryHost.Bind(IPAddress.Loopback, 0);
    using var lobbyClient = Connect(LocalPort(lobby));
    using var worldClient = Connect(LocalPort(world));
    var first = new CoachStop("first", "First", new(0x300001, "First Coach", 1, 0,
        new(0, 23000, 0, 5000, 0), StaticWorldNpcRole.Coach), new(0, 23004, 0, 5000, 0));
    var second = new CoachStop("second", "Second", new(0x300002, "Second Coach", 1, 0,
        new(0, 20746, 125, 5000, 0), StaticWorldNpcRole.Coach), new(0, 20750, 125, 5000, 0));
    var settings = new CoachTravelSettings(first, second);
    var ledger = new CoachFixture.MemoryLedger();
    var row = new CharacterRoster.Row(19, "Gnomeling", Creation());
    var active = new ActiveStationIdentity(new byte[] { 1 }, 7, "fixture-verifier");
    ledger.Stops(active.AccountId).UnionWith([first.Id, second.Id]);
    var session = new DiscoverySession(IPAddress.Loopback,
        DiscoveryProtocol.WorldList("Grease-Monkey", IPAddress.Loopback, LocalPort(world)),
        (_, _, _) => Task.FromResult<ActiveStationIdentity?>(active),
        (_, _) => Task.FromResult<ActiveStationIdentity?>(active),
        (_, _, _) => Task.FromResult<byte[]?>(CharacterRoster.Encode([row])),
        TimeProvider.System,
        findCharacter: (_, _, _) => Task.FromResult<CharacterRoster.Row?>(row),
        readCityStaff: () => settings.Placements,
        createCoachTrip: (owner, id) => new CoachTrip(settings, ledger, owner, id));
    var server = DiscoveryHost.RunSocketsAsync(lobby, world, session, stopping.Token);
    try
    {
        var client = await JoinChatWorld(lobbyClient, worldClient, LocalPort(world), "LabUser", "CoachFixture123", row.Id, 0, 0xc0);
        await SendChat(client, Talk(first));
        Check(CoachFixture.Option(await ReadChat(client, 0x0034)) == second.Name, "The UDP world offers the signed route.");
        await SendChat(client, [0x35, 0, 1, 0, 0, 0, 0]);
        Check(Read16(await ReadChat(client, 0x00b2)) == 0x00b2, "The UDP world delivers reliable coach relocation.");
        await SendChat(client, [0x49, 0, 0x0e]);
        await worldClient.SendAsync(SuccessorAck(client.Instance, client.Entity, ++client.Arrival,
            16, client.ServerFrame, FixtureMovement(0xb0, sequence: 2), stateAck: true));
        await SendChat(client, Talk(second));
        Check(CoachFixture.Option(await ReadChat(client, 0x0034)) == first.Name,
            "The same UDP session offers the reverse route after arrival.");
    }
    finally
    {
        await stopping.CancelAsync();
        try { await server; }
        catch (OperationCanceledException) when (stopping.IsCancellationRequested) { }
    }

    static byte[] Talk(CoachStop stop)
    {
        var request = new byte[6];
        request[0] = 4;
        BinaryPrimitives.WriteUInt32LittleEndian(request.AsSpan(2), stop.Coach.Id);
        return request;
    }
}

static async Task VerifySharedIpCapacity(bool clearLobby)
{
    const string password = "SharedIpFixture123";
    var clock = new TestClock();
    var names = Enumerable.Range(0, 9).Select(index => $"Box{(char)('A' + index)}").ToArray();
    var identities = names.Select((name, index) => (name, new ActiveStationIdentity([(byte)(index + 1)], 1, "fixture")))
        .ToDictionary(pair => pair.name, pair => pair.Item2, StringComparer.Ordinal);
    var rows = names.Select((name, index) => new CharacterRoster.Row(index + 1, name,
        CharacterRoster.EncodeCreation(name, [1, 3, 4, 0, 0, 0, 0, 0, 0], new int[7]))).ToArray();

    using var lobbySocket = DiscoveryHost.Bind(IPAddress.Loopback, 0);
    using var worldSocket = DiscoveryHost.Bind(IPAddress.Loopback, 0);
    using var stopping = new CancellationTokenSource(TimeSpan.FromSeconds(15));
    var lobbyPort = LocalPort(lobbySocket);
    var worldPort = LocalPort(worldSocket);
    var service = new DiscoverySession(IPAddress.Loopback,
        DiscoveryProtocol.WorldList("Grease-Monkey", IPAddress.Loopback, worldPort),
        (name, secret, _) => Task.FromResult(secret.Span.SequenceEqual(password) ? identities.GetValueOrDefault(name) : null),
        (name, _) => Task.FromResult(identities.GetValueOrDefault(name)),
        (owner, _, _) => Task.FromResult<byte[]?>(CharacterRoster.Encode([rows[owner.Span[0] - 1]])),
        clock, findCharacter: (owner, id, _) => Task.FromResult<CharacterRoster.Row?>(owner.Span[0] == id ? rows[id - 1] : null));
    var server = DiscoveryHost.RunSocketsAsync(lobbySocket, worldSocket, service, stopping.Token);
    var lobbies = names.Select(_ => Connect(lobbyPort)).ToArray();
    var worlds = names.Select(_ => Connect(worldPort)).ToArray();

    try
    {
        var eight = await Task.WhenAll(names.Take(8).Select((name, index) =>
            JoinChatWorld(lobbies[index], worlds[index], worldPort, name, password, index + 1, 0, 0xc0)));
        var peers = eight.Select(client => (IPEndPoint)client.Socket.Client.LocalEndPoint!).ToArray();
        Check(peers.All(peer => peer.Address.Equals(IPAddress.Loopback)) && peers.Select(peer => peer.Port).Distinct().Count() == 8,
            "Eight distinct accounts entered concurrently from one IP using separate UDP source ports.");
        if (clearLobby)
        {
            using var resetPacket = new MemoryStream();
            using var writer = new BinaryWriter(resetPacket);
            writer.Write(lobbyClientId);
            writer.Write(lobbyEndpoint);
            DiscoveryProtocol.WritePacked(resetPacket, DiscoveryProtocol.Reset);
            writer.Write(lobbyInstance);
            writer.Write((uint)lobbyClientId);
            var reset = FinishPacket(resetPacket, writer);
            for (var index = 0; index < eight.Length; index++)
                await lobbies[index].SendAsync(reset);
        }

        var ninthLobby = Startup(lobbyClientId, lobbyEndpoint, lobbyInstance, 0x0904, password, username: names[8]);
        var ninthWorld = Startup(worldClientId, worldEndpoint, worldInstance, 1, password, username: names[8]);
        if (clearLobby)
        {
            await RequireReply(lobbies[8], ninthLobby);
            AssertOffer(await RequireReply(lobbies[8], Ack(lobbyClientId, lobbyEndpoint, lobbyInstance, 1)), worldPort);
            Check(await Exchange(worlds[8], ninthWorld, 400) is null,
                "The ninth client gets a lobby offer but receives no selected-world response at capacity.");
        }
        else
        {
            Check(await Exchange(lobbies[8], ninthLobby, 400) is null,
                "Eight retained lobby conversations also block the ninth client before world selection.");
        }

        await ConfirmMovement(eight, 2);
        Check(true, "All eight existing clients still receive movement acknowledgements after the rejected attempt.");

        var leaving = eight[^1];
        var logout = DiscoveryProtocol.Reliable(++leaving.ClientFrame, new byte[] { 0xb0, 0x09 });
        var logoutReply = ParseWorldReply(await RequireReply(leaving.Socket,
            SuccessorAck(leaving.Instance, leaving.Entity, ++leaving.Arrival, 16, leaving.ServerFrame, logout)));
        Check(logoutReply.Instance == leaving.Instance && Read16(logoutReply.Body.AsSpan(5)) == leaving.ClientFrame,
            "Normal logout acknowledges the departing client.");
        if (clearLobby)
        {
            Check(await Exchange(worlds[8], ninthWorld, 400) is null,
                "The selected-world slot remains occupied during logout receipt retention.");
            clock.Advance(TimeSpan.FromSeconds(9));
            await RequireReply(worlds[8], ninthWorld);
            await RequireReply(worlds[8], Ack(worldClientId, worldEndpoint, worldInstance, 1));
        }
        else
        {
            clock.Advance(TimeSpan.FromSeconds(9));
            Check(await Exchange(lobbies[8], ninthLobby, 400) is null,
                "Without lobby cleanup the ninth client still cannot connect after the world slot expires.");
            clock.Advance(TimeSpan.FromMinutes(4) + TimeSpan.FromSeconds(48));
            await ConfirmMovement(eight[..^1], 3);
            clock.Advance(TimeSpan.FromSeconds(4));
            await Handshake(lobbies[8], worlds[8], password, worldPort, names[8]);
        }

        var admitted = await EnterChatWorld(worlds[8], 9, 0, 0xc0);
        await ConfirmMovement(eight[..^1], clearLobby ? (ushort)3 : (ushort)4);
        await ConfirmMovement([admitted], 2);
        Check(true, clearLobby
            ? "A retry enters after the logged-out world slot expires. Seven original clients and the new eighth remain playable."
            : "A retry enters after the five-minute lobby expiry. Seven original clients and the new eighth remain playable.");
    }
    finally
    {
        foreach (var socket in lobbies.Concat(worlds)) socket.Dispose();
        await stopping.CancelAsync();
        try { await server; }
        catch (OperationCanceledException) when (stopping.IsCancellationRequested) { }
    }

    static Task ConfirmMovement(IEnumerable<ChatProbe> clients, ushort sequence) =>
        Task.WhenAll(clients.Select(async client =>
        {
            await client.Socket.SendAsync(SuccessorAck(client.Instance, client.Entity, ++client.Arrival, 16,
                client.ServerFrame, FixtureMovement(0xc0, sequence: sequence), stateAck: true));
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            while (true)
            {
                var reply = ParseWorldReply((await client.Socket.ReceiveAsync(limit.Token)).Buffer);
                if (reply.Instance == client.Instance && reply.Entity == client.Entity && reply.Body.Length == 11 &&
                    reply.Body[7] == 0x40 && Read16(reply.Body.AsSpan(8)) == sequence)
                    return;
            }
        }));
}

static async Task<ChatProbe> JoinChatWorld(UdpClient lobby, UdpClient world, int worldPort, string name, string password, int id, byte map, byte x)
{
    await Handshake(lobby, world, password, worldPort, name);
    return await EnterChatWorld(world, id, map, x);
}

static async Task<ChatProbe> EnterChatWorld(UdpClient world, int id, byte map, byte x)
{
    await RequireReply(world, Ack(worldClientId, worldEndpoint, worldInstance, 2));
    await RequireReply(world, Ack(worldClientId, worldEndpoint, worldInstance, 3, EntryRequest(id, 1)));
    var (instance, entity, _) = await ReadWorldInitialization(world);
    var ready = new byte[] { 0xf9, 1, 1, 0, 0x12, 0xfb, 2, 2, 0, 0x14, 0 };
    await RequireReply(world, SuccessorAck(instance, entity, 1, 15, 15, ready));
    var position = new byte[41];
    Convert.FromHexString("C00000800000400000").CopyTo(position, 1);
    position[0] = map;
    position[1] = x;
    await RequireReply(world, SuccessorAck(instance, entity, 2, 16, 15, WorldEntryWire.StateFrame(0x40, position), stateAck: true));
    return new ChatProbe(world, instance, entity);
}

static async Task<byte[]> SendChat(ChatProbe probe, params byte[][] messages)
{
    var frames = messages.SelectMany(body => DiscoveryProtocol.Reliable(++probe.ClientFrame, body)).ToArray();
    var packet = SuccessorAck(probe.Instance, probe.Entity, ++probe.Arrival, 16, probe.ServerFrame, frames);
    await probe.Socket.SendAsync(packet);
    return packet;
}

static async Task<byte[]> ReadChat(ChatProbe probe, ushort opcode)
{
    using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(3));
    while (!limit.IsCancellationRequested)
    {
        var body = ParseWorldReply((await probe.Socket.ReceiveAsync(limit.Token)).Buffer).Body;
        if (ReadChatPayload(body) is not { } message || message.Sequence == probe.ServerFrame) continue;
        Check(message.Sequence == probe.ServerFrame + 1 && Read16(message.Body) == opcode,
            $"Expected reliable chat opcode {opcode:X4}.", false);
        probe.ServerFrame = message.Sequence;
        await probe.Socket.SendAsync(SuccessorAck(probe.Instance, probe.Entity, ++probe.Arrival, 16, probe.ServerFrame));
        return message.Body;
    }
    throw new InvalidOperationException("The world did not deliver a chat message.");
}

static async Task Silence(params ChatProbe[] clients)
{
    await Task.WhenAll(clients.Select(async probe =>
    {
        using var limit = new CancellationTokenSource(360);
        try
        {
            while (true)
            {
                var packet = await probe.Socket.ReceiveAsync(limit.Token);
                Check(ReadChatPayload(ParseWorldReply(packet.Buffer).Body) is null, "Unexpected chat delivery.", false);
            }
        }
        catch (OperationCanceledException) when (limit.IsCancellationRequested) { }
    }));
}

static (ushort Sequence, byte[] Body)? ReadChatPayload(byte[] body)
{
    if (body.Length < 13 || body[0] != 0x23 || body[7] != 0xfb) return null;
    var sequenceOffset = body[8] == 255 ? 11 : 9;
    return (Read16(body.AsSpan(sequenceOffset)), body[(sequenceOffset + 2)..]);
}

static async Task ExpectText(ushort opcode, int offset, string expected, params ChatProbe[] recipients)
{
    foreach (var recipient in recipients)
        Check(ReadChatText(await ReadChat(recipient, opcode), offset) == expected, $"Expected message: {expected}", false);
}

static string ReadChatText(byte[] body, int offset) =>
    Encoding.Unicode.GetString(body, offset + 4, checked((int)DiscoveryProtocol.U32(body.AsSpan(offset)) * 2));

static bool HasStaffDisplay(byte[] payload, GmDisplayMode mode, string label)
{
    var offset = 9 + ReadChatText(payload, 2).Length * 2;
    return payload.Length == offset + 37 && payload.AsSpan(offset, 4).SequenceEqual("NHGM"u8) &&
        payload[offset + 4] == (byte)mode && Encoding.ASCII.GetString(payload, offset + 5, 32).TrimEnd('\0') == label;
}

static byte[] GuildChat(string text) => ChannelChat(0x0578, 12, text);

static byte[] ChannelChat(ushort opcode, byte subcode, string text)
{
    var payload = new byte[7 + text.Length * 2];
    DiscoveryProtocol.W16(payload, opcode);
    payload[2] = subcode;
    DiscoveryProtocol.W32(payload.AsSpan(3), (uint)text.Length);
    Encoding.Unicode.GetBytes(text, payload.AsSpan(7));
    return payload;
}

static int LocalPort(Socket socket) => ((IPEndPoint)socket.LocalEndPoint!).Port;

static IReadOnlyList<StaticWorldNpc> LoadCityStaffFixture()
{
    var file = Path.Combine(Path.GetTempPath(), $"nighthaven-city-staff-{Guid.NewGuid():N}.yaml");
    const string fixture = """
        npcs:
          - { id: 3670017, role: coach, name: Coach Rowan, race: 3, gender: 0, world: 0, x: 23004, y: 0, z: 5000, heading: 0 }
          - { id: 3670018, role: spirit_master, name: Spirit Master Ash, race: 3, gender: 1, world: 0, x: 23006, y: 0, z: 5000, heading: 1 }
          - { id: 3670019, role: coach, name: Coach Flint, race: 9, gender: 0, world: 1, x: 23001, y: 0, z: 5000, heading: 0 }
        """;
    try
    {
        Check(StaticWorldNpcCatalog.Read(file).Count == 0, "An absent placement file leaves the world roster empty.");
        File.WriteAllText(file, fixture.Replace("3670018", "3670017", StringComparison.Ordinal));
        string? configurationError = null;
        Check(StaticWorldNpcCatalog.Read(file, (_, reason) => configurationError = reason).Count == 0 &&
            configurationError == "city_staff_invalid", "Duplicate city staff IDs fail validation.");
        File.WriteAllText(file, fixture);
        var staff = StaticWorldNpcCatalog.Read(file);
        Check(staff.Count == 3 && staff[0].Role == StaticWorldNpcRole.Coach && staff[1].Role == StaticWorldNpcRole.SpiritMaster,
            "The catalog loads both stationary staff roles.");
        return staff;
    }
    finally
    {
        File.Delete(file);
    }
}

static async Task VerifyCityStaff(UdpClient client, uint instance, uint entity)
{
    var ready = new byte[] { 0xf9, 1, 1, 0, 0x12, 0xfb, 2, 2, 0, 0x14, 0 };
    await RequireReply(client, SuccessorAck(instance, entity, 2, 23, 15, ready));
    var player = new byte[41];
    Convert.FromHexString("C00000800000400000").CopyTo(player, 1);
    var first = ParseWorldReply(await RequireReply(client, SuccessorAck(instance, entity, 3, 24, 15,
        WorldEntryWire.StateFrame(0x40, player), stateAck: true)));
    var offset = 11;
    var coach = DecodeBaseline(first.Body, ref offset, 1, 162);
    var spirit = DecodeBaseline(first.Body, ref offset, 2, 162);
    Check(offset == first.Body.Length && BinaryPrimitives.ReadUInt32LittleEndian(coach.AsSpan(1)) == 3670017 &&
        coach.AsSpan(116, 11).SequenceEqual("Coach Rowan"u8) && spirit.AsSpan(116, 17).SequenceEqual("Spirit Master Ash"u8),
        "Only the nearby coach and Spirit Master in the player's world appear.");

    player[1] = 0xc1;
    var away = ParseWorldReply(await RequireReply(client, SuccessorAck(instance, entity, 4, 25, 15,
        WorldEntryWire.StateFrame(0x40, player, 2), actorAcks: [1, 1, 0, 2, 1, 0, 0xf8])));
    offset = 11;
    Check(DecodeBaseline(away.Body, ref offset, 1, 1, 2)[0] == 0 &&
        DecodeBaseline(away.Body, ref offset, 2, 1, 2)[0] == 0 && offset == away.Body.Length,
        "Both actors clear their channels when the player leaves the area.");

    player[1] = 0xc0;
    var pending = ParseWorldReply(await RequireReply(client, SuccessorAck(instance, entity, 5, 26, 15,
        WorldEntryWire.StateFrame(0x40, player, 3))));
    Check(pending.Body.Length == 11, "Actor channels wait for the clear acknowledgement before reuse.");
    var back = ParseWorldReply(await RequireReply(client, SuccessorAck(instance, entity, 6, 27, 15,
        actorAcks: [1, 2, 0, 2, 2, 0, 0xf8])));
    offset = 7;
    Check(DecodeBaseline(back.Body, ref offset, 1, 162, 3).AsSpan().SequenceEqual(coach) &&
        DecodeBaseline(back.Body, ref offset, 2, 162, 3).AsSpan().SequenceEqual(spirit) && offset == back.Body.Length,
        "Returning to the area shows the same stationary actors again.");
}

static async Task VerifyNativeChat(UdpClient client, uint instance, uint entity, TestClock clock)
{
    var request = SuccessorAck(instance, entity, 7, 27, 15,
        DiscoveryProtocol.Reliable(3, NativeCommandFixture.Chat("/help")), actorAcks: [1, 3, 0, 2, 3, 0, 0xf8]);
    var receipt = ParseWorldReply(await RequireReply(client, request));
    var reply = ParseWorldReply(await ReceiveReply(client));
    Check(receipt.Body.Length == 7 && Read16(receipt.Body.AsSpan(5)) == 3 &&
        CommandReply(reply.Body, 16, "/help"), "The authenticated UDP world returns a private reliable command response.");
    var repeated = ParseWorldReply(await RequireReply(client, request));
    Check(repeated.Body.Length == 7, "A retransmitted client frame receives an ACK without dispatching the command twice.");

    clock.Advance(TimeSpan.FromSeconds(2.1));
    var retry = ParseWorldReply(await ReceiveReply(client));
    Check(CommandReply(retry.Body, 16, "/help"), "Unacknowledged native output retransmits on the same reliable sequence.");

    var alias = SuccessorAck(instance, entity, 8, 27, 16, DiscoveryProtocol.Reliable(4, NativeCommandFixture.Chat("!help")));
    await RequireReply(client, alias);
    var next = ParseWorldReply(await ReceiveReply(client));
    Check(CommandReply(next.Body, 17, "/help"), "A client ACK clears the pending output and the text alias uses the next reliable sequence.");

    static bool CommandReply(byte[] body, ushort sequence, string text) => body.Length >= 20 && body[7] == 0xfb &&
        Read16(body.AsSpan(9)) == sequence && Read16(body.AsSpan(11)) == 0x0a7b &&
        BinaryPrimitives.ReadUInt32LittleEndian(body.AsSpan(13)) == text.Length &&
        body.AsSpan(17, text.Length * 2).SequenceEqual(Encoding.Unicode.GetBytes(text));
}

static async Task VerifyManagedNativeDuty(int lobbyPort, int worldPort, string secret, string username, string marker)
{
    using var lobby = Connect(lobbyPort);
    using var world = Connect(worldPort);
    await Handshake(lobby, world, secret, worldPort, username);
    await RequireReply(world, Ack(worldClientId, worldEndpoint, worldInstance, 2));
    await RequireReply(world, Ack(worldClientId, worldEndpoint, worldInstance, 3, EntryRequest(19, 1)));
    var (instance, entity, _) = await ReadWorldInitialization(world);
    var ready = new byte[] { 0xf9, 1, 1, 0, 0x12, 0xfb, 2, 2, 0, 0x14, 0 };
    await RequireReply(world, SuccessorAck(instance, entity, 1, 15, 15, ready));
    var position = new byte[41];
    Convert.FromHexString("C00000900000400000").CopyTo(position, 1);
    position[22] = 192;
    await RequireReply(world, SuccessorAck(instance, entity, 2, 16, 15, WorldEntryWire.StateFrame(0x40, position), stateAck: true));
    var probe = new ChatProbe(world, instance, entity);

    Check((await Issue("/gm status")).Contains("Verified GM in grease_monkey. Duty off."), "Native status reads the real MySQL grant.");
    var approval = await Issue("/gm duty on");
    var reference = Regex.Match(approval, @"\b[0-9A-F]{8}\b");
    if (!reference.Success) throw new InvalidOperationException("The real world did not issue a native approval reference.");
    await File.WriteAllTextAsync(marker, reference.Value);
    using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
    while (!File.Exists(marker + ".approved")) await Task.Delay(50, deadline.Token);
    Check((await Issue("/gm position")).Contains("X 23000.000, Y 125.000, Z 5000.000, heading 1.57080 rad."),
        "The certificate and passkey approval activates the bound UDP session.");
    Check((await Issue("/gm npc capture 3670050 coach 3 0 Fixture")).Contains("saved"),
        "The managed world stages validated city staff using the on-duty GM's position.");
    Check((await Issue("/gm display blue", GmDisplayMode.Blue, "[GM]Gnomeling")).Contains("[GM]Gnomeling"),
        "The managed world uses the authenticated character name in the staff display.");
    Check((await Issue("/gm duty off", GmDisplayMode.Off)).Contains("ended") &&
        (await Issue("/gm status")).Contains("Duty off"), "In-game duty ends without a token on the game transport.");

    async Task<string> Issue(string text, GmDisplayMode? mode = null, string label = "")
    {
        await Task.Delay(275);
        await SendChat(probe, NativeCommandFixture.Chat(text));
        var body = await ReadChat(probe, 0x0a7b);
        if (mode is { } display) Check(HasStaffDisplay(body, display, label), "Expected a server-issued display update.", false);
        return ReadChatText(body, 2);
    }
}

static UdpClient Connect(int port)
{
    var socket = new UdpClient(AddressFamily.InterNetwork);
    socket.Connect(IPAddress.Loopback, port);
    return socket;
}

static async Task<byte[]> RequireReply(UdpClient socket, byte[] datagram) =>
    await Exchange(socket, datagram, 2000) ?? throw new InvalidOperationException("Expected a native UDP response.");

static async Task<byte[]> ReceiveReply(UdpClient socket, int timeout = 2000)
{
    using var limit = new CancellationTokenSource(timeout);
    return (await socket.ReceiveAsync(limit.Token)).Buffer;
}

static async Task Deny(UdpClient socket, byte[] datagram, string message) =>
    Check(await Exchange(socket, datagram, 140) is null, message);

static async Task<byte[]?> Exchange(UdpClient socket, byte[] datagram, int timeout)
{
    await socket.SendAsync(datagram);
    using var limit = new CancellationTokenSource(timeout);
    try { return (await socket.ReceiveAsync(limit.Token)).Buffer; }
    catch (OperationCanceledException) when (limit.IsCancellationRequested) { return null; }
}

static Task Handshake(UdpClient lobby, UdpClient world, string secret, int worldPort, string username = "LabUser") =>
    HandshakeThrough(packet => RequireReply(lobby, packet), packet => RequireReply(world, packet), secret, worldPort, username);

static async Task HandshakeThrough(Func<byte[], Task<byte[]>> lobby, Func<byte[], Task<byte[]>> world, string secret,
    int worldPort, string username, bool endpointBound = true)
{
    await lobby(Startup(lobbyClientId, lobbyEndpoint, lobbyInstance, 0x0904, secret, username: username));
    AssertOffer(await lobby(Ack(lobbyClientId, lobbyEndpoint, lobbyInstance, 1)), worldPort, endpointBound);
    await world(Startup(worldClientId, worldEndpoint, worldInstance, 1, secret, username: username));
    await world(Ack(worldClientId, worldEndpoint, worldInstance, 1));
}

static async Task VerifyCharacterRoster(UdpClient client, string scenario)
{
    ushort serverSequence = 3;
    ushort clientSequence = 1;
    var initial = ReadIds(await RequireReply(client, Ack(worldClientId, worldEndpoint, worldInstance, 2)), 0);
    if (scenario == "create-boundary")
    {
        Check(initial.Count == 7, "The fixture starts with seven saved characters.");
        var eighthRequest = Create("EighthMonk");
        var ninthRequest = Create("NinthMonk");
        var firstPage = await Send(eighthRequest, 0);
        Check(firstPage.Count == 8 && initial.IsSubsetOf(firstPage), "A legacy creation request fills the eighth slot.");
        var legacyLimit = await RequireReply(client, Request(ninthRequest));
        Check(DiscoveryProtocol.Parse(legacyLimit).Body.Span.EndsWith(new byte[] { 0x2e, 0 }),
            "Legacy creation is still limited to eight slots.");
        Check((await Send(Delete(firstPage.Except(initial).Single()), 0)).SetEquals(initial),
            "Deleting the eighth character leaves seven again.");

        Check((await Send(Page(1), 1)).Count == 0, "Page two opens before page one is full.");
        var createFromPageTwo = Request(eighthRequest);
        var reply = await RequireReply(client, createFromPageTwo);
        firstPage = ReadIds(reply, 0);
        Check(firstPage.Count == 8 && initial.IsSubsetOf(firstPage),
            "Creating from an empty page two fills the eighth slot and returns page one.");
        Check((await RequireReply(client, createFromPageTwo)).AsSpan().SequenceEqual(reply),
            "A retransmission replays the same roster and page footer.");
        Check((await Send(Page(1), 1)).Count == 0, "The eighth character appears only on page one.");
        var secondPage = await Send(ninthRequest, 1);
        Check(secondPage.Count == 1 && !secondPage.Overlaps(firstPage), "The ninth character opens page two.");
        Check((await Send(eighthRequest, 0)).SetEquals(firstPage),
            "A fresh retry from a different page returns the existing character without creating another.");
        Check((await Send(Page(1), 1)).SetEquals(secondPage), "Both pages retain the created characters after navigation.");
        var tenth = await Send(Create("TenthMonk"), 1);
        Check(tenth.Count == 2 && secondPage.IsSubsetOf(tenth), "The tenth character fills the second slot on page two.");
        return;
    }
    if (scenario == "pager-empty-page")
    {
        Check(initial.SetEquals([19]), "The first page contains the only saved character.");
        Check((await Send(Page(1), 1)).Count == 0, "An empty page still advertises the correct page number.");
        Check((await Send(Page(0), 0)).SetEquals(initial), "Previous restores the initial roster after an empty page.");
        return;
    }
    if (scenario == "delete-denied")
    {
        Check(initial.Contains(19) && (await Send(Delete(19), 0)).SetEquals(initial),
            "A database that refuses the deletion refreshes the unchanged roster.");
        return;
    }
    if (scenario == "delete-split")
    {
        Check(initial.Contains(18) && (await Send(Delete(18), 0)).SetEquals([19]),
            "The selected split-schema character disappears and the survivor remains.");
        return;
    }

    Check(initial.Count == 8 && initial.Contains(19) && !initial.Contains(120), "The initial roster contains only page one.");
    await Deny(client, Ack(worldClientId, worldEndpoint, worldInstance, serverSequence,
        DiscoveryProtocol.Reliable(clientSequence, Page(3))), "A fourth page request is rejected.");
    var pageTwoRequest = Request(Page(1));
    var pageTwoReply = await RequireReply(client, pageTwoRequest);
    var second = ReadIds(pageTwoReply, 1);
    Check(second.SetEquals(Enumerable.Range(106, 8)), "Next returns exactly the second page.");
    Check((await RequireReply(client, pageTwoRequest)).AsSpan().SequenceEqual(pageTwoReply),
        "A retransmitted page request gets the identical advertised roster.");
    var third = await Send(Page(2), 2);
    Check(third.SetEquals(Enumerable.Range(114, 7)), "Next returns exactly the third page.");
    Check((await Send(Page(1), 1)).SetEquals(second), "Previous restores the second page.");
    Check((await Send(Page(2), 2)).SetEquals(third), "Returning to page three restores its roster.");
    Check((await Send(Delete(19), 2)).SetEquals(third), "Deleting a character from a different page is ignored.");
    Check((await Send(Delete(900), 2)).SetEquals(third), "Deleting a character from a different account is ignored.");
    Check((await Send([.. Delete(120), 0], 2)).SetEquals(third), "Malformed deletion is ignored.");
    var creation = CharacterRoster.EncodeCreation("PagerMonk", [1, 3, 4, 0, 2, 1, 3, 1, 0], [3, 4, 2, 1, 0, 0, 0]);
    var full = await Send([0x2b, 0, .. creation], 2);
    Check(full.Count == 8 && third.IsSubsetOf(full), "Creation fills the final slot on page three.");
    var overflow = CharacterRoster.EncodeCreation("OverflowMonk", [1, 3, 4, 0, 2, 1, 3, 1, 0], [3, 4, 2, 1, 0, 0, 0]);
    var rejection = await RequireReply(client, Request([0x2b, 0, .. overflow]));
    Check(DiscoveryProtocol.Parse(rejection).Body.Span.EndsWith(new byte[] { 0x2e, 0 }), "Creation beyond 24 characters is rejected.");
    var deletion = Request(Delete(120));
    var deleted = await RequireReply(client, deletion);
    full.Remove(120);
    Check(ReadIds(deleted, 2).SetEquals(full), "Deletion refreshes the same page, removing exactly one character.");
    Check((await RequireReply(client, deletion)).AsSpan().SequenceEqual(deleted), "Reliable DELETE retransmission replays the same result.");
    Check((await Send(Delete(120), 2)).SetEquals(full), "A new request for the deleted ID leaves the remaining roster intact.");
    Check((await Send(Page(0), 0)).SetEquals(initial), "Returning to page one shows the original characters.");
    var pageLimit = await RequireReply(client, Request([0x02, 0x7f]));
    Check(DiscoveryProtocol.Parse(pageLimit).Body.Span.EndsWith(new byte[] { 0x02, 0x7f, 3 }),
        "The optional limit query agrees with the advertised page count.");

    static byte[] Page(byte page) => [(byte)(CharacterRoster.PageRequestOpcode & 0xff), (byte)(CharacterRoster.PageRequestOpcode >> 8), page];
    static byte[] Create(string name) =>
        [0x2b, 0, .. CharacterRoster.EncodeCreation(name, [1, 3, 4, 0, 2, 1, 3, 1, 0], [3, 4, 2, 1, 0, 0, 0])];
    static byte[] Delete(int id)
    {
        using var request = new MemoryStream();
        DiscoveryProtocol.Write16(request, 0x002d);
        CharacterRoster.WriteSigned(request, id);
        return request.ToArray();
    }
    static HashSet<int> ReadIds(byte[] packet, byte expectedPage)
    {
        var body = DiscoveryProtocol.Parse(packet).Body.Span;
        var roster = body[(body[12] == 255 ? 17 : 15)..];
        Check(roster.Length >= 11 && roster[^8..^4].SequenceEqual("NHPR"u8) && roster[^4] == 1 &&
            roster[^3] == 3 && roster[^2] == expectedPage && roster[^1] == 0,
            $"The roster advertises zero-based page {expectedPage} of three with the expected footer.", false);
        return CharacterRoster.ReadAppearances(roster[..^8]).Keys.ToHashSet();
    }
    byte[] Request(byte[] application) => Ack(worldClientId, worldEndpoint, worldInstance,
        serverSequence++, DiscoveryProtocol.Reliable(clientSequence++, application));
    async Task<HashSet<int>> Send(byte[] application, byte expectedPage) =>
        ReadIds(await RequireReply(client, Request(application)), expectedPage);
}

static void AssertOffer(byte[] reply, int selectedPort, bool endpointBound = true)
{
    var expected = Convert.FromHexString(
        "FC2BB307020D0000004700720065006100730065002D004D006F006E006B006500790001484E00000100007F00");
    BinaryPrimitives.WriteUInt16LittleEndian(expected.AsSpan(expected.Length - 7), (ushort)selectedPort);
    Check(DiscoveryProtocol.Parse(reply).Body.Span.EndsWith(expected), endpointBound
        ? "The authenticated offer advertises the bound Grease-Monkey UDP endpoint."
        : "The authenticated offer advertises the synthetic Grease-Monkey endpoint.");
}

static byte[] Startup(ushort source, ushort destination, uint instance, ushort opcode, string password, int version = 0x12,
    string username = "LabUser")
{
    using var aes = Aes.Create();
    aes.Key = Convert.FromHexString("ECCABF71F4BF326B5729724DC1D7AAAC538437DA68E43BB4A5E4A4E9D4896D44");
    var clear = new byte[32];
    Encoding.ASCII.GetBytes(password, clear);
    var encrypted = aes.EncryptEcb(clear, PaddingMode.None);
    Array.Clear(clear);
    using var body = new MemoryStream();
    using var writer = new BinaryWriter(body);
    writer.Write(Convert.FromHexString("200100FB0601000000"));
    writer.Write(version);
    writer.Write((byte)0xfb);
    writer.Write((byte)(55 + username.Length));
    writer.Write((ushort)2);
    writer.Write(opcode);
    writer.Write(Convert.FromHexString("00000000000000000400000045514F41"));
    writer.Write(username.Length);
    writer.Write(Encoding.ASCII.GetBytes(username));
    writer.Write((byte)1);
    writer.Write(encrypted);
    return Packet(source, destination, 0x87000, instance, body.ToArray());
}

static byte[] Ack(ushort source, ushort destination, uint instance, ushort sequence, byte[]? message = null,
    ushort? arrival = null)
{
    using var body = new MemoryStream();
    using var writer = new BinaryWriter(body);
    writer.Write((byte)0x63);
    writer.Write(instance);
    writer.Write(arrival ?? (ushort)(sequence + 1));
    writer.Write(sequence);
    writer.Write(sequence);
    if (message is not null) writer.Write(message);
    return Packet(source, destination, 0x1000, 0, body.ToArray());
}

static async Task VerifyWorldEntry(UdpClient client)
{
    const ushort rosterSequence = 5;
    var entry = EntryRequest(20, 5, new(2, 1, 3, 1));
    await Deny(client, Ack(worldClientId, worldEndpoint, worldInstance, 4, entry),
        "Entry waits for acknowledgement of the current roster.");
    await Deny(client, Ack(worldClientId, worldEndpoint, worldInstance, rosterSequence, EntryRequest(999, 5)),
        "Entry refuses a character outside the owned roster.");
    var request = Ack(worldClientId, worldEndpoint, worldInstance, rosterSequence, entry);
    var receipt = await RequireReply(client, request);
    Check(DiscoveryProtocol.Parse(receipt).Body.Length == 11, "Entry acknowledges the character-selection conversation.");

    var (instance, entity, initialization) = await ReadWorldInitialization(client);
    // Independently encoded by the retained W06 Python comparison with the TestMonk row.
    const string expectedHash = "A38B63929C92D62770C5A13E874029B87E58BA1368CF138AFC3C1943C4C1D334";
    Check(Convert.ToHexString(SHA256.HashData(initialization)) == expectedHash,
        "The five world initialization fragments reassemble to the independent private fixture.");
    Check((await RequireReply(client, request)).AsSpan().SequenceEqual(receipt),
        "A duplicate entry returns its original receipt without creating a second world conversation.");

    var combined = SuccessorAck(instance, entity, 1, 15, 7, predecessorReset: 0x53800);
    using var foreignPeer = Connect(((IPEndPoint)client.Client.RemoteEndPoint!).Port);
    await Deny(foreignPeer, combined, "The successor refuses the same routing IDs from a different UDP peer.");
    await Deny(client, SuccessorAck(instance, entity + 1, 1, 15, 7, predecessorReset: 0x53800),
        "The successor refuses an unrelated explicit destination.");
    await client.SendAsync(combined);
    for (var sequence = 8; sequence <= 15; sequence++)
    {
        var retry = ParseWorldReply(await ReceiveReply(client));
        var position = retry.Body[4] == 255 ? 7 : 5;
        Check(retry.Flags == 0x6000 && retry.Instance == instance && retry.Entity == entity &&
            Read16(retry.Body.AsSpan(position)) == sequence, "An old-conversation reset replays only unacknowledged world frames.", false);
    }
    Console.WriteLine("PASS  The combined reset and ACK retries only the unacknowledged suffix.");

    var ready = new byte[] { 0xf9, 1, 1, 0, 0x12, 0xfb, 2, 2, 0, 0x14, 0 };
    var early = ParseWorldReply(await RequireReply(client, SuccessorAck(instance, entity, 2, 23, 7, ready)));
    Check(early.Body.Length == 7, "Readiness before the final initialization fragment withholds avatar and HUD.");
    var world = ParseWorldReply(await RequireReply(client, SuccessorAck(instance, entity, 3, 24, 15, ready)));
    var offset = 7;
    var avatar = DecodeBaseline(world.Body, ref offset, 0, 162);
    var hud = DecodeBaseline(world.Body, ref offset, 0x42, 233);
    Check(offset == world.Body.Length && BinaryPrimitives.ReadUInt32LittleEndian(avatar.AsSpan(1)) == entity &&
        avatar.AsSpan(105, 4).SequenceEqual(new byte[] { 2, 1, 3, 1 }) && avatar.AsSpan(116, 8).SequenceEqual("TestMonk"u8) &&
        BinaryPrimitives.ReadUInt32LittleEndian(hud.AsSpan(28)) == 60 && BinaryPrimitives.ReadUInt32LittleEndian(hud.AsSpan(32)) == 80 &&
        BinaryPrimitives.ReadUInt32LittleEndian(hud.AsSpan(36)) == 15 && BinaryPrimitives.ReadUInt32LittleEndian(hud.AsSpan(40)) == 40,
        "The selected character's saved appearance, self entity, and HUD are delivered after readiness.");

    var positionState = new byte[] { 0x40, 41, 1, 0, 0, 0x80, 41, 0 };
    var movement = ParseWorldReply(await RequireReply(client, SuccessorAck(instance, entity, 4, 25, 15, positionState, stateAck: true,
        requestStateRefresh: true, arrivalMask: Convert.FromHexString("80808080808080808001"))));
    Check(movement.Body.AsSpan(7).SequenceEqual(new byte[] { 0x40, 1, 0, 0xf8 }),
        "The world acknowledges movement with a full arrival mask and flag 0x20 clear.");
    positionState[2] = 2;
    positionState[4] = 1;
    var delta = ParseWorldReply(await RequireReply(client, SuccessorAck(instance, entity, 5, 26, 15, positionState, shortRoute: true)));
    Check(delta.Body.AsSpan(7).SequenceEqual(new byte[] { 0x40, 2, 0, 0xf8 }),
        "A referenced position delta advances the position acknowledgement.");
    var idle = ParseWorldReply(await ReceiveReply(client, 4500));
    Check(idle.Body.Length == 7 && Read16(idle.Body.AsSpan(3)) == 5, "An idle heartbeat keeps the entered world conversation alive.");
    var logout = new byte[] { 0xfb, 2, 3, 0, 0xb0, 0x09 };
    var logoutRequest = SuccessorAck(instance, entity, 6, 28, 15, logout);
    var logoutReceipt = await RequireReply(client, logoutRequest);
    var finished = ParseWorldReply(logoutReceipt);
    Check(finished.Body.Length == 7 && Read16(finished.Body.AsSpan(5)) == 3, "Logout receives a final reliable acknowledgement.");
    Check((await RequireReply(client, logoutRequest)).AsSpan().SequenceEqual(logoutReceipt), "Retransmitted logout gets the same final receipt.");
}

static async Task VerifySessionResilience(string scenario)
{
    const int selectedPort = 32001;
    const string password = "synthetic-discovery-password";
    var clock = new TestClock();
    var lobbyPeer = new IPEndPoint(IPAddress.Loopback, 32002);
    var selectedPeer = new IPEndPoint(IPAddress.Loopback, 32003);
    var identity = new ActiveStationIdentity("fixture-account"u8.ToArray(), 7, "fixture-verifier");
    var character = new CharacterRoster.Row(19, "Gnomeling", Creation());
    var positions = new List<WorldEntryProfile.Spawn>();
    var session = new DiscoverySession(IPAddress.Loopback,
        DiscoveryProtocol.WorldList("Grease-Monkey", IPAddress.Loopback, selectedPort),
        (name, secret, _) => Task.FromResult(name == "LabUser" && secret.Span.SequenceEqual(password) ? identity : null),
        (name, _) => Task.FromResult(name == "LabUser" ? identity : null),
        (account, _, _) => Task.FromResult<byte[]?>(account.Span.SequenceEqual(identity.AccountId.Span)
            ? CharacterRoster.Encode([character]) : null),
        clock, findCharacter: (account, id, _) => Task.FromResult(account.Span.SequenceEqual(identity.AccountId.Span) &&
            id == character.Id ? character : null),
        readEntryRehearsal: () => new(character.Id, null, CapturePosition: true, ForceSpawn: false),
        observePosition: (_, state) => positions.Add(EntryRehearsalPosition.ReadPosition(state)));

    Task<IReadOnlyList<byte[]>> Send(bool selected, byte[] packet) =>
        session.ProcessRepliesAsync(selected, selected ? selectedPeer : lobbyPeer, packet, CancellationToken.None);
    await HandshakeThrough(async packet => (await Send(false, packet)).Single(),
        async packet => (await Send(true, packet)).Single(), password, selectedPort, "LabUser", endpointBound: false);
    Check((await Send(true, Ack(worldClientId, worldEndpoint, worldInstance, 2))).Count == 1, "The owned roster opens.", false);
    var handoff = await Send(true, Ack(worldClientId, worldEndpoint, worldInstance, 3, EntryRequest(character.Id, 1)));
    Check(handoff.Count == 16, "The character selection emits the full successor initialization.", false);
    var (flags, instance, entity, _) = ParseWorldReply(handoff[1]);
    Check(flags == 0x86000 && instance != worldInstance, "The fixture opens a distinct world conversation.", false);
    ushort flushed = 15;
    ushort serverFrame = 15;
    byte[] MakePacket(ushort arrival, byte[]? frames = null, bool confirm = false) =>
        SuccessorAck(instance, entity, arrival, flushed, serverFrame, frames, stateAck: confirm);
    byte[] Receive(byte[] packet)
    {
        var reply = ParseWorldReply(packet);
        Check(reply.Instance == instance && reply.Entity == entity, "Expected the original world route.", false);
        flushed = Read16(reply.Body.AsSpan(1));
        return reply.Body;
    }
    async Task<byte[][]> Transmit(ushort arrival, byte[]? frames = null, bool confirm = false) =>
        (await Send(true, MakePacket(arrival, frames, confirm))).Select(Receive).ToArray();
    var ready = new byte[] { 0xf9, 1, 1, 0, 0x12, 0xfb, 2, 2, 0, 0x14, 0 };
    _ = (await Transmit(1, ready)).Single();
    var initialMove = (await Transmit(2, FixtureMovement(0xc0), confirm: true)).Single();
    Check(initialMove.AsSpan(7).SequenceEqual(new byte[] { 0x40, 1, 0, 0xf8 }), "The fixture enters world and acknowledges initial movement.");

    if (scenario == "extended-idle-resume")
    {
        const int simulatedMinutes = 12;
        const int ticks = simulatedMinutes * 60 / 3;
        ushort arrival = 2;
        for (var index = 0; index < ticks; index++)
        {
            clock.Advance(TimeSpan.FromSeconds(3));
            var heartbeat = (await session.GetScheduledRepliesAsync(CancellationToken.None)).Single();
            var body = Receive(heartbeat.Reply);
            Check(heartbeat.Peer.Equals(selectedPeer) && body.Length == 7 && Read16(body.AsSpan(3)) == arrival,
                $"Expected an idle heartbeat acknowledging the last transport packet at tick {index + 1}.", false);
            Check((await Transmit(++arrival)).Length == 0, "Heartbeat ACK carries no application input.", false);
        }
        Check(clock.GetElapsedTime(0) == TimeSpan.FromMinutes(simulatedMinutes) && positions.Count == 1,
            "The same route survives 12 simulated minutes and 240 idle heartbeat exchanges.");
        var resumed = (await Transmit(++arrival, FixtureMovement(0xb0, sequence: 2))).Single();
        Check(resumed.AsSpan(7).SequenceEqual(new byte[] { 0x40, 2, 0, 0xf8 }), "Movement resumes on the same world route after the idle interval.");
        var chat = await Transmit(++arrival, DiscoveryProtocol.Reliable(3, NativeCommandFixture.Chat("Resumed play")));
        Check(chat.Length == 2 && ReadChatText(ReadChatPayload(chat[1])!.Value.Body, 2) == "Gnomeling says: Resumed play",
            "A reliable gameplay command succeeds on the same route after idle.");
        clock.Advance(TimeSpan.FromMinutes(5) + TimeSpan.FromSeconds(1));
        Check((await session.GetScheduledRepliesAsync(CancellationToken.None)).Count == 0 &&
            (await Transmit(++arrival, FixtureMovement(0xa0, sequence: 3))).Length == 0,
            "A silent peer past the transport deadline stops receiving heartbeats and its stale route cannot resume.");
        return;
    }

    var first = DiscoveryProtocol.Reliable(3, NativeCommandFixture.Chat("First command"));
    var second = DiscoveryProtocol.Reliable(4, NativeCommandFixture.Chat("Second command"));
    Check((await Transmit(4, second)).Length == 0, "A reordered reliable request waits for its missing predecessor.");
    var accepted = await Send(true, MakePacket(3, first));
    var lost = accepted.Count == 2 ? ReadChatPayload(ParseWorldReply(accepted[1]).Body) : null;
    Check(lost is { Sequence: 16 } original && ReadChatText(original.Body, 2) == "Gnomeling says: First command" &&
        Read16(Receive(accepted[0]).AsSpan(5)) == 3, "Re-delivering the missing request processes it once before the later request.");
    clock.Advance(TimeSpan.FromMilliseconds(1999));
    Check((await session.GetScheduledRepliesAsync(CancellationToken.None)).Count == 0, "A dropped reply waits until the reliable retry deadline.");
    clock.Advance(TimeSpan.FromMilliseconds(1));
    var retry = (await session.GetScheduledRepliesAsync(CancellationToken.None)).Single();
    var delivered = ReadChatPayload(Receive(retry.Reply));
    Check(retry.Peer.Equals(selectedPeer) && delivered is { } retryFrame && retryFrame.Sequence == lost!.Value.Sequence &&
        retryFrame.Body.AsSpan().SequenceEqual(lost.Value.Body), "A dropped reliable reply is retransmitted with the original sequence and bytes.");
    serverFrame = delivered!.Value.Sequence;
    var ordered = await Transmit(4, second);
    var next = ordered.Length == 2 ? ReadChatPayload(ordered[1]) : null;
    Check(next is { Sequence: 17 } nextFrame && ReadChatText(nextFrame.Body, 2) == "Gnomeling says: Second command" &&
        Read16(ordered[0].AsSpan(5)) == 4, "The retried later request succeeds in order on the original route.");
    serverFrame = next!.Value.Sequence;
    _ = await Transmit(5);
    Check((await Transmit(3, first)).All(body => ReadChatPayload(body) is null),
        "A delayed duplicate does not repeat its application effect.");
    var newest = (await Transmit(6, FixtureMovement(0xb0, sequence: 3))).Single();
    Check(newest.AsSpan(7).SequenceEqual(new byte[] { 0x40, 3, 0, 0xf8 }) &&
        (await Transmit(7, FixtureMovement(0xc0, sequence: 2))).Length == 0 && positions.Count == 2 && positions[^1].X == 20750f,
        "Reordered movement does not replace a newer accepted position sequence.");
    clock.Advance(TimeSpan.FromSeconds(2));
    Check((await session.GetScheduledRepliesAsync(CancellationToken.None)).Count == 0, "The final acknowledgement clears reliable retransmissions.");
}

static byte[] FixtureMovement(byte x, byte world = 0, ushort sequence = 1)
{
    var position = new byte[41];
    Convert.FromHexString("C00000900000400000").CopyTo(position, 1);
    position[0] = world;
    position[1] = x;
    position[22] = 192;
    return WorldEntryWire.StateFrame(0x40, position, sequence);
}

static async Task<(uint Instance, uint Entity, byte[] Initialization)> ReadWorldInitialization(UdpClient client)
{
    using var initialization = new MemoryStream();
    uint instance = 0;
    uint entity = 0;
    for (var sequence = 1; sequence <= 15; sequence++)
    {
        var frame = ParseWorldReply(await ReceiveReply(client));
        if (sequence == 1)
        {
            (instance, entity) = (frame.Instance, frame.Entity);
            Check(instance != worldInstance && entity is >= 0x200000 and < 0x300000,
                "World entry opens a distinct conversation with an explicit avatar entity ID.");
        }
        var position = 4;
        var length = frame.Body[position++];
        var size = length == 255 ? Read16(frame.Body.AsSpan(position)) : length;
        if (length == 255) position += 2;
        Check(frame.Flags == 0x86000 && frame.Instance == instance && frame.Entity == entity &&
            frame.Body[0] == 0x20 && Read16(frame.Body.AsSpan(1)) == sequence &&
            Read16(frame.Body.AsSpan(position)) == sequence && frame.Body.Length - position - 2 == size,
            "One successor frame arrives per bounded initialization datagram.", false);
        if (sequence is >= 4 and <= 8)
        {
            Check(frame.Body[3] == (sequence == 8 ? 0xfb : 0xfa), "Only the final fragment terminates the message.", false);
            initialization.Write(frame.Body.AsSpan(position + 2));
        }
    }
    return (instance, entity, initialization.ToArray());
}

static async Task VerifySpawnReload(int lobbyPort, int selectedPort, string secret, string username, string logDirectory,
    bool verifyLogoutSave)
{
    const int characterId = 19; // Gnomeling in the disposable managed-world fixture
    var path = Path.Combine(logDirectory, "entry-rehearsal.yaml");
    var samplePath = Path.Combine(logDirectory, "entry-position.json");
    Check(!File.Exists(path) && !File.Exists(samplePath), "The disposable world starts without qualification files.", false);

    async Task<(int World, float X, float Y, float Z, float Heading)> Enter(bool expectPositionSample = false)
    {
        using var lobby = Connect(lobbyPort);
        using var selected = Connect(selectedPort);
        await Handshake(lobby, selected, secret, selectedPort, username);
        await RequireReply(selected, Ack(worldClientId, worldEndpoint, worldInstance, 2));
        await RequireReply(selected, Ack(worldClientId, worldEndpoint, worldInstance, 3, EntryRequest(characterId, 1)));
        var (instance, entity, initialization) = await ReadWorldInitialization(selected);
        var spawn = ReadSpawn(initialization);
        var ready = new byte[] { 0xf9, 1, 1, 0, 0x12, 0xfb, 2, 2, 0, 0x14, 0 };
        await RequireReply(selected, SuccessorAck(instance, entity, 1, 15, 15, ready));
        await RequireReply(selected, SuccessorAck(instance, entity, 2, 16, 15,
            FixtureMovement(0xc0, (byte)spawn.World), stateAck: true));
        Check(File.Exists(samplePath) == expectPositionSample, "Only a targeted capture-enabled entry writes a position sample.", false);
        var logout = new byte[] { 0xfb, 2, 3, 0, 0xb0, 0x09 };
        await RequireReply(selected, SuccessorAck(instance, entity, 3, 17, 15, logout));
        return spawn;
    }

    var baseline = await Enter();
    if (verifyLogoutSave)
    {
        var saved = (0, 23000f, 125f, 5000f, MathF.PI / 2);
        var restored = await Enter();
        Check(restored == saved && baseline != saved, $"A fresh login restores the logout position. Started at {baseline}, expected {saved}, got {restored}.");
        var candidate = """
            character_id: 19
            spawn: { world: 0, x: 12, y: 20, z: 31, heading: 0 }
            """;
        await File.WriteAllTextAsync(path, candidate);
        Check(await Enter() == saved, "The saved location takes precedence over an ordinary starting point.");
        await File.WriteAllTextAsync(path, candidate + Environment.NewLine + "force_spawn: true");
        Check(await Enter() == (0, 12f, 20f, 31f, 0f), "An explicit spawn rehearsal still applies to a returning character.");
        File.Delete(path);
        Check(await Enter() == saved, "A forced spawn rehearsal leaves the saved logout position intact.");
        return;
    }
    var first = """
        character_id: 20
        capture_position: true
        spawn: { world: 1, x: 21.25, y: 13.5, z: -43.125, heading: -0.25 }
        """;
    await File.WriteAllTextAsync(path, first);
    Check(await Enter() == baseline, "Settings for another character leave spawn and position capture unchanged.");

    await File.WriteAllTextAsync(path, first.Replace("character_id: 20", "character_id: 19", StringComparison.Ordinal));
    Check(await Enter(expectPositionSample: true) == (1, 21.25f, 13.5f, -43.125f, -0.25f),
        "A new entry reads the candidate added after the world started.");
    using (var sample = JsonDocument.Parse(await File.ReadAllTextAsync(samplePath)))
    {
        var position = sample.RootElement;
        Check(position.GetProperty("character_id").GetInt32() == characterId && position.GetProperty("world").GetInt32() == 1 &&
            position.GetProperty("x").GetDouble() == 23000 && position.GetProperty("y").GetDouble() == 125 &&
            position.GetProperty("z").GetDouble() == 5000 && position.GetProperty("heading").GetDouble() == Math.PI / 2,
            "A confirmed owned entry exports the decoded position from the client state.");
    }
    File.Delete(samplePath);

    await File.WriteAllTextAsync(path, """
        character_id: 19
        spawn: { world: 0, x: -17.5, y: 42, z: 132.25, heading: 2.5 }
        """);
    Check(await Enter() == (0, -17.5f, 42f, 132.25f, 2.5f),
        "Editing the file applies the new spawn on re-entry in the same running world.");

    await File.WriteAllTextAsync(path, """
        character_id: 19
        spawn: { world: 0, x: 64000, y: 42, z: 132.25, heading: 2.5 }
        """);
    Check(await Enter() == baseline, "An out-of-range edited spawn falls back to the normal position.");
    File.Delete(path);
}

static async Task VerifyDisconnectRecovery(int lobbyPort, int selectedPort, string secret, string username)
{
    const int characterId = 19;
    var checkpoint = (0, 23000f, 125f, 5000f, MathF.PI / 2);

    async Task<(uint Instance, uint Entity, byte[] Initialization)> Enter(UdpClient lobby, UdpClient selected)
    {
        await Handshake(lobby, selected, secret, selectedPort, username);
        await RequireReply(selected, Ack(worldClientId, worldEndpoint, worldInstance, 2));
        await RequireReply(selected, Ack(worldClientId, worldEndpoint, worldInstance, 3, EntryRequest(characterId, 1)));
        var entry = await ReadWorldInitialization(selected);
        var ready = new byte[] { 0xf9, 1, 1, 0, 0x12, 0xfb, 2, 2, 0, 0x14, 0 };
        await RequireReply(selected, SuccessorAck(entry.Instance, entry.Entity, 1, 15, 15, ready));
        return entry;
    }

    async Task Move(UdpClient selected, uint instance, uint entity, byte x, string label)
    {
        var reply = ParseWorldReply(await RequireReply(selected, SuccessorAck(instance, entity, 2, 16, 15,
            FixtureMovement(x), stateAck: true)));
        Check(reply.Instance == instance && reply.Entity == entity &&
            reply.Body.AsSpan(7).SequenceEqual(new byte[] { 0x40, 1, 0, 0xf8 }), label);
    }

    using (var lobby = Connect(lobbyPort))
    using (var selected = Connect(selectedPort))
    {
        var (instance, entity, initialization) = await Enter(lobby, selected);
        Check(ReadSpawn(initialization) != checkpoint, "The initial spawn differs from the test checkpoint.");
        await Move(selected, instance, entity, 0xc0, "The server accepts the movement used for the committed checkpoint.");
        var logout = new byte[] { 0xfb, 2, 3, 0, 0xb0, 0x09 };
        var receipt = ParseWorldReply(await RequireReply(selected, SuccessorAck(instance, entity, 3, 17, 15, logout)));
        Check(receipt.Instance == instance && Read16(receipt.Body.AsSpan(5)) == 3, "The normal logout acknowledges the checkpoint session.");
    }

    using var droppedLobby = Connect(lobbyPort);
    using var droppedWorld = Connect(selectedPort);
    var dropped = await Enter(droppedLobby, droppedWorld);
    Check(ReadSpawn(dropped.Initialization) == checkpoint, "The session under test loads its committed MySQL checkpoint.");
    await Move(droppedWorld, dropped.Instance, dropped.Entity, 0xa0, "The server acknowledges a different position immediately before the disconnect.");

    // Reserve new source ports while the old sockets are open, then drop the old transport without logout or reset.
    using var freshLobby = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
    using var freshWorld = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
    freshLobby.Connect(IPAddress.Loopback, lobbyPort);
    freshWorld.Connect(IPAddress.Loopback, selectedPort);
    Check(!Equals(freshLobby.Client.LocalEndPoint, droppedLobby.Client.LocalEndPoint) &&
        !Equals(freshWorld.Client.LocalEndPoint, droppedWorld.Client.LocalEndPoint), "The fresh client owns different transport endpoints.");
    droppedWorld.Dispose();
    droppedLobby.Dispose();

    var recovered = await Enter(freshLobby, freshWorld);
    Check(recovered.Instance != dropped.Instance && ReadSpawn(recovered.Initialization) == checkpoint,
        "A fresh authenticated conversation recovers the last committed position after an ungraceful disconnect.");
    await Move(freshWorld, recovered.Instance, recovered.Entity, 0xb0, "The recovered session accepts new gameplay input.");
}

static async Task VerifyAppearancePersistence(int lobbyPort, int selectedPort, string secret, string username)
{
    const int characterId = 19;
    var customized = new CharacterAppearance(5, 1, 2, 3);

    var before = await Enter(customized);
    Check(before.Listed != customized && before.Avatar.SequenceEqual(new byte[] { 5, 1, 2, 3 }),
        "Customize and Play uses the four changed appearance values in the first world avatar.");
    var fresh = await Enter(null);
    Check(fresh.Listed == customized && fresh.Avatar.SequenceEqual(before.Avatar),
        "A fresh login reloads the customized look in both the roster and the world avatar.");
    var rejected = await Enter(new(8, 0, 0, 0));
    Check(rejected.Listed == customized && rejected.Avatar.SequenceEqual(before.Avatar),
        "Out-of-range customization leaves the saved look usable and unchanged.");

    async Task<(CharacterAppearance Listed, byte[] Avatar)> Enter(CharacterAppearance? requested)
    {
        using var lobby = Connect(lobbyPort);
        using var selected = Connect(selectedPort);
        await Handshake(lobby, selected, secret, selectedPort, username);
        var reply = await RequireReply(selected, Ack(worldClientId, worldEndpoint, worldInstance, 2));
        var body = DiscoveryProtocol.Parse(reply).Body.Span;
        var roster = body[(body[12] == 255 ? 17 : 15)..];
        if (roster.Length >= 8 && roster[^8..^4].SequenceEqual("NHPR"u8)) roster = roster[..^8];
        var listed = CharacterRoster.ReadAppearances(roster)[characterId];

        await RequireReply(selected, Ack(worldClientId, worldEndpoint, worldInstance, 3,
            EntryRequest(characterId, 1, requested ?? listed)));
        var (instance, entity, _) = await ReadWorldInitialization(selected);
        var ready = new byte[] { 0xf9, 1, 1, 0, 0x12, 0xfb, 2, 2, 0, 0x14, 0 };
        var baseline = ParseWorldReply(await RequireReply(selected, SuccessorAck(instance, entity, 1, 15, 15, ready)));
        var offset = 7;
        var avatar = DecodeBaseline(baseline.Body, ref offset, 0, 162);
        return (listed, avatar.AsSpan(105, 4).ToArray());
    }
}

static (int World, float X, float Y, float Z, float Heading) ReadSpawn(ReadOnlySpan<byte> initialization)
{
    Check(Read16(initialization) == 0x000d && initialization[2] == 0, "Expected a world-table initialization.", false);
    var offset = 3;
    offset += sizeof(int) + BinaryPrimitives.ReadInt32LittleEndian(initialization[offset..]);
    _ = DiscoveryProtocol.ReadPacked(initialization, ref offset); // Character ID
    offset += sizeof(int) + BinaryPrimitives.ReadInt32LittleEndian(initialization[offset..]);
    for (var index = 0; index < 5; index++) _ = DiscoveryProtocol.ReadPacked(initialization, ref offset);
    offset++; // Breath
    for (var index = 0; index < 4; index++) _ = DiscoveryProtocol.ReadPacked(initialization, ref offset);
    var world = (int)(DiscoveryProtocol.ReadPacked(initialization, ref offset) >> 1);
    return (world, BinaryPrimitives.ReadSingleLittleEndian(initialization[offset..]),
        BinaryPrimitives.ReadSingleLittleEndian(initialization[(offset + 4)..]),
        BinaryPrimitives.ReadSingleLittleEndian(initialization[(offset + 8)..]),
        BinaryPrimitives.ReadSingleLittleEndian(initialization[(offset + 12)..]));
}

static byte[] EntryRequest(int id, ushort sequence, CharacterAppearance appearance = default)
{
    var body = new byte[22];
    body[0] = 0x2a;
    BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(2), id);
    BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(6), appearance.Face);
    BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(10), appearance.HairStyle);
    BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(14), appearance.HairLength);
    BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(18), appearance.HairColor);
    return DiscoveryProtocol.Reliable(sequence, body);
}

static (uint Flags, uint Instance, uint Entity, byte[] Body) ParseWorldReply(byte[] packet)
{
    Check(Read16(packet) == worldEndpoint && Read16(packet.AsSpan(2)) == worldClientId &&
        DiscoveryProtocol.Crc(packet.AsSpan(0, packet.Length - 4)) == BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(packet.Length - 4)),
        "World packets use the selected endpoint, client endpoint and valid CRC.", false);
    var position = 4;
    var header = DiscoveryProtocol.ReadPacked(packet, ref position);
    var instance = BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(position));
    position += 4;
    var entity = DiscoveryProtocol.ReadPacked(packet, ref position);
    return (header & ~0x7ffu, instance, entity, packet.AsSpan(position, (int)(header & 0x7ff)).ToArray());
}

static byte[] DecodeBaseline(byte[] body, ref int offset, byte channel, int size, ushort sequence = 1)
{
    Check(body.AsSpan(offset, 5).SequenceEqual(new byte[] { channel, (byte)size, (byte)sequence, (byte)(sequence >> 8), 0 }),
        "The initial full state has the observed channel and header.", false);
    offset += 5;
    var baseline = new byte[size];
    for (var written = 0; written < size;)
    {
        var control = body[offset++];
        Check(control > 0x80 && body[offset++] == 0, "Baseline literal run uses the full-state RLE form.", false);
        var length = control & 0x7f;
        body.AsSpan(offset, length).CopyTo(baseline.AsSpan(written));
        offset += length;
        written += length;
    }
    Check(body[offset++] == 0, "Baseline RLE has an exact terminator.", false);
    return baseline;
}

static byte[] SuccessorAck(uint instance, uint entity, ushort arrival, ushort flushed, ushort reliable,
    byte[]? frames = null, uint? predecessorReset = null, bool stateAck = false, bool shortRoute = false,
    bool requestStateRefresh = false, byte[]? arrivalMask = null, byte[]? actorAcks = null)
{
    using var packet = new MemoryStream();
    using var writer = new BinaryWriter(packet);
    writer.Write(worldClientId);
    writer.Write(worldEndpoint);
    if (predecessorReset is { } reset)
    {
        DiscoveryProtocol.WritePacked(packet, reset);
        writer.Write(worldInstance);
        writer.Write((uint)worldClientId);
        if ((reset & 0x800) != 0) DiscoveryProtocol.WritePacked(packet, worldEndpoint);
    }
    var tail = frames ?? [];
    var stateAcks = actorAcks ?? (stateAck ? new byte[] { 0, 1, 0, 0x42, 1, 0, 0xf8 } : null);
    var bodyLength = 11 + tail.Length + (stateAcks?.Length ?? 0) + (arrivalMask?.Length ?? 0);
    DiscoveryProtocol.WritePacked(packet, (shortRoute ? 0x1800u : 0x3800u) | (uint)bodyLength);
    if (!shortRoute) writer.Write(instance);
    DiscoveryProtocol.WritePacked(packet, entity);
    var flags = 0x43 | (requestStateRefresh ? 0 : 0x20) | (stateAcks is null ? 0 : 0x10) | (arrivalMask is null ? 0 : 0x04);
    writer.Write((byte)flags);
    writer.Write(instance);
    writer.Write(arrival);
    writer.Write(flushed);
    if (arrivalMask is not null) writer.Write(arrivalMask);
    writer.Write(reliable);
    if (stateAcks is not null) writer.Write(stateAcks);
    writer.Write(tail);
    return FinishPacket(packet, writer);
}

static ushort Read16(ReadOnlySpan<byte> bytes) => BinaryPrimitives.ReadUInt16LittleEndian(bytes);

static byte[] Packet(ushort source, ushort destination, uint flags, uint instance, byte[] body)
{
    using var packet = new MemoryStream();
    using var writer = new BinaryWriter(packet);
    writer.Write(source);
    writer.Write(destination);
    var packed = flags | (uint)body.Length;
    while (packed >= 128)
    {
        writer.Write((byte)(packed | 0x80));
        packed >>= 7;
    }
    writer.Write((byte)packed);
    if ((flags & 0x2000) != 0) writer.Write(instance);
    writer.Write(body);
    return FinishPacket(packet, writer);
}

static byte[] FinishPacket(MemoryStream packet, BinaryWriter writer)
{
    var checksum = uint.MaxValue;
    foreach (var item in packet.ToArray())
    {
        checksum ^= item;
        for (var bit = 0; bit < 8; bit++) checksum = (checksum >> 1) ^ ((checksum & 1) == 0 ? 0 : 0xedb88320);
    }
    writer.Write(checksum ^ 0x11f19ed3);
    return packet.ToArray();
}

static void Check(bool passed, string message, bool report = true)
{
    if (!passed) throw new InvalidOperationException(message);
    if (report) Console.WriteLine($"PASS  {message}");
}

static byte[] Creation()
{
    var payload = new byte[50];
    Convert.FromHexString("09000000476E6F6D656C696E67020606000000000000").CopyTo(payload, 0);
    return payload;
}

internal sealed class TestClock : TimeProvider
{
    private long ticks;
    public override long TimestampFrequency => TimeSpan.TicksPerSecond;
    public override long GetTimestamp() => ticks;
    public void Advance(TimeSpan time) => Interlocked.Add(ref ticks, time.Ticks);
}

internal sealed class ChatProbe(UdpClient socket, uint instance, uint entity)
{
    internal UdpClient Socket { get; } = socket;
    internal uint Instance { get; } = instance;
    internal uint Entity { get; } = entity;
    internal ushort Arrival { get; set; } = 2;
    internal ushort ClientFrame { get; set; } = 2;
    internal ushort ServerFrame { get; set; } = 15;
}
