namespace Sensored;

/// <summary>
///  Resolves the worker's durable files independently of the recordings root.
/// </summary>
internal sealed class EvaluationPaths(string dataRoot)
{
    internal static string Root { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "WARP", "Sensored", "Learning", "v1");

    internal string DataRoot { get; } = Path.TrimEndingDirectorySeparator(Path.GetFullPath(dataRoot));

    internal string Ledger => Path.Combine(DataRoot, "ledger.json");
    internal string Journal => Path.Combine(DataRoot, "journal.jsonl");
    internal string Status => Path.Combine(DataRoot, "status.json");
    internal string Checkpoints => Path.Combine(DataRoot, "checkpoints");
    internal string Results => Path.Combine(DataRoot, "results");
    internal string Model => Path.Combine(DataRoot, "artifacts", "learned-model.json");
    internal string WorkerLog => Path.Combine(DataRoot, "worker.log");

    internal string Checkpoint(string name)
        => Path.Combine(Checkpoints, SanitizeName(name) + ".json");

    internal string Result(string name)
        => Path.Combine(Results, SanitizeName(name) + ".json");

    internal void DeleteCheckpoint(string name)
    {
        string path = Checkpoint(name);
        try
        {
            File.Delete(path + ".bak");
            File.Delete(path);
        }
        catch (DirectoryNotFoundException)
        {
            // A new data root need not have a checkpoints directory yet.
        }
    }

    internal void DeleteStagingFiles()
    {
        Directory.CreateDirectory(DataRoot);
        Directory.CreateDirectory(Checkpoints);
        Directory.CreateDirectory(Results);

        foreach (string file in Directory.EnumerateFiles(DataRoot, "*.writing", SearchOption.AllDirectories))
        {
            File.Delete(file);
        }
    }

    private static string SanitizeName(string name)
    {
        char[] invalid = Path.GetInvalidFileNameChars();
        return string.Concat(name.Select(character => invalid.Contains(character) ? '_' : character));
    }
}
