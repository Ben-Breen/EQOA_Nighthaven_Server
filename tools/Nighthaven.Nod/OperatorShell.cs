using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Nighthaven.Diagnostics;

namespace Nighthaven.Nod;

internal sealed class OperatorShell(OperatorClient client, string expectedWorld)
{
    private const int HistoryLimit = 20;
    private readonly List<HistoryItem> history = [];
    private int nextHistoryId;

    internal static async Task<int> RunAsync(string world, int port, string[] options)
    {
        if (options is not (["--certificate" or "--client-pfx", _] or
            ["--certificate" or "--client-pfx", _, "--server-ca", _]))
        {
            Console.Error.WriteLine("Choose --certificate <thumbprint> or --client-pfx <path>, followed by optional --server-ca <pem>.");
            return 2;
        }

        using var stopping = new CancellationTokenSource();
        ConsoleCancelEventHandler cancel = (_, signal) => { signal.Cancel = true; stopping.Cancel(); };
        Console.CancelKeyPress += cancel;
        try
        {
            using var certificate = LoadClientCertificate(options[0], options[1]);
            using var ca = options.Length == 4 ? X509Certificate2.CreateFromPem(File.ReadAllText(options[3])) : null;
            using var client = new OperatorClient(new Uri($"https://localhost:{port}"), certificate, ca, expectedWorld: world);
            OperationsConsole.WriteBanner("NOD Operator and Developer Console");
            Console.WriteLine($"World {world} · operator HTTPS port {port}");
            var shell = new OperatorShell(client, world);
            await shell.LoopAsync(stopping.Token);
            return 0;
        }
        catch (OperationCanceledException)
        {
            return 1;
        }
        catch (InvalidOperationException)
        {
            Console.Error.WriteLine("Open a private terminal for masked client PFX password entry.");
            return 2;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or CryptographicException
            or ArgumentException or PlatformNotSupportedException)
        {
            Console.Error.WriteLine("The operator certificate or trust root could not be opened. Check the selected certificate and private-key access.");
            return 2;
        }
        finally
        {
            Console.CancelKeyPress -= cancel;
        }
    }

    private async Task LoopAsync(CancellationToken stopping)
    {
        PrintHelp();
        while (!stopping.IsCancellationRequested)
        {
            Console.Write("nod> ");
            var input = await Console.In.ReadLineAsync(stopping);
            if (input is null) return;
            if (input.Length > 256 || input.Any(char.IsControl))
            {
                Console.WriteLine("Enter a supported command of up to 256 characters.");
                continue;
            }
            var words = input.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (words is ["exit" or "quit"]) return;
            try
            {
                await DispatchAsync(words, stopping);
            }
            catch (OperatorTransportException error)
            {
                Console.WriteLine(error.Message);
            }
            catch (Exception error) when (error is HttpRequestException or IOException or JsonException or
                InvalidOperationException or TimeoutException or System.ComponentModel.Win32Exception ||
                error is OperationCanceledException && !stopping.IsCancellationRequested)
            {
                Console.WriteLine("The operator endpoint could not complete the request. Check world readiness, HTTPS trust, and the client certificate.");
            }
            catch (ArgumentException)
            {
                Console.WriteLine("Invalid command arguments. Enter help for supported syntax.");
            }
        }
    }

    private async Task DispatchAsync(string[] words, CancellationToken stopping)
    {
        switch (words)
        {
            case []: return;
            case ["help"]: PrintHelp(); return;
            case ["help", "gm"]: PrintGmHelp(); return;
            case ["status"]: await SendAsync(OperatorOperation.Status, null, stopping); return;
            case ["identity"]: await SendAsync(OperatorOperation.DeveloperStatus, null, stopping); return;
            case ["diagnostics", .. var filters]:
                await SendAsync(OperatorOperation.Diagnostics, ReadArguments(OperatorOperation.Diagnostics, filters), stopping); return;
            case ["gm", "authorization"]: await SendAsync(OperatorOperation.GmAuthorization, null, stopping); return;
            case ["gm", "status"]: await SendAsync(OperatorOperation.GmStatus, null, stopping); return;
            case ["gm", "on"]: await SendAsync(OperatorOperation.GmDutyOn, null, stopping); return;
            case ["gm", "off"]: await SendAsync(OperatorOperation.GmDutyOff, null, stopping); return;
            case ["gm", "approve", var reference]:
                await SendAsync(OperatorOperation.GmApproveNativeDuty, new(Reference: reference.ToUpperInvariant()), stopping); return;
            case ["explore"]: await SendAsync(OperatorOperation.ApiCatalog, null, stopping); return;
            case ["preview" or "call" or "describe", var id, .. var arguments]:
                await ExploreAsync(words[0], id, arguments, stopping); return;
            case ["history"]:
                foreach (var item in history) Console.WriteLine($"{item.Id,3}  HTTP {item.Result.StatusCode}  {item.Result.RequestPreview.Split('\n')[0]}");
                if (history.Count == 0) Console.WriteLine("This session has no request history.");
                return;
            case ["show" or "copy" or "replay", var index]:
                await ReadHistoryAsync(words[0], index, stopping); return;
            default: Console.WriteLine("Unknown command. Enter help."); return;
        }
    }

    private async Task ExploreAsync(string mode, string id, string[] words, CancellationToken stopping)
    {
        var catalog = await client.ExecuteAsync(OperatorOperation.ApiCatalog, cancellationToken: stopping);
        if (catalog.StatusCode != 200)
        {
            Write(catalog);
            return;
        }
        using var doc = JsonDocument.Parse(catalog.Json);
        if (!doc.RootElement.TryGetProperty("operations", out var operations) || operations.ValueKind != JsonValueKind.Array)
            throw new JsonException();
        foreach (var advertised in operations.EnumerateArray())
        {
            if (advertised.ValueKind != JsonValueKind.Object || !advertised.TryGetProperty("id", out var key) ||
                key.ValueKind != JsonValueKind.String || key.GetString() != id) continue;
            if (mode == "describe")
            {
                Console.WriteLine(JsonSerializer.Serialize(advertised, new JsonSerializerOptions { WriteIndented = true }));
                return;
            }
            var endpoint = OperatorClient.Operations.SingleOrDefault(item => item.Id == id);
            if (endpoint is null) break;
            var arguments = ReadArguments(endpoint.Operation, words);
            if (mode == "preview") Console.WriteLine(OperatorClient.Preview(endpoint.Operation, arguments));
            else await SendAsync(endpoint.Operation, arguments, stopping);
            return;
        }
        Console.WriteLine("That operation is unavailable in your API catalog.");
    }

    private static OperatorArguments? ReadArguments(OperatorOperation operation, string[] words)
    {
        if (words.Length == 0) return null;
        if (operation == OperatorOperation.GmApproveNativeDuty && words is [var reference])
            return new(Reference: reference.ToUpperInvariant());
        if (operation != OperatorOperation.Diagnostics || words.Length > 2) throw new ArgumentException();
        long? after = null;
        int? limit = null;
        foreach (var word in words)
        {
            if (after is null && word.StartsWith("after=", StringComparison.Ordinal) &&
                long.TryParse(word.AsSpan(6), NumberStyles.None, CultureInfo.InvariantCulture, out var sequence))
                after = sequence;
            else if (limit is null && word.StartsWith("limit=", StringComparison.Ordinal) &&
                int.TryParse(word.AsSpan(6), NumberStyles.None, CultureInfo.InvariantCulture, out var count))
                limit = count;
            else throw new ArgumentException();
        }
        return new(After: after, Limit: limit);
    }

    private async Task SendAsync(OperatorOperation operation, OperatorArguments? args, CancellationToken stopping)
    {
        var preview = OperatorClient.Preview(operation, args);
        if (operation is OperatorOperation.GmDutyOn or OperatorOperation.GmDutyOff or OperatorOperation.GmApproveNativeDuty)
        {
            var target = await client.ExecuteAsync(OperatorOperation.Status, cancellationToken: stopping);
            using var identity = JsonDocument.Parse(target.Json);
            if (target.StatusCode != 200 || identity.RootElement.ValueKind != JsonValueKind.Object ||
                !identity.RootElement.TryGetProperty("world_id", out var reportedWorld) ||
                reportedWorld.ValueKind != JsonValueKind.String || reportedWorld.GetString() != expectedWorld)
            {
                Console.WriteLine("Duty changes require a verified connection to the selected world.");
                return;
            }
            Console.WriteLine(preview);
            Console.Write("This changes GM duty. Type yes to proceed > ");
            if (await Console.In.ReadLineAsync(stopping) != "yes") { Console.WriteLine("Cancelled."); return; }
        }
        var result = await client.ExecuteAsync(operation, args, stopping);
        if (history.Count == HistoryLimit) history.RemoveAt(0);
        history.Add(new(++nextHistoryId, operation, result.CanReplay ? args : null, result));
        Write(result);
    }

    private async Task ReadHistoryAsync(string action, string index, CancellationToken stopping)
    {
        if (!int.TryParse(index, out var id) || history.Find(item => item.Id == id) is not { } entry)
        {
            Console.WriteLine("Choose an entry from this session's history.");
            return;
        }
        if (action == "replay")
        {
            if (entry.Result.CanReplay) await SendAsync(entry.Operation, entry.Arguments, stopping);
            else Console.WriteLine("Duty changes require a new command and confirmation.");
            return;
        }
        if (action == "show") { Console.WriteLine(entry.Result.RequestPreview); Write(entry.Result); return; }
        var copy = $"{entry.Result.RequestPreview}\n\nHTTP {entry.Result.StatusCode}\n{entry.Result.Json}";
        if (OperatingSystem.IsWindows())
        {
            var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "clip.exe"))
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true,
                StandardInputEncoding = System.Text.Encoding.Unicode
            };
            using var process = Process.Start(start) ?? throw new IOException();
            await process.StandardInput.WriteAsync(copy.AsMemory(), stopping);
            process.StandardInput.Close();
            await process.WaitForExitAsync(stopping);
            if (process.ExitCode != 0) throw new IOException();
            Console.WriteLine("Copied the sanitized request and response.");
        }
        else Console.WriteLine(copy);
    }

    private static void Write(OperatorResponse result)
    {
        var id = result.RequestId is { } request ? $" · request {request}" : "";
        Console.WriteLine($"HTTP {result.StatusCode} · {result.Elapsed.TotalMilliseconds:F0} ms{id}");
        Console.WriteLine(result.Json);
        if (result.StatusCode == 403 && result.Json.Contains("\"passkey_required\"", StringComparison.Ordinal))
            Console.WriteLine("This world requires passkey verification. Open and complete duty in the secure NOD web console.");
    }

    private static X509Certificate2 LoadClientCertificate(string method, string selector)
    {
        if (method == "--client-pfx")
        {
            var password = Environment.GetEnvironmentVariable("NIGHTHAVEN_NOD_PFX_PASSWORD") ?? PromptForPassword();
            var flags = OperatingSystem.IsWindows() ? X509KeyStorageFlags.UserKeySet : X509KeyStorageFlags.EphemeralKeySet;
            return X509CertificateLoader.LoadPkcs12FromFile(selector, password, flags);
        }
        var thumbprint = selector.Replace(" ", "", StringComparison.Ordinal);
        if (thumbprint.Length is not (40 or 64) || !thumbprint.All(Uri.IsHexDigit)) throw new ArgumentException();
        using var store = new X509Store(StoreName.My, StoreLocation.CurrentUser);
        store.Open(OpenFlags.ReadOnly | OpenFlags.OpenExistingOnly);
        X509Certificate2? selected = null;
        foreach (var certificate in store.Certificates)
        {
            var hash = certificate.GetCertHashString(thumbprint.Length == 64 ? HashAlgorithmName.SHA256 : HashAlgorithmName.SHA1);
            if (selected is null && string.Equals(hash, thumbprint, StringComparison.OrdinalIgnoreCase) && certificate.HasPrivateKey)
                selected = certificate;
            else certificate.Dispose();
        }
        return selected ?? throw new CryptographicException();
    }

    private static string PromptForPassword()
    {
        if (Console.IsInputRedirected) throw new InvalidOperationException("Use a private terminal for the PFX password prompt.");
        Console.Write("Client PFX password > ");
        Span<char> buffer = stackalloc char[512];
        var length = 0;
        try
        {
            while (true)
            {
                var key = Console.ReadKey(intercept: true);
                if (key.Key == ConsoleKey.Enter) return new string(buffer[..length]);
                if (key.Key == ConsoleKey.Escape) throw new OperationCanceledException();
                if (key.Key == ConsoleKey.Backspace && length > 0) { buffer[--length] = '\0'; Console.Write("\b \b"); }
                else if (!char.IsControl(key.KeyChar) && length < buffer.Length)
                {
                    buffer[length++] = key.KeyChar;
                    Console.Write('*');
                }
                else if (!char.IsControl(key.KeyChar)) throw new ArgumentException();
            }
        }
        finally { buffer.Clear(); Console.WriteLine(); }
    }

    private static void PrintHelp() => Console.WriteLine("""
        status                                 World and service readiness
        identity                               Operator, authorization and build details
        diagnostics [after=N] [limit=N]        Diagnostic events
        help gm                                GM workflow
        explore                                Your authorized API catalog
        describe <id>                          Inspect an operation and its schema
        preview <id> [arguments]               Build a sanitized request preview
        call <id> [arguments]                  Send a registered, authorized request
        history | show <n> | copy <n>           Review or copy this session's sanitized exchanges
        replay <n>                             Repeat a read-only exchange
        exit                                   Close the operator console
        """);

    private static void PrintGmHelp() => Console.WriteLine("""
        gm authorization    Check your world grant and capabilities
        gm status           Inspect duty and remaining time
        gm on               Request duty for this terminal
        gm off              End duty for this terminal
        gm approve <ref>    Approve an in-game duty request when available
        """);

    private sealed record HistoryItem(int Id, OperatorOperation Operation, OperatorArguments? Arguments, OperatorResponse Result);
}
