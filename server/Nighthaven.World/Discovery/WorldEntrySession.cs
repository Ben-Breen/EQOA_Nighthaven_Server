using System.Security.Cryptography;
using static Nighthaven.World.Discovery.DiscoveryProtocol;

namespace Nighthaven.World.Discovery;

internal sealed class WorldEntrySession
{
    private const int SendLimit = 5;
    private const int HistorySize = 256;
    private const int ChatQueueCapacity = 32;
    private static readonly TimeSpan RetryInterval = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan HeartbeatInterval = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan LogoutReceiptLifetime = TimeSpan.FromSeconds(8);
    private readonly TimeProvider clock;
    private readonly ushort clientEndpoint;
    private readonly uint predecessor;
    private readonly uint instance;
    private readonly uint entityId;
    private readonly WorldEntryProfile profile;
    private readonly Action<byte[]>? observePosition;
    private readonly StaticWorldNpcView? cityStaff;
    private readonly CoachTrip? coachTrip;
    private readonly IReadOnlyList<byte[]> initialization;
    private readonly byte[] avatar;
    private readonly byte[] hud = WorldEntryProfile.Hud();
    private readonly Continuation?[] messages = new Continuation[HistorySize];
    private readonly WorldEntryWire.State?[] positions = new WorldEntryWire.State[HistorySize];
    private readonly Queue<byte[]> chatQueue = new(ChatQueueCapacity);
    private ushort outgoing;
    private ushort? incoming;
    private ushort reliable;
    private ushort initializationAck;
    private ushort? latestPosition;
    private int initializationSends;
    private int stateSends;
    private long initializationSent;
    private long stateSent;
    private long lastSent;
    private bool readyReceived;
    private bool avatarAck;
    private bool hudAck;
    private byte[]? logoutReceipt;
    private ushort serverReliable;
    private PendingChat? pendingChat;
    private byte[]? staffDisplayUpdate;
    private long? lastChat;

    internal WorldEntrySession(TimeProvider clock, ushort clientEndpoint, uint predecessor, CharacterRoster.Row row,
        WorldEntryProfile.Spawn? spawn = null, Action<byte[]>? observePosition = null,
        IReadOnlyList<StaticWorldNpc>? staticNpcs = null, NativeCommandSession? nativePlayer = null,
        Func<IReadOnlyList<StaticWorldNpc>>? readCatalog = null, CoachTrip? coachTrip = null)
    {
        this.clock = clock;
        this.clientEndpoint = clientEndpoint;
        CharacterId = row.Id;
        CharacterName = row.Name;
        this.predecessor = predecessor;
        do { instance = (uint)RandomNumberGenerator.GetInt32(1, int.MaxValue); } while (instance == predecessor);
        entityId = (uint)RandomNumberGenerator.GetInt32(0x200000, 0x300000);
        profile = new WorldEntryProfile(row, spawn);
        this.observePosition = observePosition;
        NativePlayer = nativePlayer;
        this.coachTrip = coachTrip;
        if (readCatalog is not null) cityStaff = new StaticWorldNpcView(readCatalog, clock);
        else if (staticNpcs is { Count: > 0 }) cityStaff = new StaticWorldNpcView(staticNpcs, clock);
        initialization = profile.InitializationFrames();
        serverReliable = (ushort)initialization.Count;
        avatar = profile.Avatar(entityId);
        LastContact = clock.GetTimestamp();
    }

    private long LastContact { get; set; }
    internal bool Closed { get; private set; }
    internal int CharacterId { get; }
    internal string CharacterName { get; }
    internal string ChatDisplayName => NativePlayer?.DisplayName ?? CharacterName;
    internal uint EntityId => entityId;
    internal bool Confirmed => avatarAck && hudAck;
    internal WorldEntryProfile.Spawn? LogoutPosition { get; private set; }
    private bool Ready => readyReceived && initializationAck >= WorldEntryProfile.InitializationSequence;
    internal NativeCommandSession? NativePlayer { get; }
    internal bool ChatReady => Confirmed && !Closed && initializationAck == initialization.Count;
    internal bool CanQueueChat => ChatReady && chatQueue.Count < ChatQueueCapacity;
    internal byte ChatMode { get; set; }
    internal bool HearsShouts { get; set; } = true;
    internal bool HearsGuild { get; set; } = true;
    internal (ulong Id, string Name, string MessageOfTheDay)? AdvertisedGuild { get; set; }
    internal WorldEntryProfile.Spawn? CurrentPosition =>
        latestPosition is { } sequence && positions[sequence % HistorySize] is { } last
            ? EntryRehearsalPosition.ReadPosition(last.Body) : null;
    internal WorldEntryProfile.Spawn ChatPosition => CurrentPosition ?? profile.StartingPosition;

    internal bool Expired(long now, TimeSpan lifetime) =>
        clock.GetElapsedTime(LastContact, now) >= (Closed ? LogoutReceiptLifetime : lifetime);

    internal bool IsDue(long now) => !Closed &&
        (InitializationDue(now) || BaselinesDue(now) || cityStaff?.IsDue(now) == true || ChatDue(now) || HeartbeatDue(now));

    internal IReadOnlyList<byte[]> Tick(long now)
    {
        var replies = new List<byte[]>();
        if (Closed) return replies;
        if (InitializationDue(now)) SendInitialization(replies, now);
        if (BaselinesDue(now)) replies.Add(SendBaselines(now, null));
        else if (cityStaff?.IsDue(now) == true) replies.Add(Receipt(now, cityStaff.TakeFrames(now), null));
        else if (HeartbeatDue(now)) replies.Add(Receipt(now, [], null));
        if (TakeChatPacket(now) is { } chat) replies.Add(chat);
        return replies;
    }

    internal IReadOnlyList<byte[]> Receive(WorldEntryWire.ClientPacket packet, long now,
        out List<WorldChatInput>? chatInputs, out List<CoachRequest>? coachInputs)
    {
        chatInputs = null;
        coachInputs = null;
        var route = packet.Destination;
        if (route.Remote != entityId || route.Instance.HasValue && route.Instance != instance || initializationSends == 0)
        {
            return [];
        }
        if (packet.PredecessorReset is { } reset &&
            (reset.Instance != predecessor || reset.Remote != WorldEndpoint || packet.SessionAck != instance))
        {
            return [];
        }
        if (route.IsReset)
        {
            Closed = true;
            LastContact = now;
            logoutReceipt = null;
            return [];
        }
        if (packet.SessionAck.HasValue && packet.SessionAck != instance ||
            (packet.Reliable is { } ack && AckAheadOfServer(ack)) ||
            (packet.Flushed is { } flushed && IsNewer(flushed, outgoing)))
        {
            return [];
        }
        if (!TryReadMessages(packet.Messages, out var newMessages)) return [];
        if (Closed)
        {
            return logoutReceipt is not null && newMessages.Count == 0 &&
                packet.Messages.Any(message => message.Sequence == reliable && IsCommand(message, 0x09b0))
                ? [logoutReceipt] : [];
        }
        var isNew = incoming is null || IsNewer(packet.Arrival, incoming.Value);
        if (!isNew && newMessages.Count != 0) return [];

        var previousAck = initializationAck;
        if (packet.Reliable is { } acknowledged && acknowledged <= initialization.Count)
            initializationAck = Math.Max(initializationAck, acknowledged);
        if (isNew)
        {
            incoming = packet.Arrival;
            LastContact = now;
            if (pendingChat is not null && packet.Reliable == serverReliable) pendingChat = null;
        }
        var logout = false;
        foreach (var message in newMessages)
        {
            reliable = message.Sequence;
            messages[reliable % HistorySize] = message with { Body = message.Body.ToArray() };
            readyReceived |= IsCommand(message, 0x0014);
            logout |= IsCommand(message, 0x09b0);
        }
        if (stateSends > 0)
        {
            avatarAck |= packet.StateAcks.GetValueOrDefault((byte)0) == 1;
            hudAck |= packet.StateAcks.GetValueOrDefault((byte)0x42) == 1;
        }
        ushort? position = Ready ? ReceivePositions(packet.Positions) : null;
        if (coachTrip is not null && position.HasValue && CurrentPosition is { } latest)
            coachTrip.ObservePosition(latest);
        if (logout)
        {
            Closed = true;
            if (Confirmed && coachTrip?.CanSavePosition != false)
            {
                LogoutPosition = CurrentPosition ?? profile.StartingPosition;
            }
            logoutReceipt = Receipt(now, [], position);
            return [logoutReceipt];
        }

        if (Confirmed && Ready)
        {
            foreach (var message in newMessages)
            {
                if (coachTrip is not null && CoachWire.Read(message) is { } request)
                    (coachInputs ??= []).Add(request);
                if (WorldChatWire.Decode(message) is { } chat) (chatInputs ??= []).Add(chat);
            }
        }

        var replies = new List<byte[]>();
        if ((packet.PredecessorReset.HasValue && initializationAck > previousAck && CanSendInitialization) || InitializationDue(now))
        {
            SendInitialization(replies, now);
        }
        byte[] staffFrames = [];
        if (Confirmed && cityStaff is not null && latestPosition is { } staffPositionSequence &&
            positions[staffPositionSequence % HistorySize] is { } staffPosition)
        {
            cityStaff.Update(EntryRehearsalPosition.ReadPosition(staffPosition.Body), packet.StateAcks);
            if (cityStaff.IsDue(now)) staffFrames = cityStaff.TakeFrames(now);
        }
        if (BaselinesDue(now)) replies.Add(SendBaselines(now, position));
        else if (packet.Messages.Count != 0 || position.HasValue || staffFrames.Length != 0)
        {
            replies.Add(Receipt(now, staffFrames, position));
        }
        return replies;

        bool AckAheadOfServer(ushort value) => initializationAck < initialization.Count
            ? value > initialization.Count
            : IsNewer(value, serverReliable);
    }

    internal async Task<NativeCommandReply> FillCoachLedgerAsync(CancellationToken stopping)
    {
        if (coachTrip is null) return new("Coach travel is unavailable on this world.");
        try
        {
            var count = await coachTrip.FillLedgerAsync(stopping);
            return new(count > 0 ? $"Your account is registered at all {count} coach stops." :
                "The coach ledger could not verify your character.");
        }
        catch (Exception error) when (DiscoveryHost.DatabaseFailure(error))
        {
            return new("The coach ledger is unavailable.");
        }
    }

    internal async Task HandleCoachesAsync(IReadOnlyList<CoachRequest> inputs, CancellationToken stopping)
    {
        foreach (var input in inputs)
        {
            if (!CanQueueChat && input.Action != CoachAction.ConfirmArrival) continue;
            await coachTrip!.HandleAsync(input, CurrentPosition, payload => TryQueueChat(payload), stopping);
            if (input.Action == CoachAction.ConfirmArrival && CurrentPosition is { } latest)
                coachTrip.ObservePosition(latest);
        }
    }

    internal bool TryTakeChatRate(long now)
    {
        if (lastChat is { } last && clock.GetElapsedTime(last, now) < TimeSpan.FromMilliseconds(250)) return false;
        lastChat = now;
        return true;
    }

    internal bool TryQueueChat(params byte[][] messages)
    {
        if (!ChatReady || messages.Length > ChatQueueCapacity - chatQueue.Count) return false;
        foreach (var message in messages) chatQueue.Enqueue(message);
        return true;
    }

    internal void UpdateStaffDisplay(NativeCommandReply reply, NativeCommandSession player) =>
        staffDisplayUpdate = WorldChatWire.DisplayReply(reply, player);

    private bool ChatDue(long now) => ChatReady && (pendingChat is { } pending
        ? clock.GetElapsedTime(pending.SentAt, now) >= RetryInterval
        : staffDisplayUpdate is not null || chatQueue.Count != 0);

    internal byte[]? TakeChatPacket(long now)
    {
        if (!ChatDue(now)) return null;
        var frame = pendingChat?.Frame;
        if (frame is null)
        {
            frame = Reliable(++serverReliable, staffDisplayUpdate ?? chatQueue.Dequeue());
            staffDisplayUpdate = null;
        }
        // Once assigned a sequence, the message must remain available until acknowledged.
        pendingChat = new(frame, now);
        return Receipt(now, frame, null);
    }

    private bool TryReadMessages(IReadOnlyList<Continuation> frames, out List<Continuation> next)
    {
        next = [];
        var expected = reliable;
        foreach (var frame in frames)
        {
            if (frame.Sequence == (ushort)(expected + 1))
            {
                next.Add(frame);
                expected = frame.Sequence;
                continue;
            }
            var previous = messages[frame.Sequence % HistorySize];
            if (previous?.Sequence != frame.Sequence || previous.Kind != frame.Kind ||
                !previous.Body.Span.SequenceEqual(frame.Body.Span)) return false;
        }
        return true;
    }

    private ushort? ReceivePositions(IReadOnlyList<WorldEntryWire.State> states)
    {
        var received = false;
        byte[]? newest = null;
        foreach (var state in states)
        {
            if (state.Body.Length != 41) continue;
            var position = state.Body;
            if (state.Reference != 0)
            {
                var baseSequence = (ushort)(state.Sequence - state.Reference);
                var basis = positions[baseSequence % HistorySize];
                if (basis?.Sequence != baseSequence) continue;
                position = (byte[])position.Clone();
                for (var i = 0; i < position.Length; i++) position[i] ^= basis.Body[i];
            }
            if (position[0] != profile.World) continue;
            var previous = positions[state.Sequence % HistorySize];
            if (previous?.Sequence == state.Sequence)
            {
                received |= previous.Body.AsSpan().SequenceEqual(position);
                continue;
            }
            if (latestPosition.HasValue && !IsNewer(state.Sequence, latestPosition.Value)) continue;

            positions[state.Sequence % HistorySize] = state with { Body = position };
            latestPosition = state.Sequence;
            newest = position;
            received = true;
        }
        if (Confirmed && newest is not null) observePosition?.Invoke(newest);
        return received ? latestPosition : null;
    }

    private bool CanSendInitialization => initializationSends < SendLimit && initializationAck < initialization.Count;

    private bool InitializationDue(long now) => CanSendInitialization &&
        (initializationSends == 0 || clock.GetElapsedTime(initializationSent, now) >= RetryInterval);

    private bool BaselinesDue(long now) => Ready && !Confirmed && stateSends < SendLimit &&
        (stateSends == 0 || clock.GetElapsedTime(stateSent, now) >= RetryInterval);

    private bool HeartbeatDue(long now) => Ready && incoming.HasValue &&
        clock.GetElapsedTime(lastSent, now) >= HeartbeatInterval;

    private void SendInitialization(List<byte[]> replies, long now)
    {
        for (var index = initializationAck; index < initialization.Count; index++)
        {
            replies.Add(WorldEntryWire.Reply(clientEndpoint, instance, entityId, ++outgoing,
                initialization[index], initializationAck == 0));
        }
        initializationSends++;
        initializationSent = lastSent = now;
    }

    private byte[] SendBaselines(long now, ushort? position)
    {
        byte[] frames = (avatarAck, hudAck) switch
        {
            (true, _) => hud,
            (_, true) => avatar,
            _ => [.. avatar, .. hud]
        };
        stateSends++;
        stateSent = now;
        return Receipt(now, frames, position);
    }

    private byte[] Receipt(long now, ReadOnlySpan<byte> frames, ushort? position)
    {
        lastSent = now;
        return WorldEntryWire.Reply(clientEndpoint, instance, entityId, ++outgoing, frames, false, incoming, reliable, position);
    }

    private static bool IsNewer(ushort candidate, ushort previous) => (ushort)(candidate - previous) is > 0 and < 0x8000;

    private static bool IsCommand(Continuation frame, ushort opcode) =>
        frame.Kind == 0xfb && frame.Body.Length == 2 && U16(frame.Body.Span) == opcode;

    private sealed record PendingChat(byte[] Frame, long SentAt);
}
