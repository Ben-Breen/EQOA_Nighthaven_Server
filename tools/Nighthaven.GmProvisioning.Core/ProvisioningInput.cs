using System.Text.RegularExpressions;
using Nighthaven.Accounts;

namespace Nighthaven.GmProvisioning;

internal static partial class ProvisioningInput
{
    internal const int MinimumPasswordLength = 15;
    internal const int MaximumPasswordLength = 128;
    internal const int MaximumOperatorPasswordLength = 512;

    internal static bool IsWorld(string value) => value is "nighthaven" or "grease_monkey";

    internal static bool IsUsername(string value) => SharedAccountRepository.IsSupportedUsername(value);

    internal static bool IsApproval(string value) => ApprovalFormat().IsMatch(value);

    internal static string HashPassword(ReadOnlySpan<char> password) => Argon2idPassword.Hash(password);

    [GeneratedRegex(@"\A[A-Za-z0-9][A-Za-z0-9_.:/-]{2,95}\z", RegexOptions.CultureInvariant)]
    private static partial Regex ApprovalFormat();
}

internal static class ProvisioningFeedback
{
    internal static string Describe(ProvisioningReceipt receipt) => receipt.Outcome switch
    {
        "created" => "created the Verified GM account",
        "granted" => "granted Verified GM status",
        _ => "the account already has Verified GM status"
    };

    internal static string? Rejection(int number) => number switch
    {
        1044 or 1045 or 1370 => "the MySQL login lacks permission to use the account authority.",
        1062 or 1205 or 1213 => "a write conflicted with another operation. No grant was committed by this request.",
        1305 => "the provisioning routines are missing from the shared account database.",
        60001 => "the MySQL server UUID did not match the configured target.",
        60002 => "the account authority rejected the request format.",
        60003 => "the operator lacks provisioning permission for that world.",
        60004 => "an account with that username already exists. Use the grant option.",
        60005 => "that account does not exist. Use the create option.",
        60006 => "operators cannot grant GM authority to their own account.",
        60007 => "the account is disabled or has no enrolled credential.",
        60008 => "the staff grant is suspended or revoked and requires separate review.",
        _ => null
    };
}
