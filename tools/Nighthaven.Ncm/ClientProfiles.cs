using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;

namespace Nighthaven.Ncm;

internal sealed record ClientProfile(
    Guid Id, string Name, string Executable, string WorkingDirectory, string[] Arguments,
    string WorldId, int? WorldHealthPort, int? UpdaterPort, string UpdaterPath, string? UpdaterAddress = null)
{
    public void Validate()
    {
        if (Id == Guid.Empty || !IsText(Name, 64) || string.IsNullOrWhiteSpace(Name))
        {
            throw new InvalidDataException("Enter a profile name of up to 64 characters.");
        }
        if ((Executable.Length != 0 && (!IsText(Executable, 1024) || !Path.IsPathFullyQualified(Executable) ||
                !string.Equals(Path.GetExtension(Executable), ".exe", StringComparison.OrdinalIgnoreCase))) ||
            (WorkingDirectory.Length != 0 && (!IsText(WorkingDirectory, 1024) || !Path.IsPathFullyQualified(WorkingDirectory))))
        {
            throw new InvalidDataException("Use an absolute path for the .exe file and working directory.");
        }
        if (Arguments.Length > 64 || Arguments.Any(argument => !IsText(argument, 1024)))
        {
            throw new InvalidDataException("Enter up to 64 launch arguments, one argument per line.");
        }
        if (WorldId.Length > 64 || WorldId.Any(character => !char.IsAsciiLetterLower(character) &&
                !char.IsAsciiDigit(character) && character is not '_' and not '-') ||
            WorldHealthPort is < 1 or > 65535 || (WorldHealthPort.HasValue && WorldId.Length == 0))
        {
            throw new InvalidDataException("Set a valid world ID when you configure a world health port.");
        }
        if (UpdaterPort is < 1 or > 65535 || (UpdaterPort.HasValue && !IsUpdaterPath(UpdaterPath)))
        {
            throw new InvalidDataException("Enter the exact updater route, for example /patch/news.txt, and a valid port.");
        }
        if (UpdaterAddress is not null && (!IPAddress.TryParse(UpdaterAddress, out var address) ||
            address.ToString() != UpdaterAddress || !IsLocalAddressType(address)))
        {
            throw new InvalidDataException("Enter 127.0.0.1 or a private IPv4 address assigned to this PC for the updater.");
        }
    }

    public ProcessStartInfo PrepareLaunch()
    {
        Validate();
        if (!File.Exists(Executable))
        {
            throw new InvalidDataException("Select an existing client executable.");
        }
        var directory = WorkingDirectory.Length == 0 ? Path.GetDirectoryName(Executable)! : WorkingDirectory;
        if (!Directory.Exists(directory))
        {
            throw new InvalidDataException("Select an existing working directory.");
        }

        var start = new ProcessStartInfo(Executable) { UseShellExecute = false, WorkingDirectory = directory };
        foreach (var argument in Arguments)
        {
            start.ArgumentList.Add(argument);
        }
        // Client applications do not need credentials from an operator terminal.
        foreach (var key in start.Environment.Keys.Where(key =>
            key.StartsWith("NIGHTHAVEN_", StringComparison.OrdinalIgnoreCase) ||
            key.StartsWith("GREASE_MONKEY_", StringComparison.OrdinalIgnoreCase)).ToArray())
        {
            start.Environment.Remove(key);
        }
        return start;
    }

    private static bool IsText(string? value, int maximum) =>
        value is not null && value.Length <= maximum && !value.Any(char.IsControl);

    private static bool IsLocalAddressType(IPAddress address)
    {
        if (address.AddressFamily != AddressFamily.InterNetwork) return false;
        var bytes = address.GetAddressBytes();
        return address.Equals(IPAddress.Loopback) || bytes[0] == 10 ||
            (bytes[0] == 172 && bytes[1] is >= 16 and <= 31) || (bytes[0] == 192 && bytes[1] == 168);
    }

    private static bool IsUpdaterPath(string path) => path is { Length: > 1 and <= 512 } && path[0] == '/' &&
        path[1..].Split('/').All(segment => segment.Length > 0 && segment is not "." and not ".." &&
            segment.All(character => char.IsAsciiLetterOrDigit(character) || character is '.' or '_' or '-'));
}

internal sealed class ClientProfileStore : IDisposable
{
    private const int MaxFileBytes = 128 * 1024;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private readonly string path;
    private readonly FileStream lease;

    public ClientProfileStore(string path)
    {
        this.path = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(this.path)!);
        try
        {
            lease = File.Open(this.path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException error)
        {
            throw new IOException("The Client Manager may already be open, or its profile folder is unavailable.", error);
        }
    }

    public ClientProfile[] Load()
    {
        if (!File.Exists(path))
        {
            return [];
        }
        using var stream = File.OpenRead(path);
        if (stream.Length > MaxFileBytes)
        {
            throw new InvalidDataException("The saved profile file exceeds 128 KiB.");
        }
        ProfileDocument? document;
        try
        {
            document = JsonSerializer.Deserialize<ProfileDocument>(stream, Json);
        }
        catch (JsonException error)
        {
            throw new InvalidDataException("The saved profile file contains invalid JSON.", error);
        }
        if (document is not { SchemaVersion: 1, Profiles: not null })
        {
            throw new InvalidDataException("The saved profile file needs schema version 1 and a profile list.");
        }
        ValidateProfiles(document.Profiles);
        return document.Profiles;
    }

    public void Save(ClientProfile[] profiles)
    {
        ValidateProfiles(profiles);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(new ProfileDocument(1, profiles), Json);
        if (bytes.Length > MaxFileBytes)
        {
            throw new InvalidDataException("The saved profile file would exceed 128 KiB.");
        }

        var temporary = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            using (var stream = File.Open(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    public void Dispose() => lease.Dispose();

    private static void ValidateProfiles(ClientProfile[] profiles)
    {
        if (profiles.Length > 32)
        {
            throw new InvalidDataException("The Client Manager supports up to 32 local profiles.");
        }
        var ids = new HashSet<Guid>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var profile in profiles)
        {
            if (profile is not { Name: not null, Executable: not null, WorkingDirectory: not null,
                    Arguments: not null, WorldId: not null, UpdaterPath: not null } ||
                !ids.Add(profile.Id) || !names.Add(profile.Name))
            {
                throw new InvalidDataException("Profiles need complete settings and unique names.");
            }
            profile.Validate();
        }
    }

    private sealed record ProfileDocument(int SchemaVersion, ClientProfile[] Profiles);
}
