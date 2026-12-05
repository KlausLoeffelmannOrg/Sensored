using System.Reflection;
using Sensored;
using WarpToolkit.WinForms.Sensors.DirectX;

namespace Sensored.Tests;

/// <summary>Checks content-driven dialog sizing, font reuse, and equal-height action rows.</summary>
[Collection(nameof(SensoredUiTestCollection))]
public sealed class SensoredDialogLayoutTests
{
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
