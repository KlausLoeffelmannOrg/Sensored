namespace Sensored;

/// <summary>
///  Applies a live duty cycle between bounded work slices.
/// </summary>
internal sealed class EvaluationThrottle
{
    private readonly TimeProvider _clock;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private readonly Func<CancellationToken, Task>? _waitForPermit;
    private int _dutyCyclePercent;
    private long _sliceStart;

    internal EvaluationThrottle(
        int dutyCyclePercent,
        TimeProvider? clock = null,
        Func<TimeSpan, CancellationToken, Task>? delay = null,
        Func<CancellationToken, Task>? waitForPermit = null)
    {
        _clock = clock ?? TimeProvider.System;
        _delay = delay ?? ((duration, token) => Task.Delay(duration, _clock, token));
        _waitForPermit = waitForPermit;
        DutyCyclePercent = dutyCyclePercent;
        _sliceStart = _clock.GetTimestamp();
    }

    internal int DutyCyclePercent
    {
        get => Volatile.Read(ref _dutyCyclePercent);
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 5);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(value, 100);
            Volatile.Write(ref _dutyCyclePercent, value);
        }
    }

    internal async Task YieldAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        int percent = DutyCyclePercent;
        if (percent < 100)
        {
            TimeSpan work = _clock.GetElapsedTime(_sliceStart);
            TimeSpan sleep = work * ((100d - percent) / percent);
            if (sleep > TimeSpan.Zero)
            {
                await _delay(sleep, cancellationToken).ConfigureAwait(false);
            }
        }

        await StartSliceAsync(cancellationToken).ConfigureAwait(false);
    }

    internal async Task StartSliceAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_waitForPermit is not null)
        {
            await _waitForPermit(cancellationToken).ConfigureAwait(false);
        }

        _sliceStart = _clock.GetTimestamp();
    }
}
