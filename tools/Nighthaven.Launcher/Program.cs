using System.Text.Json;

namespace Nighthaven.Launcher;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        try
        {
            using var form = new LauncherForm(LauncherSettings.Load());
            Application.Run(form);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {
            MessageBox.Show(error.Message, "Nighthaven Launcher", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}

internal sealed record LauncherWorld(string WorldId, string DisplayName, string? StartScript, string? Inventory)
{
    public static LauncherWorld GreaseMonkey { get; } =
        new("grease_monkey", "Grease-Monkey", "Start-GreaseMonkey.ps1", "nos-inventory.yaml");
}

internal sealed record LauncherSettings(string Repository, string RuntimeDirectory, string PowerShell, string Dotnet,
    int DashboardPort, LauncherWorld[]? Worlds = null)
{
    public IReadOnlyList<LauncherWorld> AvailableWorlds => Worlds ?? [LauncherWorld.GreaseMonkey];
    public string RuntimeFile(string name) => Path.Combine(RuntimeDirectory, name);
    public string Tool(string project, string framework, string name) =>
        Path.Combine(Repository, "tools", project, "bin", "Release", framework, name);

    public static LauncherSettings Load()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "launcher.json");
        using var file = File.OpenRead(path);
        if (file.Length > 16384) throw new InvalidDataException("Launcher configuration exceeds 16 KiB.");
        var settings = JsonSerializer.Deserialize<LauncherSettings>(file, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
        });
        if (settings is not { DashboardPort: >= 1 and <= 65535 } ||
            !Directory.Exists(settings.Repository) || !Directory.Exists(settings.RuntimeDirectory) ||
            !File.Exists(settings.PowerShell) || !File.Exists(settings.Dotnet))
        {
            throw new InvalidDataException("Check the repository, runtime folder, PowerShell, .NET and dashboard port in launcher.json.");
        }
        var worlds = settings.AvailableWorlds;
        if (worlds.Count is < 1 or > 16 || worlds.Any(world => world is null ||
                world.WorldId is not { Length: >= 1 and <= 64 } id ||
                !id.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '_') ||
                string.IsNullOrWhiteSpace(world.DisplayName) || world.DisplayName.Any(char.IsControl) ||
                !IsRuntimeFile(world.StartScript, ".ps1") || !IsRuntimeFile(world.Inventory, ".yaml") ||
                (world.StartScript is not null && world.Inventory is null)) ||
            worlds.Select(world => world.WorldId).Distinct(StringComparer.Ordinal).Count() != worlds.Count)
        {
            throw new InvalidDataException("Configure unique worlds with display names and local launcher filenames.");
        }
        return settings;
    }

    private static bool IsRuntimeFile(string? name, string extension) => name is null ||
        name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 &&
        Path.GetExtension(name).Equals(extension, StringComparison.OrdinalIgnoreCase);
}
