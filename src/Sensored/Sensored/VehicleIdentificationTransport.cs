using System.Runtime.CompilerServices;
using System.Text;
using WarpToolkit.Windows.Bluetooth;

namespace Sensored;

/// <summary>
///  Inserts one read-only VIN request after ELM initialization and before Mode 01 discovery.
///  The existing session remains the sole command owner; no second Bluetooth connection is opened.
/// </summary>
internal sealed class VehicleIdentificationTransportFactory(
    IBluetoothTransportFactory inner,
    ObdAdapterKind adapter,
    Action<VehicleIdentification?> publish,
    Action<ObdDiagnosticEntry>? traffic) : IBluetoothTransportFactory
{
    private readonly IBluetoothTransportFactory _inner = inner;
    private readonly ObdAdapterKind _adapter = adapter;
    private readonly Action<VehicleIdentification?> _publish = publish;
    private readonly Action<ObdDiagnosticEntry>? _traffic = traffic;
    private bool _probeTimedOut;

    public IBluetoothTransport Create(BluetoothDeviceProfile profile)
    {
        _publish(null);
        return new Transport(_inner.Create(profile), this);
    }

    private sealed class Transport(
        IBluetoothTransport inner,
        VehicleIdentificationTransportFactory owner) : IBluetoothTransport
    {
        private readonly object _gate = new();
        private readonly StringBuilder _reply = new();
        private TaskCompletionSource<string>? _pending;
        private bool _attempted;

        public bool IsConnected
            => inner.IsConnected;

        public event EventHandler<BluetoothConnectionStateChangedEventArgs>? ConnectionStateChanged
        {
            add => inner.ConnectionStateChanged += value;
            remove => inner.ConnectionStateChanged -= value;
        }

        public Task ConnectAsync(CancellationToken cancellationToken)
            => inner.ConnectAsync(cancellationToken);

        public async Task SendAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken)
        {
            if (!_attempted && Encoding.ASCII.GetString(data.Span).StartsWith("01", StringComparison.Ordinal))
            {
                _attempted = true;
                if (owner._adapter == ObdAdapterKind.BlueDriver || owner._probeTimedOut)
                {
                    owner._publish(new(null, "VIN query unavailable for this adapter session; choose the car manually."));
                }
                else
                {
                    TaskCompletionSource<string> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
                    lock (_gate)
                    {
                        _reply.Clear();
                        _pending = completion;
                    }

                    using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    timeout.CancelAfter(TimeSpan.FromSeconds(4));
                    owner._traffic?.Invoke(new(DateTimeOffset.UtcNow, "TX", "0902"));
                    try
                    {
                        await inner.SendAsync(Encoding.ASCII.GetBytes("0902\r"), timeout.Token).ConfigureAwait(false);
                        string response = await completion.Task.WaitAsync(timeout.Token).ConfigureAwait(false);
                        owner._traffic?.Invoke(new(DateTimeOffset.UtcNow, "RX", response));
                        try
                        {
                            owner._publish(VehicleIdentification.Parse(response));
                        }
                        catch (FormatException exception)
                        {
                            owner._publish(new(null, $"Invalid VIN reply: {exception.Message} Choose the car manually."));
                        }
                    }
                    catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                    {
                        // A missing prompt makes this stream unsafe to reuse. Reconnect once without probing.
                        owner._probeTimedOut = true;
                        throw new BluetoothException("VIN request timed out; reconnecting without vehicle identification.");
                    }
                    finally
                    {
                        lock (_gate)
                        {
                            _pending = null;
                        }
                    }
                }
            }

            await inner.SendAsync(data, cancellationToken).ConfigureAwait(false);
        }

        public async IAsyncEnumerable<ReadOnlyMemory<byte>> ReceiveAsync(
            [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await foreach (ReadOnlyMemory<byte> data in inner.ReceiveAsync(cancellationToken).ConfigureAwait(false))
            {
                List<byte> forwarded = [];
                lock (_gate)
                {
                    foreach (byte value in data.Span)
                    {
                        if (_pending is not { } pending)
                        {
                            forwarded.Add(value);
                        }
                        else if (value == '>')
                        {
                            _pending = null;
                            pending.TrySetResult(_reply.ToString());
                            _reply.Clear();
                        }
                        else if (_reply.Length >= 16384)
                        {
                            pending.TrySetException(new BluetoothException("VIN response exceeded the receive limit."));
                            throw new BluetoothException("VIN response exceeded the receive limit.");
                        }
                        else
                        {
                            _reply.Append((char)value);
                        }
                    }
                }

                if (forwarded.Count > 0)
                {
                    yield return forwarded.ToArray();
                }
            }
        }

        public ValueTask DisposeAsync()
            => inner.DisposeAsync();
    }
}
