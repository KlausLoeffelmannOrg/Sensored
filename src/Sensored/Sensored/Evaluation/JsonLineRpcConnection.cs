using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Channels;

namespace Sensored;

internal sealed class EvaluationRpcException(int code, string message) : IOException(message)
{
    internal int Code { get; } = code;
}

/// <summary>
///  Runs JSON-RPC requests and ordered notifications over one connected duplex pipe.
/// </summary>
internal sealed class JsonLineRpcConnection : IAsyncDisposable
{
    private const string ProtocolVersion = "2.0";
    private readonly Stream _stream;
    private readonly StreamReader _reader;
    private readonly StreamWriter _writer;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly SemaphoreSlim _writeLock = new(1);
    private readonly ConcurrentDictionary<long, TaskCompletionSource<JsonElement>> _pending = new();
    private readonly Channel<Request> _notifications = Channel.CreateUnbounded<Request>(
        new UnboundedChannelOptions { SingleReader = true });
    private readonly Func<string, JsonElement, object?>? _handler;
    private readonly Action<string>? _afterResponse;
    private Task? _readLoop;
    private Task? _notificationLoop;
    private long _nextId;
    private int _disposed;

    internal JsonLineRpcConnection(
        Stream stream, Func<string, JsonElement, object?>? handler = null, Action<string>? afterResponse = null)
    {
        _stream = stream;
        _handler = handler;
        _afterResponse = afterResponse;
        UTF8Encoding encoding = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
        _reader = new(stream, encoding, detectEncodingFromByteOrderMarks: false, leaveOpen: true);
        _writer = new(stream, encoding, leaveOpen: true) { NewLine = "\n" };
    }

    internal event Action<string, JsonElement>? Notification;

    internal Task Completion
        => _readLoop ?? throw new InvalidOperationException("The pipe listener has not started.");

    internal void StartListening()
    {
        if (_readLoop is not null)
        {
            throw new InvalidOperationException("The pipe listener is already running.");
        }

        _readLoop = ReadAsync(_lifetime.Token);
        _notificationLoop = WriteNotificationsAsync(_lifetime.Token);
    }

    internal async Task<JsonElement> CallAsync(string method, object? parameters, CancellationToken cancellationToken)
    {
        long id = Interlocked.Increment(ref _nextId);
        TaskCompletionSource<JsonElement> response = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending[id] = response;
        try
        {
            using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(
                cancellationToken, _lifetime.Token);
            await WriteAsync(new Request(ProtocolVersion, method, parameters, id), linked.Token).ConfigureAwait(false);

            return await response.Task.WaitAsync(linked.Token).ConfigureAwait(false);
        }
        finally
        {
            _pending.TryRemove(id, out _);
        }
    }

    internal void PostNotification(string method, object value)
        => _notifications.Writer.TryWrite(new(ProtocolVersion, method, value, id: null));

    private async Task ReadAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (await _reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } line)
            {
                using JsonDocument document = JsonDocument.Parse(line);
                JsonElement root = document.RootElement;
                if (!root.TryGetProperty("jsonrpc", out JsonElement protocol) || protocol.GetString() != ProtocolVersion)
                {
                    continue;
                }

                if (root.TryGetProperty("method", out JsonElement methodNode) && methodNode.GetString() is { } method)
                {
                    root.TryGetProperty("params", out JsonElement parameters);
                    if (root.TryGetProperty("id", out JsonElement id) && id.TryGetInt64(out long requestId))
                    {
                        await RespondAsync(method, parameters, requestId, cancellationToken).ConfigureAwait(false);
                    }
                    else
                    {
                        Notification?.Invoke(method, parameters);
                    }
                }
                else if (root.TryGetProperty("id", out JsonElement id) && id.TryGetInt64(out long responseId)
                    && _pending.TryGetValue(responseId, out TaskCompletionSource<JsonElement>? pending))
                {
                    if (root.TryGetProperty("error", out JsonElement error))
                    {
                        pending.TrySetException(new EvaluationRpcException(
                            error.GetProperty("code").GetInt32(), error.GetProperty("message").GetString() ?? "RPC failed."));
                    }
                    else
                    {
                        pending.TrySetResult(root.GetProperty("result").Clone());
                    }
                }
            }
        }
        catch (Exception exception) when (exception is IOException or OperationCanceledException
            or ObjectDisposedException or JsonException or InvalidOperationException or KeyNotFoundException)
        {
            // End this connection; the worker can accept a new connection if its parent is still alive.
        }
        finally
        {
            _notifications.Writer.TryComplete();
            _lifetime.Cancel();
        }
    }

    private async Task RespondAsync(string method, JsonElement parameters, long id, CancellationToken cancellationToken)
    {
        object? result;
        try
        {
            result = _handler is null
                ? throw new EvaluationRpcException(-32601, "Unknown method.")
                : _handler(method, parameters);
        }
        catch (EvaluationRpcException exception)
        {
            await WriteAsync(new { jsonrpc = ProtocolVersion, id, error = new { code = exception.Code, message = exception.Message } },
                cancellationToken).ConfigureAwait(false);
            return;
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException
            or System.ComponentModel.Win32Exception or UnauthorizedAccessException)
        {
            await WriteAsync(new { jsonrpc = ProtocolVersion, id, error = new { code = -32000, message = exception.Message } },
                cancellationToken).ConfigureAwait(false);
            return;
        }

        await WriteAsync(new { jsonrpc = ProtocolVersion, id, result }, cancellationToken).ConfigureAwait(false);
        _afterResponse?.Invoke(method);
    }

    private async Task WriteNotificationsAsync(CancellationToken cancellationToken)
    {
        try
        {
            await foreach (Request request in _notifications.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
            {
                await WriteAsync(request, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (Exception exception) when (exception is IOException or OperationCanceledException or ObjectDisposedException)
        {
            _lifetime.Cancel();
        }
    }

    private async Task WriteAsync(object message, CancellationToken cancellationToken)
    {
        string text = JsonSerializer.Serialize(message, AtomicFile.JsonOptions);
        await _writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await _writer.WriteLineAsync(text.AsMemory(), cancellationToken).ConfigureAwait(false);
            await _writer.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _lifetime.Cancel();
        await _stream.DisposeAsync().ConfigureAwait(false);
        if (_readLoop is not null && _notificationLoop is not null)
        {
            await Task.WhenAll(_readLoop, _notificationLoop).ConfigureAwait(false);
        }

        _reader.Dispose();
    }

    private sealed record Request(
        string jsonrpc, string method,
        [property: JsonPropertyName("params"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] object? parameters,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? id);
}
