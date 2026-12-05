using WarpToolkit.Sensors;
using WarpToolkit.Sensors.Fusion;
using WarpToolkit.Sensors.Fusion.Internal;

namespace Sensored;

/// <summary>
///  Extends live attitude support after the original engine runs out of its declared gyro budget.
/// </summary>
internal sealed class LearnedGravityFusionEngine(
    IFusionEngine inner,
    VehicleMountReference mount,
    LearnedGravityModel model,
    int generation) :
    IFusionEngine, IFusionConfigurationSource, IFusionTimingPolicy, IVehicleSpeedConsumer,
    ITabletFrameController, IFusionPlausibilityController, IFusionNavigationReset
{
    private readonly GravityHoldTracker _tracker = new(model.RateErrorRadiansPerSecond, maximumTiltErrorDegrees: 5);

    internal static IFusionEngine Wrap(
        IFusionEngine inner, VehicleMountReference? mount, LearnedGravityModel? model, int generation)
        => mount is null || model is not { Applicable: true }
            ? inner
            : new LearnedGravityFusionEngine(inner, mount, model, generation);

    /// <inheritdoc/>
    public FusionEstimate? Process(SensorEnvelope envelope)
    {
        FusionEstimate? estimate = inner.Process(envelope);
        GravityHoldCarry? hold = _tracker.Observe(envelope);
        if (estimate is null || estimate.IsAttitudeSupported || estimate.RejectedSample
            || hold is null || envelope.Kind != SensorDataKind.Imu
            || !ImuObservation.TryCreate(envelope, out ImuObservation imu, out _))
        {
            return estimate;
        }

        Vec3 body = mount.DeviceToBody.Multiply(hold.Gravity / FusionMath.StandardGravity);
        Vec3 acceleration = mount.DeviceToBody.Multiply(imu.SpecificForce + hold.Gravity);
        FusionQuantitySupport learned = new(
            FusionQuantityState.Supported,
            "learned-gyro-hold;stopped-anchor;validated-drift-bound",
            mount.Id,
            hold.AnchoredAt);

        return estimate with
        {
            Pitch = Math.Asin(Math.Clamp(-body.X, -1, 1)) * FusionMath.RadiansToDegrees,
            Roll = Math.Atan2(body.Y, body.Z) * FusionMath.RadiansToDegrees,
            LongitudinalAccel = acceleration.X,
            LateralAccel = acceleration.Y,
            VerticalAccel = acceleration.Z,
            Validity = estimate.Validity | FusionOutputValidity.Attitude | FusionOutputValidity.Acceleration,
            Support = (estimate.Support ?? FusionOutputSupport.Unavailable) with
            {
                BodyAttitude = learned,
                Acceleration = learned
            },
            PatternDiagnostics = estimate.PatternDiagnostics is { } diagnostics
                ? diagnostics with
                {
                    GravityReason = FormattableString.Invariant($"learned-gyro-hold;generation={generation}"),
                    GravityAnchorTime = hold.AnchoredAt,
                    TiltErrorBoundDegrees = hold.ErrorDegrees
                }
                : null
        };
    }

    /// <inheritdoc/>
    public void Reset()
    {
        _tracker.Reset();
        inner.Reset();
    }

    /// <inheritdoc/>
    public void ResetNavigation()
    {
        _tracker.Reset();
        ((IFusionNavigationReset)inner).ResetNavigation();
    }

    /// <inheritdoc/>
    public object Configuration
        => ((IFusionConfigurationSource)inner).Configuration;

    /// <inheritdoc/>
    public double MaximumGpsFutureOffsetSeconds
        => ((IFusionTimingPolicy)inner).MaximumGpsFutureOffsetSeconds;

    /// <inheritdoc/>
    public void SetVehicleSpeed(VehicleSpeedMeasurement? measurement)
        => ((IVehicleSpeedConsumer)inner).SetVehicleSpeed(measurement);

    /// <inheritdoc/>
    public TabletFrameStatus FrameStatus
        => ((ITabletFrameController)inner).FrameStatus;

    /// <inheritdoc/>
    public bool HasSessionDownLock
        => ((ITabletFrameController)inner).HasSessionDownLock;

    /// <inheritdoc/>
    public void BeginTabletFrameCapture()
        => ((ITabletFrameController)inner).BeginTabletFrameCapture();

    /// <inheritdoc/>
    public bool TryAcceptTabletFrame(out string? reason)
        => ((ITabletFrameController)inner).TryAcceptTabletFrame(out reason);

    /// <inheritdoc/>
    public void ApplySessionDownLock(SessionDownLock sample)
        => ((ITabletFrameController)inner).ApplySessionDownLock(sample);

    /// <inheritdoc/>
    public void ScheduleSessionDownLock(SessionDownLock sample)
        => ((ITabletFrameController)inner).ScheduleSessionDownLock(sample);

    /// <inheritdoc/>
    public void ClearSessionDownLock()
        => ((ITabletFrameController)inner).ClearSessionDownLock();

    /// <inheritdoc/>
    public FusionPlausibilitySnapshot CapturePlausibility(
        SensorEnvelope input, FusionEstimate estimate, PlausibilitySensorReading? comparison)
        => ((IFusionPlausibilityController)inner).CapturePlausibility(input, estimate, comparison);

    /// <inheritdoc/>
    public void PostPlausibility(FusionPlausibilityFeedback feedback)
        => ((IFusionPlausibilityController)inner).PostPlausibility(feedback);
}
