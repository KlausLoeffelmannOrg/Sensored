namespace Sensored;

/// <summary>Integrates one measurement-time trip independently of speed source and render cadence.</summary>
internal sealed class VehicleTripAccumulator
{
    private DateTimeOffset _previousTime;
    private double _previousSpeed = double.NaN;
    private double _kilometers;

    internal double Kilometers => Volatile.Read(ref _kilometers);

    /// <summary>
    ///  Starts a new trip at <paramref name="kilometers"/>, for example to continue an earlier trip.
    /// </summary>
    internal void Restart(double kilometers)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(kilometers);

        Volatile.Write(ref _kilometers, double.IsFinite(kilometers) ? kilometers : 0d);
    }

    internal void Observe(DateTimeOffset time, double speed)
    {
        if (time <= _previousTime)
        {
            return;
        }

        double seconds = (time - _previousTime).TotalSeconds;
        if (double.IsFinite(speed) && speed >= 0d && double.IsFinite(_previousSpeed)
            && seconds <= 2d)
        {
            Volatile.Write(ref _kilometers, _kilometers + (_previousSpeed + speed) * 0.5d * seconds / 1000d);
        }

        _previousTime = time;
        _previousSpeed = double.IsFinite(speed) && speed >= 0d ? speed : double.NaN;
    }
}
