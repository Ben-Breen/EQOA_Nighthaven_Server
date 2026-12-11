namespace Nighthaven.Ncm;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        var profilePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Nighthaven", "ClientManager", "profiles.json");
        try
        {
            using var store = new ClientProfileStore(profilePath);
            using var diagnostics = new ClientDiagnostics();
            using var form = new ClientManagerForm(store, diagnostics);
            Application.Run(form);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            MessageBox.Show($"Client profiles could not be opened.\n\n{error.Message}",
                "Nighthaven Client Manager", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
