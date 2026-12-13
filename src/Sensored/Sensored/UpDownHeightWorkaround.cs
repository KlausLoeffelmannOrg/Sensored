using System.Globalization;

namespace Sensored;

/// <summary>
///  Preserves explicit editor dimensions under the .NET 11 up/down sizing regression.
/// </summary>
internal static class UpDownHeightWorkaround
{
    /// <summary>Resets every up/down editor on first show and whenever its font changes.</summary>
    internal static void Attach(Form form)
    {
        AttachEditors(form);
        form.Shown += OnShown;
    }

    private static void AttachEditors(Control parent)
    {
        foreach (Control child in parent.Controls)
        {
            if (child is UpDownBase editor)
            {
                editor.FontChanged += OnEditorFontChanged;
                ResetHeight(editor);
            }

            AttachEditors(child);
        }
    }

    private static void OnShown(object? sender, EventArgs e)
    {
        if (sender is Control root)
        {
            ResetHeights(root);
        }
    }

    private static void ResetHeights(Control parent)
    {
        foreach (Control child in parent.Controls)
        {
            if (child is UpDownBase editor)
            {
                ResetHeight(editor);
            }

            ResetHeights(child);
        }
    }

    private static void OnEditorFontChanged(object? sender, EventArgs e)
    {
        if (sender is UpDownBase editor)
        {
            ResetHeight(editor);
        }
    }

    private static void ResetHeight(UpDownBase editor)
    {
        editor.AutoSize = false;
        if (editor is NumericUpDown numeric)
        {
            string format = (numeric.ThousandsSeparator ? "N" : "F")
                + numeric.DecimalPlaces.ToString(CultureInfo.InvariantCulture);
            int minimumWidth = TextRenderer.MeasureText(
                numeric.Minimum.ToString(format, CultureInfo.CurrentCulture), editor.Font).Width;
            int maximumWidth = TextRenderer.MeasureText(
                numeric.Maximum.ToString(format, CultureInfo.CurrentCulture), editor.Font).Width;
            int width = Math.Max(minimumWidth, maximumWidth)
                + SystemInformation.VerticalScrollBarWidth
                + editor.LogicalToDeviceUnits(12);
            editor.MinimumSize = new Size(Math.Max(width, editor.MinimumSize.Width), editor.PreferredHeight);
            editor.Width = Math.Max(editor.Width, width);
        }

        editor.Height = editor.PreferredHeight;
    }
}
