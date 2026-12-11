using System.Text;
using MySqlConnector;
using Nighthaven.Diagnostics;
using Nighthaven.GmProvisioning;

if (args is ["--help"])
{
    Console.WriteLine("Run nighthaven-gm in a private terminal. See the tool README for MySQL setup.");
    return 0;
}
if (args.Length != 0)
{
    Console.Error.WriteLine("Failure: start nighthaven-gm without arguments or use --help.");
    return 2;
}

ProvisioningDatabase? database = null;
var exitCode = 0;
try
{
    Console.InputEncoding = Encoding.UTF8;
    Console.OutputEncoding = Encoding.UTF8;
    if (OperationsConsole.Interactive)
    {
        OperationsConsole.WriteBanner("Keyforge · Private GM provisioning");
    }
    else
    {
        Console.WriteLine("Nighthaven private GM provisioning");
    }
    while (true)
    {
        var operation = Prompt("1 = grant existing account, 2 = create Verified GM, 3 = check receipt, exit = close session",
            value => value is "1" or "2" or "3" or "q" or "exit");
        if (operation is null or "q" or "exit")
        {
            Console.WriteLine("Session closed.");
            return exitCode;
        }

        if (database is null)
        {
            database = ProvisioningDatabase.FromEnvironment(PasswordVerifier.ReadOperatorPassword);
            Console.WriteLine($"Account server: {database.Target}");
        }

        var mayHaveCommitted = false;
        try
        {
            exitCode = Math.Max(exitCode,
                await RunRequestAsync(database, operation, () => mayHaveCommitted = true));
        }
        catch (OperationCanceledException)
        {
            Failure("provisioning cancelled.");
            exitCode = Math.Max(exitCode, 1);
        }
        catch (ProvisioningConfigurationException error)
        {
            Failure(error.Message);
            exitCode = Math.Max(exitCode, 2);
        }
        catch (MySqlException error) when (ProvisioningFeedback.Rejection(error.Number) is not null)
        {
            Failure(ProvisioningFeedback.Rejection(error.Number)!);
            exitCode = Math.Max(exitCode, 1);
            if (error.Number is 1044 or 1045 or 60001)
            {
                return exitCode;
            }
        }
        catch (System.Security.Cryptography.CryptographicException)
        {
            Failure("could not load the client certificate or create a password verifier.");
            return Math.Max(exitCode, 1);
        }
        catch (Exception error) when (error is MySqlException or IOException or TimeoutException
            or UnauthorizedAccessException or System.Security.Authentication.AuthenticationException
            or System.Net.Sockets.SocketException)
        {
            Failure(mayHaveCommitted
                ? "commit could not be confirmed. Open a new session and check the request ID before retrying."
                : "could not reach or verify the account authority. Check TLS, credentials and database setup.");
            return Math.Max(exitCode, mayHaveCommitted ? 3 : 1);
        }
    }
}
catch (ProvisioningConfigurationException error)
{
    Failure(error.Message);
    return Math.Max(exitCode, 2);
}
finally
{
    if (database is not null)
    {
        await database.DisposeAsync();
    }
}

static async Task<int> RunRequestAsync(ProvisioningDatabase database, string operation, Action beforeSubmit)
{
    if (operation == "3")
    {
        var receiptId = Guid.ParseExact(RequiredAnswer("Request ID", value => Guid.TryParseExact(value, "N", out _)), "N");
        var receipt = await database.ReadReceiptAsync(receiptId);
        if (receipt is null)
        {
            Failure("no committed receipt is visible to this operator.");
            return 1;
        }
        PrintReceipt(receipt, receiptId);
        return 0;
    }

    var world = RequiredAnswer("World ID (nighthaven or grease_monkey)", ProvisioningInput.IsWorld);
    var username = RequiredAnswer("Account username (1–64 characters)", ProvisioningInput.IsUsername, trim: false);
    var approval = RequiredAnswer("Approval or ticket reference", ProvisioningInput.IsApproval);
    var create = operation == "2";
    var action = create ? "Create Verified GM" : "Grant Verified GM";
    var confirmation = RequiredAnswer($"{action} for '{username}' in {world} (approval {approval})? (yes/no)",
        value => value is "yes" or "no");
    if (confirmation != "yes")
    {
        throw new OperationCanceledException();
    }

    var verifier = create ? PasswordVerifier.ReadAndHash() : null;
    var requestId = Guid.NewGuid();
    Console.WriteLine($"Request ID: {requestId:N}");
    Console.Out.Flush();
    var result = await database.ProvisionAsync(requestId, create, username, world, approval, verifier, beforeSubmit);
    PrintReceipt(result, requestId);
    return 0;
}

static string RequiredAnswer(string label, Func<string, bool> isValid, bool trim = true) =>
    Prompt(label, isValid, trim) ?? throw new OperationCanceledException();

static string? Prompt(string label, Func<string, bool> isValid, bool trim = true)
{
    while (true)
    {
        Console.Write(OperationsConsole.Colorize($"{label}: ", OperationalStatus.Accent));
        var value = Console.ReadLine();
        if (value is null)
        {
            return null;
        }
        if (trim)
        {
            value = value.Trim();
        }
        if (isValid(value))
        {
            return value;
        }
        Console.WriteLine(OperationsConsole.Colorize("Invalid answer. Follow the prompt and try again.",
            OperationalStatus.Display(OperationalState.NotReady).Rgb));
    }
}

static void PrintReceipt(ProvisioningReceipt receipt, Guid requestId)
{
    var message = ProvisioningFeedback.Describe(receipt);
    var label = OperationsConsole.Colorize("Success:", OperationalStatus.Display(OperationalState.Ready).Rgb);
    Console.WriteLine($"{label} {message}. Account {receipt.AccountId}, world {receipt.WorldId}, request {requestId:N}.");
}

static void Failure(string message)
{
    var label = OperationsConsole.Colorize("Failure:", OperationalStatus.Display(OperationalState.Unavailable).Rgb, error: true);
    Console.Error.WriteLine($"{label} {message}");
}
