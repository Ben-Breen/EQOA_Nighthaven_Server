using Nighthaven.Diagnostics;

namespace Nighthaven.World.Hosting;

internal static class ServerCommandHelp
{
    public static int Print(string topic)
    {
        var help = topic switch
        {
            "world" => """
                Start a Release world using the testing or production profile.
                nighthaven-world --config config/worlds/grease-monkey.yaml --run-world --health-port 10082
                GET /health/ready checks the configured MySQL identity. Add --directory-port to register.
                Use Ctrl+C or send a line containing stop to shut down.
                """,
            "directory" => """
                Start the loopback world directory with the matching Release inventory.
                nighthaven-world --run-directory config/worlds --directory-port 10083 --release-worlds
                Use a distinct NIGHTHAVEN_DIRECTORY_TOKEN_<WORLD_ID> for each world.
                GET /internal/worlds lists ready registered worlds.
                """,
            "services" => """
                Add --service-plan services.json to --run-world to supervise its updater and Station workers.
                The service plan supplies local executable paths, arguments, health ports and named environment variables.
                For same-PC Grease-Monkey testing, the plan can set client_address to a private IPv4 address on this PC.
                Check the authentication or updater entry in host.ndjson if a worker fails at startup.
                Keep secret values out of command-line arguments. Example configuration is in managed-server-startup.md.
                """,
            "operator" => """
                Add --operator-auth operator.yaml to --run-world for the certificate-authenticated HTTPS endpoint.
                Open https://localhost:<operator-port>/internal/operator/console for command descriptions and status.
                GM commands require an active GM grant for this world. Enable webauthn in the operator YAML
                to require an enrolled passkey verification before Duty On. Duty Off needs a current duty session.
                """,
            "discovery" => """
                Run the private native discovery service with the Grease-Monkey testing configuration.
                nighthaven-world --config config/worlds/grease-monkey.yaml --run-discovery --lobby-port 10071
                The adapter owns its lobby and selected-world UDP ports. Give them exclusive use for this rehearsal.
                Start it from an open terminal to see startup errors. Set NIGHTHAVEN_STATION_DB_UUID and the two
                database reader passwords in the process environment before launch.
                Consult the operations guide for database preparation and supported transitions.
                """,
            _ => null
        };
        if (help is null)
        {
            Console.Error.WriteLine("Choose a help topic from world, directory, services, operator, or discovery.");
            return 2;
        }
        OperationsConsole.WriteBanner("World server");
        Console.WriteLine(help);
        return 0;
    }
}
