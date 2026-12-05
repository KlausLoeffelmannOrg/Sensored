using WarpToolkit.Sensors;
using WarpToolkit.Sensors.Fusion.Internal;
using WarpToolkit.Sensors.Fusion.Patterns;

namespace Sensored;

internal sealed record GravityHoldCarry(
    Vec3 Gravity, Vec3 Bias, double ErrorDegrees, DateTimeOffset AnchoredAt,
    DateTimeOffset LastTick, DateTimeOffset LastAnchorTick, double RotationRadians);

internal sealed record GravityClosure(double DurationSeconds, double AngleDegrees, double RotationRadians);

/// <summary>
///  Propagates an independently supported stop anchor with stop-bias-corrected gyro.
/// </summary>
internal sealed class GravityHoldTracker(
    double rateErrorRadiansPerSecond,
    double maximumTiltErrorDegrees,
    bool recordedSources = false)
{
    private static readonly TimeSpan s_biasInterval = TimeSpan.FromSeconds(0.1);
    private static readonly TimeSpan s_biasWindow = TimeSpan.FromSeconds(10);
    private readonly QuietStaticPattern _quiet = new();
    private readonly Queue<(DateTimeOffset Time, Vec3 Rate)> _stopRates = new();
    private CausalObservationTimeline _timeline = CreateTimeline();
    private GravityHoldCarry? _hold;
    private DateTimeOffset? _lastBiasSample;

    internal string Reason { get; private set; } = "gravity-not-initialized";
    internal GravityClosure? Closure { get; private set; }

    internal GravityHoldCarry? Observe(SensorEnvelope envelope)
    {
        Closure = null;
        long continuity = _timeline.ImuContinuityVersion;
        _timeline.Observe(recordedSources && envelope.SourceId is null
            && envelope.Kind is SensorDataKind.Geolocation or SensorDataKind.OBD2
            ? envelope with { SourceId = envelope.Kind == SensorDataKind.Geolocation ? "recorded-gps" : "recorded-obd" }
            : envelope);
        if (envelope.Kind == SensorDataKind.Gap || _timeline.ImuContinuityVersion != continuity)
        {
            Invalidate(envelope.Kind == SensorDataKind.Gap ? "data-gap" : "imu-continuity-lost");
        }

        if (envelope.Kind != SensorDataKind.Imu)
        {
            return _hold;
        }

        if (!ImuObservation.TryCreate(envelope, out ImuObservation imu, out string? rejection)
            || !imu.HasAngularRate
            || _timeline.DecisionTime != imu.Time)
        {
            Invalidate(rejection ?? "imu-gyro-or-timing-unavailable");
            return null;
        }

        if (_hold is { } previous)
        {
            Propagate(previous, imu);
        }

        QuietStaticEvidence quiet = _quiet.Evaluate(_timeline, mount: null);
        if (quiet.StoppedSupported && quiet.GravityDevice is { } measured && quiet.MeanAngularRate is { } mean)
        {
            Anchor(imu.Time, measured, mean);
        }
        else
        {
            ClearStopRates();
        }

        return _hold;
    }

    internal GravityHoldCarry? ExportCarry()
        => _hold;

    /// <summary>
    ///  Restores only the propagated leg; the observation timeline and stop window remain chunk-local.
    /// </summary>
    internal void ImportCarry(GravityHoldCarry? carry)
    {
        Reset();
        _hold = carry;
        if (carry is not null)
        {
            Reason = "learned-gyro-hold";
        }
    }

    internal void Reset()
    {
        _timeline = CreateTimeline();
        Closure = null;
        Invalidate("gravity-reset");
    }

    private void Propagate(GravityHoldCarry previous, ImuObservation imu)
    {
        double dt = (imu.Time - previous.LastTick).TotalSeconds;
        if (dt is <= 0 or > 0.5)
        {
            Invalidate("imu-time-discontinuity");
            return;
        }

        if ((imu.Time - previous.LastAnchorTick).TotalSeconds > GravityDriftModel.MaximumLegSeconds)
        {
            Invalidate("gyro-hold-leg-limit");
            return;
        }

        Vec3 rotation = (imu.AngularRate - previous.Bias) * dt;
        Vec3 gravity = Quat.FromRotationVector(-rotation).Rotate(previous.Gravity);
        double radians = rotation.Magnitude;
        double error = previous.ErrorDegrees
            + (rateErrorRadiansPerSecond * dt + 2 * radians * radians) * FusionMath.RadiansToDegrees;
        if (!gravity.IsFinite() || !double.IsFinite(error) || error > maximumTiltErrorDegrees)
        {
            Invalidate("gravity-error-bound-exhausted");
            return;
        }

        _hold = previous with
        {
            Gravity = gravity,
            ErrorDegrees = error,
            LastTick = imu.Time,
            RotationRadians = previous.RotationRadians + radians
        };
        Reason = "learned-gyro-hold";
    }

    private void Anchor(DateTimeOffset time, Vec3 measured, Vec3 mean)
    {
        if (_hold is { } predicted)
        {
            double elapsed = (time - predicted.LastAnchorTick).TotalSeconds;
            if (elapsed >= GravityDriftModel.MinimumLegSeconds)
            {
                double angle = Math.Acos(Math.Clamp(
                    predicted.Gravity.Normalized().Dot(measured.Normalized()), -1, 1)) * FusionMath.RadiansToDegrees;
                Closure = new(elapsed, angle, predicted.RotationRadians);
            }
        }

        while (_stopRates.TryPeek(out (DateTimeOffset Time, Vec3 Rate) first) && time - first.Time > s_biasWindow)
        {
            _stopRates.Dequeue();
        }

        if (_lastBiasSample is null || time - _lastBiasSample >= s_biasInterval)
        {
            _stopRates.Enqueue((time, mean));
            _lastBiasSample = time;
        }

        Vec3 bias = Vec3.Zero;
        foreach ((DateTimeOffset _, Vec3 rate) in _stopRates)
        {
            bias += rate;
        }

        _hold = new(measured, bias / _stopRates.Count, 1, time, time, time, 0);
        Reason = "stopped-anchor";
    }

    private void Invalidate(string reason)
    {
        _hold = null;
        Reason = reason;
        ClearStopRates();
    }

    private void ClearStopRates()
    {
        _stopRates.Clear();
        _lastBiasSample = null;
    }

    private static CausalObservationTimeline CreateTimeline()
        => new(new SourceTimelineOptions { MaximumImuGapSeconds = 0.5 });
}
