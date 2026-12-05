using WarpToolkit.Sensors;
using WarpToolkit.Sensors.Fusion;

namespace Sensored;

/// <summary>
///  Extracts identical road-rule inputs from live or recorded sensor envelopes.
/// </summary>
internal static class RoadLearningSampleFactory
{
    internal static RoadLearningSample? FromInput(SensorEnvelope input, int epoch, FusionEstimate? estimate)
    {
        if (input.Kind == SensorDataKind.Geolocation
            && input.Geolocation is { SpeedValid: true } gps
            && gps.FixQuality is not <= 0
            && double.IsFinite(gps.SpeedMetersPerSecond)
            && gps.SpeedMetersPerSecond >= 0)
        {
            return new(
                ReceivedAt: input.ArrivalTimestamp,
                MeasuredAt: gps.CoordinateTimestamp,
                Sequence: input.Sequence,
                Epoch: epoch,
                SourceId: input.SourceId ?? "GPS",
                Generation: input.SourceGeneration,
                Source: LearningSource.Gps,
                Speed: gps.SpeedMetersPerSecond,
                GpsCourseDegrees: double.IsFinite(gps.CourseDegrees) ? gps.CourseDegrees : null,
                GpsAltitudeMeters: double.IsFinite(gps.AltitudeMeters)
                    && !(gps.VerticalAccuracyMeters > 30) ? gps.AltitudeMeters : null);
        }

        if (input.Kind == SensorDataKind.OBD2 && input.VehicleTelemetry is { Connected: true } vehicle)
        {
            bool speedValid = vehicle.SpeedKph is { State: SensorReadingState.Valid, Value: >= 0, Timestamp: { } stamp }
                && input.ArrivalTimestamp >= stamp && input.ArrivalTimestamp - stamp <= TimeSpan.FromSeconds(2);
            bool rpmValid = vehicle.Rpm is { State: SensorReadingState.Valid, Value: >= 0, Timestamp: { } rpmStamp }
                && input.ArrivalTimestamp >= rpmStamp && input.ArrivalTimestamp - rpmStamp <= TimeSpan.FromSeconds(2);

            return new(
                ReceivedAt: input.ArrivalTimestamp,
                MeasuredAt: speedValid ? vehicle.SpeedKph.Timestamp!.Value : input.SourceTimestamp,
                Sequence: input.Sequence,
                Epoch: epoch,
                SourceId: input.SourceId ?? "OBD2",
                Generation: input.SourceGeneration,
                Source: LearningSource.Vehicle,
                Speed: speedValid ? vehicle.SpeedKph.Value / 3.6 : null,
                Rpm: rpmValid ? vehicle.Rpm.Value : null);
        }

        if (input.Kind == SensorDataKind.Imu && input.Imu is { } imu)
        {
            bool attitude = estimate is { RejectedSample: false, IsAttitudeSupported: true };
            bool acceleration = estimate is { RejectedSample: false, IsAccelerationSupported: true };

            return new(
                ReceivedAt: input.ArrivalTimestamp,
                MeasuredAt: input.SourceTimestamp,
                Sequence: input.Sequence,
                Epoch: epoch,
                SourceId: input.SourceId ?? "Internal accelerometer/gyroscope",
                Generation: input.SourceGeneration,
                Source: LearningSource.Internal,
                AccelerationMagnitude: imu.Acceleration.Magnitude,
                AngularRateMagnitude: imu.HasAngularRate ? imu.AngularRate.Magnitude : null,
                SupportedPitch: attitude ? estimate!.Pitch : null,
                SupportedLateralAcceleration: acceleration ? estimate!.LateralAccel : null,
                AccelerationVectorG: imu.Acceleration,
                AngularRateVectorDegreesPerSecond: imu.HasAngularRate ? imu.AngularRate : null,
                SupportedLongitudinalAcceleration: acceleration ? estimate!.LongitudinalAccel : null);
        }

        return null;
    }
}
