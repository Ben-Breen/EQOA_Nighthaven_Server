using System.Buffers.Binary;
using System.Text;
using MySqlConnector;
using Nighthaven.World.Discovery;

internal static class CoachFixture
{
    internal static async Task RunAsync()
    {
        using var lifetime = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var stopping = lifetime.Token;
        var first = Stop("first", 0x300001, 100, 104);
        var second = Stop("second", 0x300002, 400, 404);
        var settings = new CoachTravelSettings(first, second);
        var ledger = new MemoryLedger();
        var player = new byte[] { 1 };
        var trip = new CoachTrip(settings, ledger, player, 19);
        var output = new List<byte[]>();

        Task Talk(CoachTrip session, CoachStop stop) => Send(session, new(CoachAction.Talk, stop.Coach.Id), stop.Coach.Position);
        Task Select(CoachTrip session, CoachStop stop) => Send(session, new(CoachAction.Select), stop.Coach.Position);
        Task Send(CoachTrip session, CoachRequest request, WorldEntryProfile.Spawn position) =>
            session.HandleAsync(request, position, payload => { output.Add(payload); return true; }, stopping);

        await Select(trip, first);
        await Send(trip, new(CoachAction.Talk, first.Coach.Id), second.Coach.Position);
        Check(output.Count == 0, "Coach ignores unsolicited selections and out-of-range interactions.");
        await Talk(trip, first);
        Check(Option(output[^1]) == "Sign the ledger", "An unregistered stop offers signing.");
        await Select(trip, second);
        Check(ledger.Stops(player).Count == 0, "Moving away invalidates the offered registration.");
        await Talk(trip, first);
        await Select(trip, first);
        await Talk(trip, first);
        Check(Option(output[^1]) == "Close", "A signature at the origin alone does not unlock the route.");
        await Talk(trip, second);
        await Select(trip, second);
        Check(ledger.Stops(player).SetEquals([first.Id, second.Id]), "Both stops persist as stable IDs.");

        trip = new CoachTrip(settings, ledger, player, 20);
        await Talk(trip, first);
        Check(Option(output[^1]) == second.Name, "Another character on the same account reopens the route without signing again.");
        await Select(trip, first);
        var warp = output[^1];
        Check(warp.Length == 31 && BinaryPrimitives.ReadUInt16LittleEndian(warp) == 0x00b2 &&
            BinaryPrimitives.ReadSingleLittleEndian(warp.AsSpan(3)) == second.Landing.X &&
            BinaryPrimitives.ReadUInt32LittleEndian(warp.AsSpan(27)) == 7,
            "The relocation carries the measured landing and observed token.");
        trip.ObservePosition(second.Landing);
        Check(!trip.CanSavePosition, "An unacknowledged ride preserves the saved checkpoint.");
        await Send(trip, new(CoachAction.ConfirmArrival), second.Landing);
        trip.ObservePosition(second.Landing);
        Check(trip.CanSavePosition, "A confirmed arrival allows normal saving.");
        await Talk(trip, second);
        Check(Option(output[^1]) == first.Name, "The arrival coach offers the return route in the same session.");

        var third = Stop("third", 0x300003, 600, 604);
        var fourth = Stop("fourth", 0x300004, 800, 804);
        var fifth = Stop("fifth", 0x300005, 1000, 1004);
        var network = new CoachTravelSettings([first, second, third, fourth, fifth]);
        trip = new CoachTrip(network, ledger, player, 20);
        Check(await trip.FillLedgerAsync(stopping) == 5 && ledger.Stops(player).Count == 5,
            "The GM fill signs each configured stop for the current account.");
        await Talk(trip, first);
        await Send(trip, new(CoachAction.Select, Option: 3), first.Coach.Position);
        Check(Option(output[^1]) == fifth.Name, "More destinations opens the next page.");
        await Send(trip, new(CoachAction.Select, Option: 0), first.Coach.Position);
        Check(BinaryPrimitives.ReadSingleLittleEndian(output[^1].AsSpan(3)) == fifth.Landing.X,
            "A paged option resolves to its own landing.");
        var indexed = CoachWire.Read(new(0xfb, 5, new byte[] { 0x35, 0, 1, 0, 0, 0, 3 }));
        Check(indexed is { Action: CoachAction.Select, Option: 3 }, "The candidate codec reads the option index.");

    }

    internal static async Task RunDatabaseAsync(uint port, Guid uuid)
    {
        using var lifetime = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        var stopping = lifetime.Token;
        var settings = new MySqlConnectionStringBuilder
        {
            Server = "127.0.0.1", Port = port, UserID = "grease_monkey_world", Database = "nighthaven_test",
            Password = Environment.GetEnvironmentVariable("NIGHTHAVEN_DISCOVERY_TEST_COACH_PASSWORD") ??
                throw new InvalidOperationException("Missing disposable world password."),
            SslMode = MySqlSslMode.Required, Pooling = false, ConnectionTimeout = 2, DefaultCommandTimeout = 2
        };
        var characters = new WorldCharacters(settings, uuid, "grease_monkey", 3);
        var store = new CoachLedgerStore(characters);
        byte[] owner = [0xa1, 0x01];
        byte[] other = [0xa1, 0x02];
        Check((await store.ReadAsync(owner, 19, stopping)).Count == 0, "The disposable ledger starts empty.");
        Check(!await store.SignAsync(other, 19, "tethelin", stopping), "A different account cannot sign for this character.");
        Check(!await store.SignAllAsync(other, 19, ["tethelin", "fayspires"], stopping),
            "A different account cannot fill a character's coach ledger.");
        Check(await store.SignAsync(owner, 19, "tethelin", stopping) &&
            await store.SignAllAsync(owner, 19, ["tethelin", "fayspires"], stopping) &&
            await store.SignAllAsync(owner, 20, ["tethelin", "fayspires"], stopping),
            "The signed stop and bulk fill commit, and a retry from another character is idempotent.");
        store = new CoachLedgerStore(characters);
        Check((await store.ReadAsync(owner, 19, stopping)).SetEquals(["tethelin", "fayspires"]) &&
            (await store.ReadAsync(owner, 20, stopping)).SetEquals(["tethelin", "fayspires"]) &&
            (await store.ReadAsync(other, 19, stopping)).Count == 0,
            "A second character on the same account can load the signatures while another account cannot.");
    }

    private static CoachStop Stop(string id, uint actor, float standing, float arrival) =>
        new(id, id, new(actor, id, 1, 0, new(0, standing, 30, 100, 0), StaticWorldNpcRole.Coach),
            new(0, arrival, 30, 100, 1));

    internal static string Option(byte[] message)
    {
        Check(BinaryPrimitives.ReadUInt16LittleEndian(message) == 0x0034, "The coach reply is a menu.");
        var offset = 10 + 2 * BinaryPrimitives.ReadInt32LittleEndian(message.AsSpan(6));
        return Encoding.Unicode.GetString(message, offset + 5, 2 * BinaryPrimitives.ReadInt32LittleEndian(message.AsSpan(offset + 1)));
    }

    private static void Check(bool result, string message)
    {
        if (!result) throw new InvalidOperationException(message);
        Console.WriteLine($"PASS {message}");
    }

    internal sealed class MemoryLedger : ICoachLedger
    {
        private readonly Dictionary<byte, HashSet<string>> accounts = [];
        public Task<bool> SignAllAsync(ReadOnlyMemory<byte> owner, int characterId,
            IReadOnlyList<string> stopIds, CancellationToken stopping)
        {
            Stops(owner).UnionWith(stopIds);
            return Task.FromResult(true);
        }
        internal HashSet<string> Stops(ReadOnlyMemory<byte> owner) =>
            accounts.TryGetValue(owner.Span[0], out var stops) ? stops : accounts[owner.Span[0]] = [];
        public Task<HashSet<string>> ReadAsync(ReadOnlyMemory<byte> owner, int characterId, CancellationToken stopping) =>
            Task.FromResult(new HashSet<string>(Stops(owner)));

        public Task<bool> SignAsync(ReadOnlyMemory<byte> owner, int characterId, string stopId, CancellationToken stopping)
        {
            Stops(owner).Add(stopId);
            return Task.FromResult(true);
        }
    }
}
