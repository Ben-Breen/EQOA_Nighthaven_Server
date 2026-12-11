using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using Nighthaven.Diagnostics;

namespace Nighthaven.Ncm;

internal sealed class ClientManagerForm : Form
{
    private static readonly Color Canvas = Color.FromArgb(24, 28, 30);
    private static readonly Color PanelColor = Color.FromArgb(32, 39, 41);
    private static readonly Color TextColor = Color.FromArgb(239, 242, 239);
    private static readonly Color QuietText = Color.FromArgb(174, 186, 184);
    private static readonly Color Accent = Color.FromArgb(unchecked((int)0xff000000) | OperationalStatus.Accent);

    private readonly ClientProfileStore store;
    private readonly ClientDiagnostics diagnostics;
    private readonly ListBox profiles = new() { Dock = DockStyle.Fill, IntegralHeight = false, DisplayMember = nameof(ClientProfile.Name) };
    private readonly TextBox name = Field(64);
    private readonly TextBox executable = Field(1024);
    private readonly TextBox workingDirectory = Field(1024);
    private readonly TextBox arguments = Field(64 * 1025);
    private readonly TextBox worldId = Field(64);
    private readonly TextBox worldPort = Field(5);
    private readonly TextBox updaterPort = Field(5);
    private readonly TextBox updaterAddress = Field(15);
    private readonly TextBox updaterPath = Field(512);
    private readonly Button checkButton = Action("&Check services");
    private readonly Button deleteButton = Action("&Delete");
    private readonly Label feedback = new() { Dock = DockStyle.Fill, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly Label worldStatus = StatusLabel();
    private readonly Label updaterStatus = StatusLabel();
    private ClientProfile[] saved;
    private Guid editingId;
    private bool updatingEditor;
    private bool dirty;
    private CancellationTokenSource? activeCheck;

    public ClientManagerForm(ClientProfileStore store, ClientDiagnostics diagnostics)
    {
        this.store = store;
        this.diagnostics = diagnostics;
        saved = store.Load();

        Text = "Nighthaven Client Manager";
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(1050, 720);
        MinimumSize = new Size(900, 710);
        AutoScaleMode = AutoScaleMode.Dpi;
        BackColor = Canvas;
        ForeColor = TextColor;

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 3, Padding = new Padding(24) };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 218));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 73));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));

        var title = new Label { Text = "Nighthaven Client Manager", Dock = DockStyle.Fill, TextAlign = ContentAlignment.TopLeft,
            Font = new Font(Font.FontFamily, 22, FontStyle.Bold), ForeColor = Accent };
        layout.Controls.Add(title, 0, 0);
        layout.SetColumnSpan(title, 2);
        layout.Controls.Add(BuildProfiles(), 0, 1);
        layout.Controls.Add(BuildEditor(), 1, 1);
        feedback.ForeColor = QuietText;
        layout.Controls.Add(feedback, 0, 2);
        layout.SetColumnSpan(feedback, 2);
        Controls.Add(layout);

        profiles.SelectedIndexChanged += (_, _) => SelectProfile();
        foreach (var input in new[] { name, executable, workingDirectory, arguments, worldId, worldPort, updaterAddress, updaterPort, updaterPath })
        {
            input.TextChanged += (_, _) => EditorChanged();
        }
        Rebind(saved.FirstOrDefault()?.Id);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!CanDiscard())
        {
            e.Cancel = true;
        }
        else
        {
            activeCheck?.Cancel();
        }
        base.OnFormClosing(e);
    }

    private Control BuildProfiles()
    {
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, BackColor = PanelColor, Padding = new Padding(12), Margin = new Padding(0, 0, 16, 0), RowCount = 3, ColumnCount = 1 };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 31));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        layout.Controls.Add(Label("Local profiles", true), 0, 0);

        profiles.BackColor = Canvas;
        profiles.ForeColor = TextColor;
        profiles.BorderStyle = BorderStyle.FixedSingle;
        profiles.AccessibleName = "Local profiles";
        layout.Controls.Add(profiles, 0, 1);
        var actions = ButtonRow();
        var create = Action("&New");
        create.Click += (_, _) => { if (CanDiscard()) Rebind(null); };
        deleteButton.Click += (_, _) => DeleteProfile();
        actions.Controls.Add(create);
        actions.Controls.Add(deleteButton);
        layout.Controls.Add(actions, 0, 2);
        return layout;
    }

    private Control BuildEditor()
    {
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = PanelColor,
            Padding = new Padding(12), Margin = Padding.Empty, ColumnCount = 3, RowCount = 13 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 140));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 88));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
        AddWide(layout, Label("Profile settings", true), 0);
        AddField(layout, "Profile name", name, 1);
        AddField(layout, "Client executable", executable, 2, BrowseClient);
        AddField(layout, "Working directory", workingDirectory, 3, BrowseDirectory);
        arguments.Multiline = true;
        arguments.ScrollBars = ScrollBars.Vertical;
        arguments.PlaceholderText = "One launch argument per line";
        AddField(layout, "Launch arguments", arguments, 4, height: 68);
        AddField(layout, "World ID", worldId, 5);
        AddField(layout, "World health port", worldPort, 6);
        updaterAddress.PlaceholderText = "127.0.0.1";
        AddField(layout, "Updater address", updaterAddress, 7);
        AddField(layout, "Updater port", updaterPort, 8);
        AddField(layout, "Updater path", updaterPath, 9);

        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        var actions = ButtonRow();
        var save = Action("&Save profile");
        save.Click += (_, _) => SaveProfile();
        checkButton.Click += async (_, _) => await CheckAsync();
        var launch = Action("&Launch client", primary: true);
        launch.Click += (_, _) => LaunchClient();
        var clear = Action("Clear diagnostics");
        clear.Click += (_, _) =>
        {
            ResetDiagnostics();
            feedback.Text = dirty ? "Unsaved profile changes" : "";
        };
        actions.Controls.Add(save);
        actions.Controls.Add(checkButton);
        actions.Controls.Add(clear);
        actions.Controls.Add(launch);
        AddWide(layout, actions, 10);

        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 43));
        AddWide(layout, worldStatus, 11);
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 43));
        AddWide(layout, updaterStatus, 12);
        return layout;
    }

    private void AddField(TableLayoutPanel layout, string description, TextBox field, int row, Action? onBrowse = null, int height = 34)
    {
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
        var label = Label(description);
        layout.Controls.Add(label, 0, row);
        field.AccessibleName = description;
        field.BackColor = Canvas;
        field.ForeColor = TextColor;
        field.Anchor = field.Multiline ? AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right
            : AnchorStyles.Left | AnchorStyles.Right;
        layout.Controls.Add(field, 1, row);
        if (onBrowse is null)
        {
            layout.SetColumnSpan(field, 2);
        }
        else
        {
            var browse = Action("Browse");
            browse.AccessibleName = $"Browse for {description.ToLowerInvariant()}";
            browse.Click += (_, _) => onBrowse();
            layout.Controls.Add(browse, 2, row);
        }
    }

    private static void AddWide(TableLayoutPanel layout, Control control, int row)
    {
        layout.Controls.Add(control, 0, row);
        layout.SetColumnSpan(control, 3);
    }

    private void Rebind(Guid? selected)
    {
        updatingEditor = true;
        profiles.Items.Clear();
        profiles.Items.AddRange(saved);
        profiles.SelectedIndex = Array.FindIndex(saved, profile => profile.Id == selected);
        LoadEditor(profiles.SelectedItem as ClientProfile);
    }

    private void SelectProfile()
    {
        if (updatingEditor) return;
        if (CanDiscard())
        {
            LoadEditor(profiles.SelectedItem as ClientProfile);
        }
        else
        {
            updatingEditor = true;
            profiles.SelectedIndex = Array.FindIndex(saved, profile => profile.Id == editingId);
            updatingEditor = false;
        }
    }

    private void LoadEditor(ClientProfile? profile)
    {
        updatingEditor = true;
        editingId = profile?.Id ?? Guid.NewGuid();
        name.Text = profile?.Name ?? "";
        executable.Text = profile?.Executable ?? "";
        workingDirectory.Text = profile?.WorkingDirectory ?? "";
        arguments.Lines = profile?.Arguments ?? [];
        worldId.Text = profile?.WorldId ?? "";
        worldPort.Text = profile?.WorldHealthPort?.ToString(CultureInfo.InvariantCulture) ?? "";
        updaterPort.Text = profile?.UpdaterPort?.ToString(CultureInfo.InvariantCulture) ?? "";
        updaterAddress.Text = profile?.UpdaterAddress ?? "";
        updaterPath.Text = profile?.UpdaterPath ?? "";
        deleteButton.Enabled = profile is not null;
        dirty = false;
        feedback.Text = profile is null ? "Enter a name to create a local profile." : "";
        ResetDiagnostics();
        updatingEditor = false;
    }

    private void EditorChanged()
    {
        if (updatingEditor) return;
        dirty = true;
        feedback.Text = "Unsaved profile changes";
        ResetDiagnostics();
    }

    private bool CanDiscard() => !dirty || MessageBox.Show(this, "Discard unsaved profile changes?", Text,
        MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;

    private void SaveProfile()
    {
        try
        {
            var profile = ReadEditor();
            var revised = saved.Where(item => item.Id != profile.Id).Append(profile)
                .OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase).ToArray();
            store.Save(revised);
            saved = revised;
            Rebind(profile.Id);
            feedback.Text = "Profile saved";
        }
        catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            feedback.Text = error.Message;
        }
    }

    private void DeleteProfile()
    {
        if (profiles.SelectedItem is not ClientProfile selected || MessageBox.Show(this,
            $"Delete the local profile '{selected.Name}'?", Text, MessageBoxButtons.YesNo,
            MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        try
        {
            var revised = saved.Where(item => item.Id != selected.Id).ToArray();
            store.Save(revised);
            saved = revised;
            Rebind(saved.FirstOrDefault()?.Id);
            feedback.Text = "Profile deleted";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            feedback.Text = error.Message;
        }
    }

    private async Task CheckAsync()
    {
        using var check = new CancellationTokenSource();
        ResetDiagnostics();
        activeCheck = check;
        checkButton.Enabled = false;
        try
        {
            var profile = ReadEditor();
            feedback.Text = "Checking local endpoints…";
            ShowState(worldStatus, "World", OperationalState.Starting, "Checking service…");
            ShowState(updaterStatus, "Updater", OperationalState.Starting, "Checking service…");
            var status = await diagnostics.CheckAsync(profile, check.Token);
            if (activeCheck != check) return;
            WorldResult(worldStatus, "World", status.World);
            WorldResult(updaterStatus, "Updater", status.Updater);
            feedback.Text = "Service check complete";
        }
        catch (Exception error) when (error is InvalidDataException or OperationCanceledException)
        {
            if (activeCheck == check) feedback.Text = error is InvalidDataException ? error.Message : "Service check canceled";
        }
        finally
        {
            if (activeCheck == check)
            {
                activeCheck = null;
                checkButton.Enabled = true;
            }
        }
    }

    private void ResetDiagnostics()
    {
        activeCheck?.Cancel();
        activeCheck = null;
        checkButton.Enabled = true;
        ShowState(worldStatus, "World", OperationalState.Unknown, "Awaiting service check");
        ShowState(updaterStatus, "Updater", OperationalState.Unknown, "Awaiting service check");
    }

    private static void WorldResult(Label label, string service, ServiceResult result)
    {
        var state = result.Availability switch
        {
            Availability.Ready => OperationalState.Ready,
            Availability.NotReady => OperationalState.NotReady,
            Availability.Unavailable => OperationalState.Unavailable,
            _ => OperationalState.Unknown
        };
        ShowState(label, service, state, result.Message);
    }

    private static void ShowState(Label label, string service, OperationalState state, string detail)
    {
        var (name, rgb) = OperationalStatus.Display(state);
        label.ForeColor = Color.FromArgb(unchecked((int)0xff000000) | rgb);
        label.Text = $"{service} · {name} · {detail}";
    }

    private ClientProfile ReadEditor()
    {
        var profile = new ClientProfile(editingId, name.Text.Trim(), executable.Text.Trim(), workingDirectory.Text.Trim(),
            arguments.Lines.Where(line => line.Length != 0).ToArray(), worldId.Text.Trim(),
            ReadPort(worldPort.Text), ReadPort(updaterPort.Text), updaterPath.Text.Trim(),
            string.IsNullOrWhiteSpace(updaterAddress.Text) ? null : updaterAddress.Text.Trim());
        profile.Validate();
        return profile;
    }

    private static int? ReadPort(string value)
    {
        if (value.Length == 0) return null;
        if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var port)) return port;
        throw new InvalidDataException("Enter a numeric port or leave the field blank.");
    }

    private void LaunchClient()
    {
        try
        {
            var start = ReadEditor().PrepareLaunch();
            using var process = Process.Start(start) ?? throw new InvalidOperationException("The client process could not be opened.");
            feedback.Text = $"Client launched · Process {process.Id}";
        }
        catch (Exception error) when (error is InvalidDataException or InvalidOperationException or Win32Exception or IOException)
        {
            feedback.Text = error.Message;
        }
    }

    private void BrowseClient()
    {
        using var dialog = new OpenFileDialog { Title = "Select the client executable", Filter = "Executables (*.exe)|*.exe", CheckFileExists = true };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        executable.Text = dialog.FileName;
        if (workingDirectory.Text.Length == 0) workingDirectory.Text = Path.GetDirectoryName(dialog.FileName)!;
    }

    private void BrowseDirectory()
    {
        using var dialog = new FolderBrowserDialog { Description = "Select the client working directory", ShowNewFolderButton = false };
        if (dialog.ShowDialog(this) == DialogResult.OK) workingDirectory.Text = dialog.SelectedPath;
    }

    private static TextBox Field(int maximum) => new() { MaxLength = maximum, BorderStyle = BorderStyle.FixedSingle };

    private Label Label(string text, bool heading = false) => new() { Text = text, Dock = DockStyle.Fill,
        TextAlign = ContentAlignment.MiddleLeft, ForeColor = heading ? TextColor : QuietText,
        Font = heading ? new Font(Font, FontStyle.Bold) : Font };

    private static Label StatusLabel() => new() { Dock = DockStyle.Fill, BackColor = Canvas,
        TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(9, 0, 5, 0), AutoEllipsis = true };

    private static FlowLayoutPanel ButtonRow() => new() { Dock = DockStyle.Fill, WrapContents = false,
        FlowDirection = FlowDirection.LeftToRight, Margin = Padding.Empty, Padding = new Padding(0, 4, 0, 0) };

    private static Button Action(string text, bool primary = false) => new() { Text = text, AutoSize = true,
        ForeColor = primary ? Canvas : TextColor, BackColor = primary ? Accent : Canvas,
        FlatStyle = FlatStyle.Flat, UseVisualStyleBackColor = false, Padding = new Padding(8, 0, 8, 0) };
}
