using System.Text.Json;
using Nighthaven.World.Hosting;

namespace Nighthaven.World.Discovery;

internal static class EntryRehearsalPosition
{
    private const int PositionSize = 41;
    private const double QuantizationScale = 16_777_216;
    private static readonly TimeSpan SampleInterval = TimeSpan.FromSeconds(1);

    internal static Action<int, byte[]> Create(string loggingDirectory, TimeProvider clock)
    {
        var path = Path.Combine(loggingDirectory, "entry-position.json");
        long? lastSample = null;
        return (characterId, state) =>
        {
            if (state.Length != PositionSize) return;
            var now = clock.GetTimestamp();
            if (lastSample is { } last && clock.GetElapsedTime(last, now) < SampleInterval) return;
            lastSample = now;

            // Replace the previous sample atomically. This diagnostic has no
            // account data, feeds no gameplay state, and keeps no movement history.
            var temporary = $"{path}.{Guid.NewGuid():N}.tmp";
            try
            {
                using (var output = OperatorPrivateFile.Create(new FileInfo(temporary)))
                {
                    JsonSerializer.Serialize(output, new
                    {
                        timestamp_utc = clock.GetUtcNow(),
                        character_id = characterId,
                        world = state[0],
                        x = PositionX(state),
                        y = PositionY(state),
                        z = PositionZ(state),
                        heading = Heading(state)
                    });
                }
                File.Move(temporary, path, overwrite: true);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // A stale sample or unavailable directory cannot interrupt world packets.
            }
            finally
            {
                try { File.Delete(temporary); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            }
        };
    }

    internal static WorldEntryProfile.Spawn ReadPosition(byte[] state) =>
        new(state[0], (float)PositionX(state), (float)PositionY(state), (float)PositionZ(state), (float)Heading(state));

    private static double PositionX(byte[] state) =>
        DecodeAxis(state.AsSpan(1, 3), EntryRehearsalSettings.HorizontalMinimum, EntryRehearsalSettings.HorizontalMaximum);

    private static double PositionY(byte[] state) =>
        DecodeAxis(state.AsSpan(4, 3), EntryRehearsalSettings.VerticalMinimum, EntryRehearsalSettings.VerticalMaximum);

    private static double PositionZ(byte[] state) =>
        DecodeAxis(state.AsSpan(7, 3), EntryRehearsalSettings.HorizontalMinimum, EntryRehearsalSettings.HorizontalMaximum);

    private static double Heading(byte[] state) => state[22] * (Math.Tau / 256) - Math.PI;

    private static double DecodeAxis(ReadOnlySpan<byte> encoded, float minimum, float maximum)
    {
        // Client channel 0x40 sends unsigned 24-bit positions in network order.
        var count = (encoded[0] << 16) | (encoded[1] << 8) | encoded[2];
        return minimum + count * ((maximum - minimum) / QuantizationScale);
    }
}
