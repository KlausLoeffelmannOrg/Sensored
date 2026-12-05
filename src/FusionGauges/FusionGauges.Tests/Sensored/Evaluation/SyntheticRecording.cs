using System.Text;
using WarpToolkit.Sensors;
using WarpToolkit.Sensors.Payloads;

namespace Sensored.Tests;

/// <summary>
///  Generates reproducible, schema-compatible drives with known true tilt and gyro drift.
/// </summary>
internal static class SyntheticRecording
{
    internal static readonly DateTimeOffset Origin = new(2026, 9, 15, 12, 0, 0, TimeSpan.Zero);

    internal static IEnumerable<SensorEnvelope> Drive(
        int movingSeconds,
        int stoppedSeconds = 6,
        double gyroBias = 0.001,
        double gyroNoise = 0.0002,
        double movingDrift = 0,
        int firstSecond = 0,
        double speed = 30)
    {
        const int SamplesPerSecond = 50;
        const double Gravity = 9.80665;
        int ticks = (2 * stoppedSeconds + movingSeconds) * SamplesPerSecond;
        for (int tick = 0; tick < ticks; tick++)
        {
            double elapsed = (double)tick / SamplesPerSecond;
            bool moving = elapsed >= stoppedSeconds && elapsed < stoppedSeconds + movingSeconds;
            DateTimeOffset time = Origin.AddMilliseconds(firstSecond * 1000L + tick * 20L);
            long sequence = firstSecond * SamplesPerSecond * 2L + tick * 2L;
            double distance = Math.Clamp(elapsed - stoppedSeconds, 0, movingSeconds) * speed;
            if (tick % SamplesPerSecond == 0)
            {
                yield return new()
                {
                    Sequence = sequence,
                    Kind = SensorDataKind.Geolocation,
                    SourceId = "synthetic-gps",
                    SourceTimestamp = time,
                    ArrivalTimestamp = time,
                    Geolocation = new(
                        LatitudeDegrees: 47,
                        LongitudeDegrees: -122 + distance / 75_800,
                        AltitudeMeters: 100,
                        HorizontalAccuracyMeters: 3,
                        VerticalAccuracyMeters: 5,
                        SpeedMetersPerSecond: moving ? speed : 0,
                        SpeedValid: true,
                        CourseDegrees: 90,
                        CourseValid: moving,
                        PositionSource: GpsPositionSource.Satellite,
                        IsRemoteSource: false,
                        CoordinateTimestamp: time,
                        SourceTimestamp: time,
                        PositionDilutionOfPrecision: 1,
                        HorizontalDilutionOfPrecision: 1,
                        VerticalDilutionOfPrecision: 1,
                        FixQuality: 1,
                        SatelliteCount: 8,
                        Confidence: 1)
                };
            }

            double turnRate = moving ? 0.025 * Math.Sin((elapsed - stoppedSeconds) * 0.15) : 0;
            yield return new()
            {
                Sequence = sequence + 1,
                Kind = SensorDataKind.Imu,
                SourceId = "synthetic-imu",
                SourceTimestamp = time,
                ArrivalTimestamp = time,
                Imu = new(
                    Acceleration: new Vec3(0, -speed * turnRate / Gravity, 1),
                    AngularRate: new Vec3(gyroBias + (moving ? movingDrift : 0)
                        + gyroNoise * Math.Sin(tick * 0.3), 0, turnRate) * (180 / Math.PI),
                    HasAngularRate: true,
                    MagneticHeadingDegrees: double.NaN,
                    MagneticHeadingConfidence: 0,
                    AbsolutePitchDegrees: double.NaN,
                    AbsoluteRollDegrees: double.NaN,
                    AbsoluteYawDegrees: double.NaN,
                    YawSource: default)
            };
        }
    }

    internal static async Task WriteAsync(string folder, params IEnumerable<SensorEnvelope>[] parts)
    {
        Directory.CreateDirectory(folder);
        CancellationToken token = TestContext.Current.CancellationToken;
        long rowNumber = 0;
        for (int index = 0; index < parts.Length; index++)
        {
            string path = Path.Combine(folder, $"part-{index + 1:D4}.csv");
            await using StreamWriter writer = new(path);
            await writer.WriteLineAsync(string.Join(';', SensorRecordingSchema.Fields.Select(static field => field.Name))
                .AsMemory(), token);

            foreach (SensorEnvelope envelope in parts[index])
            {
                SensorEnvelopeRow row = new(++rowNumber, envelope);
                StringBuilder line = new();
                for (int fieldIndex = 0; fieldIndex < SensorRecordingSchema.FieldCount; fieldIndex++)
                {
                    if (fieldIndex > 0)
                    {
                        line.Append(';');
                    }

                    string value = SensorRecordingSchema.FormatValue(
                        SensorRecordingSchema.GetValue(row, fieldIndex), SensorRecordingSchema.Fields[fieldIndex].Type);
                    line.Append(value.IndexOfAny([';', '"', '\r', '\n']) >= 0
                        ? $"\"{value.Replace("\"", "\"\"")}\""
                        : value);
                }

                await writer.WriteLineAsync(line.ToString().AsMemory(), token);
            }
        }

        await File.WriteAllTextAsync(Path.Combine(folder, "recording.manifest.json"), "{\"Version\":1}", token);
    }
}
