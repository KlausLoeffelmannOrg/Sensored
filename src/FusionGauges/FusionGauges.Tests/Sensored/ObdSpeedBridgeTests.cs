using WarpToolkit.Sensors.Fusion;
using WarpToolkit.WinForms.AppServices;

namespace Sensored.Tests;

/// <summary>
///  Checks that the speedometer keeps OBD2 speed through short outages and only then falls back to GPS.
/// </summary>
public sealed class ObdSpeedBridgeTests
{
    private static readonly DateTimeOffset Origin = new(2026, 12, 16, 18, 0, 0, TimeSpan.Zero);

    [Fact]
    public void FreshMeasurementsPassThroughUnchanged()
    {
        ObdSpeedBridge bridge = new();
        VehicleSpeedMeasurement measurement = new(20d, Origin);

        ObdBridgedSpeed? result = bridge.Observe(measurement, Origin.AddMilliseconds(100));

        Assert.Equal(new ObdBridgedSpeed(20d, Origin, IsBridged: false), result);
    }

    [Fact]
    public void OutageContinuesTheDecayingTrendUntilTheBridgeExpires()
    {
        ObdSpeedBridge bridge = new() { BridgeDuration = TimeSpan.FromSeconds(5) };
        for (int i = 0; i <= 10; i++)
        {
            DateTimeOffset time = Origin.AddMilliseconds(i * 100);
            bridge.Observe(new VehicleSpeedMeasurement(10d + (i * 0.1d), time), time);
        }

        DateTimeOffset last = Origin.AddSeconds(1);

        ObdBridgedSpeed early = bridge.Observe(measurement: null, now: last.AddSeconds(1))!.Value;
        ObdBridgedSpeed late = bridge.Observe(measurement: null, now: last.AddSeconds(4.9))!.Value;

        Assert.True(early.IsBridged);
        Assert.Equal(last.AddSeconds(1), early.Timestamp);
        Assert.InRange(early.MetersPerSecond, 11.6d, 11.7d);
        Assert.InRange(late.MetersPerSecond, early.MetersPerSecond, 12.0d);
        Assert.Null(bridge.Observe(measurement: null, now: last.AddSeconds(5.1)));
        Assert.Null(bridge.Observe(measurement: null, now: last.AddSeconds(5.2)));
    }

    [Fact]
    public void BrakingTrendNeverExtrapolatesBelowStandstill()
    {
        ObdSpeedBridge bridge = new();
        for (int i = 0; i <= 10; i++)
        {
            DateTimeOffset time = Origin.AddMilliseconds(i * 100);
            bridge.Observe(new VehicleSpeedMeasurement(Math.Max(0d, 2d - (i * 0.5d)), time), time);
        }

        ObdBridgedSpeed bridged = bridge.Observe(measurement: null, now: Origin.AddSeconds(4))!.Value;

        Assert.Equal(0d, bridged.MetersPerSecond);
    }

    [Fact]
    public void ZeroDurationFallsBackImmediatelyAndStaleMeasurementsAreNotFresh()
    {
        ObdSpeedBridge bridge = new() { BridgeDuration = TimeSpan.Zero };
        bridge.Observe(new VehicleSpeedMeasurement(15d, Origin), Origin);

        Assert.Null(bridge.Observe(new VehicleSpeedMeasurement(15d, Origin), Origin.AddSeconds(1)));
    }

    [Fact]
    public void SettingsRoundTripAndClampTheSpeedometerObdOptions()
    {
        string root = Path.Combine(Path.GetTempPath(), $"SensoredObdBridge-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        string path = Path.Combine(root, "settings.json");

        try
        {
            using (WinFormsUserSettingsService settings = new(new()
            {
                SettingsFileProvider = () => new FileInfo(path)
            }))
            {
                DemoSettings.Save(settings, DemoOptions.Default with
                {
                    ObdSpeedDampingMilliseconds = 400,
                    ObdSpeedBridgeSeconds = 8
                });
                settings.Flush();
            }

            using WinFormsUserSettingsService restarted = new(new()
            {
                SettingsFileProvider = () => new FileInfo(path)
            });
            DemoOptions loaded = DemoSettings.Load(restarted, DemoOptions.Default);
            restarted.Set(DemoSettings.ObdSpeedBridgeKey, 99);
            restarted.Set(DemoSettings.ObdSpeedDampingKey, -5);
            DemoOptions clamped = DemoSettings.Load(restarted, DemoOptions.Default);

            Assert.Equal(400, loaded.ObdSpeedDampingMilliseconds);
            Assert.Equal(8, loaded.ObdSpeedBridgeSeconds);
            Assert.Equal(30, clamped.ObdSpeedBridgeSeconds);
            Assert.Equal(0, clamped.ObdSpeedDampingMilliseconds);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
