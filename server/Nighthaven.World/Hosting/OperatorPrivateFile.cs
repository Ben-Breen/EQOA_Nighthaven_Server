using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace Nighthaven.World.Hosting;

internal static class OperatorPrivateFile
{
    private const UnixFileMode PrivateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    public static FileStream Create(FileInfo file)
    {
        if (OperatingSystem.IsWindows())
        {
            return CreateWindowsFile(file);
        }
        return file.Open(new FileStreamOptions
        {
            Mode = FileMode.CreateNew,
            Access = FileAccess.Write,
            Share = FileShare.Read,
            UnixCreateMode = PrivateMode
        });
    }

    public static void Ensure(FileInfo file)
    {
        file.Refresh();
        if ((file.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0)
        {
            throw new IOException("The operator file path is not a regular file.");
        }
        if (OperatingSystem.IsWindows())
        {
            EnsureWindowsAccess(file);
        }
        else if ((File.GetUnixFileMode(file.FullName) & ~PrivateMode) != 0)
        {
            throw new UnauthorizedAccessException("The operator file allows access outside the service user.");
        }
    }

    [SupportedOSPlatform("windows")]
    private static FileStream CreateWindowsFile(FileInfo file)
    {
        using var current = WindowsIdentity.GetCurrent();
        var security = new FileSecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        foreach (var sid in TrustedSids(current))
        {
            security.AddAccessRule(new FileSystemAccessRule(sid, FileSystemRights.FullControl, AccessControlType.Allow));
        }
        return file.Create(FileMode.CreateNew, FileSystemRights.Write, FileShare.Read, 4096, FileOptions.None, security);
    }

    [SupportedOSPlatform("windows")]
    private static void EnsureWindowsAccess(FileInfo file)
    {
        using var current = WindowsIdentity.GetCurrent();
        var allowed = TrustedSids(current);
        var security = file.GetAccessControl(AccessControlSections.Access | AccessControlSections.Owner);
        if (!allowed.Contains(security.GetOwner(typeof(SecurityIdentifier))) ||
            security.GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier))
                .OfType<FileSystemAccessRule>().Any(rule => rule.AccessControlType == AccessControlType.Allow &&
                                                          !allowed.Contains(rule.IdentityReference)))
        {
            throw new UnauthorizedAccessException("The operator file allows access outside its trusted principals.");
        }
    }

    [SupportedOSPlatform("windows")]
    private static SecurityIdentifier[] TrustedSids(WindowsIdentity current) =>
    [
        current.User ?? throw new UnauthorizedAccessException(),
        new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
        new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null)
    ];
}
