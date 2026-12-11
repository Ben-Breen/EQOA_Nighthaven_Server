using System.Security.Authentication;
using System.Security.Cryptography;
using System.Text;
using MySqlConnector;

namespace Nighthaven.GmProvisioning;

internal sealed class ProvisioningForm : Form
{
    private const string ManualProfile = "(Manual connection)";
    private readonly TabControl tabs = new() { Dock = DockStyle.Fill };
    private readonly TabPage connectionPage = new("Connection");
    private readonly TabPage provisionPage = new("Provision");
    private readonly TabPage confirmationPage = new("Confirm");
    private readonly TabPage receiptPage = new("Receipt lookup");
    private readonly Label status = new() { Dock = DockStyle.Fill, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };

    private readonly ConnectionProfileStore profileStore;
    private readonly ProvisioningConnectionProfile manualConnection = new(
        Setting("HOST", "127.0.0.1"), Setting("PORT", "3306"), Setting("USER"),
        Setting("CA"), Setting("SERVER_UUID"), Setting("CLIENT_PFX"));
    private readonly ComboBox profilePicker = Picker("Saved connection profile");
    private readonly Button saveProfile = ActionButton("Save…");
    private readonly Button removeProfile = ActionButton("Remove");
    private readonly TableLayoutPanel profileField;
    private readonly TextBox host = Input("MySQL host");
    private readonly TextBox port = Input("MySQL port");
    private readonly TextBox operatorUsername = Input("MySQL operator username");
    private readonly TextBox ca = Input("Trusted CA file");
    private readonly TextBox serverUuid = Input("Expected server UUID");
    private readonly TextBox certificate = Input("Client certificate file");
    private readonly TextBox operatorPassword = Secret("MySQL password or certificate passphrase", ProvisioningInput.MaximumOperatorPasswordLength);
    private readonly Button connect = ActionButton("Connect");
    private readonly Button disconnect = ActionButton("Disconnect");
    private readonly TableLayoutPanel connectionFields = FormGrid();

    private readonly ComboBox action = Picker("Provisioning action");
    private readonly ComboBox world = Picker("World");
    private readonly TextBox username = Input("Shared account username");
    private readonly TextBox approval = Input("Approval or ticket reference");
    private readonly TextBox password = Secret("Initial account password", ProvisioningInput.MaximumPasswordLength);
    private readonly TextBox confirmationPassword = Secret("Confirm initial account password", ProvisioningInput.MaximumPasswordLength);
    private readonly Button review = ActionButton("Review request");

    private readonly TextBox summary = Readout("Provisioning confirmation");
    private readonly Button submit = ActionButton("Confirm and submit");
    private readonly TextBox receiptId = Input("Request ID");
    private readonly ComboBox savedReceipts = Picker("Saved receipts");
    private readonly SavedReceiptStore receiptStore;
    private readonly TextBox receiptDetails = Readout("Committed receipt");
    private readonly Button lookup = ActionButton("Look up receipt");

    private ProvisioningDatabase? database;
    private Draft? draft;
    private bool busy;
    private bool updatingProfileChoices;

    internal ProvisioningForm(ConnectionProfileStore profileStore, SavedReceiptStore receiptStore)
    {
        this.profileStore = profileStore;
        this.receiptStore = receiptStore;
        profileField = FieldWithButtons(profilePicker, saveProfile, removeProfile);
        Text = "Nighthaven Keyforge — GM Provisioning";
        AccessibleName = Text;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(600, 464);
        MinimumSize = new Size(555, 490);
        Font = new Font("Segoe UI", 10F);

        tabs.TabPages.AddRange([connectionPage, provisionPage, confirmationPage, receiptPage]);
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Padding = new Padding(12) };
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 35));
        layout.Controls.Add(tabs, 0, 0);
        layout.Controls.Add(status, 0, 1);
        Controls.Add(layout);

        BuildConnection();
        BuildProvision();
        BuildConfirmation();
        BuildReceipt();
        KeyforgePalette.Apply(this, connect, review, submit, lookup);
        SetStatus("Connect to the shared account store to begin.");
        LoadProfiles();
        UpdateReceiptChoices(() => receiptStore.Load());
        RefreshControls();
    }

    private void BuildConnection()
    {
        profilePicker.DropDownWidth = 240;
        saveProfile.AccessibleName = "Save connection profile";
        removeProfile.AccessibleName = "Remove saved connection profile";
        AddField(connectionFields, "Saved profile", profileField);
        AddField(connectionFields, "MySQL host", host);
        AddField(connectionFields, "Port", port);
        AddField(connectionFields, "MySQL operator", operatorUsername);
        AddField(connectionFields, "Trusted CA file", FilePicker(ca, "Certificates|*.pem;*.crt;*.cer|All files|*.*"));
        AddField(connectionFields, "Expected server UUID", serverUuid);
        AddField(connectionFields, "Client PFX (optional)", FilePicker(certificate, "Client certificate|*.pfx;*.p12|All files|*.*"));
        AddField(connectionFields, "Password / passphrase", operatorPassword);
        AddWide(connectionFields, Buttons(connect, disconnect), SizeType.AutoSize);
        connectionPage.Controls.Add(connectionFields);
        profilePicker.SelectedIndexChanged += (_, _) =>
        {
            if (!updatingProfileChoices) SelectProfile();
        };
        saveProfile.Click += (_, _) => SaveProfile();
        removeProfile.Click += (_, _) => RemoveProfile();
        connect.Click += async (_, _) => await RunAsync(ConnectAsync, "Verifying TLS and MySQL server identity…");
        disconnect.Click += (_, _) =>
        {
            CloseConnection();
            SetStatus("Disconnected. Connect again to provision or look up a receipt.");
            RefreshControls();
        };
    }

    private SavedConnectionProfile? SelectedProfile => profilePicker.SelectedItem as SavedConnectionProfile;

    private void LoadProfiles()
    {
        SetProfileChoices(null);
        FillConnectionFields(manualConnection);
        WithProfileStore(() =>
        {
            SetProfileChoices(profileStore.Load());
            if (SelectedProfile is { } saved)
            {
                FillConnectionFields(saved.Connection);
                SetStatus($"Profile {saved.Name} loaded. Select Connect when ready.");
            }
        }, "Could not open saved profiles. You can enter the connection settings manually.");
    }

    private void SelectProfile()
    {
        var selected = SelectedProfile;
        FillConnectionFields(selected?.Connection ?? manualConnection);
        CloseConnection();
        receiptDetails.Clear();
        SetStatus(selected is null
            ? "Enter the connection settings and select Connect."
            : $"Profile {selected.Name} loaded. Select Connect when ready.");
        WithProfileStore(() => profileStore.Remember(selected), "Could not remember the selected profile.");
        RefreshControls();
    }

    private void SaveProfile()
    {
        var selected = SelectedProfile;
        var name = PromptForProfileName(selected?.Name);
        if (name is null) return;
        if (string.Equals(name, ManualProfile, StringComparison.OrdinalIgnoreCase))
        {
            SetStatus("Choose a different name for the saved profile.", error: true);
            return;
        }
        var previous = string.Equals(name, selected?.Name, StringComparison.OrdinalIgnoreCase) ? selected : null;
        WithProfileStore(() =>
        {
            var saved = profileStore.Save(name, ReadConnectionFields(), previous);
            SetProfileChoices(saved);
            FillConnectionFields(SelectedProfile!.Connection);
            SetStatus($"Saved connection profile {name}.");
        }, "Could not save the connection profile. Check access to the local profile folder.");
        RefreshControls();
    }

    private void RemoveProfile()
    {
        if (SelectedProfile is not { } selected || MessageBox.Show(this, $"Remove the saved profile “{selected.Name}”?",
            Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
        {
            return;
        }
        WithProfileStore(() =>
        {
            SetProfileChoices(profileStore.Remove(selected));
            FillConnectionFields(manualConnection);
            CloseConnection();
            receiptDetails.Clear();
            SetStatus($"Removed connection profile {selected.Name}.");
        }, "Could not remove the saved profile. Check access to the local profile folder.");
        RefreshControls();
    }

    private void SetProfileChoices(ConnectionProfiles? saved)
    {
        updatingProfileChoices = true;
        profilePicker.BeginUpdate();
        try
        {
            profilePicker.Items.Clear();
            profilePicker.Items.Add(ManualProfile);
            if (saved is not null) profilePicker.Items.AddRange(saved.Profiles);
            profilePicker.SelectedItem = saved?.Find(saved.SelectedName) is { } selected ? selected : ManualProfile;
        }
        finally
        {
            profilePicker.EndUpdate();
            updatingProfileChoices = false;
        }
    }

    private void FillConnectionFields(ProvisioningConnectionProfile profile)
    {
        host.Text = profile.Host;
        port.Text = profile.Port;
        operatorUsername.Text = profile.User;
        ca.Text = profile.Ca;
        serverUuid.Text = profile.ServerUuid;
        certificate.Text = profile.Certificate ?? "";
    }

    private ProvisioningConnectionProfile ReadConnectionFields() =>
        new(host.Text.Trim(), port.Text.Trim(), operatorUsername.Text.Trim(),
            ca.Text.Trim(), serverUuid.Text.Trim(), certificate.Text.Trim());

    private void WithProfileStore(Action operation, string unavailableMessage)
    {
        try
        {
            operation();
        }
        catch (Exception error) when (error is InvalidDataException or ProvisioningConfigurationException)
        {
            SetStatus(error.Message, error: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            SetStatus(unavailableMessage, error: true);
        }
    }

    private string? PromptForProfileName(string? currentName)
    {
        using var dialog = new Form
        {
            Text = "Save connection profile",
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            AutoScaleMode = AutoScaleMode.Dpi,
            ShowInTaskbar = false,
            MinimizeBox = false,
            MaximizeBox = false,
            ClientSize = new Size(434, 103),
            Font = Font
        };
        var name = Input("Profile name", currentName ?? "", ConnectionProfileStore.MaximumNameLength + 1);
        var save = ActionButton("Save");
        save.DialogResult = DialogResult.OK;
        var cancel = ActionButton("Cancel");
        cancel.DialogResult = DialogResult.Cancel;
        var fields = FormGrid();
        fields.ColumnStyles[0].Width = 105;
        AddField(fields, "Profile name", name);
        AddWide(fields, Buttons(save, cancel), SizeType.AutoSize);
        dialog.Controls.Add(fields);
        dialog.AcceptButton = save;
        dialog.CancelButton = cancel;
        KeyforgePalette.Apply(dialog, save);
        return dialog.ShowDialog(this) == DialogResult.OK ? name.Text.Trim() : null;
    }

    private void BuildProvision()
    {
        var fields = FormGrid();
        action.Items.AddRange(["Grant an existing account", "Create a Verified GM account"]);
        action.SelectedIndex = 0;
        world.Items.AddRange([new WorldOption("Grease-Monkey", "grease_monkey"), new WorldOption("Nighthaven", "nighthaven")]);
        AddField(fields, "Action", action);
        AddField(fields, "World", world);
        AddField(fields, "Shared account username", username);
        AddField(fields, "Approval or ticket", approval);
        AddField(fields, "Initial password", password);
        AddField(fields, "Confirm password", confirmationPassword);
        AddWide(fields, Buttons(review), SizeType.AutoSize);
        provisionPage.Controls.Add(fields);
        action.SelectedIndexChanged += (_, _) =>
        {
            password.Clear();
            confirmationPassword.Clear();
            ClearDraft();
            RefreshControls();
        };
        world.SelectedIndexChanged += (_, _) => ClearDraft();
        username.TextChanged += (_, _) => ClearDraft();
        approval.TextChanged += (_, _) => ClearDraft();
        password.TextChanged += (_, _) => ClearDraft();
        confirmationPassword.TextChanged += (_, _) => ClearDraft();
        review.Click += async (_, _) => await RunAsync(ReviewAsync, "Preparing the confirmation…");
    }

    private void BuildConfirmation()
    {
        var fields = FormGrid();
        var back = ActionButton("Back to provision");
        AddWide(fields, summary, SizeType.Percent);
        AddWide(fields, Buttons(back, submit), SizeType.AutoSize);
        confirmationPage.Controls.Add(fields);
        back.Click += (_, _) =>
        {
            ClearDraft();
            tabs.SelectedTab = provisionPage;
        };
        submit.Click += async (_, _) => await RunAsync(SubmitAsync, "Submitting the confirmed request…");
        ClearDraft();
    }

    private void BuildReceipt()
    {
        var fields = FormGrid();
        AddField(fields, "Saved receipts", savedReceipts);
        AddField(fields, "Request ID", receiptId);
        var clearReceipt = ActionButton("Clear result");
        clearReceipt.Click += (_, _) =>
        {
            receiptDetails.Clear();
            SetStatus("Receipt display cleared.");
        };
        AddWide(fields, Buttons(lookup, clearReceipt), SizeType.AutoSize);
        AddWide(fields, receiptDetails, SizeType.Percent);
        receiptPage.Controls.Add(fields);
        receiptId.TextChanged += (_, _) => receiptDetails.Clear();
        savedReceipts.SelectionChangeCommitted += (_, _) =>
        {
            if (savedReceipts.SelectedItem is SavedReceipt saved)
                receiptId.Text = saved.RequestId.ToString("N");
        };
        lookup.Click += async (_, _) => await RunAsync(LookupAsync, "Looking up the committed receipt…");
    }

    private async Task ConnectAsync()
    {
        var profile = ReadConnectionFields();
        ProvisioningDatabase? pending = null;
        try
        {
            if (operatorPassword.TextLength == 0 && string.IsNullOrEmpty(profile.Certificate))
            {
                throw new ProvisioningConfigurationException("Enter the MySQL operator password or select a client PFX.");
            }
            if (operatorPassword.TextLength > ProvisioningInput.MaximumOperatorPasswordLength)
            {
                throw new ProvisioningConfigurationException($"Use at most {ProvisioningInput.MaximumOperatorPasswordLength} characters for the operator credential.");
            }
            pending = ProvisioningDatabase.FromProfile(profile, () => operatorPassword.Text);
            await pending.VerifyConnectionAsync();
            database = pending;
            pending = null;
        }
        finally
        {
            pending?.Dispose();
            operatorPassword.Clear();
        }
        tabs.SelectedTab = receiptId.Text.Length == 0 ? provisionPage : receiptPage;
        SetStatus($"Connected to verified account store {database.Target}.");
    }

    private async Task ReviewAsync()
    {
        if (database is null) throw new ProvisioningConfigurationException("Connect to the account store first.");
        if (world.SelectedItem is not WorldOption choice) throw new ProvisioningConfigurationException("Select the target world.");
        if (!ProvisioningInput.IsUsername(username.Text))
        {
            throw new ProvisioningConfigurationException("Enter a supported shared account username.");
        }
        var ticket = approval.Text.Trim();
        if (!ProvisioningInput.IsApproval(ticket))
        {
            throw new ProvisioningConfigurationException("Enter a valid approval or ticket reference, for example NH-GM_Test-0000001.");
        }

        var create = action.SelectedIndex == 1;
        string? verifier = null;
        if (create)
        {
            var initialPassword = password.Text;
            if (initialPassword.Length is < ProvisioningInput.MinimumPasswordLength or > ProvisioningInput.MaximumPasswordLength)
            {
                throw new ProvisioningConfigurationException($"Use {ProvisioningInput.MinimumPasswordLength}–{ProvisioningInput.MaximumPasswordLength} characters.");
            }
            if (!initialPassword.Equals(confirmationPassword.Text, StringComparison.Ordinal))
            {
                throw new ProvisioningConfigurationException("The passwords differ.");
            }
            password.Clear();
            confirmationPassword.Clear();
            verifier = await Task.Run(() => ProvisioningInput.HashPassword(initialPassword.AsSpan()));
        }
        draft = new Draft(create, username.Text, choice, ticket, verifier);
        summary.Text = $"Action    {(create ? "Create Verified GM account" : "Grant Verified GM status")}" + Environment.NewLine +
            $"Account   {draft.Username}" + Environment.NewLine + $"World     {choice.Label} ({choice.Id})" + Environment.NewLine +
            $"Approval  {draft.Approval}" + Environment.NewLine + $"Server    {database.Target}";
        tabs.SelectedTab = confirmationPage;
        SetStatus("Review the account, world, and approval before submitting.");
    }

    private async Task SubmitAsync()
    {
        if (database is not { } store || draft is not { } request) return;
        draft = null;
        var requestId = Guid.NewGuid();
        receiptId.Text = requestId.ToString("N");
        summary.AppendText(Environment.NewLine + $"Request   {requestId:N}");
        var mayHaveCommitted = false;
        try
        {
            var receipt = await store.ProvisionAsync(requestId, request.Create, request.Username, request.World.Id,
                request.Approval, request.Verifier, () => mayHaveCommitted = true);
            ShowReceipt(receipt, requestId);
        }
        catch (MySqlException error) when (ProvisioningFeedback.Rejection(error.Number) is { } message)
        {
            SetStatus(message, error: true);
            if (error.Number is 1044 or 1045 or 60001) CloseConnection();
        }
        catch (Exception error) when (IsConnectionFailure(error))
        {
            CloseConnection();
            tabs.SelectedTab = receiptPage;
            SetStatus(mayHaveCommitted
                ? "Commit unconfirmed. Reconnect and check this request ID before retrying."
                : "Could not submit the request. Reconnect to the account store.", error: true);
        }
    }

    private async Task LookupAsync()
    {
        if (database is not { } store) return;
        if (!Guid.TryParseExact(receiptId.Text.Trim(), "N", out var requestId))
        {
            throw new ProvisioningConfigurationException("Enter the 32-character request ID.");
        }
        var receipt = await store.ReadReceiptAsync(requestId);
        if (receipt is null)
        {
            receiptDetails.Clear();
            SetStatus("No committed receipt is visible to this operator.", error: true);
            return;
        }
        ShowReceipt(receipt, requestId);
    }

    private async Task RunAsync(Func<Task> operation, string progress)
    {
        if (busy) return;
        busy = true;
        RefreshControls();
        SetStatus(progress);
        try
        {
            await operation();
        }
        catch (ProvisioningConfigurationException error)
        {
            SetStatus(error.Message, error: true);
        }
        catch (MySqlException error) when (error.Number == 1045)
        {
            CloseConnection();
            SetStatus("MySQL rejected the operator credentials or source host.", error: true);
        }
        catch (MySqlException error) when (ProvisioningFeedback.Rejection(error.Number) is { } message)
        {
            if (error.Number is 1044 or 60001) CloseConnection();
            SetStatus(char.ToUpperInvariant(message[0]) + message[1..], error: true);
        }
        catch (EncoderFallbackException)
        {
            SetStatus("The password contains invalid Unicode.", error: true);
        }
        catch (Exception error) when (IsConnectionFailure(error))
        {
            CloseConnection();
            SetStatus("Could not verify or reach the account store. Check TLS and the operator credentials.", error: true);
        }
        finally
        {
            busy = false;
            RefreshControls();
        }
    }

    private void ShowReceipt(ProvisioningReceipt receipt, Guid request)
    {
        var outcome = ProvisioningFeedback.Describe(receipt);
        receiptDetails.Text = $"{char.ToUpperInvariant(outcome[0])}{outcome[1..]}." + Environment.NewLine +
            $"Account ID   {receipt.AccountId}" + Environment.NewLine + $"World     {receipt.WorldId}" +
            Environment.NewLine + $"Request   {request:N}";
        tabs.SelectedTab = receiptPage;
        SetStatus("Committed receipt verified.", ready: true);
        UpdateReceiptChoices(() => receiptStore.Save(new SavedReceipt(request, receipt.WorldId, DateTimeOffset.Now)), request);
    }

    private void UpdateReceiptChoices(Func<SavedReceipt[]> read, Guid? selected = null)
    {
        try
        {
            var receipts = read();
            savedReceipts.Items.Clear();
            savedReceipts.Items.AddRange(receipts);
            savedReceipts.SelectedIndex = Array.FindIndex(receipts, receipt => receipt.RequestId == selected);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException)
        {
            SetStatus(selected.HasValue
                ? "Receipt verified. Local history could not be saved. Copy the request ID."
                : "Could not load saved receipts. You can still look up a request ID.", error: true);
        }
    }

    private void SetStatus(string message, bool error = false, bool ready = false)
    {
        status.Text = message;
        status.ForeColor = SystemInformation.HighContrast ? SystemColors.ControlText :
            error ? KeyforgePalette.Error : ready ? KeyforgePalette.Ready : ForeColor;
    }

    private void ClearDraft()
    {
        draft = null;
        summary.Text = "Review a provisioning request to see its confirmation.";
        submit.Enabled = false;
    }

    private void CloseConnection()
    {
        database?.Dispose();
        database = null;
        operatorPassword.Clear();
        password.Clear();
        confirmationPassword.Clear();
        ClearDraft();
    }

    private void RefreshControls()
    {
        var connected = database is not null;
        tabs.Enabled = !busy;
        foreach (Control field in connectionFields.Controls)
        {
            if (connectionFields.GetColumn(field) == 1 && field != profileField) field.Enabled = !connected;
        }
        profilePicker.Enabled = !connected;
        removeProfile.Enabled = !connected && SelectedProfile is not null;
        connect.Enabled = !connected;
        disconnect.Enabled = connected;
        review.Enabled = connected;
        submit.Enabled = connected && draft is not null;
        lookup.Enabled = connected;
        password.Enabled = confirmationPassword.Enabled = action.SelectedIndex == 1;
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (busy) e.Cancel = true;
        base.OnFormClosing(e);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        CloseConnection();
        base.OnFormClosed(e);
    }

    private static bool IsConnectionFailure(Exception error) => error is MySqlException or IOException or TimeoutException
        or AuthenticationException or UnauthorizedAccessException or CryptographicException or System.Net.Sockets.SocketException;

    private static string Setting(string name, string fallback = "") =>
        Environment.GetEnvironmentVariable("NIGHTHAVEN_GM_DB_" + name) ?? fallback;

    private static TextBox Input(string name, string value = "", int limit = 1024) =>
        new() { AccessibleName = name, Text = value, MaxLength = limit, Dock = DockStyle.Fill };

    private static TextBox Secret(string name, int limit)
    {
        // Allow one extra character so overlong input can be rejected instead of silently accepted.
        var input = Input(name, limit: limit + 1);
        input.UseSystemPasswordChar = true;
        return input;
    }

    private static TextBox Readout(string name) =>
        new() { AccessibleName = name, ReadOnly = true, Multiline = true, Dock = DockStyle.Fill, ScrollBars = ScrollBars.Vertical };

    private static ComboBox Picker(string name) =>
        new() { AccessibleName = name, DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };

    private static Button ActionButton(string text) => new() { Text = text, AutoSize = true, Padding = new Padding(6, 2, 6, 2) };

    private static TableLayoutPanel FormGrid()
    {
        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 0, Padding = new Padding(12), AutoScroll = true
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 190));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        return grid;
    }

    private static void AddField(TableLayoutPanel grid, string title, Control field)
    {
        var row = grid.RowCount++;
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 35));
        grid.Controls.Add(new Label { Text = title, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, row);
        grid.Controls.Add(field, 1, row);
    }

    private static void AddWide(TableLayoutPanel grid, Control control, SizeType size)
    {
        var row = grid.RowCount++;
        grid.RowStyles.Add(new RowStyle(size, size == SizeType.Percent ? 100 : 0));
        grid.Controls.Add(control, 0, row);
        grid.SetColumnSpan(control, 2);
    }

    private static FlowLayoutPanel Buttons(params Button[] buttons)
    {
        var bar = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = false };
        bar.Controls.AddRange(buttons);
        return bar;
    }

    private static Control FilePicker(TextBox text, string filter)
    {
        var browse = ActionButton("Browse…");
        browse.AccessibleName = "Browse for " + text.AccessibleName;
        browse.Click += (_, _) =>
        {
            using var dialog = new OpenFileDialog { Filter = filter, RestoreDirectory = true };
            if (dialog.ShowDialog(text.FindForm()) == DialogResult.OK) text.Text = dialog.FileName;
        };
        return FieldWithButtons(text, browse);
    }

    private static TableLayoutPanel FieldWithButtons(Control input, params Button[] buttons)
    {
        var container = new TableLayoutPanel
        {
            ColumnCount = buttons.Length + 1, RowCount = 1, Dock = DockStyle.Fill, Margin = Padding.Empty
        };
        container.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        container.Controls.Add(input, 0, 0);
        for (var i = 0; i < buttons.Length; i++)
        {
            container.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            container.Controls.Add(buttons[i], i + 1, 0);
        }
        return container;
    }

    private sealed record Draft(bool Create, string Username, WorldOption World, string Approval, string? Verifier);
    private sealed record WorldOption(string Label, string Id)
    {
        public override string ToString() => Label;
    }
}
