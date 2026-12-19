using System.Reflection;
using Sensored;
using WarpToolkit.WinForms.Sensors.DirectX;

namespace Sensored.Tests;

/// <summary>Checks content-driven dialog sizing, font reuse, and equal-height action rows.</summary>
[Collection(nameof(SensoredUiTestCollection))]
public sealed class SensoredDialogLayoutTests
{
    [Theory]
    [InlineData(10f)]
    [InlineData(18f)]
    [InlineData(24f)]
    [InlineData(36f)]
    public void FuelFillMeasuresInputsAndKeepsActionsOutsideScrollingContent(float points)
        => D2DTestEnvironment.RunOnSta(() =>
        {
            using Font font = new(SystemFonts.MessageBoxFont!.FontFamily, points);
            using FuelFillDialog dialog = new(
                new FuelFillEvent(DateTimeOffset.Now, 20, 70),
                WarpToolkit.WinForms.DirectX.Gauges.D2DFuelUnit.Liters);
            dialog.Font = font;
            dialog.ShowInTaskbar = false;
            dialog.Opacity = 0;
            dialog.Show();
            Application.DoEvents();

            Panel viewport = Find<Panel>(dialog, "_contentViewport");
            TableLayoutPanel content = Find<TableLayoutPanel>(dialog, "_layout");
            TableLayoutPanel footer = Find<TableLayoutPanel>(dialog, "_footerPanel");
            Assert.False(dialog.AutoSize);
            Assert.False(dialog.AutoScroll);
            Assert.True(viewport.AutoScroll);
            Assert.Same(dialog, footer.Parent);
            Assert.True(content.Width >= content.MinimumSize.Width);
            Assert.True(content.Width <= viewport.ClientSize.Width,
                $"Content {content.Width} is wider than its viewport {viewport.ClientSize.Width}.");
            Assert.True(content.Width > dialog.Font.Height * 12);
            AssertContentFits(content);
            AssertNumericEditorsFit(dialog);
            Assert.True(dialog.ClientRectangle.Contains(footer.Bounds));

            Find<CheckBox>(dialog, "_waitForPeakCheckBox").Checked = true;
            Application.DoEvents();
            AssertContentFits(content);
            Assert.True(viewport.AutoScrollMinSize.Width >= content.MinimumSize.Width);

            dialog.Size = new Size(
                Math.Max(dialog.MinimumSize.Width, 540),
                Math.Max(dialog.MinimumSize.Height, 300));
            dialog.PerformLayout();
            Rectangle fixedBounds = footer.Bounds;
            viewport.ScrollControlIntoView(Find<NumericUpDown>(dialog, "_amountUpDown"));
            Application.DoEvents();
            Assert.Equal(fixedBounds, footer.Bounds);
            Assert.True(dialog.ClientRectangle.Contains(footer.Bounds));
            AssertContentFits(content);
            AssertNumericEditorsFit(dialog);
            Assert.True(footer.Top >= viewport.Bottom);
            Assert.All(footer.Controls.OfType<TableLayoutPanel>().SelectMany(panel => panel.Controls.OfType<Button>()),
                button => Assert.True(button.Height >= button.GetPreferredSize(Size.Empty).Height));
        });

    [Theory]
    [InlineData(10f)]
    [InlineData(18f)]
    [InlineData(24f)]
    [InlineData(36f)]
    public void AllOptionsPagesPreserveContentDemandInSmallViewports(float points)
        => D2DTestEnvironment.RunOnSta(() =>
        {
            using Font font = new(SystemFonts.MessageBoxFont!.FontFamily, points);
            using OptionsDialog dialog = new(DemoOptions.Default, bluetoothScanner: new EmptyBluetoothScanner());
            dialog.Font = font;
            dialog.ShowInTaskbar = false;
            dialog.Opacity = 0;
            dialog.Show();
            Application.DoEvents();
            dialog.Size = new Size(Math.Max(720, dialog.MinimumSize.Width), Math.Max(500, dialog.MinimumSize.Height));
            TabControl tabs = Find<TabControl>(dialog, "_tabControl");
            Control footer = FindControl(dialog, "_buttonPanel")!;

            foreach (TabPage page in tabs.TabPages)
            {
                tabs.SelectedTab = page;
                Application.DoEvents();
                AssertContentFits(page);
                AssertNumericEditorsFit(page);
                Assert.True(dialog.ClientRectangle.Contains(
                    dialog.RectangleToClient(footer.RectangleToScreen(footer.ClientRectangle))), page.Text);
            }

            dialog.Size = dialog.MinimumSize;
            Application.DoEvents();
            AssertContentFits(Find<TableLayoutPanel>(dialog, "_rootLayout"));
        });

    [Theory]
    [InlineData(10f)]
    [InlineData(18f)]
    [InlineData(24f)]
    [InlineData(36f)]
    public void FusionOptionsPagesKeepReadableInputsAndScrollableContent(float points)
        => D2DTestEnvironment.RunOnSta(() =>
        {
            using Font font = new(SystemFonts.MessageBoxFont!.FontFamily, points);
            using WinFormsFusionGauges.WinFormsApp.OptionsDialog dialog = new(new(), font);
            dialog.Opacity = 0;
            dialog.Show();
            Application.DoEvents();
            dialog.Size = new Size(Math.Max(720, dialog.MinimumSize.Width), Math.Max(500, dialog.MinimumSize.Height));
            WarpToolkit.WinForms.Containers.FluentTabControl tabs =
                Field<WarpToolkit.WinForms.Containers.FluentTabControl>(dialog, "_tabs");

            for (int index = 0; index < 4; index++)
            {
                tabs.CurrentTabIndex = index;
                Application.DoEvents();
                Control page = tabs.CurrentTab!;
                AssertContentFits(page);
                AssertNumericEditorsFit(page);
                Control footer = Field<Control>(dialog, "_buttons");
                Assert.True(dialog.ClientRectangle.Contains(footer.Bounds));
                Assert.False(footer.Parent is ScrollableControl { AutoScroll: true });
            }

            dialog.Size = dialog.MinimumSize;
            Application.DoEvents();
            Control actions = Field<Control>(dialog, "_buttons");
            Assert.True(dialog.ClientRectangle.Contains(actions.Bounds));
            Assert.All(actions.Controls.OfType<Button>(),
                button => Assert.True(actions.ClientRectangle.Contains(button.Bounds)));
        });

    [Theory]
    [InlineData(10f)]
    [InlineData(36f)]
    public void RemainingModalSurfacesKeepContentDemandAndPinnedActions(float points)
        => D2DTestEnvironment.RunOnSta(() =>
        {
            using Font font = new(SystemFonts.MessageBoxFont!.FontFamily, points);
            (Func<Form> Create, string Content, string Actions)[] cases =
            [
                (() => new SensorReferenceFrameDialog(default, "Reference", dialogFont: font), "_layout", "_buttonLayout"),
                (() => new WinFormsFusionGauges.WinFormsApp.SessionNameDialog("drive", font), "_layout", "_buttons"),
                (() => new WinFormsFusionGauges.WinFormsApp.MotionCalibrationDialog(), "_layout", "_buttons"),
                (() => new WinFormsFusionGauges.WinFormsApp.CanDiagnosticResultsDialog(), "_layout", "_close"),
                (() => new RoadLearningEvidenceDialog(), "_layout", "_closeButton"),
                (() => new EvaluationStatusDialog(), "_rootLayout", "_buttonLayout"),
                (() => new RawLogViewerDialog(DemoOptions.Default.ReadingFormats, DemoOptions.Default.ToolbarSize),
                    "_contentLayout", "_toolStrip")
            ];
            foreach ((Func<Form> create, string contentName, string actionsName) in cases)
            {
                using Form dialog = create();
                dialog.Font = font;
                dialog.Opacity = 0;
                dialog.Show();
                Application.DoEvents();
                Control content = Field<Control>(dialog, contentName);
                Control actions = Field<Control>(dialog, actionsName);
                AssertContentFits(content);
                AssertNumericEditorsFit(dialog);
                Assert.True(Screen.FromControl(dialog).WorkingArea.Contains(dialog.Bounds), dialog.GetType().Name);
                Assert.True(dialog.ClientRectangle.Contains(actions.Bounds), dialog.GetType().Name);

                dialog.Size = new Size(Math.Max(640, dialog.MinimumSize.Width), Math.Max(400, dialog.MinimumSize.Height));
                Application.DoEvents();
                AssertContentFits(content);
                AssertNumericEditorsFit(dialog);
                Assert.True(dialog.ClientRectangle.Contains(actions.Bounds), dialog.GetType().Name);
                Assert.False(actions.Parent is ScrollableControl { AutoScroll: true });
            }
        });

    [Fact]
    public void MeasurementIsRepeatableAndReflowsTheFooterWithinASmallWorkingArea()
        => D2DTestEnvironment.RunOnSta(() =>
        {
            using Font large = new(SystemFonts.MessageBoxFont!.FontFamily, 36f);
            using Font small = new(SystemFonts.MessageBoxFont!.FontFamily, 10f);
            using FuelFillDialog dialog = new(new FuelFillEvent(DateTimeOffset.Now, 20, 70),
                WarpToolkit.WinForms.DirectX.Gauges.D2DFuelUnit.Liters);
            dialog.Font = small;
            dialog.Opacity = 0;
            dialog.Show();
            Application.DoEvents();
            int originalMinimum = Find<NumericUpDown>(dialog, "_amountUpDown").MinimumSize.Width;
            dialog.Font = large;
            Application.DoEvents();
            AssertNumericEditorsFit(dialog);

            Type policyType = typeof(FuelFillDialog).Assembly.GetType("Sensored.UiSupport.DialogLayout")!;
            Control footer = Field<Control>(dialog, "_footerPanel");
            object policy = Field<object>(dialog, "_dialogLayout");
            MethodInfo fit = policyType.GetMethod("FitToWorkingArea", BindingFlags.Instance | BindingFlags.NonPublic)!;
            Rectangle area = new(0, 0, 360, 520);
            fit.Invoke(policy, [area]);
            dialog.PerformLayout();
            Assert.True(area.Contains(dialog.Bounds));
            Assert.True(dialog.ClientRectangle.Contains(footer.Bounds));
            TableLayoutPanel buttons = Field<TableLayoutPanel>(dialog, "_buttonPanel");
            Assert.True(buttons.RowCount > 1);
            AssertContentFits(buttons);
            Rectangle stable = dialog.Bounds;
            fit.Invoke(policy, [area]);
            Assert.Equal(stable, dialog.Bounds);

            dialog.Font = small;
            Application.DoEvents();
            Assert.Equal(originalMinimum, Find<NumericUpDown>(dialog, "_amountUpDown").MinimumSize.Width);
            AssertNumericEditorsFit(dialog);
        });

    private static T Field<T>(Form form, string name)
        => (T)form.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(form)!;

    private static void AssertContentFits(Control parent)
    {
        foreach (Control child in parent.Controls)
        {
            if (!child.Visible)
            {
                continue;
            }

            if (parent is TableLayoutPanel)
            {
                Assert.True(parent.ClientRectangle.Contains(child.Bounds),
                    $"{parent.Name}: {child.Name} {child.Bounds} exceeds {parent.ClientRectangle}.");
                Control[] siblings = parent.Controls.Cast<Control>()
                    .Where(sibling => sibling != child && sibling.Visible).ToArray();
                Assert.All(siblings, sibling => Assert.False(sibling.Bounds.IntersectsWith(child.Bounds),
                    $"{parent.Name}: {child.Name} {child.Bounds} overlaps {sibling.Name} {sibling.Bounds}."));
            }
            else if (parent is ScrollableControl { AutoScroll: true } viewport)
            {
                Assert.True(viewport.DisplayRectangle.Size.Width >= child.MinimumSize.Width);
                Assert.True(viewport.DisplayRectangle.Size.Height >= child.MinimumSize.Height);
                Control[] targets = Leaves(child)
                    .Where(control => control.Visible
                        && control.Width <= viewport.ClientSize.Width
                        && control.Height <= viewport.ClientSize.Height).ToArray();
                if (targets.Length > 0)
                {
                    Control[] edges =
                    [
                        targets.MaxBy(control => control.Parent!.RectangleToScreen(control.Bounds).Right)!,
                        targets.MaxBy(control => control.Parent!.RectangleToScreen(control.Bounds).Bottom)!
                    ];
                    foreach (Control target in edges)
                    {
                        viewport.ScrollControlIntoView(target);
                        Rectangle bounds = viewport.RectangleToClient(target.Parent!.RectangleToScreen(target.Bounds));
                        Assert.True(viewport.ClientRectangle.Contains(bounds),
                            $"{target.Name} {bounds} cannot be scrolled into {viewport.ClientRectangle}.");
                    }
                }
            }

            if (child is ContainerControl or Panel or GroupBox)
            {
                AssertContentFits(child);
            }
        }
    }

    private static IEnumerable<Control> Leaves(Control root)
    {
        if (root is UpDownBase or TextBoxBase or ComboBox or ListBox or ListView or TreeView or DataGridView
            || root.Controls.Count == 0)
        {
            yield return root;
            yield break;
        }

        foreach (Control child in root.Controls)
        {
            foreach (Control leaf in Leaves(child))
            {
                yield return leaf;
            }
        }
    }

    private static void AssertNumericEditorsFit(Control root)
    {
        foreach (Control child in root.Controls)
        {
            if (child is NumericUpDown numeric)
            {
                int textWidth = TextRenderer.MeasureText(
                    numeric.Maximum.ToString($"F{numeric.DecimalPlaces}", System.Globalization.CultureInfo.CurrentCulture),
                    numeric.Font).Width;
                Assert.True(numeric.Width >= textWidth + numeric.LogicalToDeviceUnits(20), numeric.Name);
                Assert.True(numeric.Height >= numeric.PreferredHeight, numeric.Name);
                TextBoxBase edit = Assert.Single(numeric.Controls.OfType<TextBoxBase>());
                Assert.True(numeric.ClientRectangle.Contains(edit.Bounds),
                    $"{numeric.Name}: private editor {edit.Bounds} exceeds {numeric.ClientRectangle}.");
            }
            else if (child is ContainerControl or Panel or GroupBox or TabControl)
            {
                AssertNumericEditorsFit(child);
            }
        }
    }

    private sealed class EmptyBluetoothScanner : WarpToolkit.Windows.Bluetooth.IBluetoothDeviceScanner
    {
        public Task<IReadOnlyList<WarpToolkit.Windows.Bluetooth.BluetoothDeviceInfo>> ScanAsync(
            WarpToolkit.Windows.Bluetooth.BluetoothScanOptions options,
            CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<WarpToolkit.Windows.Bluetooth.BluetoothDeviceInfo>>([]);

        public async IAsyncEnumerable<WarpToolkit.Windows.Bluetooth.BluetoothDeviceInfo> WatchAsync(
            WarpToolkit.Windows.Bluetooth.BluetoothScanOptions options,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await Task.CompletedTask;
            yield break;
        }
    }

    [Theory]
    [InlineData(9f)]
    [InlineData(12f)]
    [InlineData(18f)]
    [InlineData(24f)]
    public void CleanupFitsContentAndResizesItsVisibleActionRow(float points)
        => D2DTestEnvironment.RunOnSta(() =>
        {
            using Font font = new(SystemFonts.MessageBoxFont!.FontFamily, points);
            using CleanupProgressForm dialog = new("Finishing sensor cleanup. Please wait.", font);
            dialog.StartPosition = FormStartPosition.Manual;
            dialog.Location = new Point(-20000, -20000);
            dialog.TopMost = false;
            dialog.Show();
            Assert.Equal(points, dialog.Font.SizeInPoints);
            Assert.True(dialog.AutoSize);
            Assert.Equal(AutoSizeMode.GrowAndShrink, dialog.AutoSizeMode);
            TableLayoutPanel layout = Assert.IsType<TableLayoutPanel>(Assert.Single(dialog.Controls.Cast<Control>()));
            Assert.True(layout.AutoSize);
            Assert.Equal(AutoSizeMode.GrowAndShrink, layout.AutoSizeMode);
            Assert.All(layout.RowStyles.Cast<RowStyle>(), row => Assert.Equal(SizeType.AutoSize, row.SizeType));
            TableLayoutPanel buttons = Assert.Single(layout.Controls.OfType<TableLayoutPanel>());

            foreach (var (running, canRetry, count) in new[] { (true, true, 2), (false, true, 3), (false, false, 2) })
            {
                typeof(CleanupProgressForm).GetMethod("ShowActions", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .Invoke(dialog, [running, canRetry]);
                dialog.PerformLayout();
                Assert.True(buttons.AutoSize);
                Assert.Equal(AutoSizeMode.GrowAndShrink, buttons.AutoSizeMode);
                Assert.Equal(count, buttons.ColumnCount);
                Assert.All(buttons.ColumnStyles.Cast<ColumnStyle>(), column =>
                {
                    Assert.Equal(SizeType.Percent, column.SizeType);
                    Assert.InRange(Math.Abs(column.Width - (100f / count)), 0f, 0.0001f);
                });
                Assert.Equal(SizeType.AutoSize, buttons.RowStyles[0].SizeType);
                Button[] actions = buttons.Controls.OfType<Button>().Where(button => button.Visible).ToArray();
                Assert.Equal(count, actions.Length);
                Assert.All(actions, button =>
                {
                    Assert.Equal(points, button.Font.SizeInPoints);
                    Assert.True(button.AutoSize);
                    Assert.Equal(AutoSizeMode.GrowAndShrink, button.AutoSizeMode);
                    Assert.Equal(AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right, button.Anchor);
                    Assert.Equal(actions[0].Height, button.Height);
                    Assert.InRange(Math.Abs(actions[0].Width - button.Width), 0, 1);
                    Assert.True(button.Height >= button.GetPreferredSize(Size.Empty).Height);
                });
                Assert.True(dialog.ClientRectangle.Contains(layout.Bounds));
                Assert.All(layout.Controls.Cast<Control>(), control =>
                    Assert.True(layout.ClientRectangle.Contains(control.Bounds),
                        $"{control.Name} {control.Bounds} exceeds {layout.ClientRectangle}; dialog {dialog.Bounds}."));
            }

            Button first = buttons.Controls.OfType<Button>().First(button => button.Visible);
            int shortHeight = first.Height;
            first.Text = DialogButtonText.WrapCaption("Return to the application after sensor cleanup has failed");
            dialog.PerformLayout();
            Assert.True(first.Height > shortHeight);
            Assert.All(buttons.Controls.OfType<Button>().Where(button => button.Visible),
                button => Assert.Equal(first.Height, button.Height));
            first.Text = "Return to app";
            dialog.PerformLayout();
            Assert.Equal(shortHeight, first.Height);

            typeof(CleanupProgressForm).GetMethod("ShowFailure", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(dialog, [new IOException(new string('x', 160)), false]);
            dialog.PerformLayout();
            Assert.All(layout.Controls.Cast<Control>(), control =>
                Assert.True(layout.ClientRectangle.Contains(control.Bounds)));
        });

    [Fact]
    public void LearningPageRoundTripsEvaluationOptionsAndFitsWhenScaled()
        => D2DTestEnvironment.RunOnSta(() =>
        {
            BackgroundEvaluationOptions original = new()
            {
                Automatic = true,
                RequireAcPower = false,
                IdleMinutes = 17,
                ThrottlePercent = 40,
                Priority = EvaluationPriority.BelowNormal,
                ApplyLearnedModel = false
            };
            using OptionsDialog dialog = new(DemoOptions.Default with { Evaluation = original });
            dialog.StartPosition = FormStartPosition.Manual;
            dialog.Location = new Point(-20000, -20000);
            dialog.TopMost = false;
            int statusRequests = 0;
            dialog.EvaluationStatusRequested += (_, _) => statusRequests++;
            dialog.MinimumSize = Size.Empty;
            dialog.Show();
            dialog.ClientSize = new Size(1100, 800);

            TabPage page = Assert.IsType<TabPage>(FindControl(dialog, "_learningPage"));
            ToolStripItem section = FindToolItem(dialog, "_learningSectionButton")
                ?? throw new InvalidOperationException("The Learning section button was not created.");
            section.PerformClick();
            Assert.Same(page, page.Parent is TabControl tabs ? tabs.SelectedTab : null);
            AssertLearningPageFits(page);

            dialog.Scale(new SizeF(2f, 2f));
            dialog.PerformLayout();
            AssertLearningPageFits(page);

            CheckBox automatic = Find<CheckBox>(page, "_evaluateAutomaticallyCheckBox");
            CheckBox acPower = Find<CheckBox>(page, "_evaluationAcPowerCheckBox");
            NumericUpDown idle = Find<NumericUpDown>(page, "_evaluationIdleMinutes");
            NumericUpDown throttle = Find<NumericUpDown>(page, "_evaluationThrottlePercent");
            ComboBox priority = Find<ComboBox>(page, "_evaluationPriorityComboBox");
            CheckBox apply = Find<CheckBox>(page, "_applyLearnedModelCheckBox");
            Assert.True(automatic.Checked);
            Assert.False(acPower.Checked);
            Assert.Equal(17, idle.Value);
            Assert.Equal(40, throttle.Value);
            Assert.False(apply.Checked);
            Assert.Contains("Below normal", priority.Text, StringComparison.Ordinal);

            automatic.Checked = false;
            acPower.Checked = true;
            idle.Value = 120;
            throttle.Value = 5;
            priority.SelectedIndex = 0;
            apply.Checked = true;
            Find<Button>(page, "_openEvaluationStatusButton").PerformClick();
            Assert.Equal(1, statusRequests);
            Assert.NotEqual(DialogResult.OK, dialog.DialogResult);

            typeof(OptionsDialog).GetMethod("OnAcceptClick", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(dialog, [null, EventArgs.Empty]);
            Assert.Equal(new BackgroundEvaluationOptions
            {
                Automatic = false,
                RequireAcPower = true,
                IdleMinutes = 120,
                ThrottlePercent = 5,
                Priority = EvaluationPriority.Idle,
                ApplyLearnedModel = true
            }, dialog.Options.Evaluation);
        });

    [Fact]
    public void LongTextBoxValuesDoNotWidenOptionsPagesOrCauseHorizontalScrolling()
        => D2DTestEnvironment.RunOnSta(() =>
        {
            using OptionsDialog dialog = new(DemoOptions.Default, bluetoothScanner: new EmptyBluetoothScanner());
            string longPath = @"C:\" + string.Join('\\', Enumerable.Repeat("A very long OneDrive synchronized folder", 12));
            Find<TextBox>(dialog, "_recordingFolderTextBox").Text = longPath;
            Find<TextBox>(dialog, "_routePathTextBox").Text = longPath;
            dialog.ShowInTaskbar = false;
            dialog.Opacity = 0;
            dialog.Show();
            Application.DoEvents();
            TabControl tabs = Find<TabControl>(dialog, "_tabControl");
            Rectangle screen = Screen.FromControl(dialog).WorkingArea;
            Assert.True(dialog.Width < screen.Width, $"Dialog width {dialog.Width} follows text width.");
            foreach (string name in new[] { "_recordingFolderTextBox", "_routePathTextBox" })
            {
                TextBox editor = Find<TextBox>(dialog, name);
                TabPage page = Assert.IsType<TabPage>(Ancestors(editor).OfType<TabPage>().First());
                tabs.SelectedTab = page;
                Application.DoEvents();
                Assert.True(page.AutoScrollMinSize.Width <= page.ClientSize.Width,
                    $"{page.Name} scroll width {page.AutoScrollMinSize.Width} exceeds {page.ClientSize.Width}.");
                Assert.False(page.HorizontalScroll.Visible, page.Name);
                Assert.True(editor.Width > editor.MinimumSize.Width, $"{name} no longer stretches.");
                Assert.True(page.ClientRectangle.Contains(page.RectangleToClient(editor.RectangleToScreen(editor.ClientRectangle))),
                    $"{name} exceeds its page.");
            }
        });

    [Fact]
    public void OptionsPagesDoNotInflateHostedViewsBeyondClientSizeAcrossScaling()
        => D2DTestEnvironment.RunOnSta(() =>
        {
            using Font normal = new(SystemFonts.MessageBoxFont!.FontFamily, 9f);
            using Font doubled = new(normal.FontFamily, normal.Size * 2f);
            using OptionsDialog dialog = new(DemoOptions.Default, bluetoothScanner: new EmptyBluetoothScanner());
            dialog.Font = normal;
            dialog.ShowInTaskbar = false;
            dialog.Opacity = 0;
            dialog.Show();
            Application.DoEvents();
            TabControl tabs = Find<TabControl>(dialog, "_tabControl");
            Dictionary<string, int> initial = AssertHostedViewsWithinPages(tabs, phase: "Initial");

            dialog.Font = doubled;
            Application.DoEvents();
            AssertHostedViewsWithinPages(tabs, phase: "Doubled font");

            dialog.Font = normal;
            Application.DoEvents();
            Dictionary<string, int> roundTripped = AssertHostedViewsWithinPages(tabs, phase: "Round trip");

            // A preferred size that is echoed back as a minimum keeps the scale factor after the round trip.
            foreach ((string name, int width) in initial)
            {
                Assert.True(
                    roundTripped[name] <= width + 8,
                    $"{name} minimum width ratcheted from {width} to {roundTripped[name]}.");
            }
        });

    private static Dictionary<string, int> AssertHostedViewsWithinPages(TabControl tabs, string phase)
    {
        const int tolerance = 2;
        Dictionary<string, int> minimumWidths = [];
        foreach (TabPage page in tabs.TabPages)
        {
            tabs.SelectedTab = page;
            Application.DoEvents();
            int available = page.ClientSize.Width - page.Padding.Horizontal;
            Assert.True(
                page.AutoScrollMinSize.Width <= page.ClientSize.Width + tolerance,
                $"{phase}: {page.Name} scroll width {page.AutoScrollMinSize.Width} exceeds {page.ClientSize.Width}.");
            Assert.False(page.HorizontalScroll.Visible, $"{phase}: {page.Name}");
            foreach (TableLayoutPanel view in page.Controls.OfType<TableLayoutPanel>().Where(view => view.Visible))
            {
                int demand = view.MinimumSize.Width + view.Margin.Horizontal;
                Assert.True(
                    demand <= available + tolerance,
                    $"{phase}: {page.Name}.{view.Name} minimum width {demand} exceeds the host client width {available}.");
                Assert.True(
                    view.Width <= available + tolerance,
                    $"{phase}: {page.Name}.{view.Name} width {view.Width} exceeds the host client width {available}.");
                minimumWidths[$"{page.Name}.{view.Name}"] = view.MinimumSize.Width;
            }
        }

        return minimumWidths;
    }

    private static IEnumerable<Control> Ancestors(Control control)
    {
        for (Control? parent = control.Parent; parent is not null; parent = parent.Parent)
        {
            yield return parent;
        }
    }

    private static void AssertLearningPageFits(TabPage page)
    {
        Assert.True(page.AutoScroll);
        TableLayoutPanel layout = Assert.IsType<TableLayoutPanel>(Assert.Single(page.Controls.Cast<Control>()));
        Assert.True(layout.AutoSize);
        Assert.Equal(AutoSizeMode.GrowAndShrink, layout.AutoSizeMode);
        Assert.All(layout.RowStyles.Cast<RowStyle>(), row => Assert.Equal(SizeType.AutoSize, row.SizeType));
        Assert.Equal(SizeType.AutoSize, layout.ColumnStyles[0].SizeType);
        Assert.Equal(SizeType.Percent, layout.ColumnStyles[1].SizeType);
        layout.PerformLayout();
        Assert.True(layout.Width <= page.ClientSize.Width + 2,
            $"Learning layout width {layout.Width} exceeds page {page.ClientSize.Width}.");
        Assert.False(page.HorizontalScroll.Visible);
        Assert.All(layout.Controls.Cast<Control>(), control =>
        {
            Assert.True(control.Width > 0 && control.Height > 0, control.Name);
            Assert.True(layout.DisplayRectangle.Contains(control.Bounds),
                $"{control.Name} {control.Bounds} exceeds {layout.DisplayRectangle}.");
            Assert.False(string.IsNullOrWhiteSpace(control.Text), control.Name);
        });
    }

    private static T Find<T>(Control root, string name)
        where T : Control
    {
        Control? match = FindControl(root, name);

        return Assert.IsType<T>(match);
    }

    private static Control? FindControl(Control root, string name)
    {
        if (root.Name == name)
        {
            return root;
        }

        foreach (Control child in root.Controls)
        {
            Control? match = FindControl(child, name);
            if (match is not null)
            {
                return match;
            }
        }

        return null;
    }

    private static ToolStripItem? FindToolItem(Control root, string name)
    {
        if (root is ToolStrip strip)
        {
            foreach (ToolStripItem item in strip.Items)
            {
                if (item.Name == name)
                {
                    return item;
                }
            }
        }

        foreach (Control child in root.Controls)
        {
            ToolStripItem? match = FindToolItem(child, name);
            if (match is not null)
            {
                return match;
            }
        }

        return null;
    }
}
