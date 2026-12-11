namespace Nighthaven.World.Discovery;

internal sealed class WorldChatRouter(TimeProvider clock, Func<int, CancellationToken, Task<GuildChatRoster?>>? readGuild)
{
    private const float SayRange = 200;
    private static readonly (byte, byte, byte) TellColor = (255, 132, 218);

    internal async Task AdvertiseGuildAsync(WorldEntrySession player, CancellationToken stopping)
    {
        if (readGuild is not null) AdvertiseGuild(player, await readGuild(player.CharacterId, stopping));
    }

    internal static bool IsTell(string text)
    {
        var boundary = text.IndexOf(' ');
        var command = boundary < 0 ? text.AsSpan() : text.AsSpan(0, boundary);
        return command.Equals("/t", StringComparison.OrdinalIgnoreCase) ||
            command.Equals("/tell", StringComparison.OrdinalIgnoreCase);
    }

    internal async Task RouteAsync(WorldEntrySession sender, WorldChatInput input, IReadOnlyList<WorldEntrySession> online,
        CancellationToken stopping)
    {
        switch (input.Kind)
        {
            case WorldChatInputKind.Mode:
                sender.ChatMode = input.Value;
                return;
            case WorldChatInputKind.ShoutPreference:
                sender.HearsShouts = input.Value == 1;
                return;
            case WorldChatInputKind.GuildPreference:
                sender.HearsGuild = input.Value == 1;
                if (sender.AdvertisedGuild.HasValue)
                    sender.TryQueueChat(WorldChatWire.GuildStatus(sender.HearsGuild ? (byte)13 : (byte)14));
                return;
        }
        if (input.Text is not { } text || !sender.CanQueueChat || !sender.TryTakeChatRate(clock.GetTimestamp())) return;
        if (input.Kind == WorldChatInputKind.Speech && IsTell(text))
        {
            SendTell(sender, text, online);
            return;
        }

        // Dedicated packets carry the channel even when the client restores a temporary mode in the same datagram.
        if (input.Kind == WorldChatInputKind.Guild || input.Kind == WorldChatInputKind.Speech && sender.ChatMode == 4)
        {
            await SendGuildAsync(sender, text, online, stopping);
        }
        else if (input.Kind == WorldChatInputKind.Shout || input.Kind == WorldChatInputKind.Speech && sender.ChatMode == 3)
        {
            SendShout(sender, online, text);
        }
        else if (sender.ChatMode == 2)
        {
            Notify(sender, "Group chat is unavailable.");
        }
        else
        {
            SendSay(sender, online, text);
        }
    }

    private static void SendShout(WorldEntrySession sender, IReadOnlyList<WorldEntrySession> online, string text)
    {
        var message = WorldChatWire.ColoredText($"{sender.ChatDisplayName} shouts: {text}", (63, 255, 63));
        foreach (var player in online)
        {
            if (player == sender || player.HearsShouts) player.TryQueueChat(message);
        }
    }

    private static void SendSay(WorldEntrySession sender, IReadOnlyList<WorldEntrySession> online, string text)
    {
        var message = WorldChatWire.ColoredText($"{sender.ChatDisplayName} says: {text}", (255, 255, 255));
        var origin = sender.ChatPosition;
        foreach (var player in online)
        {
            if (player == sender)
            {
                player.TryQueueChat(message);
                continue;
            }
            var position = player.ChatPosition;
            var dx = position.X - origin.X;
            var dz = position.Z - origin.Z;
            if (origin.World == position.World && dx * dx + dz * dz <= SayRange * SayRange)
                player.TryQueueChat(message);
        }
    }

    private static void SendTell(WorldEntrySession sender, string command, IReadOnlyList<WorldEntrySession> online)
    {
        var words = command.Split(' ', 3, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (words.Length != 3 || words[1].Length is < 3 or > 23 || !words[1].All(char.IsAsciiLetter))
        {
            Notify(sender, "Usage: /tell <character> <message>");
            return;
        }

        var matches = online.Where(player => player.CharacterName.Equals(words[1], StringComparison.OrdinalIgnoreCase))
            .DistinctBy(player => player.CharacterId).Take(2).ToArray();
        if (matches.Length != 1 || matches[0].CharacterId == sender.CharacterId)
        {
            Notify(sender, "That character is unavailable for tells.");
            return;
        }

        var recipient = matches[0];
        if (recipient.TryQueueChat(WorldChatWire.TellReplyName(sender.CharacterName),
            WorldChatWire.ColoredText($"{sender.ChatDisplayName} tells you: {words[2]}", TellColor)))
        {
            sender.TryQueueChat(WorldChatWire.ColoredText($"You tell {recipient.CharacterName}: {words[2]}", TellColor));
        }
        else Notify(sender, "That character is unavailable for tells.");
    }

    private async Task SendGuildAsync(WorldEntrySession sender, string text, IReadOnlyList<WorldEntrySession> online,
        CancellationToken stopping)
    {
        var roster = readGuild is null ? null : await readGuild(sender.CharacterId, stopping);
        AdvertiseGuild(sender, roster);
        if (roster is null || !roster.Members.Contains(sender.CharacterId))
        {
            Notify(sender, "Guild chat is unavailable for this character.");
            return;
        }

        var line = WorldChatWire.GuildLine(sender.EntityId, $"[Guild] {sender.ChatDisplayName}: {text}");
        foreach (var player in online)
        {
            if (!roster.Members.Contains(player.CharacterId)) continue;
            AdvertiseGuild(player, roster);
            if (player == sender || player.HearsGuild) player.TryQueueChat(line);
        }
    }

    private static void AdvertiseGuild(WorldEntrySession player, GuildChatRoster? roster)
    {
        (ulong, string, string)? identity = roster is null ? null : (roster.Id, roster.Name, roster.MessageOfTheDay);
        if (player.AdvertisedGuild == identity) return;
        var info = roster is null ? WorldChatWire.GuildStatus(2) : WorldChatWire.GuildInfo(roster.Name, roster.MessageOfTheDay);
        if (player.TryQueueChat(info)) player.AdvertisedGuild = identity;
    }

    private static void Notify(WorldEntrySession sender, string text) =>
        sender.TryQueueChat(WorldChatWire.ColoredText(text, (255, 210, 128)));
}
