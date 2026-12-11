namespace Nighthaven.World.Discovery;

internal sealed class CoachTrip(CoachTravelSettings route, ICoachLedger ledger,
    ReadOnlyMemory<byte> owner, int characterId)
{
    private const int PageSize = 3;
    private enum Choice { Close, Sign, Travel, Next }
    private sealed record Option(string Text, Choice Choice, CoachStop? Destination = null);
    private sealed record Menu(CoachStop Origin, IReadOnlyList<Option> Options, int Page);
    private Menu? offered;
    private WorldEntryProfile.Spawn? pendingLanding;
    private bool arrivalAcknowledged;

    internal bool CanSavePosition => pendingLanding is null;

    internal void ObservePosition(WorldEntryProfile.Spawn position)
    {
        if (arrivalAcknowledged && pendingLanding is { } landing && Near(landing, position))
            pendingLanding = null;
    }

    internal async Task HandleAsync(CoachRequest request, WorldEntryProfile.Spawn? position,
        Func<byte[], bool> queue, CancellationToken stopping)
    {
        if (request.Action == CoachAction.ConfirmArrival)
        {
            if (pendingLanding is not null) arrivalAcknowledged = true;
            return;
        }

        if (request.Action == CoachAction.Talk)
        {
            offered = null;
            if (pendingLanding is not null || route.Find(request.Actor) is not { } stop ||
                position is null || !Near(stop.Coach.Position, position)) return;

            var signed = await ledger.ReadAsync(owner, characterId, stopping);
            Offer(stop, signed, 0, queue);
            return;
        }

        if (offered is not { } answer) return;
        offered = null;
        if (request.Option >= answer.Options.Count || position is null ||
            !Near(answer.Origin.Coach.Position, position)) return;
        var option = answer.Options[request.Option];
        if (option.Choice == Choice.Next)
        {
            Offer(answer.Origin, await ledger.ReadAsync(owner, characterId, stopping), answer.Page + 1, queue);
            return;
        }
        if (option.Choice == Choice.Sign)
        {
            if (await ledger.SignAsync(owner, characterId, answer.Origin.Id, stopping))
            {
                queue(WorldChatWire.CommandReply(new($"{answer.Origin.Name} registered.")));
            }
            else
            {
                queue(WorldChatWire.CommandReply(new("The coach ledger could not save.")));
            }
            return;
        }
        if (option is not { Choice: Choice.Travel, Destination: { } target }) return;
        if (queue(CoachWire.Relocation(target.Landing)))
        {
            pendingLanding = target.Landing;
            arrivalAcknowledged = false;
        }
    }

    internal async Task<int> FillLedgerAsync(CancellationToken stopping) =>
        await ledger.SignAllAsync(owner, characterId, route.Stops.Select(stop => stop.Id).ToArray(), stopping)
            ? route.Stops.Count : 0;

    private void Offer(CoachStop origin, HashSet<string> signed, int page, Func<byte[], bool> queue)
    {
        if (!signed.Contains(origin.Id))
        {
            Publish("Sign the ledger to register this stop.", [new("Sign the ledger", Choice.Sign)]);
            return;
        }
        var destinations = route.Stops.Where(stop => stop.Id != origin.Id && signed.Contains(stop.Id)).ToArray();
        if (destinations.Length == 0)
        {
            Publish("Sign at another stop before riding there.", [new("Close", Choice.Close)]);
            return;
        }

        var pages = (destinations.Length + PageSize - 1) / PageSize;
        page %= pages;
        var options = destinations.Skip(page * PageSize).Take(PageSize)
            .Select(destination => new Option(destination.Name, Choice.Travel, destination)).ToList();
        if (pages > 1) options.Add(new("More destinations", Choice.Next));
        Publish("Where would you like to go?", options);

        void Publish(string prompt, IReadOnlyList<Option> choices)
        {
            if (queue(CoachWire.Menu(prompt, choices.Select(choice => choice.Text).ToArray())))
                offered = new(origin, choices, page);
        }
    }

    internal static bool Near(WorldEntryProfile.Spawn first, WorldEntryProfile.Spawn second) =>
        first.World == second.World && MathF.Abs(first.X - second.X) <= 12 &&
        MathF.Abs(first.Z - second.Z) <= 12 && MathF.Abs(first.Y - second.Y) <= 8;
}
