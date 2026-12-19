namespace ObdAdapterProbe;

/// <summary>
///  Classifies a raw adapter reply so unknown adapters can be triaged from a single capture.
/// </summary>
internal enum ElmResponseKind
{
    None,
    Binary,
    Incomplete,
    Ok,
    Identity,
    Unknown,
    Searching,
    NoData,
    Stopped,
    BusError,
    Data,
    Text
}

/// <summary>
///  Applies the ELM327 status vocabulary (prompt, <c>?</c>, <c>SEARCHING...</c>, <c>BUS INIT</c>,
///  <c>NO DATA</c>, <c>STOPPED</c>, <c>UNABLE TO CONNECT</c>, <c>CAN ERROR</c>, <c>BUFFER FULL</c>)
///  to a raw reply without assuming echo, line-feed or space settings.
/// </summary>
internal static class ElmResponseClassifier
{
    /// <summary>
    ///  Returns the most specific state for <paramref name="raw"/>; NUL padding is ignored.
    /// </summary>
    internal static ElmResponseKind Classify(string raw)
    {
        if (raw.Length == 0)
        {
            return ElmResponseKind.None;
        }

        if (raw.Any(character => character > 127 || (character < 32 && character is not ('\r' or '\n' or '\t' or '\0'))))
        {
            return ElmResponseKind.Binary;
        }

        if (!raw.Contains('>'))
        {
            return ElmResponseKind.Incomplete;
        }

        string[] lines = [.. raw
            .Replace("\0", "", StringComparison.Ordinal)
            .Replace(">", "", StringComparison.Ordinal)
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(line => line.ToUpperInvariant())];
        string compact = string.Concat(lines).Replace(" ", "", StringComparison.Ordinal);

        if (lines.Length == 0)
        {
            return ElmResponseKind.Ok;
        }

        if (lines.Any(line => line.StartsWith("ELM327", StringComparison.Ordinal)
            || line.StartsWith("STN", StringComparison.Ordinal)
            || line.StartsWith("OBDLINK", StringComparison.Ordinal)
            || line.StartsWith("VLINKER", StringComparison.Ordinal)))
        {
            return ElmResponseKind.Identity;
        }

        if (lines[^1] == "?")
        {
            return ElmResponseKind.Unknown;
        }

        if (compact.Contains("NODATA", StringComparison.Ordinal))
        {
            return ElmResponseKind.NoData;
        }

        if (compact.Contains("STOPPED", StringComparison.Ordinal))
        {
            return ElmResponseKind.Stopped;
        }

        if (compact.Contains("UNABLETOCONNECT", StringComparison.Ordinal)
            || compact.Contains("ERROR", StringComparison.Ordinal)
            || compact.Contains("BUFFERFULL", StringComparison.Ordinal)
            || compact.Contains("BUSBUSY", StringComparison.Ordinal)
            || (compact.Contains("BUSINIT", StringComparison.Ordinal)
                && !compact.Contains("BUSINIT:OK", StringComparison.Ordinal)
                && !compact.Contains("BUSINIT:...OK", StringComparison.Ordinal)))
        {
            return ElmResponseKind.BusError;
        }

        string[] payload = [.. lines.Where(line => line is not ("SEARCHING..." or "OK")
            && !line.StartsWith("BUS INIT", StringComparison.Ordinal))];

        if (payload.Length == 0)
        {
            return lines.Contains("OK")
                ? ElmResponseKind.Ok
                : ElmResponseKind.Searching;
        }

        return payload.All(line => line.Replace(" ", "", StringComparison.Ordinal)
            .Replace(":", "", StringComparison.Ordinal)
            .All(Uri.IsHexDigit))
                ? ElmResponseKind.Data
                : ElmResponseKind.Text;
    }
}
