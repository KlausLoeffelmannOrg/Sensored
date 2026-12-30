using WarpToolkit.ComponentModel;

namespace Sensored;

/// <summary>
///  Selects a car and shared fuel-data folder without guessing identity from an adapter name.
/// </summary>
internal sealed partial class VehicleProfileDialog : Form
{
    private readonly UiSupport.DialogLayout _dialogLayout;
    private string _deviceId = string.Empty;
    private string? _detectedVin;
    private VehicleIdentification? _identification;
    private VehicleProfileStore? _store;
    private readonly IUserSettingsService? _userSettings;
    private bool _restoredBounds;
    private bool _canImportLegacy;

    public VehicleProfileDialog()
    {
        InitializeComponent();
        _dialogLayout = UiSupport.DialogLayout.Attach(this, _content, _footer, sizeToContent: true, preserveSize: () => _restoredBounds);
    }

    internal VehicleProfileDialog(
        string? folder,
        string deviceId,
        VehicleIdentification? identification,
        VehicleProfile? current,
        bool canImportLegacy,
        IUserSettingsService? userSettings = null) : this()
    {
        _deviceId = deviceId;
        _userSettings = userSettings;
        _canImportLegacy = canImportLegacy;
        _detectedVin = identification?.Vin;
        _identification = identification;
        _message.Text = (identification?.Status ?? "Choose the car before recording fuel data.")
            + (identification?.IsComplete == true
                ? string.Empty
                : "\nEnter any manufacturer/model details the car did not report, or pick an existing car.")
            + "\nUse the same OneDrive-synced folder on each tracking device. Configure only while parked.";
        _folder.Text = folder ?? string.Empty;
        _importLegacy.Visible = canImportLegacy;
        try
        {
            ReloadProfiles(current?.Id);
        }
        catch (Exception exception) when (IsStorageError(exception))
        {
            _store = null;
            _message.Text += $"\nCannot read this folder: {exception.Message}\nChoose another folder or repair its files, then Browse again.";
        }
    }

    internal VehicleProfile? Profile { get; private set; }
    internal VehicleProfileStore? Store
        => _store;
    internal bool ImportLegacy
        => _canImportLegacy && _importLegacy.Checked;

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        _restoredBounds = DialogBoundsPlacement.Restore(this, _userSettings, "VehicleProfiles.Bounds");
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        DialogBoundsPlacement.Save(this, _userSettings, "VehicleProfiles.Bounds");
        base.OnFormClosed(e);
    }

    private void ReloadProfiles(Guid? selectedId = null)
    {
        _profiles.Items.Clear();
        _profiles.Items.Add("Create a new car profile");
        _store = string.IsNullOrWhiteSpace(_folder.Text)
            ? null
            : new VehicleProfileStore(_folder.Text, _deviceId);
        if (_store is not null)
        {
            foreach (VehicleProfile profile in _store.LoadProfiles())
            {
                _profiles.Items.Add(profile);
            }
        }

        _profiles.SelectedIndex = 0;
        for (int index = 1; index < _profiles.Items.Count; index++)
        {
            if (_profiles.Items[index] is VehicleProfile profile && profile.Id == selectedId)
            {
                _profiles.SelectedIndex = index;
                break;
            }
        }
    }

    private void OnProfileChanged(object? sender, EventArgs e)
    {
        VehicleProfile? profile = _profiles.SelectedItem as VehicleProfile;
        string? manufacturer = profile?.Manufacturer;
        string? model = profile?.Model;
        _manufacturer.Text = string.IsNullOrWhiteSpace(manufacturer) ? _identification?.Manufacturer ?? string.Empty : manufacturer;
        _model.Text = string.IsNullOrWhiteSpace(model) ? _identification?.Model ?? string.Empty : model;
        _name.Text = profile?.Name ?? _identification?.SuggestedName ?? string.Empty;
        _vin.Text = _detectedVin ?? profile?.Vin ?? string.Empty;
        _vin.ReadOnly = _detectedVin is not null;
    }

    private static bool IsStorageError(Exception exception)
        => exception is IOException or InvalidDataException or UnauthorizedAccessException
            or System.Text.Json.JsonException or ArgumentException or InvalidOperationException;

    private void OnBrowse(object? sender, EventArgs e)
    {
        using FolderBrowserDialog browser = new()
        {
            Description = "Choose the same OneDrive-synced vehicle data folder on each device",
            UseDescriptionForTitle = true,
            SelectedPath = _folder.Text
        };
        if (browser.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        try
        {
            _folder.Text = browser.SelectedPath;
            ReloadProfiles();
        }
        catch (Exception exception) when (IsStorageError(exception))
        {
            _store = null;
            MessageBox.Show(this, exception.Message, "Cannot read vehicle profiles", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void OnSave(object? sender, EventArgs e)
    {
        if (_store is null || string.IsNullOrWhiteSpace(_name.Text))
        {
            MessageBox.Show(this, "Choose a shared data folder and enter a profile name.", "Vehicle profile", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        string? vin = VehicleProfile.NormalizeVin(_vin.Text);
        if (!string.IsNullOrWhiteSpace(_vin.Text) && vin is null)
        {
            MessageBox.Show(this, "A VIN must contain 17 letters/digits, without I, O or Q. Leave it empty if unavailable.", "Vehicle profile", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        VehicleProfile profile = (_profiles.SelectedItem as VehicleProfile ?? new VehicleProfile()) with
        {
            Name = _name.Text.Trim(),
            Manufacturer = _manufacturer.Text.Trim(),
            Model = _model.Text.Trim(),
            Vin = vin
        };
        try
        {
            _store.SaveProfile(profile);
            Profile = profile;
            DialogResult = DialogResult.OK;
        }
        catch (Exception exception) when (IsStorageError(exception))
        {
            MessageBox.Show(this, exception.Message, "Cannot save vehicle profile", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
