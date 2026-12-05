using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using WarpToolkit.Sensors;

namespace Sensored;

internal sealed record EvaluationRecording(
    string Name, string FolderPath, string[] Parts, string? Fingerprint, long Bytes,
    bool Finalized, DateTimeOffset CreatedAt);

/// <summary>
///  Lists recordings and fingerprints only finalized recording snapshots.
/// </summary>
internal static class EvaluationRecordingCatalog
{
    internal static IReadOnlyList<EvaluationRecording> Scan(string root)
    {
        if (!Directory.Exists(root))
        {
            return [];
        }

        return
        [
            .. Directory.EnumerateDirectories(root)
                .Where(static folder => !Path.GetFileName(folder).Equals("RawObd", StringComparison.OrdinalIgnoreCase))
                .Select(ScanFolder)
                .OrderBy(static recording => recording.CreatedAt)
                .ThenBy(static recording => recording.Name, StringComparer.Ordinal)
        ];
    }

    internal static EvaluationRecording ScanFolder(string folder)
    {
        const string ManifestName = "recording.manifest.json";
        string name = Path.GetFileName(folder);
        DateTimeOffset created = Directory.GetCreationTimeUtc(folder);

        try
        {
            string[] files = Directory.GetFiles(folder);
            string[] parts = files
                .Where(static path => SensorRecordingReader.DetectFormat(path) != SensorRecordingFormats.None
                    && Path.GetFileName(path).StartsWith("part-", StringComparison.Ordinal)
                    && !Path.GetFileName(path).Contains("--writing", StringComparison.Ordinal))
                .GroupBy(static path => GetPartIndex(path) is long index
                    ? index.ToString(CultureInfo.InvariantCulture)
                    : Path.GetFileName(path)[..^GetFormatSuffix(path).Length])
                .Select(static group => group.OrderBy(GetFormat).ThenBy(static path => path, StringComparer.Ordinal).First())
                .OrderBy(static path => GetPartIndex(path) ?? long.MaxValue)
                .ThenBy(static path => path, StringComparer.Ordinal)
                .ToArray();
            bool finalized = File.Exists(Path.Combine(folder, ManifestName))
                && !File.Exists(Path.Combine(folder, ManifestName + ".writing"))
                && !Directory.EnumerateFiles(folder, "part-*--writing*").Any();
            long bytes = 0;
            using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            if (finalized)
            {
                hash.AppendData(File.ReadAllBytes(Path.Combine(folder, ManifestName)));
            }

            foreach (string part in parts)
            {
                long length = new FileInfo(part).Length;
                bytes += length;
                if (finalized)
                {
                    hash.AppendData(Encoding.UTF8.GetBytes(
                        string.Create(CultureInfo.InvariantCulture, $"{Path.GetFileName(part)}|{length}\n")));
                }
            }

            string? fingerprint = finalized ? Convert.ToHexStringLower(hash.GetHashAndReset()) : null;

            return new(name, folder, parts, fingerprint, bytes, finalized, created);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            // A recorder or user may rename or remove files during the scan.
            return new(name, folder, [], null, 0, false, created);
        }
    }

    private static long? GetPartIndex(string path)
    {
        ReadOnlySpan<char> fileName = Path.GetFileName(path).AsSpan()[5..];
        int separator = fileName.IndexOfAny('-', '.');
        ReadOnlySpan<char> text = separator < 0 ? fileName : fileName[..separator];

        return long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out long index) ? index : null;
    }

    private static int GetFormat(string path)
        => GetFormatSuffix(path) switch
        {
            ".csv" => 0,
            ".compact.json" => 1,
            ".jsonl" => 2,
            _ => int.MaxValue
        };

    private static string GetFormatSuffix(string path)
        => path.EndsWith(".compact.json", StringComparison.OrdinalIgnoreCase)
            ? ".compact.json"
            : Path.GetExtension(path).ToLowerInvariant();
}
