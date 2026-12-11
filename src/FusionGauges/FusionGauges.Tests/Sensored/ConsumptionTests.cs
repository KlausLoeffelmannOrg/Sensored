using System.Reflection;
using Sensored.TabViews;
using WarpToolkit.ComponentModel;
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
                settings.Flush();
            }

            using WinFormsUserSettingsService restarted = Settings(path);
            Assert.Equal(options.Consumption, DemoSettings.Load(restarted, DemoOptions.Default).Consumption);
            Assert.Equal((61.5d, 33d), DemoSettings.LoadFuelState(restarted));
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

    [Fact]
    public void OptionsConsumptionPageRoundTripsItsValues()
        => D2DTestEnvironment.RunOnSta(() =>
        {
            using OptionsDialog dialog = new(DemoOptions.Default);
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

    private static T Field<T>(object target, string name)
        => (T)target.GetType()
            .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(target)!;
}
