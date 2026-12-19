using System.Globalization;
using System.Runtime.CompilerServices;

namespace Sensored.UiSupport;

/// <summary>
///  Measures dialog content independently of its viewport, preserving useful editor
///  minima while keeping the action row on screen. Static layout stays in the Designer.
/// </summary>
internal sealed class DialogLayout
{
    private static readonly ConditionalWeakTable<Control, MinimumDemand> s_demands = new();
    private static readonly ConditionalWeakTable<TableLayoutPanel, WrapDemand> s_wrapDemands = new();
    [ThreadStatic]
    private static List<(Control Editor, Size Maximum)>? s_measuredEditors;
    private readonly Form _form;
    private readonly Control _content;
    private readonly Control _actions;
    private readonly bool _sizeToContent;
    private readonly Func<bool>? _preserveSize;
    private readonly ActionTable[] _actionTables;
    private bool _measuring;
    private bool _metricsPending;
    private bool _shown;
    private string? _screenName;

    private DialogLayout(Form form, Control content, Control actions, bool sizeToContent, Func<bool>? preserveSize)
    {
        _form = form;
        _content = content;
        _actions = actions;
        _sizeToContent = sizeToContent;
        _preserveSize = preserveSize;
        _actionTables = DescendantsAndSelf(actions).OfType<TableLayoutPanel>()
            .Where(table => table.Controls.Count > 0 && table.Controls.Cast<Control>().All(child => child is Button))
            .Select(table => new ActionTable(
                table,
                table.Controls.OfType<Button>().OrderBy(table.GetRow).ThenBy(table.GetColumn).ToArray(),
                table.ColumnCount)).ToArray();
        CaptureDemands(form);
        foreach (Control caption in DescendantsAndSelf(form).Where(control => control is Label or ButtonBase or GroupBox))
        {
            caption.TextChanged += OnMetricsChanged;
        }

        form.Load += OnInitialLayout;
        form.Shown += OnShown;
        form.FontChanged += OnMetricsChanged;
        form.DpiChanged += OnDpiChanged;
        form.LocationChanged += OnLocationChanged;
    }

    /// <summary>
    ///  Attaches font/DPI-aware measurement after runtime pages and values have been created.
    ///  Actions must be outside every scrolling content ancestor.
    /// </summary>
    internal static DialogLayout Attach(
        Form form,
        Control content,
        Control actions,
        bool sizeToContent = false,
        Func<bool>? preserveSize = null)
        => new(form, content, actions, sizeToContent, preserveSize);

    private void OnInitialLayout(object? sender, EventArgs e)
        => Fit();

    private void OnShown(object? sender, EventArgs e)
    {
        Fit();
        _shown = true;
    }

    private void OnDpiChanged(object? sender, DpiChangedEventArgs e)
        => OnMetricsChanged(sender, e);

    private void OnMetricsChanged(object? sender, EventArgs e)
    {
        if (_form.IsHandleCreated && !_metricsPending && !_form.IsDisposed)
        {
            _metricsPending = true;
            _form.BeginInvoke(() =>
            {
                _metricsPending = false;
                Fit();
            });
        }
    }

    private void OnLocationChanged(object? sender, EventArgs e)
    {
        if (_shown && !_measuring && Screen.FromControl(_form).DeviceName != _screenName)
        {
            OnMetricsChanged(sender, e);
        }
    }

    /// <summary>
    ///  Refreshes demand after runtime content changes.
    /// </summary>
    internal void Refresh()
        => Fit();

    private void Fit()
        => FitToWorkingArea(Screen.FromControl(_shown ? _form : _form.Owner ?? _form).WorkingArea);

    /// <summary>
    ///  Measures and arranges within an explicit available outer rectangle.
    /// </summary>
    internal void FitToWorkingArea(Rectangle area)
    {
        if (_measuring || _form.IsDisposed)
        {
            return;
        }

        _measuring = true;
        try
        {
            _screenName = Screen.FromRectangle(area).DeviceName;
            Size previousSize = _form.Size;
            Size chrome = _form.Size - _form.ClientSize;
            s_measuredEditors = [];
            Prepare(_form);
            EqualizeActions();
            ReflowActions(area.Width - chrome.Width);
            _form.PerformLayout();

            Size content = _content.GetPreferredSize(Size.Empty);
            Size actions = _actions.GetPreferredSize(Size.Empty) + _actions.Margin.Size;
            int fixedHeight = MeasureOtherFixedRows();
            bool separateActions = !_content.Contains(_actions);
            Size padding = _form.Padding.Size;
            for (Control? parent = _content.Parent; parent is not null && parent != _form; parent = parent.Parent)
            {
                padding += parent.Padding.Size;
            }

            Size actionPadding = _form.Padding.Size;
            for (Control? parent = _actions.Parent; parent is not null && parent != _form; parent = parent.Parent)
            {
                actionPadding += parent.Padding.Size;
            }

            Size desiredClient = new(
                Math.Max(content.Width + _content.Margin.Horizontal, actions.Width) + padding.Width,
                content.Height + _content.Margin.Vertical + padding.Height
                    + (separateActions ? actions.Height + fixedHeight : 0));
            Size desired = desiredClient + chrome;
            if (_preserveSize?.Invoke() == true || ((_shown || _form.Visible) && !_sizeToContent))
            {
                desired = previousSize;
            }
            else if (!_sizeToContent)
            {
                desired = new Size(Math.Max(desired.Width, previousSize.Width), Math.Max(desired.Height, previousSize.Height));
            }

            // Content may scroll in either direction; the command bar may not.
            Size minimum = new(
                Math.Min(area.Width, actions.Width + actionPadding.Width + chrome.Width),
                Math.Min(area.Height, actions.Height + fixedHeight + actionPadding.Height
                    + chrome.Height + _form.Font.Height * 3));
            _form.MinimumSize = minimum;
            _form.MaximumSize = area.Size;
            _form.Size = new Size(
                Math.Clamp(desired.Width, minimum.Width, area.Width),
                Math.Clamp(desired.Height, minimum.Height, area.Height));

            if ((!_form.Visible && _form.StartPosition != FormStartPosition.Manual) || !area.Contains(_form.Bounds))
            {
                Rectangle reference = _form.Owner?.Bounds ?? area;
                _form.Location = new Point(
                    Math.Clamp(reference.Left + (reference.Width - _form.Width) / 2, area.Left, area.Right - _form.Width),
                    Math.Clamp(reference.Top + (reference.Height - _form.Height) / 2, area.Top, area.Bottom - _form.Height));
            }
        }
        finally
        {
            RestoreEditorWidths();
            _measuring = false;
        }
    }

    /// <summary>
    ///  Lets measured editors stretch again. Their text never contributes to the dialog's or a
    ///  viewport's minimum width, so long paths cannot cause horizontal scrolling.
    /// </summary>
    private static void RestoreEditorWidths()
    {
        if (s_measuredEditors is not { } editors)
        {
            return;
        }

        s_measuredEditors = null;
        HashSet<Control> parents = [];
        foreach ((Control editor, Size maximum) in editors)
        {
            editor.MaximumSize = maximum;
            if (editor.Parent is { } parent)
            {
                parents.Add(parent);
            }
        }

        foreach (Control parent in parents)
        {
            parent.PerformLayout();
        }
    }

    private int MeasureOtherFixedRows()
    {
        int height = 0;
        for (Control current = _actions; current.Parent is { } parent; current = parent)
        {
            if (parent is TableLayoutPanel table)
            {
                int currentRow = table.GetRow(current);
                int[] rows = table.GetRowHeights();
                for (int row = 0; row < rows.Length; row++)
                {
                    if ((row < currentRow || row >= currentRow + table.GetRowSpan(current))
                        && (row >= table.RowStyles.Count || table.RowStyles[row].SizeType != SizeType.Percent))
                    {
                        height += rows[row];
                    }
                }
            }
            else
            {
                height += parent.Controls.Cast<Control>()
                    .Where(sibling => sibling != current && (sibling.Visible || !parent.Visible)
                        && sibling.Dock is DockStyle.Top or DockStyle.Bottom)
                    .Sum(sibling => sibling.GetPreferredSize(Size.Empty).Height);
            }

            if (parent == _form)
            {
                break;
            }
        }

        return height;
    }

    private void EqualizeActions()
    {
        Button[] buttons = DescendantsAndSelf(_actions).OfType<Button>().Where(button => button.Visible).ToArray();
        if (buttons.Length == 0)
        {
            return;
        }

        Size largest = new(
            buttons.Max(button => button.GetPreferredSize(Size.Empty).Width),
            buttons.Max(button => button.GetPreferredSize(Size.Empty).Height));
        foreach (Button button in buttons)
        {
            button.MinimumSize = largest;
        }
    }

    private void ReflowActions(int availableWidth)
    {
        foreach (ActionTable group in _actionTables)
        {
            int insets = 0;
            for (Control? control = group.Table; control is not null; control = control.Parent)
            {
                insets += control.Padding.Horizontal + control.Margin.Horizontal;
                if (control == _form)
                {
                    break;
                }
            }

            int cellWidth = group.Buttons.Max(button => button.MinimumSize.Width + button.Margin.Horizontal);
            int columns = Math.Clamp((availableWidth - insets) / Math.Max(1, cellWidth), 1, group.Columns);
            int rows = (group.Buttons.Length + columns - 1) / columns;
            group.Table.SuspendLayout();
            group.Table.ColumnStyles.Clear();
            group.Table.RowStyles.Clear();
            group.Table.ColumnCount = columns;
            group.Table.RowCount = rows;
            for (int column = 0; column < columns; column++)
            {
                group.Table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / columns));
            }

            for (int row = 0; row < rows; row++)
            {
                group.Table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            }

            for (int index = 0; index < group.Buttons.Length; index++)
            {
                group.Table.SetCellPosition(group.Buttons[index], new TableLayoutPanelCellPosition(index % columns, index / columns));
            }

            group.Table.ResumeLayout(performLayout: true);
        }
    }

    private static void Prepare(Control control)
    {
        MinimumDemand demand = s_demands.GetValue(control, CaptureDemand);
        Size baseline = new(
            (int)Math.Ceiling(demand.Size.Width * (double)control.DeviceDpi / demand.Dpi),
            (int)Math.Ceiling(demand.Size.Height * (double)control.DeviceDpi / demand.Dpi));
        Size minimum = baseline;
        int textWidth = TextRenderer.MeasureText("00000000000000000000", control.Font).Width;
        int lineHeight = control.Font.Height;

        switch (control)
        {
            case UpDownBase editor:
                editor.AutoSize = false;
                Size preferred = editor.GetPreferredSize(Size.Empty);
                int width = preferred.Width;
                if (editor is NumericUpDown numeric)
                {
                    string format = (numeric.ThousandsSeparator ? "N" : "F")
                        + numeric.DecimalPlaces.ToString(CultureInfo.InvariantCulture);
                    string lower = numeric.Hexadecimal
                        ? ((System.Numerics.BigInteger)numeric.Minimum).ToString("X", CultureInfo.CurrentCulture)
                        : numeric.Minimum.ToString(format, CultureInfo.CurrentCulture);
                    string upper = numeric.Hexadecimal
                        ? ((System.Numerics.BigInteger)numeric.Maximum).ToString("X", CultureInfo.CurrentCulture)
                        : numeric.Maximum.ToString(format, CultureInfo.CurrentCulture);
                    width = Math.Max(
                        TextRenderer.MeasureText(lower, editor.Font).Width,
                        TextRenderer.MeasureText(upper, editor.Font).Width);
                }
                else if (editor is DomainUpDown domain)
                {
                    width = domain.Items.Cast<object>().Select(item =>
                        TextRenderer.MeasureText(item.ToString(), editor.Font).Width).DefaultIfEmpty(textWidth).Max();
                }

                minimum = new Size(
                    Math.Max(baseline.Width, width + control.LogicalToDeviceUnits(28)),
                    Math.Max(baseline.Height, editor.PreferredHeight));
                editor.Height = minimum.Height;
                break;

            case MaskedTextBox masked:
                minimum = new Size(
                    Math.Max(baseline.Width, Math.Max(textWidth, TextRenderer.MeasureText(masked.Mask, masked.Font).Width)
                        + control.LogicalToDeviceUnits(12)),
                    Math.Max(baseline.Height, masked.PreferredHeight));
                break;

            case TextBoxBase text:
                minimum = new Size(
                    Math.Max(baseline.Width, textWidth),
                    Math.Max(baseline.Height, text.Multiline ? lineHeight * 6 : text.PreferredHeight));
                break;

            case ComboBox combo:
                int itemWidth = combo.Items.Cast<object>()
                    .Select(item => TextRenderer.MeasureText(combo.GetItemText(item), combo.Font).Width)
                    .DefaultIfEmpty(textWidth).Max();
                minimum = new Size(
                    Math.Max(baseline.Width, itemWidth + control.LogicalToDeviceUnits(28)),
                    Math.Max(baseline.Height, combo.PreferredHeight));
                break;

            case DateTimePicker picker:
                string sample = picker.Format == DateTimePickerFormat.Custom
                    ? DateTime.Now.ToString(picker.CustomFormat, CultureInfo.CurrentCulture)
                    : DateTime.Now.ToString(picker.Format == DateTimePickerFormat.Time ? "T" : "D", CultureInfo.CurrentCulture);
                minimum = new Size(
                    Math.Max(baseline.Width, TextRenderer.MeasureText(sample, picker.Font).Width + control.LogicalToDeviceUnits(36)),
                    Math.Max(baseline.Height, picker.PreferredHeight));
                break;

            case ListBox or ListView or TreeView or DataGridView:
                minimum = new Size(Math.Max(baseline.Width, textWidth * 2), Math.Max(baseline.Height, lineHeight * 8));
                break;
        }

        if (control is not Form)
        {
            control.MinimumSize = minimum;
        }

        // A TextBox reports its whole text as preferred width; measure only its useful minimum.
        if (control is TextBoxBase && s_measuredEditors is { } measured)
        {
            measured.Add((control, control.MaximumSize));
            control.MaximumSize = new Size(minimum.Width, 0);
        }
        if (control is not UpDownBase && (control is ContainerControl or Panel or GroupBox or TabControl))
        {
            foreach (Control child in control.Controls)
            {
                Prepare(child);
            }
        }

        // A docked/anchored child otherwise reports only its already-constrained viewport.
        // Measure the cells' minima, not table.GetPreferredSize: that echoes stretched editor bounds
        // and unwrapped captions back as a minimum, which AutoScale then multiplies on every font/DPI change.
        if (control is TableLayoutPanel table && GetScrollingAncestor(control) is { } scrollingAncestor)
        {
            table.PerformLayout();
            int available = AvailableWidth(table, scrollingAncestor) - table.Padding.Horizontal;
            Size cells = MeasureCells(table, Math.Max(1, available));
            FitWrappedHeight(
                table,
                scrollingAncestor,
                new Size(
                    Math.Max(minimum.Width, cells.Width),
                    Math.Max(minimum.Height, cells.Height)));
        }

        if (control is ScrollableControl { AutoScroll: true } viewport)
        {
            UpdateScrollMinimum(viewport);
        }
    }

    /// <summary>
    ///  Adds the height that wrapped captions need at the viewport's current width to the cell minima.
    /// </summary>
    private static void FitWrappedHeight(TableLayoutPanel table, ScrollableControl viewport, Size minimum)
    {
        int width = Math.Max(minimum.Width, AvailableWidth(table, viewport));
        s_wrapDemands.AddOrUpdate(table, new WrapDemand(minimum, width));
        table.MinimumSize = minimum;
        int height = table.GetPreferredSize(new Size(width, 0)).Height;
        table.MinimumSize = new Size(minimum.Width, Math.Max(minimum.Height, height));
    }

    private static int AvailableWidth(Control table, ScrollableControl viewport)
        => viewport.ClientSize.Width - viewport.Padding.Horizontal - table.Margin.Horizontal;

    private static void UpdateScrollMinimum(ScrollableControl viewport)
    {
        MinimumDemand original = s_demands.GetValue(viewport, CaptureDemand);
        Size minimum = new(
            (int)Math.Ceiling(original.ScrollSize.Width * (double)viewport.DeviceDpi / original.Dpi),
            (int)Math.Ceiling(original.ScrollSize.Height * (double)viewport.DeviceDpi / original.Dpi));
        foreach (Control child in viewport.Controls)
        {
            if (!child.Visible && viewport.Visible)
            {
                continue;
            }

            minimum = new Size(
                Math.Max(minimum.Width, child.MinimumSize.Width + child.Margin.Horizontal + viewport.Padding.Horizontal),
                Math.Max(minimum.Height, child.MinimumSize.Height + child.Margin.Vertical + viewport.Padding.Vertical));
        }

        // WinForms ignores Dock=Fill children when discovering a scrolling extent.
        if (viewport.AutoScrollMinSize != minimum)
        {
            viewport.AutoScrollMinSize = minimum;
        }
    }

    private static Size MeasureCells(TableLayoutPanel table, int availableWidth)
    {
        int[] widths = new int[table.ColumnCount];
        int[] heights = new int[table.RowCount];
        List<(Control Child, TableLayoutPanelCellPosition Position, Size Preferred)> wrappingContent = [];
        foreach (Control child in table.Controls.Cast<Control>()
            .OrderBy(table.GetColumnSpan).ThenBy(table.GetRowSpan))
        {
            if (!child.Visible && table.Visible)
            {
                continue;
            }

            TableLayoutPanelCellPosition position = table.GetPositionFromControl(child);
            if (position.Column < 0 || position.Row < 0)
            {
                continue;
            }

            Size preferred = child.AutoSize ? child.GetPreferredSize(Size.Empty) : child.MinimumSize;

            // Text and flow rows in a Percent (value) column can wrap: measure them last, against the width
            // left beside the other columns, never with their unwrapped single-line or Designer MaximumSize width.
            if (child is Label { AutoSize: true } or FlowLayoutPanel { AutoSize: true, WrapContents: true }
                && SpansPercentColumn(table, position.Column, table.GetColumnSpan(child)))
            {
                wrappingContent.Add((child, position, preferred));
                continue;
            }

            Reserve(widths, heights, table, child, position, preferred);
        }

        foreach ((Control wrapping, TableLayoutPanelCellPosition position, Size preferred) in wrappingContent)
        {
            int span = table.GetColumnSpan(wrapping);
            int otherColumns = widths
                .Where((_, column) => column < position.Column || column >= position.Column + span)
                .Sum();
            int cellWidth = Math.Max(1, availableWidth - otherColumns - wrapping.Margin.Horizontal);

            // Width demand is only the unbreakable part (longest word, widest flow item); the current cell
            // width would otherwise persist as a minimum after the viewport narrows.
            int unbreakable = wrapping.GetPreferredSize(new Size(2, 0)).Width;
            Size constrained = wrapping.GetPreferredSize(new Size(cellWidth, 0));
            Size wrapped = new(
                Math.Min(preferred.Width, Math.Min(unbreakable, constrained.Width)),
                Math.Max(preferred.Height, constrained.Height));
            Reserve(widths, heights, table, wrapping, position, wrapped);
        }

        return new Size(widths.Sum() + table.Padding.Horizontal, heights.Sum() + table.Padding.Vertical);
    }

    private static bool SpansPercentColumn(TableLayoutPanel table, int column, int span)
    {
        for (int index = column; index < Math.Min(table.ColumnStyles.Count, column + span); index++)
        {
            if (table.ColumnStyles[index].SizeType == SizeType.Percent)
            {
                return true;
            }
        }

        return false;
    }

    private static void Reserve(
        int[] widths,
        int[] heights,
        TableLayoutPanel table,
        Control child,
        TableLayoutPanelCellPosition position,
        Size preferred)
    {
        Size demand = new(
            Math.Max(preferred.Width, child.MinimumSize.Width) + child.Margin.Horizontal,
            Math.Max(preferred.Height, child.MinimumSize.Height) + child.Margin.Vertical);
        ReserveSpan(widths, position.Column, table.GetColumnSpan(child), demand.Width);
        ReserveSpan(heights, position.Row, table.GetRowSpan(child), demand.Height);
    }

    private static void ReserveSpan(int[] sizes, int start, int span, int demand)
    {
        int end = Math.Min(sizes.Length, start + span);
        int available = 0;
        for (int index = start; index < end; index++)
        {
            available += sizes[index];
        }

        if (end > start && demand > available)
        {
            sizes[end - 1] += demand - available;
        }
    }

    private static ScrollableControl? GetScrollingAncestor(Control control)
    {
        for (Control? parent = control.Parent; parent is not null && parent is not Form; parent = parent.Parent)
        {
            if (parent is ScrollableControl { AutoScroll: true } viewport)
            {
                return viewport;
            }
        }

        return null;
    }

    private static void CaptureDemands(Control control)
    {
        s_demands.GetValue(control, CaptureDemand);
        if (control is UpDownBase)
        {
            Prepare(control);
            control.FontChanged += OnEditorFontChanged;
        }

        if (control is ScrollableControl { AutoScroll: true } viewport)
        {
            viewport.Layout += OnViewportLayout;
        }

        if (control is not UpDownBase && (control is ContainerControl or Panel or GroupBox or TabControl))
        {
            foreach (Control child in control.Controls)
            {
                CaptureDemands(child);
            }
        }
    }

    private static void OnEditorFontChanged(object? sender, EventArgs e)
    {
        if (sender is UpDownBase editor)
        {
            Prepare(editor);
        }
    }

    private static void OnViewportLayout(object? sender, LayoutEventArgs e)
    {
        if (sender is ScrollableControl viewport)
        {
            // A width change rewraps captions; measure their height again before updating the scroll extent.
            foreach (TableLayoutPanel table in viewport.Controls.OfType<TableLayoutPanel>())
            {
                if (s_wrapDemands.TryGetValue(table, out WrapDemand? demand)
                    && demand.Width != Math.Max(demand.Minimum.Width, AvailableWidth(table, viewport)))
                {
                    FitWrappedHeight(table, viewport, demand.Minimum);
                }
            }

            UpdateScrollMinimum(viewport);
        }
    }

    private static MinimumDemand CaptureDemand(Control control)
        => new(
            control.MinimumSize,
            control.DeviceDpi,
            control is ScrollableControl viewport ? viewport.AutoScrollMinSize : Size.Empty);

    private static IEnumerable<Control> DescendantsAndSelf(Control root)
    {
        yield return root;
        foreach (Control child in root.Controls)
        {
            foreach (Control descendant in DescendantsAndSelf(child))
            {
                yield return descendant;
            }
        }
    }

    private sealed record MinimumDemand(Size Size, int Dpi, Size ScrollSize);

    private sealed record WrapDemand(Size Minimum, int Width);

    private sealed record ActionTable(TableLayoutPanel Table, Button[] Buttons, int Columns);
}
