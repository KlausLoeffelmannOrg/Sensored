using System.Reflection;
using Sensored.TabViews;
using WarpToolkit.ComponentModel;
using WarpToolkit.Sensors;
using WarpToolkit.WinForms.AppServices;
using WarpToolkit.WinForms.DirectX.Gauges;
using WarpToolkit.Windows.Bluetooth;

namespace Sensored.Tests;

/// <summary>
///  Checks tank-fill detection, capacity learning, consumption integration and their presentation.
/// </summary>
[Collection(nameof(SensoredUiTestCollection))]
public sealed class ConsumptionTests
{
    private static readonly DateTimeOffset Origin = new(2026, 12, 11, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void ReconnectedSessionDoesNotIntegrateFuelOrDistanceAcrossAnOutage()
    {
        ConsumptionTracker tracker = new();
        tracker.Observe(Sample(0, speedKph: 36, rpm: 2000, fuelRate: 3.6));
        tracker.Observe(Sample(1, speedKph: 36, rpm: 2000, fuelRate: 3.6));
        tracker.ObserveDisconnected();
        tracker.Observe(Sample(6, speedKph: 36, rpm: 2000, fuelRate: 3.6));
        tracker.Observe(Sample(7, speedKph: 36, rpm: 2000, fuelRate: 3.6));

        ConsumptionBlock session = Assert.IsType<ConsumptionBlock>(tracker.Session(double.NaN));
        Assert.Equal(Origin, session.Start);
        Assert.Equal(0.02, session.Kilometers, precision: 6);
        Assert.Equal(0.002, session.Liters, precision: 6);
    }

    [Fact]
    public void SloshDoesNotTriggerButASettledRiseReportsOneFill()
    {
        FuelFillDetector detector = new(thresholdPercent: 5d, settleTime: TimeSpan.FromSeconds(60));
        DateTimeOffset time = Origin;
        double[] levels = [40, 40, 40, 52, 40, 40, 40];
        foreach (double level in levels)
        {
            Assert.Null(detector.Observe(time, level));
            time = time.AddSeconds(5);
        }

        Assert.Equal(40d, detector.BaselinePercent);
        Assert.False(detector.IsRising);

        List<FuelFillEvent> fills = [];
        double[] filling = [55, 62, 66, 70, 70, 71, 71, 71];
        foreach (double level in filling)
        {
            if (detector.Observe(time, level) is { } fill)
            {
                fills.Add(fill);
            }

            time = time.AddSeconds(5);
        }

        Assert.Empty(fills);
        Assert.True(detector.IsRising);
        DateTimeOffset settledAfter = time.AddSeconds(60);
        while (time <= settledAfter && fills.Count == 0)
        {
            if (detector.Observe(time, 71) is { } fill)
            {
                fills.Add(fill);
            }

            time = time.AddSeconds(5);
        }

        FuelFillEvent detected = Assert.Single(fills);
        Assert.Equal(40d, detected.BeforePercent);
        Assert.Equal(71d, detected.AfterPercent);
        Assert.Equal(71d, detector.BaselinePercent);
        Assert.Null(detector.Observe(time, 71));
    }

    [Fact]
    public void FillMadeWhileDisconnectedIsDetectedAgainstThePersistedLevel()
    {
        FuelFillDetector detector = new(persistedBaselinePercent: 20d);
        detector.ObserveDisconnected();
        FuelFillEvent? fill = null;
        for (int second = 0; second <= 80 && fill is null; second += 5)
        {
            fill = detector.Observe(Origin.AddSeconds(second), 65d);
        }

        Assert.NotNull(fill);
        Assert.Equal(20d, fill.BeforePercent);
        Assert.Equal(65d, fill.AfterPercent);
        Assert.Equal(45d, fill.RisePercent);
    }

    [Fact]
    public void ARiseThatFallsBackBelowTheThresholdIsNotAFill()
    {
        FuelFillDetector detector = new(persistedBaselinePercent: 40d);
        double[] levels = [48, 48, 48, 41, 41, 41, 41];
        DateTimeOffset time = Origin;
        foreach (double level in levels)
        {
            Assert.Null(detector.Observe(time, level));
            time = time.AddSeconds(5);
        }

        Assert.False(detector.IsRising);
        Assert.Equal(41d, detector.BaselinePercent);
    }

    [Fact]
    public void TwentyMinuteDampedRiseRetainsTheMinimumDateAndPartialFillPeak()
    {
        FuelFillDetector detector = new();
        for (int second = 0; second <= 10; second += 5)
        {
            Assert.Null(detector.Observe(Origin.AddSeconds(second), 30d));
        }

        for (int second = 15; second <= 1215; second += 5)
        {
            double level = 30d + (second - 10) / 120d;
            Assert.Null(detector.Observe(Origin.AddSeconds(second), level));
        }

        Assert.True(detector.IsRising);
        Assert.Equal(30d, detector.BaselinePercent);
        List<FuelFillEvent> fills = [];
        double peak = 30d + 1205d / 120d;
        for (int second = 1220; second <= 1320; second += 5)
        {
            if (detector.Observe(Origin.AddSeconds(second), peak) is { } fill)
            {
                fills.Add(fill);
            }
        }

        FuelFillEvent completed = Assert.Single(fills);
        Assert.Equal(Origin.AddSeconds(10), completed.StartedAt);
        Assert.Equal(30d, completed.BeforePercent);
        Assert.Equal(peak, completed.AfterPercent, 6);
        Assert.True(completed.AfterPercent < 100d);
    }

    [Fact]
    public void FallingAfterAPartialFillRecordsTheZenithNotTheLaterLevel()
    {
        FuelFillDetector detector = new(persistedBaselinePercent: 40d);
        for (int second = 0; second <= 20; second += 5)
        {
            Assert.Null(detector.Observe(Origin.AddSeconds(second), 65d));
        }

        FuelFillEvent? completed = null;
        for (int second = 25; second <= 90 && completed is null; second += 5)
        {
            completed = detector.Observe(Origin.AddSeconds(second), 64.5d);
        }

        Assert.NotNull(completed);
        Assert.Equal(65d, completed.AfterPercent);
        Assert.Equal(65d, detector.BaselinePercent);
        Assert.Null(detector.Observe(Origin.AddSeconds(95), 64.5d));
    }

    [Fact]
    public void QuantizedSlowClimbKeepsItsMinimumThroughPausesLongerThanTheSettleSetting()
    {
        FuelFillDetector detector = new();
        for (int second = 0; second <= 10; second += 5)
        {
            Assert.Null(detector.Observe(Origin.AddSeconds(second), 30d));
        }

        for (int second = 15; second <= 1330; second += 5)
        {
            double level = 30d + Math.Min(10, (second - 10) / 120);
            Assert.Null(detector.Observe(Origin.AddSeconds(second), level));
        }

        Assert.True(detector.IsRising);
        Assert.Equal(30d, detector.BaselinePercent);
        FuelFillEvent? completed = null;
        for (int second = 1335; second <= 1500 && completed is null; second += 5)
        {
            completed = detector.Observe(Origin.AddSeconds(second), 40d);
        }

        Assert.NotNull(completed);
        Assert.Equal(Origin.AddSeconds(125), completed.StartedAt);
        Assert.Equal(30d, completed.BeforePercent);
        Assert.Equal(40d, completed.AfterPercent);
    }

    [Fact]
    public void SmallFurtherRisesRestartTheSettleTimerAndStaleReadingsCannotCompleteAFill()
    {
        FuelFillDetector detector = new(persistedBaselinePercent: 40d);
        for (int second = 0; second <= 120; second += 5)
        {
            Assert.Null(detector.Observe(Origin.AddSeconds(second), 45d + second / 120d));
        }

        Assert.Null(detector.Observe(Origin.AddSeconds(10), 99d));
        Assert.Null(detector.Observe(Origin.AddSeconds(125), double.NaN));
        Assert.Null(detector.Observe(Origin.AddSeconds(125), 101d));
        Assert.True(detector.IsRising);
        Assert.InRange(detector.CaptureState().PeakPercent, 45d, 46d);
    }

    [Fact]
    public void ReportedFillKeepsTheCorrectedStartingLevelUntilTheDampedGaugeCatchesUp()
    {
        FuelFillEvent reported = new(Origin, 30d, 30d) { StartedAt = Origin.AddMinutes(-1) };
        FuelFillDetector detector = new();
        detector.BeginReportedFill(reported);
        for (int second = 0; second <= 120; second += 5)
        {
            Assert.Null(detector.Observe(Origin.AddSeconds(second), 29d));
        }

        Assert.Equal(30d, detector.BaselinePercent);
        FuelFillDetectorState state = detector.CaptureState();
        Assert.True(state.IsReportedFill);
        FuelFillDetector restarted = new(persistedState: state);
        FuelFillEvent? completed = null;
        for (int second = 125; second <= 220 && completed is null; second += 5)
        {
            completed = restarted.Observe(Origin.AddSeconds(second), 32d);
        }

        Assert.NotNull(completed);
        Assert.Equal(30d, completed.BeforePercent);
        Assert.Equal(32d, completed.AfterPercent);
        Assert.Equal(reported.StartedAt, completed.StartedAt);
        Assert.Equal(60d, FuelTank.Unknown.LearnFromFill(1.2d, completed).CapacityLiters);
    }

    [Fact]
    public void TankCapacityIsLearnedFromPlausibleReportsAndOverrideWins()
    {
        FuelFillEvent fill = new(Origin, 20d, 70d);
        FuelTank tank = FuelTank.Unknown.LearnFromFill(30d, fill);
        Assert.Equal(60d, tank.CapacityLiters, 6);
        Assert.Equal(30d, tank.LitersAt(50d), 6);

        tank = tank.LearnFromFill(32d, fill);
        Assert.Equal(62d, tank.LearnedLiters, 6);
        Assert.Same(tank, tank.LearnFromFill(500d, fill));
        Assert.Same(tank, tank.LearnFromFill(30d, new FuelFillEvent(Origin, 50d, 50.5d)));

        tank = tank with { OverrideLiters = 45d };
        Assert.Equal(45d, tank.CapacityLiters);
        Assert.True(double.IsNaN(FuelTank.Unknown.LitersAt(50d)));
    }

    [Fact]
    public void FuelUnitsCycleAndConvertEconomy()
    {
        Assert.Equal(D2DFuelUnit.UsGallons, FuelUnits.Next(D2DFuelUnit.Percent));
        Assert.Equal(D2DFuelUnit.Liters, FuelUnits.Next(D2DFuelUnit.UsGallons));
        Assert.Equal(D2DFuelUnit.Percent, FuelUnits.Next(D2DFuelUnit.Liters));
        Assert.Equal(10d, FuelUnits.Economy(10d, 100d, D2DFuelUnit.Liters), 6);
        Assert.Equal(23.521458d, FuelUnits.Economy(10d, 100d, D2DFuelUnit.UsGallons), 5);
        Assert.True(double.IsNaN(FuelUnits.Economy(1d, 0.01d, D2DFuelUnit.Liters)));
        Assert.Equal("---", FuelUnits.Format(double.NaN));
        Assert.Equal(1.5d.ToString("##0.0"), FuelUnits.Format(1.54d));
    }

    [Fact]
    public void FuelRateIsIntegratedIntoBlocksWithDistanceEconomyAndSportiness()
    {
        ConsumptionTracker tracker = new();
        for (int second = 0; second <= 600; second++)
        {
            tracker.Observe(Sample(second, speedKph: 72, rpm: 2000, fuelRate: 7.2, commanded: 20, actual: 30));
        }

        ConsumptionBlock session = Assert.IsType<ConsumptionBlock>(tracker.Session(double.NaN));
        Assert.Equal(1.2d, session.Liters, 3);
        Assert.Equal(12d, session.Kilometers, 3);
        Assert.Equal(10d, session.Economy(D2DFuelUnit.Liters), 3);
        Assert.Equal(25d, session.SportinessPercent, 6);
        Assert.Equal(ConsumptionSource.FuelRate, session.Source);
        Assert.Equal(TimeSpan.Zero, session.PureBatteryTime);

        IReadOnlyList<ConsumptionBlock> blocks = tracker.Blocks(TimeSpan.FromMinutes(5), double.NaN);
        Assert.Equal(3, blocks.Count);
        Assert.Equal(0.6d, blocks[0].Liters, 2);
        Assert.Equal(TimeSpan.FromMinutes(5), blocks[0].Duration);
        Assert.Equal(Origin.AddMinutes(5), blocks[1].Start);
        Assert.Equal(11, tracker.Blocks(TimeSpan.FromMinutes(1), double.NaN).Count);
    }

    [Fact]
    public void DrivingWithTheEngineStoppedAndABatteryReadingConsumesNoFuel()
    {
        ConsumptionTracker tracker = new();
        for (int second = 0; second <= 120; second++)
        {
            tracker.Observe(Sample(second, speedKph: 30, rpm: 0, battery: 60 - second / 60d));
        }

        ConsumptionBlock session = tracker.Session(60d)!;
        Assert.Equal(0d, session.Liters);
        Assert.Equal(ConsumptionSource.Battery, session.Source);
        Assert.Equal(TimeSpan.FromSeconds(120), session.PureBatteryTime);
        Assert.Equal(60d, session.BatteryStartPercent, 6);
        Assert.Equal(58d, session.BatteryEndPercent, 6);
        Assert.True(double.IsNaN(session.SportinessPercent));
    }

    [Fact]
    public void AirFlowAndFuelLevelFallbacksEstimateFuel()
    {
        ConsumptionTracker airFlow = new();
        for (int second = 0; second <= 60; second++)
        {
            airFlow.Observe(Sample(second, speedKph: 50, rpm: 1500, airFlow: 10));
        }

        ConsumptionBlock flowSession = airFlow.Session(double.NaN)!;
        Assert.Equal(ConsumptionSource.AirFlow, flowSession.Source);
        Assert.Equal(600d / (14.7d * 745d), flowSession.Liters, 6);

        ConsumptionTracker level = new();
        for (int second = 0; second <= 240; second++)
        {
            level.Observe(Sample(second, speedKph: 50, rpm: 1500, level: second < 120 ? 50 : 45));
        }

        ConsumptionBlock levelSession = level.Session(60d)!;
        Assert.Equal(ConsumptionSource.FuelLevel, levelSession.Source);
        Assert.Equal(3d, levelSession.Liters, 6);
        Assert.True(double.IsNaN(level.Session(double.NaN)!.Liters));
    }

    [Fact]
    public void GapsAreNotIntegratedAndResetStartsANewSession()
    {
        ConsumptionTracker tracker = new();
        tracker.Observe(Sample(0, speedKph: 72, rpm: 2000, fuelRate: 36));
        tracker.Observe(Sample(60, speedKph: 72, rpm: 2000, fuelRate: 36));
        Assert.Equal(0d, tracker.Session(double.NaN)!.Kilometers);
        tracker.Reset();
        Assert.False(tracker.HasData);
        Assert.Null(tracker.Session(double.NaN));
    }

    [Fact]
    public void ConsumptionOptionsAndFuelStatePersistAcrossRestart()
    {
        string folder = Path.Combine(Path.GetTempPath(), $"sensored-consumption-{Guid.NewGuid():N}");
        string path = Path.Combine(folder, "settings.json");
        try
        {
            DemoOptions options = DemoOptions.Default with
            {
                Consumption = new ConsumptionOptions
                {
                    FuelUnit = D2DFuelUnit.UsGallons,
                    BlockMinutes = 10,
                    FillThresholdPercent = 7,
                    FillSettleSeconds = 90,
                    TankCapacityOverrideLiters = 55
                }
            };
            using (WinFormsUserSettingsService settings = Settings(path))
            {
                DemoSettings.Save(settings, options);
                DemoSettings.SaveFuelState(settings, 61.5d, 33d);
                FuelFillDetector detector = new();
                for (int second = 0; second <= 10; second += 5)
                {
                    detector.Observe(Origin.AddSeconds(second), 33d);
                }

                for (int second = 15; second <= 55; second += 5)
                {
                    detector.Observe(Origin.AddSeconds(second), 33d + (second - 10) / 30d);
                }

                Assert.True(detector.IsRising);
                settings.Set(DemoSettings.FuelFillDetectorStateKey, detector.CaptureState());
                FuelFillEvent detected = new(Origin.AddMinutes(20), 33d, 63d)
                {
                    StartedAt = Origin.AddSeconds(10)
                };
                settings.Set(DemoSettings.LastDetectedFillKey, detected);
                settings.Set<FuelFillReport[]>(DemoSettings.FuelFillReportsKey,
                    [new FuelFillReport(detected, 18d, Origin.AddMinutes(25))]);
                settings.Set(DemoSettings.PendingFuelFillReportKey,
                    new FuelFillReport(detected, 18d, Origin.AddMinutes(25)));
                settings.Flush();
            }

            using WinFormsUserSettingsService restarted = Settings(path);
            Assert.Equal(options.Consumption, DemoSettings.Load(restarted, DemoOptions.Default).Consumption);
            Assert.Equal((61.5d, 33d), DemoSettings.LoadFuelState(restarted));
            FuelFillDetectorState state = Assert.IsType<FuelFillDetectorState>(
                restarted.Get<FuelFillDetectorState?>(DemoSettings.FuelFillDetectorStateKey, null));
            FuelFillDetector resumed = new(persistedState: state);
            resumed.ObserveDisconnected();
            Assert.Equal(33d, resumed.BaselinePercent);
            FuelFillEvent? completed = null;
            for (int second = 60; second <= 160 && completed is null; second += 5)
            {
                completed = resumed.Observe(Origin.AddSeconds(second), 43d);
            }

            Assert.NotNull(completed);
            Assert.Equal(Origin.AddSeconds(10), completed.StartedAt);
            Assert.Equal(33d, completed.BeforePercent);
            Assert.Equal(43d, completed.AfterPercent);
            Assert.Equal(Origin.AddSeconds(10),
                restarted.Get<FuelFillEvent?>(DemoSettings.LastDetectedFillKey, null)!.StartedAt);
            FuelFillReport report = Assert.Single(restarted.Get(
                DemoSettings.FuelFillReportsKey, Array.Empty<FuelFillReport>()));
            Assert.Equal(18d, report.FilledLiters);
            Assert.Equal(Origin.AddSeconds(10), report.Fill.StartedAt);
            Assert.Equal(report, restarted.Get<FuelFillReport?>(DemoSettings.PendingFuelFillReportKey, null));
            DemoSettings.SaveFuelState(restarted, double.NaN, double.NaN);
            (double learned, double level) = DemoSettings.LoadFuelState(restarted);
            Assert.True(double.IsNaN(learned));
            Assert.True(double.IsNaN(level));
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }

    [Fact]
    public void FuelGaugeShowsVolumeAndDoubleClickOnTheFuelInstrumentRequestsTheNextUnit()
        => D2DTestEnvironment.RunOnSta(() =>
        {
            using ObdTelemetryView view = new() { Size = new Size(360, 520) };
            view.PerformLayout();
            TableLayoutPanel layout = Assert.IsType<TableLayoutPanel>(Assert.Single(view.Controls.Cast<Control>()));
            D2DVehicleGaugePanel gauges = Assert.IsType<D2DVehicleGaugePanel>(Assert.Single(layout.Controls.Cast<Control>()));
            ObdMetric speed = new(0, Origin, ObdReadingStatus.Valid);
            ObdTelemetrySnapshot snapshot = new(true, true, new(speed, speed, speed, speed)
            {
                FuelLevel = new(50, Origin, ObdReadingStatus.Valid),
                Battery = new(80, Origin, ObdReadingStatus.Valid)
            }, "OBD2");

            view.Present(snapshot, Origin, 6000, D2DFuelUnit.Liters, 60d);
            Assert.Equal($"{FuelUnits.Format(30d)} L / 80%", gauges.FuelAndBattery.Readout);
            view.Present(snapshot, Origin, 6000, D2DFuelUnit.UsGallons, double.NaN);
            Assert.StartsWith("--- gal", gauges.FuelAndBattery.Readout);

            int requests = 0;
            view.FuelUnitCycleRequested += () => requests++;
            MethodInfo handler = typeof(ObdTelemetryView).GetMethod(
                "OnGaugesDoubleClick",
                BindingFlags.Instance | BindingFlags.NonPublic)!;
            handler.Invoke(view, [gauges, new MouseEventArgs(MouseButtons.Left, 2, gauges.Width / 2, 5, 0)]);
            Assert.Equal(0, requests);
            handler.Invoke(view, [gauges, new MouseEventArgs(MouseButtons.Left, 2, gauges.Width / 2, gauges.Height - 5, 0)]);
            Assert.Equal(1, requests);
        });

    [Fact]
    public void ConsumptionTabPresentsDecimalAlignedSessionValuesInTheSelectedUnit()
        => D2DTestEnvironment.RunOnSta(() =>
        {
            using ConsumptionTabView view = new();
            ConsumptionTracker tracker = new();
            for (int second = 0; second <= 600; second++)
            {
                tracker.Observe(Sample(second, speedKph: 72, rpm: 2000, fuelRate: 7.2, commanded: 20, actual: 30));
            }

            FuelTank tank = new(60d, 0d);
            view.Present(
                tracker.Blocks(TimeSpan.FromMinutes(5), 60d),
                tracker.Session(60d),
                50d,
                tank,
                D2DFuelUnit.Liters,
                5);
            Assert.Equal(FuelUnits.Format(30d), view.SummaryValue(0));
            Assert.Equal(FuelUnits.Format(60d), view.SummaryValue(1));
            Assert.Equal(FuelUnits.Format(1.2d), view.SummaryValue(2));
            Assert.Equal(FuelUnits.Format(10d), view.SummaryValue(4));
            Assert.Equal(FuelUnits.Format(25d), view.SummaryValue(5));
            Assert.Equal("Fuel rate", view.SummaryValue(7));
            Assert.Equal(3, view.HistogramBlockCount);

            view.Present([], null, double.NaN, FuelTank.Unknown, D2DFuelUnit.UsGallons, 5);
            Assert.Equal("---", view.SummaryValue(0));
            Assert.Equal(0, view.HistogramBlockCount);
        });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ConsumptionSummaryStaysReadableAtItsNarrowestSplitterPosition(bool liveEconomy)
        => D2DTestEnvironment.RunOnSta(() =>
        {
            using Form form = D2DTestEnvironment.CreateOffscreenForm();
            form.AutoScaleMode = AutoScaleMode.Font;
            form.Font = new Font("Segoe UI", 12f);
            form.ClientSize = new Size(964, 420);
            ConsumptionTabView view = new() { Dock = DockStyle.Fill };
            form.Controls.Add(view);
            form.Show();

            SplitContainer split = Field<SplitContainer>(view, "_split");
            Assert.Same(view, split.Parent);
            Assert.Equal(FixedPanel.Panel1, split.FixedPanel);
            Assert.IsType<ConsumptionHistogram>(Assert.Single(split.Panel2.Controls.Cast<Control>()));
            Assert.Same(Field<TableLayoutPanel>(view, "_summaryLayout"), Assert.Single(split.Panel1.Controls.Cast<Control>()));

            view.PresentProfile(null, @"C:\Users\driver\OneDrive\Sensored\Consumption\VeryLongFolderNameWithoutBreaks");
            view.Present([], null, 50d, new FuelTank(60d, 0d), D2DFuelUnit.Liters, 5);

            if (liveEconomy)
            {
                view.PresentInstantaneousEconomy(12.3d, "L/100 km", "Mass air flow");
            }

            int startWidth = 0;
            foreach ((float points, int width) in new[] { (12f, 964), (24f, 1900), (12f, 964) })
            {
                form.Font = new Font("Segoe UI", points);
                form.ClientSize = new Size(width, 420 * (int)(points / 12f));
                split.SplitterDistance = split.Panel1MinSize;
                form.PerformLayout();
                Application.DoEvents();

                Assert.Equal(split.Panel1MinSize, split.SplitterDistance);
                Assert.False(split.Panel1.HorizontalScroll.Visible);
                Assert.Empty(FindOversizedViews(view)
                    .Concat(FindOversizedViews(split.Panel1))
                    .Concat(FindOversizedViews(split.Panel2)));
                AssertSummaryLabelsAreNotClipped(view);

                if (startWidth == 0)
                {
                    startWidth = split.Panel1MinSize;
                }
            }

            // AutoScale rounds the Designer margins (4 -> 10 -> 5 px), so allow that rounding but no
            // growth from a measured width being fed back as a minimum.
            Assert.InRange(split.Panel1MinSize, startWidth - 3, startWidth + startWidth / 20 + 3);
            Assert.True(split.Panel2MinSize >= form.Font.Height * 10);
        });

    [Fact]
    public void ConsumptionSummaryWidthRoundTripsThroughUserSettingsInLogicalPixels()
    {
        string folder = Path.Combine(Path.GetTempPath(), $"sensored-split-{Guid.NewGuid():N}");
        string path = Path.Combine(folder, "settings.json");
        try
        {
            D2DTestEnvironment.RunOnSta(() =>
            {
                using (WinFormsUserSettingsService settings = Settings(path))
                using (Form form = CreateConsumptionHost(out ConsumptionTabView view))
                {
                    view.AttachSettings(settings);
                    Assert.False(settings.TryGet(DemoSettings.ConsumptionSummaryWidthKey, out int _));
                    SplitContainer split = Field<SplitContainer>(view, "_split");

                    // Layout-driven moves must not be persisted as user choices.
                    split.SplitterDistance = split.Panel1MinSize + 20;
                    Assert.False(settings.TryGet(DemoSettings.ConsumptionSummaryWidthKey, out int _));

                    int target = split.Panel1MinSize + 60;
                    split.OnSplitterMoving(new SplitterCancelEventArgs(target, 0, target, 0));
                    split.SplitterDistance = target;
                    split.OnSplitterMoved(new SplitterEventArgs(target, 0, target, 0));
                    Assert.True(settings.TryGet(DemoSettings.ConsumptionSummaryWidthKey, out int saved));
                    Assert.Equal(view.LogicalSummaryWidth, saved);
                    Assert.Equal((int)Math.Round(target * 96d / view.DeviceDpi), saved);
                    settings.Flush();
                }

                using WinFormsUserSettingsService restarted = Settings(path);
                Assert.True(restarted.TryGet(DemoSettings.ConsumptionSummaryWidthKey, out int restoredLogical));
                using (Form form = CreateConsumptionHost(out ConsumptionTabView view))
                {
                    view.AttachSettings(restarted);
                    Assert.InRange(view.LogicalSummaryWidth, restoredLogical - 1, restoredLogical + 1);

                    SplitContainer split = Field<SplitContainer>(view, "_split");
                    Assert.True(view.TryRestoreSummaryWidth(100_000));
                    Assert.Equal(split.Width - split.SplitterWidth - split.Panel2MinSize, split.SplitterDistance);
                    Assert.True(view.TryRestoreSummaryWidth(1));
                    Assert.Equal(split.Panel1MinSize, split.SplitterDistance);
                    Assert.False(view.TryRestoreSummaryWidth(-5));
                }
            });
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }
    [Fact]
    public void OptionsConsumptionPageRoundTripsItsValues()
        => D2DTestEnvironment.RunOnSta(() =>
        {
            using OptionsDialog dialog = new(DemoOptions.Default);
            dialog.StartPosition = FormStartPosition.Manual;
            dialog.Location = new Point(-20000, -20000);
            dialog.Show();
            Field<TabControl>(dialog, "_tabControl").SelectedTab = Assert.IsType<TabPage>(
                dialog.Controls.Find("_consumptionPage", searchAllChildren: true).Single());
            int fillRequests = 0;
            dialog.FuelFillReportRequested += (_, _) => fillRequests++;
            Field<Button>(dialog, "_reportFuelFillButton").PerformClick();
            Assert.Equal(1, fillRequests);
            Assert.NotEqual(DialogResult.OK, dialog.DialogResult);
            dialog.CanReportFuelFill = false;
            Field<Button>(dialog, "_reportFuelFillButton").PerformClick();
            Assert.Equal(1, fillRequests);
            Field<NumericUpDown>(dialog, "_consumptionBlockMinutes").Value = 10;
            Field<NumericUpDown>(dialog, "_fillThresholdPercent").Value = 8;
            Field<NumericUpDown>(dialog, "_fillSettleSeconds").Value = 120;
            Field<NumericUpDown>(dialog, "_tankCapacityLiters").Value = 5;
            Field<CheckBox>(dialog, "_forgetLearnedCapacityCheckBox").Checked = true;
            typeof(OptionsDialog)
                .GetMethod("OnAcceptClick", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(dialog, [null, EventArgs.Empty]);

            Assert.Equal(DialogResult.OK, dialog.DialogResult);
            ConsumptionOptions consumption = dialog.Options.Consumption;
            Assert.Equal(10, consumption.BlockMinutes);
            Assert.Equal(8d, consumption.FillThresholdPercent);
            Assert.Equal(120, consumption.FillSettleSeconds);
            Assert.Equal(0d, consumption.TankCapacityOverrideLiters);
            Assert.True(consumption.ForgetLearnedCapacity);
        });

    [Theory]
    [InlineData(9f)]
    [InlineData(18f)]
    public void NumericEditorsRetainExplicitDimensionsAtLargerFonts(float points)
        => D2DTestEnvironment.RunOnSta(() =>
        {
            using Font font = new(SystemFonts.MessageBoxFont!.FontFamily, points);
            using OptionsDialog options = new(DemoOptions.Default);
            using FuelFillDialog fill = new(new FuelFillEvent(Origin, 20d, 70d), D2DFuelUnit.Liters);
            using SensorReferenceFrameDialog reference = new(default, "Numeric editor sizing");
            using EvaluationStatusDialog evaluation = new();
            using WinFormsFusionGauges.WinFormsApp.AppearanceOptionsView appearance = new();
            using WinFormsFusionGauges.WinFormsApp.SourceOptionsView source = new();
            using WinFormsFusionGauges.WinFormsApp.RecordingOptionsView recording = new();
            Control[] roots = [options, fill, reference, evaluation, appearance, source, recording];
            foreach (Control root in roots)
            {
                root.Font = font;
                root.CreateControl();
                root.PerformLayout();
                foreach (NumericUpDown editor in NumericEditors(root))
                {
                    Assert.False(editor.AutoSize);
                    string maximum = editor.Maximum.ToString(
                        "F" + editor.DecimalPlaces.ToString(System.Globalization.CultureInfo.InvariantCulture),
                        System.Globalization.CultureInfo.CurrentCulture);
                    int contentWidth = TextRenderer.MeasureText(maximum, editor.Font).Width
                        + SystemInformation.VerticalScrollBarWidth;
                    Assert.True(editor.Width >= contentWidth,
                        $"{editor.Name}: width {editor.Width} cannot fit {maximum} ({contentWidth})");
                    Assert.True(editor.Height >= editor.Font.Height,
                        $"{editor.Name}: height {editor.Height} clips font {editor.Font.Height}");
                }
            }
        });

    private static IEnumerable<NumericUpDown> NumericEditors(Control parent)
    {
        foreach (Control child in parent.Controls)
        {
            if (child is NumericUpDown editor)
            {
                yield return editor;
            }

            foreach (NumericUpDown descendant in NumericEditors(child))
            {
                yield return descendant;
            }
        }
    }

    [Fact]
    public void ManualFillReportAcceptsCorrectedLevelsAndDateAndRejectsInvalidAmounts()
        => D2DTestEnvironment.RunOnSta(() =>
        {
            FuelFillEvent suggestion = new(Origin.AddMinutes(20), 20d, 70d)
            {
                StartedAt = Origin
            };
            using FuelFillDialog dialog = new(suggestion, D2DFuelUnit.Liters);
            NumericUpDown before = Field<NumericUpDown>(dialog, "_beforeUpDown");
            NumericUpDown after = Field<NumericUpDown>(dialog, "_afterUpDown");
            NumericUpDown amount = Field<NumericUpDown>(dialog, "_amountUpDown");
            Button accept = Field<Button>(dialog, "_okButton");
            Assert.Equal(20m, before.Value);
            Assert.Equal(70m, after.Value);
            Assert.False(accept.Enabled);

            before.Value = 30m;
            after.Value = 75m;
            amount.Value = 27m;
            DateTimeOffset correctedStart = Origin.AddMinutes(-5);
            Field<DateTimePicker>(dialog, "_startedAtPicker").Value = correctedStart.LocalDateTime;
            Assert.True(accept.Enabled);
            FuelFillEvent reported = dialog.GetFill();
            Assert.Equal(30d, reported.BeforePercent);
            Assert.Equal(75d, reported.AfterPercent);
            Assert.Equal(correctedStart, reported.StartedAt);
            Assert.Equal(60d, FuelTank.Unknown.LearnFromFill(dialog.FilledLiters, reported).CapacityLiters);
            Assert.Contains("60", Field<Label>(dialog, "_capacityLabel").Text);

            amount.Value = 500m;
            Assert.False(accept.Enabled);
            amount.Value = 27m;
            after.Value = before.Value;
            Assert.False(accept.Enabled);
        });

    [Fact]
    public void ManualAmountCanBeSavedBeforeTheGaugeShowsAnyRise()
        => D2DTestEnvironment.RunOnSta(() =>
        {
            using FuelFillDialog dialog = new(
                new FuelFillEvent(Origin, 30d, 30d) { StartedAt = Origin },
                D2DFuelUnit.Liters,
                waitForPeak: true);
            NumericUpDown amount = Field<NumericUpDown>(dialog, "_amountUpDown");
            Button accept = Field<Button>(dialog, "_okButton");
            Assert.True(dialog.WaitForPeak);
            Assert.False(Field<NumericUpDown>(dialog, "_afterUpDown").Enabled);
            Assert.False(accept.Enabled);
            amount.Value = 20m;
            Assert.True(accept.Enabled);
            Assert.Equal(20d, dialog.FilledLiters);
            Assert.Equal(30d, dialog.GetFill().BeforePercent);
            Assert.Contains("saved now", Field<Label>(dialog, "_capacityLabel").Text);
            Field<CheckBox>(dialog, "_waitForPeakCheckBox").Checked = false;
            Assert.False(accept.Enabled);
        });

    [Fact]
    public void SavedManualAmountIsAppliedAfterRestartWithoutASecondPrompt()
    {
        string folder = Path.Combine(Path.GetTempPath(), $"sensored-pending-fill-{Guid.NewGuid():N}");
        string path = Path.Combine(folder, "settings.json");
        try
        {
            D2DTestEnvironment.RunOnSta(() =>
            {
                SensorService service = new(new DelegateSensorSourceFactory("no-hardware", _ =>
                    new SensorSourceSet(NoSensorImuSource.Instance, NoSensorGpsSource.Instance)));
                try
                {
                    using (WinFormsUserSettingsService settings = Settings(path))
                    using (MainForm form = new(service, settings))
                    {
                        FuelFillEvent fill = new(Origin, 30d, 30d) { StartedAt = Origin.AddMinutes(-1) };
                        typeof(MainForm).GetMethod("SavePendingFillReport", BindingFlags.Instance | BindingFlags.NonPublic)!
                            .Invoke(form, [fill, 12d]);
                        Assert.True(double.IsNaN(Field<FuelTank>(form, "_fuelTank").LearnedLiters));
                        Assert.NotNull(settings.Get<FuelFillReport?>(DemoSettings.PendingFuelFillReportKey, null));
                    }

                    using WinFormsUserSettingsService restarted = Settings(path);
                    using MainForm restored = new(service, restarted);
                    MethodInfo observe = typeof(MainForm).GetMethod(
                        "ObserveFuelLevel", BindingFlags.Instance | BindingFlags.NonPublic)!;
                    for (int second = 0; second <= 100; second += 5)
                    {
                        observe.Invoke(restored, [new ObdMetric(50d, Origin.AddSeconds(second), ObdReadingStatus.Valid)]);
                    }

                    Assert.Equal(60d, Field<FuelTank>(restored, "_fuelTank").LearnedLiters);
                    Assert.Null(restarted.Get<FuelFillReport?>(DemoSettings.PendingFuelFillReportKey, null));
                    Assert.Null(Field<FuelFillEvent?>(restored, "_pendingFill"));
                    FuelFillReport report = Assert.Single(restarted.Get(
                        DemoSettings.FuelFillReportsKey, Array.Empty<FuelFillReport>()));
                    Assert.Equal(12d, report.FilledLiters);
                    Assert.Equal(30d, report.Fill.BeforePercent);
                    Assert.Equal(50d, report.Fill.AfterPercent);
                    Assert.Equal(Origin.AddMinutes(-1), report.Fill.StartedAt);
                }
                finally
                {
                    service.DisposeAsync().AsTask().GetAwaiter().GetResult();
                }
            });
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }

    [Fact]
    public void AirFlowEstimateAppliesCommandedLambdaAndBankAveragedTrims()
    {
        FuelFlowEstimate stoich = FuelFlowModel.Estimate(
            Sample(0, speedKph: 50, rpm: 2000, airFlow: 29.4),
            idleRpm: FuelFlowModel.DefaultIdleRpm);
        FuelFlowEstimate corrected = FuelFlowModel.Estimate(
            Sample(0, speedKph: 50, rpm: 2000, airFlow: 29.4) with
            {
                CommandedLambda = 0.8,
                ShortTermTrimBank1Percent = 4,
                LongTermTrimBank1Percent = 6,
                ShortTermTrimBank2Percent = -2,
                LongTermTrimBank2Percent = 2
            },
            idleRpm: FuelFlowModel.DefaultIdleRpm);
        FuelFlowEstimate bank1Only = FuelFlowModel.Estimate(
            Sample(0, speedKph: 50, rpm: 2000, airFlow: 29.4) with { LongTermTrimBank1Percent = 10 },
            idleRpm: FuelFlowModel.DefaultIdleRpm);

        Assert.Equal(FuelFlowSource.MafStoich, stoich.Source);
        Assert.Equal(2d * 3600d / ConsumptionTracker.FuelDensityGramsPerLiter, stoich.LitersPerHour, 6);
        Assert.Equal(FuelFlowSource.MafLambdaTrim, corrected.Source);
        Assert.Equal(2.5d * 1.05d * 3600d / ConsumptionTracker.FuelDensityGramsPerLiter, corrected.LitersPerHour, 6);
        Assert.Equal(FuelFlowSource.MafLambdaTrim, bank1Only.Source);
        Assert.Equal(2.2d * 3600d / ConsumptionTracker.FuelDensityGramsPerLiter, bank1Only.LitersPerHour, 6);
    }

    [Fact]
    public void ReportedFuelRateIsPreferredAndImplausibleLambdaFallsBackToStoich()
    {
        FuelFlowEstimate measured = FuelFlowModel.Estimate(
            Sample(0, speedKph: 50, rpm: 2000, fuelRate: 5, airFlow: 30) with
            {
                FuelSystemStatus = 4,
                CommandedLambda = 0.8
            },
            idleRpm: FuelFlowModel.DefaultIdleRpm);
        FuelFlowEstimate implausible = FuelFlowModel.Estimate(
            Sample(0, speedKph: 50, rpm: 2000, airFlow: 29.4) with { CommandedLambda = 3.9 },
            idleRpm: FuelFlowModel.DefaultIdleRpm);
        FuelFlowEstimate stopped = FuelFlowModel.Estimate(
            Sample(0, speedKph: 50, rpm: 0, airFlow: 29.4),
            idleRpm: FuelFlowModel.DefaultIdleRpm);

        Assert.Equal(new FuelFlowEstimate(LitersPerHour: 5, Source: FuelFlowSource.MeasuredFuelRate), measured);
        Assert.Equal(FuelFlowSource.MafStoich, implausible.Source);
        Assert.Equal(2d * 3600d / ConsumptionTracker.FuelDensityGramsPerLiter, implausible.LitersPerHour, 6);
        Assert.Equal(new FuelFlowEstimate(LitersPerHour: 0, Source: FuelFlowSource.EngineStopped), stopped);
    }

    [Fact]
    public void FuelCutRequiresLowDemandWithStatusAndAllSignalsWithoutIt()
    {
        ConsumptionSample coasting = Sample(0, speedKph: 80, rpm: 2000, airFlow: 8, commanded: 1);
        double idle = FuelFlowModel.DefaultIdleRpm;

        Assert.Equal(
            FuelFlowSource.FuelCut,
            FuelFlowModel.Estimate(coasting with { FuelSystemStatus = 4 }, idle).Source);
        Assert.Equal(0d, FuelFlowModel.Estimate(coasting with { FuelSystemStatus = 4 }, idle).LitersPerHour);

        // The same open-loop bit under power is load enrichment, not a fuel cut.
        Assert.Equal(
            FuelFlowSource.MafStoich,
            FuelFlowModel.Estimate(coasting with { FuelSystemStatus = 4, CommandedThrottlePercent = 80 }, idle).Source);

        // A closed-loop status overrides the heuristic.
        Assert.Equal(
            FuelFlowSource.MafStoich,
            FuelFlowModel.Estimate(coasting with { FuelSystemStatus = 2, AbsoluteLoadPercent = 10 }, idle).Source);

        // Without PID 03 the heuristic needs engine speed above idle, a closed throttle and a low load.
        Assert.Equal(
            FuelFlowSource.FuelCut,
            FuelFlowModel.Estimate(coasting with { AbsoluteLoadPercent = 10 }, idle).Source);
        Assert.Equal(FuelFlowSource.MafStoich, FuelFlowModel.Estimate(coasting, idle).Source);
        Assert.Equal(
            FuelFlowSource.MafStoich,
            FuelFlowModel.Estimate(coasting with { AbsoluteLoadPercent = 10, Rpm = 1100 }, idle).Source);
        Assert.Equal(
            FuelFlowSource.MafStoich,
            FuelFlowModel.Estimate(coasting with { AbsoluteLoadPercent = 25 }, idle).Source);
    }

    [Fact]
    public void FuelCutIsIntegratedAsZeroAirFlowFuel()
    {
        ConsumptionTracker tracker = new();
        for (int second = 0; second <= 60; second++)
        {
            tracker.Observe(Sample(second, speedKph: 72, rpm: 2000, airFlow: 8, commanded: 0) with { FuelSystemStatus = 4 });
        }

        ConsumptionBlock session = tracker.Session(double.NaN)!;

        Assert.Equal(ConsumptionSource.AirFlow, session.Source);
        Assert.Equal(0d, session.Liters);
        Assert.Equal(1.2d, session.Kilometers, 6);
    }

    [Fact]
    public void InstantEconomySmoothesFlowAndReportsDistanceEconomyFromWalkingSpeed()
    {
        InstantFuelEconomy economy = new();
        economy.Observe(Sample(0, speedKph: 100, rpm: 2000, fuelRate: 10));

        Assert.Equal(10d, economy.LitersPerHour, 6);
        Assert.Equal(10d, economy.LitersPer100Km, 6);
        Assert.Equal(FuelFlowSource.MeasuredFuelRate, economy.Source);

        economy.Observe(Sample(1, speedKph: 100, rpm: 2000, fuelRate: 20));
        double alpha = 1d - Math.Exp(-1d);

        Assert.Equal(10d + 10d * alpha, economy.LitersPerHour, 6);
        Assert.Equal(economy.LitersPerHour, economy.LitersPer100Km, 6);

        economy.Observe(Sample(2, speedKph: 100, rpm: 2000, airFlow: 8, commanded: 0) with { FuelSystemStatus = 4 });

        Assert.Equal(FuelFlowSource.FuelCut, economy.Source);
        Assert.True(economy.LitersPerHour < 10d + 10d * alpha);

        // A gap restarts the smoothing; at walking pace only L/h is meaningful.
        economy.Observe(Sample(10, speedKph: 3, rpm: 800, airFlow: 2.94));

        Assert.Equal(FuelFlowSource.MafStoich, economy.Source);
        Assert.Equal(0.2d * 3600d / ConsumptionTracker.FuelDensityGramsPerLiter, economy.LitersPerHour, 6);
        Assert.True(double.IsNaN(economy.LitersPer100Km));

        economy.Observe(Sample(11, speedKph: 50, rpm: 1500));

        Assert.Equal(FuelFlowSource.None, economy.Source);
        Assert.True(double.IsNaN(economy.LitersPerHour));

        economy.Reset();

        Assert.Null(economy.UpdatedAt);
        Assert.True(double.IsNaN(economy.Economy(D2DFuelUnit.Liters)));
    }

    private static ConsumptionSample Sample(
        int second,
        double speedKph = double.NaN,
        double rpm = double.NaN,
        double fuelRate = double.NaN,
        double airFlow = double.NaN,
        double level = double.NaN,
        double commanded = double.NaN,
        double actual = double.NaN,
        double battery = double.NaN)
        => new(
            Time: Origin.AddSeconds(second),
            SpeedKph: speedKph,
            Rpm: rpm,
            FuelLevelPercent: level,
            FuelRateLitersPerHour: fuelRate,
            MassAirFlowGramsPerSecond: airFlow,
            CommandedThrottlePercent: commanded,
            ActualThrottlePercent: actual,
            BatteryPercent: battery);

    private static WinFormsUserSettingsService Settings(string path)
        => new(new()
        {
            SettingsFileProvider = () => new FileInfo(path),
            SaveMode = UserSettingsSaveMode.ExplicitFlush
        });

    private static Form CreateConsumptionHost(out ConsumptionTabView view)
    {
        Form form = D2DTestEnvironment.CreateOffscreenForm();
        form.AutoScaleMode = AutoScaleMode.Font;
        form.Font = new Font("Segoe UI", 12f);
        form.ClientSize = new Size(964, 420);
        view = new ConsumptionTabView { Dock = DockStyle.Fill };
        form.Controls.Add(view);
        form.Show();
        Application.DoEvents();

        return form;
    }

    private static void AssertSummaryLabelsAreNotClipped(ConsumptionTabView view)
    {
        TableLayoutPanel layout = Field<TableLayoutPanel>(view, "_summaryLayout");
        foreach (Label label in layout.Controls.OfType<Label>())
        {
            // AutoEllipsis labels (car name, VIN, folder) may shorten by design; all others must fit.
            if (!label.Visible || label.AutoEllipsis)
            {
                continue;
            }

            int unbreakable = label.Text
                .Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Select(word => TextRenderer.MeasureText(word, label.Font, Size.Empty, TextFormatFlags.NoPadding).Width)
                .DefaultIfEmpty(0)
                .Max() + label.Padding.Horizontal;
            Size wrapped = label.GetPreferredSize(new Size(label.Width, 0));
            Assert.True(
                label.Width >= unbreakable - 1,
                $"{label.Name} '{label.Text}' is {label.Width} wide but needs {unbreakable}.");
            Assert.True(
                label.Height >= wrapped.Height - 1,
                $"{label.Name} '{label.Text}' is {label.Height} high but needs {wrapped.Height}.");
            Assert.True(
                label.Right <= layout.ClientSize.Width,
                $"{label.Name} ends at {label.Right} beyond {layout.ClientSize.Width}.");
        }
    }

    private static IEnumerable<string> FindOversizedViews(Control host, int tolerance = 2)
    {
        Size client = host.ClientSize - host.Padding.Size;
        foreach (Control child in host.Controls)
        {
            if (!child.Visible)
            {
                continue;
            }

            Size preferred = child.GetPreferredSize(new Size(client.Width, 0));
            if (child.Width > client.Width + tolerance
                || child.MinimumSize.Width + child.Margin.Horizontal > client.Width + tolerance
                || preferred.Width > client.Width + tolerance)
            {
                yield return $"{host.Name}/{child.Name}: width {child.Width}, minimum {child.MinimumSize.Width}, "
                    + $"preferred {preferred.Width} > client {client.Width}";
            }

            if (host is not ScrollableControl { AutoScroll: true }
                && child.MinimumSize.Height + child.Margin.Vertical > client.Height + tolerance)
            {
                yield return $"{host.Name}/{child.Name}: minimum height {child.MinimumSize.Height} "
                    + $"> client {client.Height} without a scrolling host";
            }
        }

        if (host is ScrollableControl { AutoScroll: true } viewport
            && viewport.HorizontalScroll.Visible)
        {
            yield return $"{host.Name}: horizontal scrolling at {viewport.AutoScrollMinSize.Width} "
                + $"for client {viewport.ClientSize.Width}";
        }
    }

    private static T Field<T>(object target, string name)
        => (T)target.GetType()
            .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(target)!;
}
