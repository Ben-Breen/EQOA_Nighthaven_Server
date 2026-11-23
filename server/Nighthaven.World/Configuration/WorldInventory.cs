using System.Net;
using System.Text;

namespace Nighthaven.World.Configuration;

internal static class WorldInventory
{
    public static int Validate(string directory, string? environmentLogLevel) =>
        Load(directory, environmentLogLevel).Count;

    public static IReadOnlyList<WorldConfiguration> Load(string directory, string? environmentLogLevel)
    {
        string[] paths;
        try
        {
            paths = Directory.GetFiles(directory, "*.yaml");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw new ConfigLocation(directory).Error("World directory could not be read.");
        }

        if (paths.Length == 0)
        {
            throw new ConfigLocation(directory).Error("World directory contains no .yaml documents.");
        }

        Array.Sort(paths, StringComparer.Ordinal);
        var worlds = new List<WorldConfiguration>();
        foreach (var path in paths)
        {
            var world = WorldConfigurationLoader.Load(path, environmentLogLevel);
            foreach (var existing in worlds)
            {
                CheckIsolation(world, existing, new ConfigLocation(path));
            }

            worlds.Add(world);
        }

        return worlds.AsReadOnly();
    }

    private static void CheckIsolation(WorldConfiguration world, WorldConfiguration other, ConfigLocation location)
    {
        if (world.WorldId == other.WorldId)
        {
            throw location.Child("world_id").Error("World ID is already used by another world.");
        }

        if (EqualIgnoringCase(NormalizeName(world.AdvertisedName), NormalizeName(other.AdvertisedName)))
        {
            throw location.Child("advertised_name").Error("Advertised name is already used by another world.");
        }

        if (world.Listener.Port == other.Listener.Port &&
            AddressesOverlap(world.Listener.Address, other.Listener.Address))
        {
            throw location.Child("listener").Error("Listener overlaps with another world's listener.");
        }

        var database = world.Database;
        var otherDatabase = other.Database;
        if (database.Host == otherDatabase.Host && database.Port == otherDatabase.Port)
        {
            if (database.Name == otherDatabase.Name)
            {
                throw location.Child("database").Error("Database target is already used by another world.");
            }

            if (EqualIgnoringCase(database.User, otherDatabase.User))
            {
                throw location.Child("database").Error("Database runtime user is already used by another world on this server.");
            }
        }

        if (database.PasswordEnv == otherDatabase.PasswordEnv)
        {
            throw location.Child("database").Child("password_env").Error("Password reference is already used by another world.");
        }

        var pathComparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (string.Equals(world.Logging.Directory, other.Logging.Directory, pathComparison))
        {
            throw location.Child("logging").Child("directory").Error("Log directory is already used by another world.");
        }
    }

    private static string NormalizeName(string name) => name.Normalize(NormalizationForm.FormKC).Trim();

    private static bool EqualIgnoringCase(string left, string right) =>
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    // Treat IPv6 wildcard bindings as potentially dual-stack until a runtime bind policy exists.
    private static bool AddressesOverlap(IPAddress first, IPAddress second) =>
        first.Equals(second) || first.Equals(IPAddress.IPv6Any) || second.Equals(IPAddress.IPv6Any) ||
        (first.AddressFamily == second.AddressFamily &&
            (first.Equals(IPAddress.Any) || second.Equals(IPAddress.Any)));
}
