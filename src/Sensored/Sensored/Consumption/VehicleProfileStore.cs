using System.Text.Json;
using System.Text.Json.Serialization;

namespace Sensored;

/// <summary>
///  Persists vehicle identities and per-device fuel snapshots in an optionally OneDrive-backed folder.
///  Reads never create folders. Unreadable fuel snapshots do not discard healthy sibling snapshots.
/// </summary>
internal sealed class VehicleProfileStore
{
    private const int SchemaVersion = 1;
    private static readonly JsonSerializerOptions s_json = new()
    {
        WriteIndented = true,
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true
    };

    private readonly string _deviceId;
    private readonly HashSet<string> _reportedSnapshots = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    ///  Creates a store without touching disk. Device identities must be GUIDs, not arbitrary paths.
    /// </summary>
    public VehicleProfileStore(string folder, string deviceId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        if (!Guid.TryParse(deviceId, out Guid parsedDeviceId) || parsedDeviceId == Guid.Empty)
        {
            throw new ArgumentException("The device identity must be a nonempty GUID.", nameof(deviceId));
        }

        Folder = Path.GetFullPath(folder);
        _deviceId = parsedDeviceId.ToString("N");
    }

    public string Folder { get; }

    /// <summary>
    ///  Finds the first existing personal or business OneDrive root, without creating any folders.
    /// </summary>
    public static string? FindOneDriveFolder()
    {
        foreach (string variable in new[] { "OneDriveConsumer", "OneDrive", "OneDriveCommercial" })
        {
            string? root = Environment.GetEnvironmentVariable(variable);
            if (!string.IsNullOrWhiteSpace(root) && Directory.Exists(root))
            {
                return Path.Combine(root, "Apps", "Sensored", "Vehicles");
            }
        }

        return null;
    }

    /// <summary>
    ///  Reads all saved profiles, validating their schema, identity and VIN.
    /// </summary>
    public IReadOnlyList<VehicleProfile> LoadProfiles()
    {
        if (!Directory.Exists(Folder))
        {
            return [];
        }

        List<VehicleProfile> profiles = [];
        foreach (string directory in Directory.GetDirectories(Folder).Order(StringComparer.Ordinal))
        {
            string path = Path.Combine(directory, "profile.json");
            if (!File.Exists(path))
            {
                continue;
            }

            ProfileDocument document = ReadDocument<ProfileDocument>(path);
            if (document.SchemaVersion != SchemaVersion || document.Profile is null)
            {
                throw new InvalidDataException($"Unsupported or incomplete vehicle profile: {path}");
            }

            VehicleProfile profile = document.Profile;
            ValidateStoredProfile(profile, path);
            if (!string.Equals(Path.GetFileName(directory), profile.Id.ToString("N"), StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException($"Vehicle identity does not match its folder: {path}");
            }

            profiles.Add(profile with { Vin = VehicleProfile.NormalizeVin(profile.Vin) });
        }

        return profiles;
    }

    /// <summary>
    ///  Resolves only an exact canonical VIN. Duplicate matches are unsafe and fail explicitly.
    /// </summary>
    public VehicleProfile? FindByVin(string? vin)
    {
        string? normalized = VehicleProfile.NormalizeVin(vin);
        if (normalized is null)
        {
            return null;
        }

        VehicleProfile[] matches = [.. LoadProfiles().Where(profile => profile.Vin == normalized)];
        if (matches.Length > 1)
        {
            throw new InvalidDataException($"Multiple vehicle profiles use VIN {normalized}.");
        }

        return matches.SingleOrDefault();
    }

    /// <summary>
    ///  Saves normalized metadata without reassigning an existing VIN or sharing it with another profile.
    /// </summary>
    public void SaveProfile(VehicleProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ValidateProfile(profile);
        VehicleProfile normalized = profile with { Vin = VehicleProfile.NormalizeVin(profile.Vin) };
        foreach (VehicleProfile existing in LoadProfiles())
        {
            if (existing.Id == normalized.Id)
            {
                if (existing.Vin is not null && normalized.Vin is not null && existing.Vin != normalized.Vin)
                {
                    throw new InvalidDataException("An existing vehicle identity cannot be assigned a different VIN.");
                }
            }
            else if (normalized.Vin is not null && existing.Vin == normalized.Vin)
            {
                throw new InvalidDataException("This VIN already belongs to another vehicle profile.");
            }
        }

        WriteDocument(
            Path.Combine(VehicleFolder(profile.Id), "profile.json"),
            new ProfileDocument(SchemaVersion, normalized));
    }

    /// <summary>
    ///  Takes capacity settings from the newest capacity change and coherent fill state from the newest
    ///  fuel observation. Each timestamped group outranks unversioned snapshots independently; a group
    ///  with no timestamps uses save time. History is merged, and missing snapshots yield an empty state.
    /// </summary>
    public VehicleFuelState LoadState(Guid vehicleId, Action<string>? reportWarning = null)
    {
        StateDocument[] documents = LoadStateDocuments(
            vehicleId: vehicleId,
            reportWarning: reportWarning,
            writePath: null,
            backupLocalSnapshot: out _);
        VehicleFuelState latest = documents.LastOrDefault()?.State ?? new VehicleFuelState();
        VehicleFuelState freshestObservation = documents
            .Where(document => document.State.FuelObservedAt is not null)
            .OrderBy(document => document.State.FuelObservedAt)
            .LastOrDefault()?.State ?? latest;
        VehicleFuelState freshestCapacity = documents
            .Where(document => document.State.CapacityUpdatedAt is not null)
            .OrderBy(document => document.State.CapacityUpdatedAt)
            .LastOrDefault()?.State ?? latest;
        VehicleFuelState baseline = latest with
        {
            CapacityUpdatedAt = freshestCapacity.CapacityUpdatedAt,
            LearnedCapacityLiters = freshestCapacity.LearnedCapacityLiters,
            TankCapacityOverrideLiters = freshestCapacity.TankCapacityOverrideLiters,
            FuelObservedAt = freshestObservation.FuelObservedAt,
            Detector = freshestObservation.Detector,
            LastDetectedFill = freshestObservation.LastDetectedFill,
            PendingReport = freshestObservation.PendingReport
        };

        return MergeHistory(baseline, documents);
    }

    /// <summary>
    ///  Writes only this device's snapshot, retaining historical values already synchronized from others.
    ///  A malformed local snapshot is backed up as part of replacing it. Other devices' files
    ///  and snapshots from an unsupported version are never rewritten.
    /// </summary>
    public void SaveState(Guid vehicleId, VehicleFuelState state, Action<string>? reportWarning = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        ValidateState(state);
        string path = Path.Combine(VehicleFolder(vehicleId), $"state-{_deviceId}.json");
        StateDocument[] documents = LoadStateDocuments(
            vehicleId: vehicleId,
            reportWarning: reportWarning,
            writePath: path,
            backupLocalSnapshot: out bool backupLocalSnapshot);
        VehicleFuelState merged = MergeHistory(state, documents);
        string? backup = backupLocalSnapshot ? path + $".{Guid.NewGuid():N}.corrupt" : null;
        WriteDocument(
            path,
            new StateDocument(SchemaVersion, DateTimeOffset.UtcNow, merged),
            backup);

        if (backup is not null)
        {
            reportWarning?.Invoke($"Recreated the local vehicle fuel snapshot. Original preserved at: {backup}");
        }

        _reportedSnapshots.Remove(path);
    }

    private string VehicleFolder(Guid vehicleId)
    {
        if (vehicleId == Guid.Empty)
        {
            throw new ArgumentException("The vehicle identity must be nonempty.", nameof(vehicleId));
        }

        return Path.Combine(Folder, vehicleId.ToString("N"));
    }

    private StateDocument[] LoadStateDocuments(
        Guid vehicleId,
        Action<string>? reportWarning,
        string? writePath,
        out bool backupLocalSnapshot)
    {
        backupLocalSnapshot = false;
        string[] paths;
        try
        {
            paths = Directory.GetFiles(VehicleFolder(vehicleId), "state-*.json");
        }
        catch (DirectoryNotFoundException)
        {
            return [];
        }

        List<StateDocument> documents = [];
        foreach (string path in paths.Order(StringComparer.Ordinal))
        {
            bool isWriteTarget = string.Equals(path, writePath, StringComparison.OrdinalIgnoreCase);
            StateDocument? document;
            try
            {
                document = ReadStateDocument(path);
            }
            catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
            {
                continue;
            }
            catch (Exception exception) when (exception is InvalidDataException or JsonException)
            {
                backupLocalSnapshot |= isWriteTarget;
                ReportSkippedSnapshot(path, exception.Message, reportWarning);
                continue;
            }

            if (document is null)
            {
                const string reason = "Unsupported vehicle fuel snapshot version.";
                if (isWriteTarget)
                {
                    throw new InvalidDataException($"{reason} The original was not changed: {path}");
                }

                ReportSkippedSnapshot(path, reason, reportWarning);
                continue;
            }

            _reportedSnapshots.Remove(path);
            documents.Add(document);
        }

        return [.. documents.OrderBy(document => document.UpdatedAt)];
    }

    private void ReportSkippedSnapshot(string path, string reason, Action<string>? reportWarning)
    {
        if (reportWarning is not null && _reportedSnapshots.Add(path))
        {
            reportWarning($"Skipped vehicle fuel snapshot '{path}': {reason}");
        }
    }

    private static StateDocument? ReadStateDocument(string path)
    {
        using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        using JsonDocument json = JsonSerializer.Deserialize<JsonDocument>(stream, s_json)
            ?? throw new InvalidDataException("The vehicle fuel snapshot is null.");
        JsonElement root = json.RootElement;
        if (root.ValueKind == JsonValueKind.Object
            && root.TryGetProperty(nameof(StateDocument.SchemaVersion), out JsonElement version)
            && version.ValueKind == JsonValueKind.Number
            && version.TryGetInt32(out int schema)
            && schema > 0
            && schema != SchemaVersion)
        {
            return null;
        }

        StateDocument? document = root.Deserialize<StateDocument>(s_json);
        if (document is null
            || document.SchemaVersion != SchemaVersion
            || document.UpdatedAt == default
            || document.UpdatedAt.Offset != TimeSpan.Zero
            || document.State is null)
        {
            throw new InvalidDataException("Incomplete vehicle fuel snapshot.");
        }

        try
        {
            ValidateState(document.State);
        }
        catch (ArgumentException exception)
        {
            throw new InvalidDataException("Invalid vehicle fuel snapshot.", exception);
        }

        return document;
    }

    private static VehicleFuelState MergeHistory(VehicleFuelState baseline, StateDocument[] documents)
        => baseline with
        {
            Reports = [.. documents.SelectMany(document => document.State.Reports).Concat(baseline.Reports).Distinct()],
            Sessions =
            [
                .. documents.SelectMany(document => document.State.Sessions)
                    .Concat(baseline.Sessions)
                    .GroupBy(session => session.Start)
                    .Select(checkpoints => checkpoints.Last())
            ],
            LegacyImported = baseline.LegacyImported || documents.Any(document => document.State.LegacyImported)
        };

    private static void ValidateProfile(VehicleProfile profile)
    {
        if (profile.Id == Guid.Empty || profile.Name is null || profile.Manufacturer is null || profile.Model is null)
        {
            throw new ArgumentException("A vehicle requires an identity and nonnull descriptive fields.", nameof(profile));
        }

        if (!string.IsNullOrWhiteSpace(profile.Vin) && VehicleProfile.NormalizeVin(profile.Vin) is null)
        {
            throw new ArgumentException("A VIN must contain 17 letters or digits, excluding I, O and Q.", nameof(profile));
        }
    }

    private static void ValidateStoredProfile(VehicleProfile profile, string path)
    {
        try
        {
            ValidateProfile(profile);
        }
        catch (ArgumentException exception)
        {
            throw new InvalidDataException($"Invalid vehicle profile: {path}", exception);
        }
    }

    private static void ValidateState(VehicleFuelState state)
    {
        if (state.Reports is null || state.Sessions is null
            || state.Reports.Any(report => report is null || report.Fill is null)
            || state.Sessions.Any(session => session is null)
            || state.PendingReport is { Fill: null })
        {
            throw new ArgumentException("Fuel history collections and their entries must not be null.", nameof(state));
        }
    }

    private static T ReadDocument<T>(string path) where T : class
    {
        try
        {
            using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);

            return JsonSerializer.Deserialize<T>(stream, s_json)
                ?? throw new InvalidDataException($"The vehicle document is null: {path}");
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"Malformed vehicle document: {path}", exception);
        }
    }

    private static void WriteDocument<T>(string path, T document, string? backup = null)
    {
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(document, s_json);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = path + $".{Guid.NewGuid():N}.tmp";
        try
        {
            using (FileStream stream = new(
                path: temporary,
                mode: FileMode.CreateNew,
                access: FileAccess.Write,
                share: FileShare.None))
            {
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }

            if (backup is null)
            {
                File.Move(temporary, path, overwrite: true);
            }
            else
            {
                File.Replace(temporary, path, backup);
            }
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    private sealed record ProfileDocument(int SchemaVersion, VehicleProfile Profile);

    private sealed record StateDocument(int SchemaVersion, DateTimeOffset UpdatedAt, VehicleFuelState State);
}
