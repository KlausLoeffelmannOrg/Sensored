using Sensored.TabViews;
using WarpToolkit.ComponentModel;

namespace Sensored;

/// <summary>
///  Shows the live adapter TX/RX tail and records raw OBD2 traffic in its own window.
/// </summary>
internal sealed partial class ObdRawDataForm : Form
{
    private const string BoundsKey = "ObdRawDataForm.Bounds";
    private readonly IUserSettingsService? _settings;

    /// <summary>
    ///  Initializes the window for the Designer.
    /// </summary>
    public ObdRawDataForm()
    {
        InitializeComponent();
    }

    /// <summary>
    ///  Initializes the window and restores its last placement.
    /// </summary>
    /// <param name="owner">The dashboard that owns the raw capture.</param>
    /// <param name="settings">The settings that store the window placement, if any.</param>
    internal ObdRawDataForm(Form owner, IUserSettingsService? settings)
        : this()
    {
        ArgumentNullException.ThrowIfNull(owner);

        _settings = settings;
        Owner = owner;
        Font = owner.Font;
        Icon = owner.Icon;
        DialogBoundsPlacement.Restore(this, settings, BoundsKey);
    }

    /// <summary>
    ///  Gets the raw message view that raises record and stop requests.
    /// </summary>
    internal ObdRawTabView View
        => _rawView;

    /// <inheritdoc/>
    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        DialogBoundsPlacement.Save(this, _settings, BoundsKey);
        base.OnFormClosed(e);
    }
}
