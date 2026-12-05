using System.Text.Json;
using WarpToolkit.Sensors;
using WarpToolkit.Sensors.Fusion;

namespace Sensored.Tests;

/// <summary>
///  Measures gravity support on causal streams with known synthetic ground truth.
/// </summary>
public sealed class EvaluationGravityHoldTests
{
    internal static VehicleMountReference Mount { get; } = new(
        id: "synthetic", version: 1, forwardDevice: new(1, 0, 0), downDevice: new(0, 0, 1));

    [Fact]
    public void LearnedHoldExtendsTwentyThreeSecondBaselineBeyondTwoMinutes()
    {
        IFusionEngine baseline = FusionEngineFactory.CreateDefault(Mount);
        IFusionEngine wrapper = LearnedGravityFusionEngine.Wrap(
            FusionEngineFactory.CreateDefault(Mount), Mount, Model(), generation: 7);
        const int Departure = 6;
        DateTimeOffset movingStart = SyntheticRecording.Origin.AddSeconds(Departure);
        double baselineSeconds = -1;
        double learnedSeconds = -1;
        foreach (SensorEnvelope input in SyntheticRecording.Drive(movingSeconds: 148, stoppedSeconds: Departure))
        {
            double elapsed = (input.SourceTimestamp - movingStart).TotalSeconds;
            if (elapsed >= 148)
            {
                break;
            }

            FusionEstimate? standard = baseline.Process(input);
            FusionEstimate? result = wrapper.Process(input);
            if (standard is { IsAttitudeSupported: true })
            {
                baselineSeconds = elapsed;
                Assert.Equal(standard, result);
            }

            if (result is { IsAttitudeSupported: true })
            {
                learnedSeconds = elapsed;
                if (standard is { IsAttitudeSupported: false })
                {
                    Assert.Contains("generation=7", result.PatternDiagnostics!.GravityReason);
                    Assert.InRange(result.Pitch, -1, 1);
                    Assert.InRange(result.Roll, -1, 1);
                    Assert.True(result.IsAccelerationSupported);
                    Assert.True(double.IsFinite(result.LongitudinalAccel));
                    Assert.True(double.IsFinite(result.LateralAccel));
                    Assert.True(double.IsFinite(result.VerticalAccel));
                }
            }
        }

        Assert.InRange(baselineSeconds, 20, 26);
        Assert.True(learnedSeconds >= 120, $"Learned hold ended after {learnedSeconds:F2}s.");
    }

    [Fact]
    public void WrappedConfigurationRemainsReplayCompatibleAndUnusedModelsDoNotWrap()
    {
        IFusionEngine inner = FusionEngineFactory.CreateDefault(Mount);
        Assert.Same(inner, LearnedGravityFusionEngine.Wrap(inner, Mount, model: null, generation: 1));
        Assert.Same(inner, LearnedGravityFusionEngine.Wrap(inner, Mount, Model() with { Applicable = false }, generation: 1));
        Assert.Same(inner, LearnedGravityFusionEngine.Wrap(inner, mount: null, Model(), generation: 1));

        IFusionEngine wrapped = LearnedGravityFusionEngine.Wrap(inner, Mount, Model(), generation: 1);
        JsonElement expected = JsonSerializer.SerializeToElement(((IFusionConfigurationSource)inner).Configuration);
        JsonElement configuration = JsonSerializer.SerializeToElement(((IFusionConfigurationSource)wrapped).Configuration);
        Assert.True(JsonElement.DeepEquals(expected, configuration));
        Assert.NotNull(FusionEngineFactory.CreateFromRecordedConfiguration(configuration));
    }

    [Theory]
    [InlineData("gap")]
    [InlineData("late")]
    [InlineData("missing gyro")]
    [InlineData("source transition")]
    [InlineData("reset")]
    public void TrackerInvalidatesDiscontinuousHolds(string interrupt)
    {
        GravityHoldTracker tracker = new(0.0005, 5);
        SensorEnvelope[] drive = [.. SyntheticRecording.Drive(45).TakeWhile(
            static input => input.SourceTimestamp < SyntheticRecording.Origin.AddSeconds(35))];
        foreach (SensorEnvelope input in drive)
        {
            tracker.Observe(input with { SourceId = input.Kind == SensorDataKind.Imu ? "imu" : "gps" });
        }

        Assert.NotNull(tracker.ExportCarry());
        SensorEnvelope last = drive[^1] with { SourceId = "imu" };
        DateTimeOffset nextTime = last.SourceTimestamp.AddMilliseconds(20);
        SensorEnvelope next = last with { SourceTimestamp = nextTime, ArrivalTimestamp = nextTime };
        switch (interrupt)
        {
            case "gap":
                tracker.Observe(next with { Kind = SensorDataKind.Gap, Imu = null });
                break;

            case "late":
                DateTimeOffset late = nextTime.AddSeconds(0.6);
                tracker.Observe(next with { SourceTimestamp = late, ArrivalTimestamp = late });
                break;

            case "missing gyro":
                tracker.Observe(next with { Imu = next.Imu!.Value with { HasAngularRate = false } });
                break;

            case "source transition":
                tracker.Observe(next with { Kind = SensorDataKind.SourceTransition, Imu = null,
                    SourceTransition = new("imu", 1, "disconnected", "test") });
                break;

            case "reset":
                tracker.Reset();
                break;
        }

        Assert.Null(tracker.ExportCarry());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EngineResetAlsoDiscardsTheLearnedHold(bool navigationOnly)
    {
        IFusionEngine wrapper = LearnedGravityFusionEngine.Wrap(
            FusionEngineFactory.CreateDefault(Mount), Mount, Model(), generation: 1);
        FusionEstimate? estimate = null;
        foreach (SensorEnvelope input in SyntheticRecording.Drive(45).TakeWhile(
            static input => input.SourceTimestamp < SyntheticRecording.Origin.AddSeconds(35)))
        {
            estimate = wrapper.Process(input) ?? estimate;
        }

        Assert.Contains("learned-gyro-hold", estimate!.PatternDiagnostics!.GravityReason);
        if (navigationOnly)
        {
            ((IFusionNavigationReset)wrapper).ResetNavigation();
        }
        else
        {
            wrapper.Reset();
        }

        SensorEnvelope nextImu = SyntheticRecording.Drive(45).First(static input =>
            input.Kind == SensorDataKind.Imu && input.SourceTimestamp == SyntheticRecording.Origin.AddSeconds(35));
        Assert.False(wrapper.Process(nextImu)!.IsAttitudeSupported);
    }

    [Fact]
    public void StopClosureMeasuresInjectedDriftAndSurvivesCarryRoundTrip()
    {
        GravityHoldTracker continuous = new(0, double.PositiveInfinity);
        GravityHoldTracker resumed = new(0, double.PositiveInfinity);
        List<GravityClosure> closures = [];
        List<GravityClosure> restored = [];
        foreach (SensorEnvelope input in SyntheticRecording.Drive(30, gyroNoise: 0, movingDrift: 0.002))
        {
            if (input.Kind == SensorDataKind.Geolocation
                && input.SourceTimestamp == SyntheticRecording.Origin.AddSeconds(18))
            {
                byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(resumed.ExportCarry());
                resumed = new(0, double.PositiveInfinity);
                resumed.ImportCarry(JsonSerializer.Deserialize<GravityHoldCarry>(bytes));
            }

            continuous.Observe(input);
            resumed.Observe(input);
            if (continuous.Closure is { } closure)
            {
                closures.Add(closure);
            }

            if (resumed.Closure is { } resumedClosure)
            {
                restored.Add(resumedClosure);
            }
        }

        GravityClosure result = Assert.Single(closures);
        Assert.InRange(result.DurationSeconds, 30, 34);
        Assert.InRange(result.AngleDegrees, 3.2, 3.6);
        Assert.Equal(result, Assert.Single(restored));
    }

    [Fact]
    public void RateBoundNeedsIndependentEvidenceAndContractsAsIdenticalEvidenceAccumulates()
    {
        GravityClosure moderate = new(30, 2, 0.1);
        Assert.False(GravityDriftModel.Aggregate(Enumerable.Repeat(moderate, 19), recordings: 2).Applicable);
        Assert.False(GravityDriftModel.Aggregate(Enumerable.Repeat(moderate, 40), recordings: 1).Applicable);
        LearnedGravityModel first = GravityDriftModel.Aggregate(Enumerable.Repeat(moderate, 20), recordings: 2);
        LearnedGravityModel more = GravityDriftModel.Aggregate(Enumerable.Repeat(moderate, 80), recordings: 5);
        Assert.True(first.Applicable);
        Assert.True(more.RateErrorRadiansPerSecond < first.RateErrorRadiansPerSecond);
        Assert.True(more.LearnedHoldSeconds > first.LearnedHoldSeconds);
        LearnedGravityModel lower = GravityDriftModel.Aggregate(
            Enumerable.Repeat(moderate with { AngleDegrees = 0 }, 20), recordings: 2);
        Assert.Equal(0.0003, lower.RateErrorRadiansPerSecond);
        LearnedGravityModel noisy = GravityDriftModel.Aggregate(
            Enumerable.Repeat(moderate with { AngleDegrees = 20 }, 20), recordings: 2);
        Assert.False(noisy.Applicable);
        Assert.Equal(0.003, noisy.RateErrorRadiansPerSecond);
    }

    internal static LearnedGravityModel Model()
        => new(true, 0.0005, 0.003, 20, 2, 0.0004,
            GravityDriftModel.HoldSeconds(0.003), GravityDriftModel.HoldSeconds(0.0005), "synthetic");
}
