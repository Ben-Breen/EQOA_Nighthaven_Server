using System.Net;

namespace Nighthaven.World.Configuration;

internal sealed record WorldConfiguration(
    int SchemaVersion,
    string WorldId,
    string Profile,
    string AdvertisedName,
    ListenerSettings Listener,
    DatabaseSettings Database,
    CreationSettings Creation,
    LoggingSettings Logging);

internal sealed record ListenerSettings(IPAddress Address, int Port);

internal sealed record DatabaseSettings(string Host, int Port, string Name, string User, string PasswordEnv)
{
    public override string ToString() => "[redacted]";
}

internal sealed record CreationSettings(string Policy, IReadOnlyList<CreationTuple> ExperimentalAllowlist);

internal sealed record CreationTuple(string Race, string Class, string Origin);

internal sealed record LoggingSettings(string Directory, string Level);
