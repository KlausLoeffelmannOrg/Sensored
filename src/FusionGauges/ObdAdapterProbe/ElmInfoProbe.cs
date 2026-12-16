using System.Text;
using WarpToolkit.Windows.Bluetooth;

namespace ObdAdapterProbe;

internal sealed record ElmInfoExchange(string Command, string Response);

/// <summary>
///  Runs a fixed, read-only ELM327 query session: adapter identity, protocol detection,
///  supported PIDs, a live snapshot, vehicle information and stored/pending trouble codes.
/// </summary>
internal static class ElmInfoProbe
{
    // Read-only by construction: AT queries, mode 01 (live), 03/07 (DTC read) and 09 (vehicle info).
    // Mode 04 (clear DTCs) and any configuration-writing command are intentionally absent.
    internal static readonly (string Command, int TimeoutSeconds)[] Commands =
    [
        ("ATZ", 5), ("ATE0", 2), ("ATL1", 2), ("ATH0", 2), ("ATS1", 2),
        ("ATI", 2), ("AT@1", 2), ("STI", 2), ("STDI", 2), ("ATRV", 2),
        ("ATSP0", 2), ("0100", 20), ("ATDP", 2), ("ATDPN", 2),
        ("0120", 5), ("0140", 5), ("0160", 5), ("0101", 5),
        ("0104", 5), ("0105", 5), ("010C", 5), ("010D", 5), ("010F", 5), ("0111", 5),
        ("011F", 5), ("012F", 5), ("0131", 5), ("0133", 5), ("0142", 5), ("0146", 5), ("011C", 5),
        ("0900", 5), ("0902", 8), ("0904", 8), ("0906", 8), ("090A", 8),
        ("03", 8), ("07", 8)
    ];

    internal static async Task<IReadOnlyList<ElmInfoExchange>> RunAsync(IBluetoothTransport transport,
        TextWriter log, CancellationToken cancellationToken)
    {
        List<ElmInfoExchange> exchanges = [];
        StringBuilder buffer = new();
        using CancellationTokenSource receiving = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        await using IAsyncEnumerator<ReadOnlyMemory<byte>> receiver =
            transport.ReceiveAsync(receiving.Token).GetAsyncEnumerator(receiving.Token);
        Task<bool>? pending = null;
        try
        {
            foreach ((string command, int seconds) in Commands)
            {
                buffer.Clear();
                await log.WriteLineAsync($"TX: {command}");
                await transport.SendAsync(Encoding.ASCII.GetBytes(command + "\r"), cancellationToken);
                Task deadline = Task.Delay(TimeSpan.FromSeconds(seconds), cancellationToken);
                bool prompt = false;
                while (!prompt)
                {
                    pending ??= receiver.MoveNextAsync().AsTask();
                    if (await Task.WhenAny(pending, deadline) == deadline)
                    {
                        break;
                    }

                    if (!await pending)
                    {
                        throw new InvalidOperationException("Transport closed during the query session.");
                    }

                    pending = null;
                    foreach (byte value in receiver.Current.Span)
                    {
                        if (value == '>')
                        {
                            prompt = true;
                        }
                        else if (value is >= 32 and < 127 or 10 or 13)
                        {
                            buffer.Append((char)value);
                        }
                    }
                }

                string response = string.Join(" | ", buffer.ToString()
                    .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
                if (!prompt)
                {
                    response += " [no prompt; timed out]";
                }

                await log.WriteLineAsync($"RX: {response}");
                exchanges.Add(new(command, response));
            }
        }
        finally
        {
            receiving.Cancel();
            if (pending is not null)
            {
                // Finish an outstanding MoveNext before disposing the async enumerator.
                try
                {
                    await pending;
                }
                catch (OperationCanceledException)
                {
                }
            }
        }

        return exchanges;
    }
}
