namespace Sensored;

/// <summary>
///  Identifies how the fuel volume of a block was obtained.
/// </summary>
internal enum ConsumptionSource
{
    /// <summary>
    ///  No usable data.
    /// </summary>
    None,

    /// <summary>
    ///  Integrated from the reported engine fuel rate (PID 5E, or PID 9D converted from g/s).
    /// </summary>
    FuelRate,

    /// <summary>
    ///  Estimated from mass air flow (PID 10), corrected by commanded lambda and fuel trims when available.
    /// </summary>
    AirFlow,

    /// <summary>
    ///  Derived from the drop in fuel level and the tank capacity.
    /// </summary>
    FuelLevel,

    /// <summary>
    ///  The engine was stopped throughout; only battery operation or standstill.
    /// </summary>
    Battery
}

/// <summary>
///  Contains one held set of OBD values; NaN marks unavailable or stale measurements.
/// </summary>
/// <param name="FuelSystemStatus">The raw PID 03 fuel system 1 status byte.</param>
/// <param name="CommandedLambda">The commanded equivalence ratio (PID 44).</param>
/// <param name="ShortTermTrimBank1Percent">The short term fuel trim of bank 1 (PID 06).</param>
/// <param name="LongTermTrimBank1Percent">The long term fuel trim of bank 1 (PID 07).</param>
/// <param name="ShortTermTrimBank2Percent">The short term fuel trim of bank 2 (PID 08).</param>
/// <param name="LongTermTrimBank2Percent">The long term fuel trim of bank 2 (PID 09).</param>
/// <param name="AbsoluteLoadPercent">The absolute load (PID 43).</param>
/// <param name="RelativePedalPercent">The relative accelerator pedal position (PID 5A).</param>
internal readonly record struct ConsumptionSample(
    DateTimeOffset Time,
    double SpeedKph,
    double Rpm,
    double FuelLevelPercent,
    double FuelRateLitersPerHour,
    double MassAirFlowGramsPerSecond,
    double CommandedThrottlePercent,
    double ActualThrottlePercent,
    double BatteryPercent,
    double FuelSystemStatus = double.NaN,
    double CommandedLambda = double.NaN,
    double ShortTermTrimBank1Percent = double.NaN,
    double LongTermTrimBank1Percent = double.NaN,
    double ShortTermTrimBank2Percent = double.NaN,
    double LongTermTrimBank2Percent = double.NaN,
    double AbsoluteLoadPercent = double.NaN,
    double RelativePedalPercent = double.NaN);

/// <summary>
///  Summarizes fuel use, distance, driving style and battery state for a span of time.
/// </summary>
internal sealed record ConsumptionBlock(
    DateTimeOffset Start,
    TimeSpan Duration,
    double Liters,
    double Kilometers,
    double SportinessPercent,
    double BatteryStartPercent,
    double BatteryEndPercent,
    TimeSpan PureBatteryTime,
    ConsumptionSource Source)
{
    /// <summary>
    ///  Gets the economy in L/100 km or US mpg for the selected unit, or NaN.
    /// </summary>
    internal double Economy(WarpToolkit.WinForms.DirectX.Gauges.D2DFuelUnit unit)
        => FuelUnits.Economy(Liters, Kilometers, unit);
}

/// <summary>
///  Integrates fuel use per minute and aggregates it into blocks of any whole-minute length.
/// </summary>
/// <remarks>
///  Fuel flow prefers a reported fuel rate (PID 5E or 9D), then mass air flow corrected by commanded
///  lambda and fuel trims, with deceleration fuel cuts counted as zero flow; see <see cref="FuelFlowModel"/>.
///  While moving with the engine stopped and a battery
///  reading available, the vehicle runs on its battery and fuel flow is zero. Blocks lacking flow data
///  fall back to the smoothed fuel-level drop, which requires a known tank capacity.
/// </remarks>
internal sealed class ConsumptionTracker
{
    /// <summary>
    ///  Gets the air-fuel ratio of a stoichiometric gasoline mixture.
    /// </summary>
    internal const double StoichiometricAirFuelRatio = 14.7d;

    /// <summary>
    ///  Gets the gasoline density in grams per liter.
    /// </summary>
    internal const double FuelDensityGramsPerLiter = 745d;

    private const double MovingKph = 1d;
    private const double EngineRunningRpm = 50d;
    private const int LevelWindowSize = 5;
    private static readonly TimeSpan s_maximumGap = TimeSpan.FromSeconds(10);

    private readonly TimeSpan _sliceLength;
    private readonly List<Slice> _slices = [];
    private readonly List<double> _levelWindow = [];
    private readonly FuelFlowModel _flowModel = new();
    private ConsumptionSample? _previous;
    private DateTimeOffset _sessionStart;
    private ConsumptionBlock? _continued;

    /// <summary>
    ///  Creates an empty tracker.
    /// </summary>
    /// <param name="sliceLength">The aggregation granularity; blocks are whole multiples of it.</param>
    internal ConsumptionTracker(TimeSpan? sliceLength = null)
    {
        _sliceLength = sliceLength ?? TimeSpan.FromMinutes(1);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(_sliceLength, TimeSpan.Zero);
    }

    /// <summary>
    ///  Gets a counter that changes whenever integrated data changes.
    /// </summary>
    internal int Version { get; private set; }

    /// <summary>
    ///  Gets whether any sample was observed.
    /// </summary>
    internal bool HasData
        => _slices.Count > 0;

    /// <summary>
    ///  Gets the earlier session this session continues, or <see langword="null"/>.
    /// </summary>
    internal ConsumptionBlock? Continued
        => _continued;

    /// <summary>
    ///  Clears the session.
    /// </summary>
    internal void Reset()
    {
        _slices.Clear();
        _levelWindow.Clear();
        _previous = null;
        _continued = null;
        Version++;
    }

    /// <summary>
    ///  Starts an empty session that continues an earlier session's totals.
    /// </summary>
    /// <param name="previous">The persisted totals of the session to continue.</param>
    internal void Continue(ConsumptionBlock previous)
    {
        ArgumentNullException.ThrowIfNull(previous);

        Reset();
        _continued = previous;
    }

    /// <summary>
    ///  Ends the integration interval without ending the current session.
    /// </summary>
    internal void ObserveDisconnected()
    {
        _previous = null;
        _levelWindow.Clear();
    }

    /// <summary>
    ///  Integrates the time since the previous sample using the current sample's held values.
    /// </summary>
    internal void Observe(ConsumptionSample sample)
    {
        if (_previous is not { } previous)
        {
            if (!HasData)
            {
                _sessionStart = sample.Time;
            }

            _previous = sample;
            SliceAt(sample.Time).Observe(sample, SmoothedLevel(sample.FuelLevelPercent));
            Version++;

            return;
        }

        TimeSpan elapsed = sample.Time - previous.Time;
        if (elapsed <= TimeSpan.Zero)
        {
            return;
        }

        FuelFlowEstimate flow = _flowModel.Observe(sample);
        _previous = sample;
        Slice slice = SliceAt(sample.Time);
        slice.Observe(sample, SmoothedLevel(sample.FuelLevelPercent));
        slice.LastTime = sample.Time;
        Version++;
        if (elapsed > s_maximumGap)
        {
            return;
        }

        double seconds = elapsed.TotalSeconds;
        if (double.IsFinite(sample.SpeedKph) && double.IsFinite(previous.SpeedKph))
        {
            slice.Kilometers += (sample.SpeedKph + previous.SpeedKph) / 2d * seconds / 3600d;
        }

        bool moving = double.IsFinite(sample.SpeedKph) && sample.SpeedKph > MovingKph;
        bool engineStopped = double.IsFinite(sample.Rpm) && sample.Rpm < EngineRunningRpm;
        bool engineRunning = double.IsFinite(sample.Rpm) && sample.Rpm >= EngineRunningRpm;
        if (moving && engineStopped && double.IsFinite(sample.BatteryPercent))
        {
            slice.PureBatterySeconds += seconds;
            slice.BatterySeconds += seconds;
        }
        else if (engineStopped)
        {
            slice.BatterySeconds += seconds;
        }
        else if (flow.Source == FuelFlowSource.MeasuredFuelRate)
        {
            slice.MeasuredLiters += flow.LitersPerHour * seconds / 3600d;
            slice.FuelRateSeconds += seconds;
        }
        else if (flow.Source is FuelFlowSource.MafLambdaTrim or FuelFlowSource.MafStoich or FuelFlowSource.FuelCut)
        {
            slice.MeasuredLiters += flow.LitersPerHour * seconds / 3600d;
            slice.AirFlowSeconds += seconds;
        }
        else
        {
            slice.UnknownSeconds += seconds;
        }

        double throttle = MeanOfFinite(sample.CommandedThrottlePercent, sample.ActualThrottlePercent);
        if (moving && engineRunning && double.IsFinite(throttle))
        {
            slice.ThrottleSum += throttle * seconds;
            slice.ThrottleSeconds += seconds;
        }
    }

    /// <summary>
    ///  Aggregates the session into consecutive blocks; the last block may be partial.
    /// </summary>
    /// <param name="blockLength">The block length; rounded down to whole slices, at least one.</param>
    /// <param name="capacityLiters">The tank capacity for fuel-level fallback, or NaN.</param>
    internal IReadOnlyList<ConsumptionBlock> Blocks(TimeSpan blockLength, double capacityLiters)
    {
        int slicesPerBlock = Math.Max(1, (int)(blockLength.Ticks / _sliceLength.Ticks));
        TimeSpan length = _sliceLength * slicesPerBlock;
        List<ConsumptionBlock> blocks = [];
        IGrouping<long, Slice>[] groups = [.. _slices.GroupBy(slice => slice.Index / slicesPerBlock)];
        for (int index = 0; index < groups.Length; index++)
        {
            DateTimeOffset start = _sessionStart + length * groups[index].Key;
            bool complete = index < groups.Length - 1;
            blocks.Add(Aggregate(start, length, [.. groups[index]], capacityLiters, complete));
        }

        return blocks;
    }

    /// <summary>
    ///  Aggregates the whole session, or returns <see langword="null"/> without data.
    /// </summary>
    internal ConsumptionBlock? Session(double capacityLiters)
    {
        ConsumptionBlock? current = _slices.Count == 0
            ? null
            : Aggregate(_sessionStart, TimeSpan.MaxValue, _slices, capacityLiters, complete: false);

        return _continued is { } continued
            ? Combine(continued, current)
            : current;
    }

    /// <summary>
    ///  Combines an earlier session with the session that continues it, keeping the earlier start so
    ///  the persisted checkpoint of the earlier session is replaced rather than counted twice.
    /// </summary>
    internal static ConsumptionBlock Combine(ConsumptionBlock earlier, ConsumptionBlock? later)
    {
        if (later is null)
        {
            return earlier;
        }

        DateTimeOffset end = later.Start + later.Duration;
        TimeSpan span = end > earlier.Start + earlier.Duration
            ? end - earlier.Start
            : earlier.Duration;

        return new ConsumptionBlock(
            Start: earlier.Start,
            Duration: span,
            Liters: SumOfFinite(earlier.Liters, later.Liters),
            Kilometers: SumOfFinite(earlier.Kilometers, later.Kilometers),
            SportinessPercent: WeightedMean(
                earlier.SportinessPercent,
                earlier.Duration,
                later.SportinessPercent,
                later.Duration),
            BatteryStartPercent: double.IsFinite(earlier.BatteryStartPercent)
                ? earlier.BatteryStartPercent
                : later.BatteryStartPercent,
            BatteryEndPercent: double.IsFinite(later.BatteryEndPercent)
                ? later.BatteryEndPercent
                : earlier.BatteryEndPercent,
            PureBatteryTime: earlier.PureBatteryTime + later.PureBatteryTime,
            Source: later.Source == ConsumptionSource.None
                ? earlier.Source
                : later.Source);
    }

    private static double SumOfFinite(double first, double second)
        => (double.IsFinite(first), double.IsFinite(second)) switch
        {
            (true, true) => first + second,
            (true, false) => first,
            (false, true) => second,
            _ => double.NaN
        };

    private static double WeightedMean(double first, TimeSpan firstWeight, double second, TimeSpan secondWeight)
    {
        bool firstValid = double.IsFinite(first) && firstWeight > TimeSpan.Zero;
        bool secondValid = double.IsFinite(second) && secondWeight > TimeSpan.Zero;

        return (firstValid, secondValid) switch
        {
            (true, true) => (first * firstWeight.TotalSeconds + second * secondWeight.TotalSeconds)
                / (firstWeight.TotalSeconds + secondWeight.TotalSeconds),
            (true, false) => first,
            (false, true) => second,
            _ => double.NaN
        };
    }

    private static ConsumptionBlock Aggregate(
        DateTimeOffset start,
        TimeSpan length,
        IReadOnlyList<Slice> slices,
        double capacityLiters,
        bool complete)
    {
        double measuredLiters = slices.Sum(slice => slice.MeasuredLiters);
        double fuelRateSeconds = slices.Sum(slice => slice.FuelRateSeconds);
        double airFlowSeconds = slices.Sum(slice => slice.AirFlowSeconds);
        double batterySeconds = slices.Sum(slice => slice.BatterySeconds);
        double unknownSeconds = slices.Sum(slice => slice.UnknownSeconds);
        double measuredSeconds = fuelRateSeconds + airFlowSeconds + batterySeconds;
        double throttleSeconds = slices.Sum(slice => slice.ThrottleSeconds);
        double levelStart = slices.Select(slice => slice.LevelStart).FirstOrDefault(double.IsFinite, double.NaN);
        double levelEnd = slices.Select(slice => slice.LevelEnd).LastOrDefault(double.IsFinite, double.NaN);

        double liters;
        ConsumptionSource source;
        if (unknownSeconds > measuredSeconds)
        {
            liters = double.IsFinite(levelStart) && double.IsFinite(levelEnd)
                ? Math.Max(0d, levelStart - levelEnd) * capacityLiters / 100d
                : double.NaN;
            source = ConsumptionSource.FuelLevel;
        }
        else if (measuredSeconds > 0d)
        {
            double fuelSeconds = fuelRateSeconds + airFlowSeconds;
            liters = fuelSeconds > 0d && unknownSeconds > 0d
                ? measuredLiters + measuredLiters / measuredSeconds * unknownSeconds
                : measuredLiters;
            source = fuelSeconds == 0d
                ? ConsumptionSource.Battery
                : fuelRateSeconds >= airFlowSeconds
                    ? ConsumptionSource.FuelRate
                    : ConsumptionSource.AirFlow;
        }
        else
        {
            liters = double.NaN;
            source = ConsumptionSource.None;
        }

        DateTimeOffset last = slices[^1].LastTime;
        TimeSpan observed = last - start;
        TimeSpan duration = complete || observed >= length
            ? length
            : observed;

        return new ConsumptionBlock(
            Start: start,
            Duration: duration < TimeSpan.Zero ? TimeSpan.Zero : duration,
            Liters: liters,
            Kilometers: slices.Sum(slice => slice.Kilometers),
            SportinessPercent: throttleSeconds > 0d
                ? slices.Sum(slice => slice.ThrottleSum) / throttleSeconds
                : double.NaN,
            BatteryStartPercent: slices.Select(slice => slice.BatteryStart).FirstOrDefault(double.IsFinite, double.NaN),
            BatteryEndPercent: slices.Select(slice => slice.BatteryEnd).LastOrDefault(double.IsFinite, double.NaN),
            PureBatteryTime: TimeSpan.FromSeconds(slices.Sum(slice => slice.PureBatterySeconds)),
            Source: source);
    }

    private Slice SliceAt(DateTimeOffset time)
    {
        long index = Math.Max(0L, (time - _sessionStart).Ticks / _sliceLength.Ticks);
        if (_slices.Count > 0 && _slices[^1].Index == index)
        {
            return _slices[^1];
        }

        Slice slice = new(index) { LastTime = time };
        _slices.Add(slice);

        return slice;
    }

    private double SmoothedLevel(double percent)
    {
        if (!double.IsFinite(percent))
        {
            return double.NaN;
        }

        _levelWindow.Add(percent);
        if (_levelWindow.Count > LevelWindowSize)
        {
            _levelWindow.RemoveAt(0);
        }

        double[] sorted = [.. _levelWindow];
        Array.Sort(sorted);

        return sorted[sorted.Length / 2];
    }

    private static double MeanOfFinite(double first, double second)
        => (double.IsFinite(first), double.IsFinite(second)) switch
        {
            (true, true) => (first + second) / 2d,
            (true, false) => first,
            (false, true) => second,
            _ => double.NaN
        };

    /// <summary>
    ///  Accumulates one slice of the session.
    /// </summary>
    private sealed class Slice(long index)
    {
        internal long Index { get; } = index;
        internal DateTimeOffset LastTime { get; set; }
        internal double MeasuredLiters { get; set; }
        internal double FuelRateSeconds { get; set; }
        internal double AirFlowSeconds { get; set; }
        internal double BatterySeconds { get; set; }
        internal double PureBatterySeconds { get; set; }
        internal double UnknownSeconds { get; set; }
        internal double Kilometers { get; set; }
        internal double ThrottleSum { get; set; }
        internal double ThrottleSeconds { get; set; }
        internal double LevelStart { get; private set; } = double.NaN;
        internal double LevelEnd { get; private set; } = double.NaN;
        internal double BatteryStart { get; private set; } = double.NaN;
        internal double BatteryEnd { get; private set; } = double.NaN;

        internal void Observe(ConsumptionSample sample, double smoothedLevel)
        {
            if (double.IsFinite(smoothedLevel))
            {
                if (double.IsNaN(LevelStart))
                {
                    LevelStart = smoothedLevel;
                }

                LevelEnd = smoothedLevel;
            }

            if (double.IsFinite(sample.BatteryPercent))
            {
                if (double.IsNaN(BatteryStart))
                {
                    BatteryStart = sample.BatteryPercent;
                }

                BatteryEnd = sample.BatteryPercent;
            }
        }
    }
}
