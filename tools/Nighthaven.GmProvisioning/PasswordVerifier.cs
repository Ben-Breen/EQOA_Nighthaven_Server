using System.Text;
using Nighthaven.Diagnostics;

namespace Nighthaven.GmProvisioning;

internal static class PasswordVerifier
{
    public static string ReadAndHash()
    {
        Span<char> password = stackalloc char[ProvisioningInput.MaximumPasswordLength];
        Span<char> confirmation = stackalloc char[ProvisioningInput.MaximumPasswordLength];
        try
        {
            while (true)
            {
                var length = ReadSecret("Initial account password (15–128 characters)", password);
                if (length < ProvisioningInput.MinimumPasswordLength)
                {
                    Console.WriteLine("Use at least 15 characters.");
                    continue;
                }
                var confirmationLength = ReadSecret("Confirm initial account password", confirmation);
                if (!password[..length].SequenceEqual(confirmation[..confirmationLength]))
                {
                    Console.WriteLine("Passwords differ. Try again.");
                    continue;
                }
                try
                {
                    return ProvisioningInput.HashPassword(password[..length]);
                }
                catch (EncoderFallbackException)
                {
                    Console.WriteLine("The password contains invalid Unicode. Try again.");
                }
            }
        }
        finally
        {
            password.Clear();
            confirmation.Clear();
        }
    }

    public static string ReadOperatorPassword()
    {
        Span<char> password = stackalloc char[ProvisioningInput.MaximumOperatorPasswordLength];
        try
        {
            var length = ReadSecret("MySQL operator password", password);
            return new string(password[..length]);
        }
        finally
        {
            password.Clear();
        }
    }

    private static int ReadSecret(string prompt, Span<char> buffer)
    {
        if (Console.IsInputRedirected || Console.IsOutputRedirected)
        {
            throw new ProvisioningConfigurationException("A private interactive terminal is required for password prompts.");
        }
        buffer.Clear();
        var label = OperationsConsole.Colorize($"{prompt}: ", OperationalStatus.Accent);
        Console.Write(label);
        var length = 0;
        var overflow = 0;
        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            switch (key.Key)
            {
                case ConsoleKey.Enter when overflow > 0:
                    Console.WriteLine("\nPassword exceeds the supported length. Re-enter it.");
                    Console.Write(label);
                    buffer.Clear();
                    length = 0;
                    overflow = 0;
                    break;
                case ConsoleKey.Enter:
                    Console.WriteLine();
                    return length;
                case ConsoleKey.Escape:
                    Console.WriteLine();
                    throw new OperationCanceledException();
                case ConsoleKey.Backspace:
                    if (overflow > 0)
                    {
                        overflow--;
                        Console.Write("\b \b");
                    }
                    else if (length > 0)
                    {
                        buffer[--length] = '\0';
                        Console.Write("\b \b");
                    }
                    break;
                default:
                    if (!char.IsControl(key.KeyChar))
                    {
                        Console.Write('*');
                        if (length == buffer.Length)
                        {
                            overflow++;
                        }
                        else
                        {
                            buffer[length++] = key.KeyChar;
                        }
                    }
                    break;
            }
        }
    }
}
