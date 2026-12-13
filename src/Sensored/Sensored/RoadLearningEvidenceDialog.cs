namespace Sensored;

/// <summary>
///  Presents a frozen quiz's evidence in a working-area-constrained modal window.
/// </summary>
internal sealed partial class RoadLearningEvidenceDialog : Form
{
    /// <summary>
    ///  Initializes the dialog for the Designer.
    /// </summary>
    public RoadLearningEvidenceDialog()
    {
        InitializeComponent();
        UiSupport.DialogLayout.Attach(this, _layout, _closeButton);
    }

    internal RoadLearningEvidenceDialog(RoadLearningQuestion question, Font font)
        : this()
    {
        Font = font;
        _heading.Text = $"{RoadConditions.Headline(question.Condition, question.Level)}; {question.Start:T} - {question.End:T}\n"
            + "Percentages are rule-evidence shares, not independent probability gains.\n"
            + "RPM and gyro are context only.";
        foreach (RoadSourceEvidence source in question.Sources)
        {
            _table.Rows.Add(
                source.Abbreviation, source.Sensors, source.Samples, Format(source.Speed),
                Format(source.Acceleration), Format(source.Rpm), Format(source.Vibration), Format(source.Pitch),
                Format(source.AngularRate), $"{source.Contribution:0.0}", source.Explanation);
        }
    }

    private static string Format(double? number)
        => number?.ToString("0.00", System.Globalization.CultureInfo.CurrentCulture) ?? "--";
}
