using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;
using Nighthaven.Diagnostics;

namespace Nighthaven.Launcher;

internal sealed class LauncherForm : Form
{
    private static readonly Color Background = Color.FromArgb(17, 23, 34);
    private static readonly Color Surface = Color.FromArgb(27, 36, 51);
    private static readonly Color TextColor = Color.FromArgb(237, 244, 255);
    private readonly LauncherSettings settings;
    private readonly ComboBox worldPicker = new()
    {
        DropDownStyle = ComboBoxStyle.DropDownList,
        DisplayMember = nameof(LauncherWorld.DisplayName),
        AccessibleName = "Server instance",
        Width = 185,
        BackColor = Surface,
        ForeColor = TextColor,
        Margin = new Padding(4, 5, 10, 0)
    };
    private readonly Label serverState = new() { AutoSize = true, Padding = new Padding(12, 6, 12, 6), BackColor = Surface };
    private readonly RichTextBox output = new() { ReadOnly = true, Dock = DockStyle.Fill, BorderStyle = BorderStyle.None,
        BackColor = Surface, ForeColor = TextColor, Font = new Font("Consolas", 10), DetectUrls = false };
    private readonly Button start = ButtonFor("Start server", primary: true);
    private readonly Button stop = ButtonFor("Stop server");
    private readonly Button checkStatus;
    private readonly Button dashboardStop = ButtonFor("Stop dashboard");
    private readonly HttpClient dashboardProbe = new(new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false })
        { Timeout = TimeSpan.FromSeconds(1) };
    private Process? server;
    private Process? dashboard;
    private bool closing;
    private bool closeAfterStop;

    public LauncherForm(LauncherSettings settings)
    {
        this.settings = settings;
        checkStatus = ButtonFor("Check status", CheckServer);
        Text = "Nighthaven Launcher";
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(900, 650);
        MinimumSize = new Size(760, 580);
        AutoScaleMode = AutoScaleMode.Dpi;
        BackColor = Background;
        ForeColor = TextColor;

        var page = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(25), ColumnCount = 1 };
        page.RowStyles.Add(new RowStyle(SizeType.Absolute, 47));
        page.RowStyles.Add(new RowStyle(SizeType.Absolute, 37));
        for (var row = 0; row < 4; row++) page.RowStyles.Add(new RowStyle(SizeType.Absolute, 53));
        page.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var title = new Label { Text = "Nighthaven Launcher", Dock = DockStyle.Fill, Font = new Font(Font.FontFamily, 24, FontStyle.Bold) };
        page.Controls.Add(title, 0, 0);
        var statusRow = new FlowLayoutPanel { Dock = DockStyle.Fill };
        statusRow.Controls.Add(new Label { Text = "World", AutoSize = true, Margin = new Padding(0, 9, 0, 0) });
        worldPicker.Items.AddRange(settings.AvailableWorlds.Cast<object>().ToArray());
        statusRow.Controls.Add(worldPicker);
        statusRow.Controls.Add(serverState);
        page.Controls.Add(statusRow, 0, 1);

        start.Click += (_, _) => TryAction(StartServer);
        stop.Click += async (_, _) => await StopServerAsync();
        dashboardStop.Click += (_, _) => TryAction(StopDashboard);
        stop.Enabled = dashboardStop.Enabled = false;
        page.Controls.Add(ToolRow("NOS · Server", start, stop, checkStatus), 0, 2);
        var openDashboard = ButtonFor("Open dashboard");
        openDashboard.Click += async (_, _) =>
        {
            openDashboard.Enabled = false;
            try { await OpenDashboardAsync(); }
            catch (Exception error) when (error is IOException or Win32Exception or InvalidOperationException)
            { AddLine($"NOD · {error.Message}"); }
            finally { if (!IsDisposed) openDashboard.Enabled = true; }
        };
        page.Controls.Add(ToolRow("NOD · Dashboard", openDashboard, dashboardStop), 0, 3);
        page.Controls.Add(ToolRow("NDT / NCM", ButtonFor("Inspect latest log", InspectLatest),
            ButtonFor("Choose log…", ChooseLog), ButtonFor("Open Client Manager", OpenClientManager)), 0, 4);
        page.Controls.Add(ToolRow("Keyforge · GM provisioning",
            ButtonFor("Open Keyforge", () => OpenDesktopTool("Nighthaven.GmProvisioning.Gui", "nighthaven-gm-gui.exe"))), 0, 5);

        var logLabel = new Label { Text = "Activity", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
        var clearOutput = ButtonFor("Clear output", output.Clear);
        var activityHeader = new TableLayoutPanel
        {
            ColumnCount = 2, RowCount = 1, Dock = DockStyle.Fill, Margin = Padding.Empty, AutoSize = true
        };
        activityHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        activityHeader.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        activityHeader.Controls.Add(logLabel, 0, 0);
        activityHeader.Controls.Add(clearOutput, 1, 0);
        output.AccessibleName = "Tool activity";
        page.Controls.Add(activityHeader, 0, 6);
        page.Controls.Add(output, 0, 7);
        Controls.Add(page);
        worldPicker.SelectedIndexChanged += (_, _) => ShowSelectedWorld();
        worldPicker.SelectedIndex = 0;
    }

    private LauncherWorld SelectedWorld => (LauncherWorld)worldPicker.SelectedItem!;

    private void ShowSelectedWorld()
    {
        var world = SelectedWorld;
        checkStatus.Enabled = world.Inventory is { } inventory && File.Exists(settings.RuntimeFile(inventory));
        start.Enabled = !closing && server is null && checkStatus.Enabled &&
            world.StartScript is { } script && File.Exists(settings.RuntimeFile(script));
        SetState(start.Enabled ? OperationalState.Unknown : OperationalState.Unavailable, start.Enabled ? null : "Setup required");
    }

    private void StartServer()
    {
        if (server is not null) return;
        var world = SelectedWorld;
        var script = world.StartScript is null ? null : settings.RuntimeFile(world.StartScript);
        if (script is null || !File.Exists(script)) throw new FileNotFoundException($"The startup script for {world.DisplayName} is missing.");
        server = StartCaptured("NOS", settings.PowerShell, ["-NoProfile", "-File", script], process =>
        {
            if (server != process) return;
            server = null;
            stop.Enabled = false;
            worldPicker.Enabled = !closing;
            ShowSelectedWorld();
            SetState(process.ExitCode == 0 ? OperationalState.Stopped : OperationalState.Unavailable);
        });
        worldPicker.Enabled = false;
        start.Enabled = false;
        stop.Enabled = true;
        SetState(OperationalState.Starting);
    }

    private void CheckServer()
    {
        if (SelectedWorld.Inventory is { } inventory)
            StartTool("NOS", "Nos", "nighthaven-nos.dll", ["status", settings.RuntimeFile(inventory), "--json"]);
    }

    private async Task StopServerAsync()
    {
        if (server is not { } process) return;
        stop.Enabled = false;
        AddLine("NOS · Stopping server…");
        try
        {
            if (!process.HasExited)
            {
                await process.StandardInput.WriteLineAsync("stop");
                await process.StandardInput.FlushAsync();
                using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(120));
                await process.WaitForExitAsync(deadline.Token);
            }
        }
        catch (Exception error) when (error is OperationCanceledException or IOException or InvalidOperationException)
        {
            if (server != process) return;
            AddLine("NOS · Shutdown did not complete. The launcher will keep the server attached.");
            stop.Enabled = true;
        }
    }

    private async Task OpenDashboardAsync()
    {
        var url = $"http://127.0.0.1:{settings.DashboardPort}/";
        if (!await DashboardRespondsAsync(url) && dashboard is null)
        {
            dashboard = StartTool("NOD", "Nod", "nighthaven-nod.dll",
                ["--config", settings.RuntimeFile("dashboard.json"), "--web", settings.DashboardPort.ToString()], process =>
                {
                    if (dashboard != process) return;
                    dashboard = null;
                    dashboardStop.Enabled = false;
                });
            dashboardStop.Enabled = true;
        }

        for (var attempt = 0; attempt < 12 && !closing; attempt++)
        {
            if (await DashboardRespondsAsync(url))
            {
                using var browser = Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
                return;
            }
            await Task.Delay(200);
        }
        if (!closing) AddLine("NOD · The dashboard did not become available. Check its startup messages.");
    }

    private async Task<bool> DashboardRespondsAsync(string url)
    {
        try
        {
            using var response = await dashboardProbe.GetAsync(url + "api/status", HttpCompletionOption.ResponseHeadersRead);
            return response.IsSuccessStatusCode && response.Content.Headers.ContentType?.MediaType == "application/json";
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException) { return false; }
    }

    private void StopDashboard()
    {
        if (dashboard is { HasExited: false } process) process.Kill();
    }

    private void InspectLatest()
    {
        var world = SelectedWorld;
        var log = Path.Combine(settings.Repository, "config", "logs", world.WorldId, "host.ndjson");
        if (!File.Exists(log)) throw new FileNotFoundException($"{world.DisplayName} has not written its diagnostic log yet.");
        Inspect(log);
    }

    private void ChooseLog()
    {
        using var dialog = new OpenFileDialog { Filter = "Nighthaven diagnostics (*.ndjson)|*.ndjson|All files (*.*)|*.*" };
        if (dialog.ShowDialog(this) == DialogResult.OK) Inspect(dialog.FileName);
    }

    private void Inspect(string log) => StartTool("NDT", "Ndt", "nighthaven-ndt.dll", ["inspect-events", log]);

    private void OpenClientManager() => OpenDesktopTool("Nighthaven.Ncm", "Nighthaven.Ncm.exe");

    private void OpenDesktopTool(string project, string name)
    {
        var executable = settings.Tool(project, "net10.0-windows7.0", name);
        var launch = new ProcessStartInfo(executable) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(executable)! };
        using var client = Process.Start(launch);
    }

    private Process StartTool(string name, string project, string dll, string[] arguments, Action<Process>? exited = null) =>
        StartCaptured(name, settings.Dotnet, [settings.Tool($"Nighthaven.{project}", "net10.0", dll), .. arguments], exited);

    private Process StartCaptured(string name, string executable, string[] arguments, Action<Process>? exited)
    {
        var info = new ProcessStartInfo(executable) { WorkingDirectory = settings.Repository, UseShellExecute = false,
            CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in arguments) info.ArgumentList.Add(argument);
        var process = Process.Start(info) ?? throw new InvalidOperationException($"Could not start {name}.");
        process.OutputDataReceived += (_, line) => Dispatch(() => ReadOutput(name, line.Data));
        process.ErrorDataReceived += (_, line) => Dispatch(() => ReadOutput(name, line.Data));
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        _ = ObserveExitAsync();
        return process;

        async Task ObserveExitAsync()
        {
            await Task.Yield();
            await process.WaitForExitAsync();
            try
            {
                if (IsDisposed) return;
                if (process.ExitCode != 0) AddLine($"{name} · Exited with code {process.ExitCode}");
                exited?.Invoke(process);
            }
            finally { process.Dispose(); }
        }
    }

    private void ReadOutput(string name, string? line)
    {
        if (string.IsNullOrWhiteSpace(line)) return;
        if (name == "NOS" && line.StartsWith('{'))
        {
            try
            {
                using var document = JsonDocument.Parse(line);
                var data = document.RootElement;
                if (data.TryGetProperty("world_id", out var worldId) && worldId.ValueKind == JsonValueKind.String &&
                    SelectedWorld.WorldId == worldId.GetString() &&
                    data.TryGetProperty("status", out var status) && status.ValueKind == JsonValueKind.String)
                {
                    var code = status.GetString();
                    SetState(OperationalStatus.FromCode(code));
                    var fields = new[] { ("MySQL", "mysql_status"), ("Updater", "updater_status"),
                        ("Station", "authentication_status"), ("Discovery", "discovery_status") };
                    var details = fields.Where(field => data.TryGetProperty(field.Item2, out var value) && value.ValueKind == JsonValueKind.String)
                        .Select(field => $"{field.Item1} {OperationalStatus.Display(OperationalStatus.FromCode(data.GetProperty(field.Item2).GetString())).Label}");
                    AddLine($"NOS · {code?.Replace('_', ' ')}  {string.Join("  ·  ", details)}");
                    return;
                }
            }
            catch (JsonException) { }
        }
        AddLine($"{name} · {line}");
    }

    protected override async void OnFormClosing(FormClosingEventArgs e)
    {
        if (closeAfterStop) { base.OnFormClosing(e); return; }
        if (closing) { e.Cancel = true; return; }
        if (server is null)
        {
            TryAction(StopDashboard);
            dashboardProbe.Dispose();
            base.OnFormClosing(e);
            return;
        }

        e.Cancel = true;
        if (MessageBox.Show(this, $"Stop the supervised {SelectedWorld.DisplayName} server and close the launcher?", Text,
            MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        closing = true;
        await StopServerAsync();
        await Task.Yield();
        if (server is not null) { closing = false; return; }
        TryAction(StopDashboard);
        dashboardProbe.Dispose();
        closeAfterStop = true;
        Close();
    }

    private void TryAction(Action action)
    {
        try { action(); }
        catch (Exception error) when (error is IOException or Win32Exception or InvalidOperationException or UnauthorizedAccessException)
        { AddLine(error.Message); }
    }

    private void Dispatch(Action action)
    {
        if (IsDisposed || !IsHandleCreated) return;
        try { BeginInvoke(action); }
        catch (InvalidOperationException) { }
    }

    private void SetState(OperationalState state, string? detail = null)
    {
        var (label, rgb) = OperationalStatus.Display(state);
        serverState.Text = $"{SelectedWorld.DisplayName}  ·  {detail ?? label}";
        serverState.ForeColor = Color.FromArgb(unchecked((int)0xff000000) | rgb);
    }

    private void AddLine(string text)
    {
        if (output.TextLength > 65536)
        {
            output.Select(0, output.TextLength - 49152);
            output.SelectedText = "";
        }
        output.AppendText($"{DateTime.Now:HH:mm:ss}  {text}{Environment.NewLine}");
    }

    private static Panel ToolRow(string title, params Button[] actions)
    {
        var panel = new Panel { Dock = DockStyle.Fill, BackColor = Surface, Margin = new Padding(0, 5, 0, 0) };
        panel.Controls.Add(new FlowLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(4, 4, 0, 0), WrapContents = false });
        panel.Controls[0].Controls.AddRange(actions);
        panel.Controls.Add(new Label { Text = title, Dock = DockStyle.Left, Width = 151, Padding = new Padding(12, 0, 0, 0),
            TextAlign = ContentAlignment.MiddleLeft });
        return panel;
    }

    private Button ButtonFor(string text, Action action)
    {
        var button = ButtonFor(text);
        button.Click += (_, _) => TryAction(action);
        return button;
    }

    private static Button ButtonFor(string text, bool primary = false) => new() { Text = text, AutoSize = true,
        FlatStyle = FlatStyle.Flat, BackColor = primary ? Color.FromArgb(103, 232, 255) : Background,
        ForeColor = primary ? Background : TextColor, UseVisualStyleBackColor = false, Padding = new Padding(9, 3, 9, 3) };
}
