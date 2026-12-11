using System.Net;
using System.Security.Cryptography;
using Nighthaven.Accounts;
using Nighthaven.World.Configuration;
using Nighthaven.World.Hosting;
using static Nighthaven.World.Discovery.DiscoveryProtocol;

namespace Nighthaven.World.Discovery;

internal sealed class DiscoverySession(
    IPAddress listenAddress,
    byte[] worldList,
    Func<string, ReadOnlyMemory<char>, CancellationToken, Task<ActiveStationIdentity?>> authenticate,
    Func<string, CancellationToken, Task<ActiveStationIdentity?>> lookup,
    Func<ReadOnlyMemory<byte>, int, CancellationToken, Task<byte[]?>> readCharacters,
    TimeProvider clock,
    Func<ReadOnlyMemory<byte>, ReadOnlyMemory<byte>, bool, CancellationToken, Task<CharacterCommandReply>>? characterCommand = null,
    Func<ReadOnlyMemory<byte>, int, CancellationToken, Task<CharacterRoster.Row?>>? findCharacter = null,
    Action<string, string>? reportEntry = null,
    Func<EntryRehearsalSettings>? readEntryRehearsal = null,
    Action<int, byte[]>? observePosition = null,
    WorldPositionStore? positionStore = null,
    Func<IReadOnlyList<StaticWorldNpc>>? readCityStaff = null,
    NativeSlashCommands? nativeCommands = null,
    Func<ReadOnlyMemory<byte>, int, int, CancellationToken, Task<byte[]?>>? deleteCharacter = null,
    int rosterPages = CreationSettings.DefaultRosterPages,
    bool advertisePager = false,
    Func<int, CancellationToken, Task<GuildChatRoster?>>? readGuildChat = null,
    Func<ReadOnlyMemory<byte>, int, CoachTrip>? createCoachTrip = null,
    Func<ReadOnlyMemory<byte>, CharacterRoster.Row, CharacterAppearance, CancellationToken,
        Task<CharacterRoster.Row?>>? saveAppearance = null)
{
    private static readonly byte[] LegacyKey = Convert.FromHexString(
        "ECCABF71F4BF326B5729724DC1D7AAAC538437DA68E43BB4A5E4A4E9D4896D44");
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);
    private const int MaximumContexts = 8;
    private const int MaximumAttempts = 32;
    private readonly Dictionary<ConversationKey, Conversation> lobby = [];
    private readonly Dictionary<ConversationKey, Conversation> selected = [];
    private readonly Dictionary<string, Offer> offers = new(StringComparer.Ordinal);
    private readonly Queue<long> attempts = [];
    private readonly WorldChatRouter chat = new(clock, readGuildChat);

    // The listener serializes the two sockets through this single state machine.
    public async Task<IReadOnlyList<byte[]>> ProcessRepliesAsync(bool isWorld, IPEndPoint peer,
        ReadOnlyMemory<byte> raw, CancellationToken stopping)
    {
        if (!ClientEndpoint.IsLocalPeer(listenAddress, peer.Address) || raw.Length is < 9 or > MaximumDatagramLength)
        {
            return [];
        }
        var now = clock.GetTimestamp();
        Prune(now);
        var key = new ConversationKey(peer, U16(raw.Span), U16(raw.Span[2..]));
        if (isWorld && WorldEntryWire.IsWorldPacket(raw.Span))
        {
            if (!selected.TryGetValue(key, out var current) || current.World is not { } successor) return [];
            var packet = WorldEntryWire.Parse(raw);
            if (!await IsActiveAsync(current, stopping))
            {
                CloseNative(current);
                selected.Remove(key);
                return [];
            }
            var wasConfirmed = successor.Confirmed;
            var wasChatReady = successor.ChatReady;
            var replies = successor.Receive(packet, clock.GetTimestamp(), out var chatInputs, out var coachInputs);
            if (coachInputs is not null)
            {
                try
                {
                    await successor.HandleCoachesAsync(coachInputs, stopping);
                }
                catch (Exception error) when (DiscoveryHost.DatabaseFailure(error))
                {
                    successor.TryQueueChat(WorldChatWire.CommandReply(new("The coach ledger is unavailable.")));
                    reportEntry?.Invoke("unavailable", "coach_ledger_unavailable");
                }
            }
            if (!wasConfirmed && successor.Confirmed) reportEntry?.Invoke("ready", "avatar_hud_acknowledged");
            if (!wasChatReady && successor.ChatReady)
            {
                if (current.EntryNotice is { } notice)
                {
                    successor.TryQueueChat(WorldChatWire.CommandReply(new(notice)));
                    current.EntryNotice = null;
                }
                await chat.AdvertiseGuildAsync(successor, stopping);
            }
            if (successor.Closed) CloseNative(current);
            if (chatInputs is not null) await RouteChatAsync(successor, chatInputs, stopping);
            if (replies.Count != 0 && successor.LogoutPosition is { } position && current.PositionEntry is { } entry)
            {
                try
                {
                    var saved = await positionStore!.SaveAsync(current.Identity.AccountId, entry, position, stopping);
                    current.PositionEntry = null;
                    reportEntry?.Invoke(saved ? "ready" : "ignored", saved ? "logout_position_saved" : "logout_position_superseded");
                }
                catch (Exception error) when (DiscoveryHost.DatabaseFailure(error))
                {
                    reportEntry?.Invoke("unavailable", "logout_position_save_failed");
                }
            }
            return successor.TakeChatPacket(clock.GetTimestamp()) is { } chatReply ? [.. replies, chatReply] : replies;
        }

        var receipt = await ProcessAsync(isWorld, peer, raw, stopping);
        if (receipt is null) return [];
        now = clock.GetTimestamp();
        if (isWorld && selected.TryGetValue(key, out var predecessor) && predecessor.World is { } world && world.IsDue(now))
        {
            return [receipt, .. world.Tick(now)];
        }
        return [receipt];
    }

    private async Task RouteChatAsync(WorldEntrySession sender, IReadOnlyList<WorldChatInput> inputs, CancellationToken stopping)
    {
        var online = selected.Values.Select(conversation => conversation.World)
            .OfType<WorldEntrySession>().Where(player => player.ChatReady).ToArray();
        var displayChecked = false;
        foreach (var input in inputs)
        {
            if (input is { Kind: WorldChatInputKind.Speech, Text: { } text } && !WorldChatRouter.IsTell(text))
            {
                if (nativeCommands is not null && sender.NativePlayer is { } player)
                {
                    nativeCommands.Observe(player, text);
                    if (nativeCommands.Accepts(text))
                    {
                        var previousDisplay = player.DisplayMode;
                        if (sender.CanQueueChat &&
                            await nativeCommands.ExecuteAsync(player, text, sender.CurrentPosition, stopping) is { } answer)
                        {
                            if (answer.FillCoachLedger) answer = await sender.FillCoachLedgerAsync(stopping);
                            if (answer.PublishDisplay || previousDisplay != player.DisplayMode) sender.UpdateStaffDisplay(answer, player);
                            else sender.TryQueueChat(WorldChatWire.CommandReply(answer));
                        }
                        continue;
                    }
                }
                if (text.StartsWith('/')) continue;
            }
            if (!displayChecked && input.Text is not null && sender.NativePlayer is { DisplayMode: not GmDisplayMode.Off } staff)
            {
                await RefreshStaffDisplayAsync(sender, staff, stopping);
                displayChecked = true;
            }
            await chat.RouteAsync(sender, input, online, stopping);
        }
    }

    private async Task RefreshStaffDisplayAsync(WorldEntrySession world, NativeCommandSession player, CancellationToken stopping)
    {
        if (await nativeCommands!.RefreshDisplayAsync(player, stopping))
            world.UpdateStaffDisplay(new("GM identification display is off."), player);
    }

    public async Task<IReadOnlyList<(IPEndPoint Peer, byte[] Reply)>> GetScheduledRepliesAsync(CancellationToken stopping)
    {
        var now = clock.GetTimestamp();
        Prune(now);
        var replies = new List<(IPEndPoint Peer, byte[] Reply)>();
        foreach (var (key, current) in selected.ToArray())
        {
            if (current.World is not { Closed: false } world) continue;
            var staff = world.NativePlayer;
            var checkDisplay = staff is not null && nativeCommands!.IsDisplayCheckDue(staff);
            if (!checkDisplay && !world.IsDue(now)) continue;
            if (!await IsActiveAsync(current, stopping))
            {
                CloseNative(current);
                selected.Remove(key);
                continue;
            }
            if (checkDisplay) await RefreshStaffDisplayAsync(world, staff!, stopping);
            foreach (var reply in world.Tick(now)) replies.Add((key.Peer, reply));
        }
        return replies;
    }

    public async Task<byte[]?> ProcessAsync(bool isWorld, IPEndPoint peer, ReadOnlyMemory<byte> raw, CancellationToken stopping)
    {
        if (!ClientEndpoint.IsLocalPeer(listenAddress, peer.Address)) return null;
        var packet = Parse(raw);
        if (isWorld && packet.Destination != WorldEndpoint) return null;
        var contexts = isWorld ? selected : lobby;
        var now = clock.GetTimestamp();
        Prune(now);
        var key = new ConversationKey(peer, packet.Source, packet.Destination);
        contexts.TryGetValue(key, out var current);
        if (packet.Flags == Reset)
        {
            if (current is { World: null } && packet.Instance == current.Instance) contexts.Remove(key);
            return null;
        }

        if (packet.Flags == Startup)
        {
            var digest = SHA256.HashData(raw.Span);
            if (current is not null && packet.Instance == current.Instance)
            {
                if (!current.StartupDigest.AsSpan().SequenceEqual(digest) || !await IsActiveAsync(current, stopping))
                {
                    return null;
                }
                return current.StartupReply;
            }

            var result = await StartAsync(isWorld, packet, digest, current is not null || contexts.Count < MaximumContexts, now, stopping);
            if (result is null) return null;

            if (current is not null) CloseNative(current);
            contexts[key] = result;
            return result.StartupReply;
        }

        if (current is null || (packet.Instance.HasValue && packet.Instance != current.Instance)) return null;

        var ack = ParseAck(packet);
        if (ack.Instance.HasValue && ack.Instance != current.Instance) return null;
        if (!await IsActiveAsync(current, stopping))
        {
            CloseNative(current);
            contexts.Remove(key);
            var offerKey = OfferKey(current.Identity);
            if (offers.TryGetValue(offerKey, out var offer) && current.Identity.Matches(offer.Identity))
            {
                offers.Remove(offerKey);
            }
            return null;
        }

        if (current.Phase == Phase.Version)
        {
            return AcknowledgeVersion(isWorld, packet, current, ack, now);
        }

        return await ContinueAsync(isWorld, packet, current, ack, raw, stopping);
    }

    private async Task<Conversation?> StartAsync(bool isWorld, Packet packet, byte[] digest, bool room,
        long now, CancellationToken stopping)
    {
        var request = ParseStartup(packet, isWorld ? (ushort)1 : (ushort)0x0904);
        if (!room || attempts.Count >= MaximumAttempts) return null;

        attempts.Enqueue(now);
        var password = DecryptPassword(request.Token);
        ActiveStationIdentity? identity;
        try { identity = await authenticate(request.Username, password, stopping); }
        finally { Array.Clear(password); }
        if (identity is null) return null;

        if (isWorld)
        {
            var offerKey = OfferKey(identity);
            if (!offers.TryGetValue(offerKey, out var offer) || !identity.Matches(offer.Identity)) return null;

            offers.Remove(offerKey);
        }

        var version = new byte[6];
        W32(version.AsSpan(2), request.Version);
        var instance = packet.Instance!.Value;
        var reply = MakeReply(packet, 0x3000, instance, 1, request.Arrival, 2, Reliable(1, version));
        return new Conversation(instance, request.Username, identity, now, digest, reply);
    }

    private byte[]? AcknowledgeVersion(bool isWorld, Packet packet, Conversation current, Acknowledgement ack, long now)
    {
        if (ack.Flush != 1 || ack.Guaranteed != 1 || ack.Messages.Count != 0) return null;
        byte[] message;
        if (isWorld)
        {
            var initialization = new byte[6];
            W16(initialization, 0x07d1);
            W32(initialization.AsSpan(2), uint.MaxValue);
            message = Reliable(2, initialization);
            current.Phase = Phase.Initializing;
        }
        else
        {
            var offerKey = OfferKey(current.Identity);
            if (offers.Count >= MaximumContexts && !offers.ContainsKey(offerKey)) return null;

            message = new byte[worldList.Length + 2];
            message[0] = 0xfc;
            message[1] = (byte)worldList.Length;
            worldList.CopyTo(message.AsSpan(2));
            offers[offerKey] = new Offer(current.Identity, now);
            current.Phase = Phase.Listed;
        }

        current.VersionReply = MakeReply(packet, 0x1000, current.Instance, 2, ack.Arrival, 2, message);
        return current.VersionReply;
    }

    private async Task<byte[]?> ContinueAsync(bool isWorld, Packet packet, Conversation current, Acknowledgement ack,
        ReadOnlyMemory<byte> raw, CancellationToken stopping)
    {
        var digest = SHA256.HashData(raw.Span);
        if (current.LastArrival is { } last)
        {
            var distance = (ushort)(ack.Arrival - last);
            if (distance == 0) return digest.AsSpan().SequenceEqual(current.LastDigest) ? current.LastReply : null;
            if (distance >= 0x8000) return null;
        }
        else if (ack.Flush == 1 && ack.Guaranteed == 1 && ack.Messages.Count == 0)
        {
            return current.VersionReply;
        }

        var phase = current.Phase;
        if (ack.Guaranteed > current.LastReliable) return null;
        if (isWorld && phase == Phase.Initializing && ack.Guaranteed == 2) phase = Phase.Authorized;

        // Validate the whole acknowledgement before committing any sequence state.
        var nextClientSequence = current.ClientSequence;
        var newMessages = new Dictionary<ushort, byte[]>();
        ReadOnlyMemory<byte>? command = null;
        // The distinct master profile starts application actions at one. The
        // implicit v4 route otherwise continues the login's reliable sequence.
        if (isWorld && phase == Phase.Authorized && current.LastReliable >= 3 && current.ClientMessages.Count == 0 &&
            ack.Messages.Count != 0 && ack.Messages[0].Sequence is 1 or 2 &&
            ack.Messages.Any(message => message.Kind == 0xfb && message.Body.Length >= 2 &&
                SupportsCharacterAction(U16(message.Body.Span))))
        {
            nextClientSequence = (ushort)(ack.Messages[0].Sequence - 1);
        }
        foreach (var message in ack.Messages)
        {
            var opcode = message.Kind == 0xfb && message.Body.Length >= 2 ? U16(message.Body.Span) : 0;
            var isAction = isWorld && phase == Phase.Authorized && SupportsCharacterAction(opcode);
            if (!isAction && (message.Kind != 0xf9 || message.Body.Length != 1)) return null;
            if (message.Sequence <= nextClientSequence)
            {
                if ((current.ClientMessages.TryGetValue(message.Sequence, out var previous) ||
                     newMessages.TryGetValue(message.Sequence, out previous)) && !previous.AsSpan().SequenceEqual(message.Body.Span))
                {
                    return null;
                }
                continue;
            }
            if (message.Sequence != nextClientSequence + 1 || message.Sequence > 1026) return null;
            if (isAction)
            {
                if (command is not null || current.World is not null || current.LastReliable < 3 ||
                    (current.Pending is not null && ack.Guaranteed != current.LastReliable)) return null;
                command = message.Body;
            }
            nextClientSequence = message.Sequence;
            newMessages.Add(message.Sequence, message.Body.ToArray());
        }

        var pending = current.Pending;
        if (ack.Guaranteed >= current.LastReliable) pending = null;
        if (isWorld && phase == Phase.Authorized && current.LastReliable == 2)
        {
            var characterList = await readCharacters(current.Identity.AccountId, 0, stopping);
            if (characterList is null) return null;

            pending = Reliable(3, RosterForWire(characterList, 0));
            current.SetRoster(characterList);
            current.LastReliable = 3;
        }
        if (command is { } operation)
        {
            if (U16(operation.Span) == 0x002a)
            {
                if (operation.Length != 22) return null;
                var id = U32(operation.Span[2..]);
                if (id is 0 or > int.MaxValue || current.Roster is not { } listed ||
                    !listed.TryGetValue((int)id, out var listedAppearance)) return null;
                var row = await findCharacter!(current.Identity.AccountId, (int)id, stopping);
                if (row is null || row.Id != id) return null;
                if (saveAppearance is not null)
                {
                    row = await ResolveAppearanceAsync(current, row, listedAppearance,
                        CharacterAppearance.ReadSelection(operation.Span), stopping);
                    if (row is null || row.Id != id) return null;
                }
                var rehearsal = readEntryRehearsal?.Invoke() ?? default;
                if (!rehearsal.AppliesTo(row.Id)) rehearsal = default;
                Action<byte[]>? capture = rehearsal.CapturePosition && observePosition is not null
                    ? position => observePosition(row.Id, position)
                    : null;
                var entry = positionStore is not null && !rehearsal.ForceSpawn
                    ? await positionStore.OpenAsync(current.Identity.AccountId, row.Id, stopping) : null;
                current.PositionEntry = entry;
                var spawn = entry?.Position ?? rehearsal.Spawn;
                var nativePlayer = nativeCommands is null ? null :
                    new NativeCommandSession(current.Identity.AccountId.ToArray(), row.Id, row.Name);
                Func<IReadOnlyList<StaticWorldNpc>>? activeCatalog = nativeCommands is { GmEnabled: true }
                    ? () => nativeCommands.CityStaff.Active : null;
                current.World = new WorldEntrySession(clock, packet.Source, current.Instance, row, spawn, capture,
                    activeCatalog is null ? readCityStaff?.Invoke() : null, nativePlayer, activeCatalog,
                    createCoachTrip?.Invoke(current.Identity.AccountId, row.Id));
                reportEntry?.Invoke("starting", "character_selected");
                if (entry?.Position is not null) reportEntry?.Invoke("starting", "saved_position_loaded");
                else if (rehearsal.Spawn is not null) reportEntry?.Invoke("starting", "spawn_candidate_applied");
            }
            else
            {
                byte[] reply;
                switch (U16(operation.Span))
                {
                    case CharacterRoster.PageRequestOpcode:
                        if (operation.Length != 3 || operation.Span[2] >= rosterPages) return null;
                        var page = operation.Span[2];
                        var rosterPage = await readCharacters(current.Identity.AccountId, page, stopping);
                        if (rosterPage is null) return null;
                        reply = rosterPage;
                        current.SetRoster(reply);
                        current.RosterPage = page;
                        break;
                    case CharacterRoster.PageLimitOpcode:
                        if (operation.Length != 2) return null;
                        reply = [(byte)(CharacterRoster.PageLimitOpcode & 0xff),
                            (byte)(CharacterRoster.PageLimitOpcode >> 8), (byte)rosterPages];
                        break;
                    case 0x002d:
                        reply = await DeleteFromRosterAsync(current, operation, stopping);
                        current.SetRoster(reply);
                        break;
                    default:
                        var result = await characterCommand!(current.Identity.AccountId, operation, current.RosterPage.HasValue, stopping);
                        reply = result.Payload;
                        if (reply.Length >= 3 && U16(reply) == 0x002c)
                        {
                            current.SetRoster(reply);
                            current.RosterPage = result.Page;
                        }
                        break;
                }
                pending = Reliable(++current.LastReliable, reply.Length >= 3 && U16(reply) == 0x002c
                    ? RosterForWire(reply, current.RosterPage ?? 0) : reply);
            }
        }

        foreach (var (sequence, body) in newMessages) current.ClientMessages.Add(sequence, body);
        current.ClientSequence = nextClientSequence;
        current.Phase = phase;
        current.Pending = pending;
        current.LastArrival = ack.Arrival;
        current.LastDigest = digest;
        if (isWorld && phase == Phase.Authorized) current.LastRosterActivity = clock.GetTimestamp();
        var response = ack.Messages.Count > 0 || (ack.HasStateList && ack.Flush.HasValue && ack.Guaranteed.HasValue) ||
            (pending is not null && ack.Guaranteed.HasValue);
        current.LastReply = response
            ? MakeReply(packet, 0x1000, current.Instance, ++current.ServerSequence, ack.Arrival, current.ClientSequence, pending)
            : null;
        return current.LastReply;
    }

    private async Task<CharacterRoster.Row?> ResolveAppearanceAsync(Conversation current, CharacterRoster.Row row,
        CharacterAppearance listed, CharacterAppearance? requested, CancellationToken stopping)
    {
        current.EntryNotice = null;
        if (requested is not { } desired)
        {
            current.EntryNotice = "Those appearance choices are invalid. Using your saved appearance.";
            reportEntry?.Invoke("ignored", "character_appearance_invalid");
            return row;
        }
        // Frontiers echoes the roster's look on ordinary Play. Keep any newer saved appearance.
        if (desired == listed) return row;

        var account = current.Identity.AccountId;
        try
        {
            if (await saveAppearance!(account, row, desired, stopping) is { } updated)
            {
                if (!ReferenceEquals(updated, row)) reportEntry?.Invoke("ready", "character_appearance_saved");
                return updated;
            }
            reportEntry?.Invoke("ignored", "character_appearance_conflict");
        }
        catch (Exception error) when (DiscoveryHost.DatabaseFailure(error))
        {
            reportEntry?.Invoke("unavailable", "character_appearance_save_failed");
        }

        // Recheck ownership and the committed look before entering after a failed or uncertain write.
        var saved = await findCharacter!(account, row.Id, stopping);
        if (saved?.Creation is { } currentCreation &&
            CharacterAppearance.FromFields(CharacterRoster.Decode(currentCreation).Fields) != desired)
            current.EntryNotice = "The appearance change could not be saved. Using your saved appearance.";
        return saved;
    }

    private byte[] RosterForWire(byte[] roster, int page) =>
        advertisePager ? CharacterRoster.WithPageFooter(roster, rosterPages, page) : roster;

    private bool SupportsCharacterAction(int opcode) => opcode switch
    {
        0x002a => findCharacter is not null,
        0x002d => deleteCharacter is not null,
        CharacterRoster.PageRequestOpcode or CharacterRoster.PageLimitOpcode => true,
        0x0012 or 0x002b => characterCommand is not null,
        _ => false
    };

    private async Task<byte[]> DeleteFromRosterAsync(Conversation current, ReadOnlyMemory<byte> operation,
        CancellationToken stopping)
    {
        var previous = current.RosterReply!;
        if (CharacterRoster.ReadDeleteId(operation.Span) is not { } id || current.Roster?.ContainsKey(id) != true ||
            selected.Values.Any(conversation => conversation.World is { Closed: false } world && world.CharacterId == id))
        {
            return previous;
        }

        var accountId = current.Identity.AccountId;
        var page = current.RosterPage ?? 0;
        try
        {
            if (await deleteCharacter!(accountId, id, page, stopping) is { } roster) return roster;
        }
        catch (Exception error) when (DiscoveryHost.DatabaseFailure(error) || error is FormatException)
        {
            // Re-read in case the connection dropped during commit. If it is still down,
            // restore the last list to undo the client's optimistic local removal.
        }
        try { return await readCharacters(accountId, page, stopping) ?? previous; }
        catch (Exception error) when (DiscoveryHost.DatabaseFailure(error) || error is FormatException) { return previous; }
    }

    private async Task<bool> IsActiveAsync(Conversation current, CancellationToken stopping)
    {
        try { return current.Identity.Matches(await lookup(current.Username, stopping)); }
        catch (Exception error) when (DiscoveryHost.DatabaseFailure(error))
        {
            CloseNative(current);
            throw;
        }
    }

    private void CloseNative(Conversation current)
    {
        if (current.World?.NativePlayer is { } player) nativeCommands?.Close(player);
    }

    private static string OfferKey(ActiveStationIdentity identity) => Convert.ToHexString(identity.AccountId.Span);

    private static char[] DecryptPassword(byte[] encrypted)
    {
        using var aes = Aes.Create();
        aes.Key = LegacyKey;
        var clear = aes.DecryptEcb(encrypted, PaddingMode.None);
        try
        {
            var end = Array.IndexOf(clear, (byte)0);
            if (end < 0) end = clear.Length;
            if (end == 0 || clear.AsSpan(0, end).ContainsAnyExceptInRange((byte)1, (byte)127)) throw new FormatException();
            var result = new char[end];
            for (var i = 0; i < end; i++) result[i] = (char)clear[i];
            return result;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(clear);
        }
    }

    private void Prune(long now)
    {
        foreach (var key in lobby.Where(entry => Expired(entry.Value.Created, now)).Select(entry => entry.Key).ToArray()) lobby.Remove(key);
        foreach (var key in selected.Where(entry => entry.Value.World is { } world
            ? world.Expired(now, Lifetime) : Expired(entry.Value.LastRosterActivity ?? entry.Value.Created, now))
            .Select(entry => entry.Key).ToArray())
        {
            var current = selected[key];
            if (current.World is null && current.LastRosterActivity.HasValue)
                reportEntry?.Invoke("ignored", "roster_idle_expired");
            CloseNative(current);
            selected.Remove(key);
        }
        foreach (var key in offers.Where(entry => Expired(entry.Value.Created, now)).Select(entry => entry.Key).ToArray()) offers.Remove(key);
        while (attempts.TryPeek(out var first) && Expired(first, now)) attempts.Dequeue();
    }

    private bool Expired(long start, long now) => clock.GetElapsedTime(start, now) >= Lifetime;

    private enum Phase { Version, Listed, Initializing, Authorized }
    private sealed record ConversationKey(IPEndPoint Peer, ushort Source, ushort Destination);
    private sealed record Offer(ActiveStationIdentity Identity, long Created);

    private sealed record Conversation(uint Instance, string Username, ActiveStationIdentity Identity,
        long Created, byte[] StartupDigest, byte[] StartupReply)
    {
        public Phase Phase { get; set; }
        public byte[]? VersionReply { get; set; }
        public ushort ServerSequence { get; set; } = 2;
        public ushort ClientSequence { get; set; } = 2;
        public ushort LastReliable { get; set; } = 2;
        public ushort? LastArrival { get; set; }
        public byte[]? LastDigest { get; set; }
        public byte[]? LastReply { get; set; }
        public byte[]? Pending { get; set; }
        public long? LastRosterActivity { get; set; }
        public Dictionary<int, CharacterAppearance>? Roster { get; private set; }
        public byte[]? RosterReply { get; private set; }
        public int? RosterPage { get; set; }
        public void SetRoster(byte[] reply)
        {
            Roster = CharacterRoster.ReadAppearances(reply);
            RosterReply = reply;
        }
        public WorldEntrySession? World { get; set; }
        public string? EntryNotice { get; set; }
        public WorldPositionStore.Entry? PositionEntry { get; set; }
        public Dictionary<ushort, byte[]> ClientMessages { get; } = [];
    }
}
