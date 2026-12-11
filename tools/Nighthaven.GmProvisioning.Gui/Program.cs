namespace Nighthaven.GmProvisioning;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        var dataFolder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify),
            "Nighthaven", "GmProvisioning");
        using var form = new ProvisioningForm(new ConnectionProfileStore(Path.Combine(dataFolder, "profiles.json")),
            new SavedReceiptStore(Path.Combine(dataFolder, "receipts.json")));
        Application.Run(form);
    }
}
