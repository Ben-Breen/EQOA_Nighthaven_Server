using System.Text.Json;

namespace Nighthaven.GmProvisioning;

internal sealed record SavedConnectionProfile(string Name, ProvisioningConnectionProfile Connection)
{
    public override string ToString() => Name;
}

internal sealed record ConnectionProfiles(int Version, string? SelectedName, SavedConnectionProfile[] Profiles)
{
    internal SavedConnectionProfile? Find(string? name) =>
        Array.Find(Profiles, profile => string.Equals(profile.Name, name, StringComparison.OrdinalIgnoreCase));
}

internal sealed class ConnectionProfileStore(string path)
{
    internal const int MaximumNameLength = 64;
    private const int FileVersion = 1;
    private const int MaximumFileSize = 128 * 1024;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true
    };

    private string ProfilePath => Path.IsPathFullyQualified(path)
        ? path
        : throw new IOException("Windows local application data is unavailable.");

    internal ConnectionProfiles Load()
    {
        try
        {
            using var file = File.Open(ProfilePath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            if (file.Length > MaximumFileSize)
            {
                throw new InvalidDataException("The saved profile file exceeds 128 KiB.");
            }
            var document = JsonSerializer.Deserialize<ConnectionProfiles>(file, Json);
            if (document is not { Version: FileVersion, Profiles: not null })
            {
                throw new InvalidDataException("The saved profile file needs version 1 and a profile list.");
            }
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var profile in document.Profiles)
            {
                if (profile is not { Connection: not null } || !IsValidName(profile.Name) || !names.Add(profile.Name))
                {
                    throw new InvalidDataException("Saved profiles need complete settings and unique names.");
                }
                ProvisioningDatabase.ValidateProfile(profile.Connection);
                if (!Path.IsPathFullyQualified(profile.Connection.Ca) ||
                    (profile.Connection.Certificate is { Length: > 0 } certificate && !Path.IsPathFullyQualified(certificate)))
                {
                    throw new InvalidDataException("Saved profiles need absolute certificate file paths.");
                }
            }
            return document;
        }
        catch (FileNotFoundException)
        {
            return new(FileVersion, null, []);
        }
        catch (DirectoryNotFoundException)
        {
            return new(FileVersion, null, []);
        }
        catch (JsonException error)
        {
            throw new InvalidDataException("The saved profile file contains invalid JSON.", error);
        }
        catch (ProvisioningConfigurationException error)
        {
            throw new InvalidDataException("A saved profile has invalid MySQL connection settings.", error);
        }
    }

    internal ConnectionProfiles Save(string name, ProvisioningConnectionProfile connection, SavedConnectionProfile? previous)
    {
        if (!IsValidName(name))
        {
            throw new InvalidDataException($"Enter a profile name of up to {MaximumNameLength} characters.");
        }
        ProvisioningDatabase.ValidateProfile(connection);
        var saved = new SavedConnectionProfile(name, connection with
        {
            Ca = FullCertificatePath(connection.Ca),
            Certificate = string.IsNullOrEmpty(connection.Certificate) ? null : FullCertificatePath(connection.Certificate)
        });
        return Update(current =>
        {
            var existing = current.Find(saved.Name);
            if (existing != previous)
            {
                throw new InvalidDataException(previous is null
                    ? "That profile name is already saved. Select it first to update it."
                    : "The saved profile changed in another window. Reopen the companion to refresh it.");
            }
            return new ConnectionProfiles(FileVersion, saved.Name,
                current.Profiles.Where(profile => profile != existing).Append(saved)
                    .OrderBy(profile => profile.Name, StringComparer.OrdinalIgnoreCase).ToArray());
        });
    }

    internal void Remember(SavedConnectionProfile? selected)
    {
        Update(current =>
        {
            if (current.Find(selected?.Name) != selected)
            {
                throw new InvalidDataException("The saved profile changed in another window. Reopen the companion to refresh it.");
            }
            return current.SelectedName == selected?.Name ? current : current with { SelectedName = selected?.Name };
        });
    }

    internal ConnectionProfiles Remove(SavedConnectionProfile selected) =>
        Update(current =>
        {
            if (current.Find(selected.Name) != selected)
            {
                throw new InvalidDataException("The saved profile changed in another window. Reopen the companion to refresh it.");
            }
            return current with
            {
                SelectedName = null,
                Profiles = current.Profiles.Where(profile => profile != selected).ToArray()
            };
        });

    private ConnectionProfiles Update(Func<ConnectionProfiles, ConnectionProfiles> change)
    {
        var profilePath = ProfilePath;
        Directory.CreateDirectory(Path.GetDirectoryName(profilePath)!);
        using var lease = File.Open(profilePath + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        var current = Load();
        var updated = change(current);
        if (ReferenceEquals(current, updated)) return current;

        var bytes = JsonSerializer.SerializeToUtf8Bytes(updated, Json);
        if (bytes.Length > MaximumFileSize)
        {
            throw new InvalidDataException("The saved profile file would exceed 128 KiB.");
        }
        var temporary = $"{profilePath}.{Guid.NewGuid():N}.tmp";
        try
        {
            using (var file = File.Open(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                file.Write(bytes);
                file.Flush(flushToDisk: true);
            }
            File.Move(temporary, profilePath, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
        return updated;
    }

    private static bool IsValidName(string? name) => name is { Length: > 0 and <= MaximumNameLength } &&
        name == name.Trim() && !name.Any(char.IsControl);

    private static string FullCertificatePath(string value)
    {
        try
        {
            return Path.GetFullPath(value);
        }
        catch (Exception error) when (error is ArgumentException or NotSupportedException)
        {
            throw new InvalidDataException("Enter a valid path for the trusted CA file or client PFX.", error);
        }
    }
}
