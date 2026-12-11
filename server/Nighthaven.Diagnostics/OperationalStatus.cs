namespace Nighthaven.Diagnostics;

public enum OperationalState
{
    Ready,
    Starting,
    NotReady,
    Unavailable,
    Stopped,
    Unknown
}

public static class OperationalStatus
{
    public const int Accent = 0x67e8ff;

    public static OperationalState FromCode(string? code) => code switch
    {
        "ready" or "registered" or "available" or "valid" or "bound" => OperationalState.Ready,
        "checking" or "pending" or "starting" or "started" or "waiting_to_restart" or "registering" or "waiting_for_mysql" or
            "waiting_for_services" => OperationalState.Starting,
        "not_ready" or "degraded" or "missing_credentials" or "authentication_failed" or "schema_mismatch" or
            "identity_mismatch" or "invalid" or "registration_rejected" or "registration_conflict" => OperationalState.NotReady,
        "unavailable" or "health_unavailable" or "database_unavailable" or "directory_unavailable" or "failed" or "startup_failed" or "port_in_use" or
            "process_start_failed" or "shutdown_failed" or "invalid_response" or "health_contract_mismatch" => OperationalState.Unavailable,
        "stopping" or "stopped" or "exited" or "terminating" or "terminated" => OperationalState.Stopped,
        _ => OperationalState.Unknown
    };

    public static (string Label, int Rgb) Display(OperationalState state) => state switch
    {
        OperationalState.Ready => ("Ready", 0x5fffc2),
        OperationalState.Starting => ("Starting", Accent),
        OperationalState.NotReady => ("Not Ready", 0xffe073),
        OperationalState.Unavailable => ("Unavailable", 0xff829d),
        OperationalState.Stopped => ("Stopped", 0xa4afc3),
        _ => ("Unknown", 0xa4afc3)
    };
}

public static class OperationsConsole
{
    public static bool Interactive => !Console.IsOutputRedirected;

    public static void WriteBanner(string tool)
    {
        if (!Interactive)
        {
            return;
        }
        Console.WriteLine(Colorize("   /\\    /\\\n  /  \\__/  \\   NIGHTHAVEN\n /__________\\  " + tool, OperationalStatus.Accent));
    }

    public static string Describe(OperationalState state)
    {
        var (label, rgb) = OperationalStatus.Display(state);
        return Colorize(label, rgb);
    }

    public static string Describe(string code)
    {
        var state = OperationalStatus.FromCode(code);
        var label = Describe(state);
        var reason = code.Replace('_', ' ');
        return reason.Equals(OperationalStatus.Display(state).Label, StringComparison.OrdinalIgnoreCase)
            ? label : $"{label} ({reason})";
    }

    public static string Colorize(string text, int rgb, bool error = false) =>
        !(error ? Console.IsErrorRedirected : Console.IsOutputRedirected) &&
        string.IsNullOrEmpty(Environment.GetEnvironmentVariable("NO_COLOR")) && Environment.GetEnvironmentVariable("TERM") != "dumb"
        ? $"\u001b[38;2;{(rgb >> 16) & 255};{(rgb >> 8) & 255};{rgb & 255}m{text}\u001b[0m" : text;
}
