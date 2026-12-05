using System.Reflection;
using Sensored;
using WarpToolkit.Sensors;
using WarpToolkit.Sensors.Fusion;
using WarpToolkit.Sensors.Payloads;
using WarpToolkit.Sensors.Presentation;
using WarpToolkit.WinForms.Sensors.DirectX;
using WarpToolkit.WinForms.ToolStrips;

namespace Sensored.Tests;

/// <summary>Verifies the compact status contract and explicit unavailable raw readings.</summary>
[Collection(nameof(SensoredUiTestCollection))]
public sealed class SensoredStatusTests
{
    [Theory]
    [InlineData(10f)]
    [InlineData(18f)]
    public void CappedStatusTextCannotPaintIntoItsNeighbor(float points)
        => D2DTestEnvironment.RunOnSta(() =>
        {
            using Font font = new("Segoe UI", points);
            using StatusStrip strip = new() { Font = font };
            using ToolStripStatusLabel label = new()
            {
                AutoSize = false,
                Size = new Size(100, 50),
                Text = "RAW: P+12.34 R-56.78 Y+90.12 KM/H 123",
                TextAlign = ContentAlignment.MiddleLeft
            };
            strip.Items.Add(label);
            strip.CreateControl();
            Assert.True(DashboardStatusRenderer.MeasureTextWidth(label) > label.Width);
            using Bitmap bitmap = new(800, 80);
            using Graphics graphics = Graphics.FromImage(bitmap);
            graphics.Clear(Color.Magenta);
            DashboardStatusRenderer renderer = new();
            renderer.DrawItemText(new ToolStripItemTextRenderEventArgs(
                graphics, label, label.Text, new Rectangle(0, 0, 800, 50), Color.White,
                font, TextFormatFlags.Left | TextFormatFlags.NoClipping));
            for (int x = label.Width; x < bitmap.Width; x++)
            {
                for (int y = 0; y < bitmap.Height; y++)
                {
                    Assert.Equal(Color.Magenta.ToArgb(), bitmap.GetPixel(x, y).ToArgb());
                }
            }
        });

    [Theory]
    [InlineData(SensorServiceState.Stopped, "Stopped")]
    [InlineData(SensorServiceState.Starting, "Starting up...")]
    [InlineData(SensorServiceState.Running, "Running at 100.0 HZ (GPS: 5.0 HZ)")]
    [InlineData(SensorServiceState.Stopping, "Stopping...(sources [2])")]
    public void LifecycleHasStableMeasuredRateAndCleanupFormatting(SensorServiceState state, string expected)
        => Assert.Equal(expected, DashboardStatusText.Session(state, new SensorRateSnapshot(100, 5), "sources", 2));

    [Fact]
    public void RawAttitudeHasSignsAndSpeedUsesKilometersPerHour()
    {
        RawImuPayload imu = new(default, default, default, default, default, -1.25, 2.5, -0.001, default);
        Assert.Equal("RAW: P-1.25 R+2.50 Y+0.00 KM/H 036", DashboardStatusText.Raw(imu, 10));
        Assert.Equal("RAW: P-- R-- Y-- KM/H ---", DashboardStatusText.Raw(null, double.NaN));
        Assert.Equal("RAW: P-- R-- Y-- KM/H ---", DashboardStatusText.Raw(null, -1));
    }

    [Fact]
    public void CleanupDisplaysTheActualWorkInsteadOfAFormatPlaceholder()
        => Assert.Equal("Stopping...(Restoring the GPS receiver. [3])",
            DashboardStatusText.Session(SensorServiceState.Stopping, default,
                "Restoring the GPS receiver.", 3));

    [Fact]
    public void EvaluationStatusItemReflectsStateColourAndFits()
        => D2DTestEnvironment.RunOnSta(() =>
        {
            SensorService service = new(new DelegateSensorSourceFactory(
                "no-hardware",
                _ => new SensorSourceSet(NoSensorImuSource.Instance, NoSensorGpsSource.Instance)));
            try
            {
            using MainForm form = new(service);
            form.CreateControl();
            SymbolStatusStrip strip = Field<SymbolStatusStrip>(form, "_statusStrip");
            strip.Width = 1800;
            SymbolStatusStripCommand button = Field<SymbolStatusStripCommand>(form, "_evaluationStatusButton");
            ToolStripStatusLabel imu = Field<ToolStripStatusLabel>(form, "_imuRateLabel");
            ToolStripStatusLabel spring = Field<ToolStripStatusLabel>(form, "_statusSpring");
            Assert.Equal(strip.Items.IndexOf(imu) + 1, strip.Items.IndexOf(button));
            Assert.Equal(strip.Items.IndexOf(button) + 1, strip.Items.IndexOf(spring));
            Assert.NotNull(button.Symbol);
            Assert.Equal(ToolStripItemDisplayStyle.ImageAndText, button.DisplayStyle);

            AssertStatus(form, button, Sample(EvaluationState.Evaluating, bytesProcessed: 42, bytesTotal: 100), TabletFrameQuality.Green);
            AssertStatus(form, button, Sample(EvaluationState.Paused, EvaluationPauseReason.Driving), TabletFrameQuality.Yellow);
            AssertStatus(form, button, Sample(EvaluationState.Scanning), TabletFrameQuality.Yellow);
            AssertStatus(form, button, Sample(EvaluationState.Faulted, error: "disk full"), TabletFrameQuality.Red);
            AssertStatus(form, button, Sample(EvaluationState.NotRunning), TabletFrameQuality.Unavailable);
            AssertStatus(
                form,
                button,
                Sample(EvaluationState.Idle, generation: 7, pending: 0, failed: 0),
                TabletFrameQuality.Green);

            int opens = 0;
            form.EvaluationStatusOpenRequested += (_, _) => opens++;
            button.PerformClick();
            Assert.Equal(1, opens);

            form.ApplyEvaluationStatus(Sample(EvaluationState.Stopping));
            Assert.False(button.Available);
            ContextMenuStrip menu = Field<ContextMenuStrip>(form, "_evaluationStatusMenu");
            Assert.Equal(
                ["Evaluate recordings now", "Pause", "Resume", "Status…"],
                menu.Items.Cast<ToolStripItem>().Select(item => item.Text).ToArray());
            Assert.All(menu.Items.OfType<SymbolToolStripMenuItem>(), item => Assert.NotNull(item.Symbol));

            button.Available = true;
            button.Text = new string('W', 80);
            typeof(MainForm).GetMethod("FitStatusFields", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(form, null);
            int cap = (int)Math.Round(200d * form.DeviceDpi / 96d);
            Assert.InRange(button.Width, cap - 8, cap);
            }
            finally
            {
                service.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
        });

    private static void AssertStatus(
        MainForm form,
        SymbolStatusStripCommand button,
        EvaluationStatus status,
        TabletFrameQuality quality)
    {
        form.ApplyEvaluationStatus(status);
        Assert.Equal(EvaluationStatusText.Short(status), button.Text);
        Assert.Equal(EvaluationStatusText.Tooltip(status), button.ToolTipText);
        Assert.Equal(
            TabletFrameStatusColors.GetColor(quality, Application.IsDarkModeEnabled),
            button.ForeColor);
        Assert.True(button.Available);
        int cap = (int)Math.Round(200d * form.DeviceDpi / 96d);
        Assert.InRange(button.Width, 1, cap);
    }

    private static EvaluationStatus Sample(
        EvaluationState state,
        EvaluationPauseReason pause = EvaluationPauseReason.None,
        long bytesProcessed = 0,
        long bytesTotal = 0,
        int generation = 0,
        int pending = 1,
        int failed = 0,
        string? error = null)
        => new(
            state,
            pause,
            state == EvaluationState.Evaluating ? "drive-a" : null,
            state == EvaluationState.Evaluating ? 2 : 0,
            state == EvaluationState.Evaluating ? 4 : 0,
            state == EvaluationState.Evaluating ? "part-0002.csv" : null,
            12,
            3,
            pending,
            failed,
            0,
            bytesProcessed,
            bytesTotal,
            25,
            EvaluationPriority.Idle,
            generation,
            generation > 0 ? DateTimeOffset.Parse("2026-03-01T12:00:00Z") : null,
            23.3,
            generation > 0 ? 134.2 : null,
            12,
            4,
            2,
            DateTimeOffset.Parse("2026-03-01T12:00:00Z"),
            1,
            error,
            DateTimeOffset.Parse("2026-03-01T12:00:00Z"));

    private static T Field<T>(object target, string name)
        => (T)target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(target)!;
}
