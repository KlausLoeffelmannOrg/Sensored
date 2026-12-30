using System.Text.Json.Nodes;
using Sensored;

namespace FusionGauges.Tests;

/// <summary>
///  Verifies exact vehicle identity and synchronization of per-device fuel snapshots.
/// </summary>
public sealed class VehicleProfileStoreTests : IDisposable
{
    private const string FirstDevice = "11111111111111111111111111111111";
    private const string SecondDevice = "22222222222222222222222222222222";
    private const string FirstVin = "1HGCM82633A004352";
    private const string SecondVin = "1HGCM82633A004353";
    private readonly string _folder = Path.Combine(
        Directory.GetCurrentDirectory(),
        $"vehicle-profile-tests-{Guid.NewGuid():N}");

    [Theory]
    [InlineData(" 1hgcm82633a004352 ", FirstVin)]
    [InlineData(null, null)]
    [InlineData("   ", null)]
    [InlineData("1HGCM82633A00435", null)]
    [InlineData("1HGCM82633A0043520", null)]
    [InlineData("IHGCM82633A004352", null)]
    [InlineData("OHGCM82633A004352", null)]
    [InlineData("QHGCM82633A004352", null)]
    [InlineData("1HGCM82633A00435-", null)]
    public void NormalizesOnlyValidVins(string? input, string? expected)
        => Assert.Equal(expected, VehicleProfile.NormalizeVin(input));

    [Fact]
    public void MatchingUsesOnlyExactVinAndKeepsSameModelVehiclesSeparate()
    {
        VehicleProfileStore store = new(_folder, FirstDevice);
        Assert.Empty(store.LoadProfiles());
        Assert.Empty(store.LoadState(Guid.NewGuid()).Reports);
        Assert.False(Directory.Exists(_folder));
        VehicleProfile first = new()
        {
            Name = "First car",
            Manufacturer = "Honda",
            Model = "Accord",
            Vin = $" {FirstVin.ToLowerInvariant()} "
        };
        VehicleProfile second = first with { Id = Guid.NewGuid(), Name = "Second car", Vin = SecondVin };
        VehicleProfile manual = first with { Id = Guid.NewGuid(), Name = "Unidentified car", Vin = null };
        store.SaveProfile(first);
        store.SaveProfile(second);
        store.SaveProfile(manual);
        store.SaveState(first.Id, new VehicleFuelState { LearnedCapacityLiters = 55d });
        store.SaveState(second.Id, new VehicleFuelState { LearnedCapacityLiters = 60d });

        Assert.Equal(first.Id, store.FindByVin($" {FirstVin.ToLowerInvariant()} ")!.Id);
        Assert.Equal(second.Id, store.FindByVin(SecondVin)!.Id);
        Assert.Null(store.FindByVin("1HGCM82633A004354"));
        Assert.Null(store.FindByVin(null));
        Assert.Null(store.FindByVin("Honda Accord"));
        Assert.Equal(3, store.LoadProfiles().Count);
        Assert.Equal(55d, store.LoadState(first.Id).LearnedCapacityLiters);
        Assert.Equal(60d, store.LoadState(second.Id).LearnedCapacityLiters);
        Assert.Equal("First car", first.ToString());
    }

    [Fact]
    public void SaveRejectsInvalidDuplicateOrReassignedVinsAndLookupRejectsSyncedDuplicates()
    {
        VehicleProfileStore store = new(_folder, FirstDevice);
        VehicleProfile first = new() { Name = "First", Vin = FirstVin };
        store.SaveProfile(first);
        Assert.Throws<ArgumentException>(() => store.SaveProfile(new VehicleProfile { Vin = "not a VIN" }));
        Assert.Throws<InvalidDataException>(() => store.SaveProfile(first with { Vin = SecondVin }));
        Assert.Throws<InvalidDataException>(() => store.SaveProfile(first with { Id = Guid.NewGuid() }));

        VehicleProfile second = new() { Name = "Second" };
        store.SaveProfile(second);
        string path = Path.Combine(_folder, second.Id.ToString("N"), "profile.json");
        JsonNode document = JsonNode.Parse(File.ReadAllText(path))!;
        document["Profile"]!["Vin"] = FirstVin;
        File.WriteAllText(path, document.ToJsonString());

        Assert.Throws<InvalidDataException>(() => store.FindByVin(FirstVin));
    }

    [Fact]
    public void TwoDevicesUnionHistoryUseLatestBaselineAndPreserveRemoteFiles()
    {
        VehicleProfileStore firstStore = new(_folder, FirstDevice);
        VehicleProfileStore secondStore = new(_folder, SecondDevice);
        Guid vehicleId = Guid.NewGuid();
        DateTimeOffset time = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
        FuelFillEvent firstFill = new(time, 20d, 80d);
        FuelFillEvent secondFill = new(time.AddDays(1), 30d, 90d);
        FuelFillReport firstReport = new(firstFill, 30d, time);
        FuelFillReport secondReport = new(secondFill, 35d, time.AddDays(1));
        ConsumptionBlock firstSession = Session(time);
        ConsumptionBlock secondSession = Session(time.AddDays(1));
        VehicleFuelState firstState = new()
        {
            LearnedCapacityLiters = 50d,
            TankCapacityOverrideLiters = 52d,
            Detector = new(20d, time, false, 0d, null, 0d, default),
            LastDetectedFill = firstFill,
            PendingReport = firstReport,
            Reports = [firstReport],
            Sessions = [firstSession],
            LegacyImported = true
        };
        VehicleFuelState secondState = new()
        {
            LearnedCapacityLiters = 60d,
            TankCapacityOverrideLiters = 62d,
            Detector = new(30d, time.AddDays(1), false, 0d, null, 0d, default),
            LastDetectedFill = secondFill,
            PendingReport = secondReport,
            Reports = [firstReport with { }, secondReport],
            Sessions = [firstSession with { }, secondSession]
        };
        firstStore.SaveState(vehicleId, firstState);
        string firstPath = StatePath(vehicleId, FirstDevice);
        SetUpdatedAt(firstPath, time.AddDays(3));
        string firstContents = File.ReadAllText(firstPath);
        secondStore.SaveState(vehicleId, secondState);
        string secondPath = StatePath(vehicleId, SecondDevice);
        SetUpdatedAt(secondPath, time.AddDays(2));

        VehicleFuelState firstWins = secondStore.LoadState(vehicleId);
        Assert.Equal(firstState.Detector, firstWins.Detector);
        Assert.Equal(firstState.PendingReport, firstWins.PendingReport);
        Assert.Equal(50d, firstWins.LearnedCapacityLiters);
        Assert.Equal(2, firstWins.Reports.Length);
        Assert.Equal(2, firstWins.Sessions.Length);
        Assert.True(firstWins.LegacyImported);
        Assert.Equal(firstContents, File.ReadAllText(firstPath));

        SetUpdatedAt(secondPath, time.AddDays(4));
        VehicleFuelState secondWins = firstStore.LoadState(vehicleId);
        Assert.Equal(secondState.Detector, secondWins.Detector);
        Assert.Equal(secondState.LastDetectedFill, secondWins.LastDetectedFill);
        Assert.Equal(secondState.PendingReport, secondWins.PendingReport);
        Assert.Equal(60d, secondWins.LearnedCapacityLiters);
        Assert.Equal(62d, secondWins.TankCapacityOverrideLiters);
        Assert.Contains(firstReport, secondWins.Reports);
        Assert.Contains(secondReport, secondWins.Reports);
        Assert.Contains(firstSession, secondWins.Sessions);
        Assert.Contains(secondSession, secondWins.Sessions);

        string secondContents = File.ReadAllText(secondPath);
        firstStore.SaveState(vehicleId, new VehicleFuelState());
        VehicleFuelState afterStaleSave = secondStore.LoadState(vehicleId);
        Assert.Equal(2, afterStaleSave.Reports.Length);
        Assert.Equal(2, afterStaleSave.Sessions.Length);
        Assert.True(afterStaleSave.LegacyImported);
        Assert.Equal(secondContents, File.ReadAllText(secondPath));
        Assert.Equal(2, Directory.GetFiles(Path.GetDirectoryName(firstPath)!).Length);
        Assert.Empty(Directory.GetFiles(_folder, "*.tmp", SearchOption.AllDirectories));
    }

    [Theory]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("{\"SchemaVersion\":99,\"Profile\":null}")]
    [InlineData("{\"SchemaVersion\":1,\"Profile\":{}}")]
    public void MalformedOrUnsupportedProfilesFailInsteadOfLookingEmpty(string json)
    {
        VehicleProfileStore store = new(_folder, FirstDevice);
        string directory = Path.Combine(_folder, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "profile.json"), json);

        Assert.Throws<InvalidDataException>(() => store.LoadProfiles());
        Assert.Throws<InvalidDataException>(() => store.SaveProfile(new VehicleProfile()));
    }

    [Theory]
    [InlineData("\0\0\0")]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("{\"SchemaVersion\":1,\"UpdatedAt\":\"2026-12-01T00:00:00Z\",\"State\":null}")]
    [InlineData("{\"SchemaVersion\":1,\"UpdatedAt\":\"2026-12-01T00:00:00Z\",\"State\":{}}")]
    public void MalformedRemoteSnapshotsDoNotHideHealthyHistoryOrBlockSaving(string json)
    {
        VehicleProfileStore store = new(_folder, FirstDevice);
        Guid vehicleId = Guid.NewGuid();
        ConsumptionBlock session = Session(DateTimeOffset.UnixEpoch);
        store.SaveState(vehicleId, new VehicleFuelState { Sessions = [session] });
        string path = StatePath(vehicleId, SecondDevice);
        File.WriteAllText(path, json);
        List<string> warnings = [];

        Assert.Equal(session, Assert.Single(store.LoadState(vehicleId, warnings.Add).Sessions));
        store.SaveState(vehicleId, new VehicleFuelState(), warnings.Add);
        Assert.Equal(session, Assert.Single(store.LoadState(vehicleId, warnings.Add).Sessions));
        Assert.Contains(path, Assert.Single(warnings));
        Assert.Equal(json, File.ReadAllText(path));
    }

    [Fact]
    public void MalformedLocalSnapshotIsBackedUpAndRecreatedFromRemainingHistory()
    {
        VehicleProfileStore store = new(_folder, FirstDevice);
        VehicleProfileStore remote = new(_folder, SecondDevice);
        Guid vehicleId = Guid.NewGuid();
        ConsumptionBlock session = Session(DateTimeOffset.UnixEpoch);
        remote.SaveState(vehicleId, new VehicleFuelState { Sessions = [session] });
        string path = StatePath(vehicleId, FirstDevice);
        byte[] corrupt = [0, 0, 0, 0];
        File.WriteAllBytes(path, corrupt);

        VehicleFuelState recovered = store.LoadState(vehicleId);
        Assert.Equal(session, Assert.Single(recovered.Sessions));
        Assert.Equal(corrupt, File.ReadAllBytes(path));
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(path)!, "*.corrupt"));

        store.SaveState(vehicleId, recovered);
        string backup = Assert.Single(Directory.GetFiles(Path.GetDirectoryName(path)!, "*.corrupt"));
        Assert.Equal(corrupt, File.ReadAllBytes(backup));

        File.Delete(StatePath(vehicleId, SecondDevice));
        Assert.Equal(session, Assert.Single(store.LoadState(vehicleId).Sessions));
    }

    [Fact]
    public void UnsupportedLocalSnapshotDoesNotBlockReadingButCannotBeOverwritten()
    {
        VehicleProfileStore store = new(_folder, FirstDevice);
        Guid vehicleId = Guid.NewGuid();
        string path = StatePath(vehicleId, FirstDevice);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        const string future = """{"SchemaVersion":2,"DifferentStateFormat":{}}""";
        File.WriteAllText(path, future);

        Assert.Empty(store.LoadState(vehicleId).Sessions);
        Assert.Throws<InvalidDataException>(() => store.SaveState(vehicleId, new VehicleFuelState()));
        Assert.Equal(future, File.ReadAllText(path));
        Assert.Single(Directory.GetFiles(Path.GetDirectoryName(path)!));
    }

    [Fact]
    public void MissingSnapshotCanBeRecreatedWithoutReplacingTheProfile()
    {
        VehicleProfileStore store = new(_folder, FirstDevice);
        VehicleProfile profile = new() { Name = "First car" };
        store.SaveProfile(profile);
        string path = StatePath(profile.Id, FirstDevice);
        store.SaveState(profile.Id, new VehicleFuelState { LearnedCapacityLiters = 55d });
        File.Delete(path);

        VehicleFuelState recovered = store.LoadState(profile.Id);
        Assert.Null(recovered.LearnedCapacityLiters);
        store.SaveState(profile.Id, recovered with { LearnedCapacityLiters = 60d });

        Assert.Equal(60d, store.LoadState(profile.Id).LearnedCapacityLiters);
        Assert.Equal(profile, Assert.Single(store.LoadProfiles()));
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(path)!, "*.corrupt"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void LateIdleSaveCannotReplaceMoreRecentlyObservedFuelState(bool hasOlderObservation)
    {
        VehicleProfileStore firstStore = new(_folder, FirstDevice);
        VehicleProfileStore secondStore = new(_folder, SecondDevice);
        Guid vehicleId = Guid.NewGuid();
        DateTimeOffset time = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
        FuelFillEvent olderFill = new(time, 10d, 70d);
        FuelFillEvent newerFill = new(time.AddDays(1), 20d, 80d);
        VehicleFuelState older = new()
        {
            FuelObservedAt = hasOlderObservation ? time : null,
            CapacityUpdatedAt = hasOlderObservation ? time : null,
            LearnedCapacityLiters = 45d,
            TankCapacityOverrideLiters = 46d,
            Detector = new(70d, time, false, 0d, null, 0d, default),
            LastDetectedFill = olderFill,
            PendingReport = new(olderFill, 30d, time)
        };
        VehicleFuelState newer = new()
        {
            FuelObservedAt = time.AddDays(1),
            CapacityUpdatedAt = time.AddDays(1),
            LearnedCapacityLiters = 50d,
            TankCapacityOverrideLiters = 52d,
            Detector = new(80d, time.AddDays(1), false, 0d, null, 0d, default),
            LastDetectedFill = newerFill,
            PendingReport = new(newerFill, 35d, time.AddDays(1))
        };
        firstStore.SaveState(vehicleId, older);
        secondStore.SaveState(vehicleId, newer);
        firstStore.SaveState(vehicleId, older);
        SetUpdatedAt(StatePath(vehicleId, SecondDevice), time.AddDays(2));
        SetUpdatedAt(StatePath(vehicleId, FirstDevice), time.AddDays(3));

        VehicleFuelState actual = secondStore.LoadState(vehicleId);
        Assert.Equal(newer.FuelObservedAt, actual.FuelObservedAt);
        Assert.Equal(newer.Detector, actual.Detector);
        Assert.Equal(newer.LastDetectedFill, actual.LastDetectedFill);
        Assert.Equal(newer.PendingReport, actual.PendingReport);
        Assert.Equal(newer.CapacityUpdatedAt, actual.CapacityUpdatedAt);
        Assert.Equal(newer.LearnedCapacityLiters, actual.LearnedCapacityLiters);
        Assert.Equal(newer.TankCapacityOverrideLiters, actual.TankCapacityOverrideLiters);
        JsonNode persisted = JsonNode.Parse(File.ReadAllText(StatePath(vehicleId, FirstDevice)))!;
        Assert.Equal(older.FuelObservedAt, persisted["State"]!["FuelObservedAt"]?.GetValue<DateTimeOffset>());
        Assert.Equal(older.CapacityUpdatedAt, persisted["State"]!["CapacityUpdatedAt"]?.GetValue<DateTimeOffset>());
    }

    [Fact]
    public void CapacityAndFuelObservationFreshnessAreIndependent()
    {
        VehicleProfileStore firstStore = new(_folder, FirstDevice);
        VehicleProfileStore secondStore = new(_folder, SecondDevice);
        Guid vehicleId = Guid.NewGuid();
        DateTimeOffset time = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
        FuelFillDetectorState freshestDetector = new(80d, time.AddDays(1), false, 0d, null, 0d, default);
        VehicleFuelState first = new()
        {
            FuelObservedAt = time.AddDays(1),
            CapacityUpdatedAt = time,
            Detector = freshestDetector,
            LearnedCapacityLiters = 45d,
            TankCapacityOverrideLiters = 46d
        };
        VehicleFuelState second = new()
        {
            FuelObservedAt = time,
            CapacityUpdatedAt = time.AddDays(2),
            Detector = freshestDetector with { BaselinePercent = 20d },
            LearnedCapacityLiters = 55d,
            TankCapacityOverrideLiters = 56d
        };
        firstStore.SaveState(vehicleId, first);
        secondStore.SaveState(vehicleId, second);

        VehicleFuelState actual = firstStore.LoadState(vehicleId);
        Assert.Equal(first.FuelObservedAt, actual.FuelObservedAt);
        Assert.Equal(freshestDetector, actual.Detector);
        Assert.Equal(second.CapacityUpdatedAt, actual.CapacityUpdatedAt);
        Assert.Equal(second.LearnedCapacityLiters, actual.LearnedCapacityLiters);
        Assert.Equal(second.TankCapacityOverrideLiters, actual.TankCapacityOverrideLiters);

        firstStore.SaveState(vehicleId, first with
        {
            CapacityUpdatedAt = time.AddDays(3),
            LearnedCapacityLiters = null,
            TankCapacityOverrideLiters = 0d
        });
        VehicleFuelState forgotten = secondStore.LoadState(vehicleId);
        Assert.Null(forgotten.LearnedCapacityLiters);
        Assert.Equal(0d, forgotten.TankCapacityOverrideLiters);
        Assert.Equal(time.AddDays(3), forgotten.CapacityUpdatedAt);
    }

    [Fact]
    public void LegacySnapshotsWithoutSemanticTimestampsUseNewestSave()
    {
        VehicleProfileStore firstStore = new(_folder, FirstDevice);
        VehicleProfileStore secondStore = new(_folder, SecondDevice);
        Guid vehicleId = Guid.NewGuid();
        DateTimeOffset time = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
        FuelFillDetectorState firstDetector = new(40d, time, false, 0d, null, 0d, default);
        FuelFillDetectorState secondDetector = firstDetector with { BaselinePercent = 60d };
        firstStore.SaveState(vehicleId, new VehicleFuelState
        {
            Detector = firstDetector,
            LearnedCapacityLiters = 45d,
            TankCapacityOverrideLiters = 46d
        });
        secondStore.SaveState(vehicleId, new VehicleFuelState
        {
            Detector = secondDetector,
            LearnedCapacityLiters = 55d,
            TankCapacityOverrideLiters = 56d
        });
        foreach (string deviceId in new[] { FirstDevice, SecondDevice })
        {
            string path = StatePath(vehicleId, deviceId);
            JsonNode document = JsonNode.Parse(File.ReadAllText(path))!;
            document["State"]!.AsObject().Remove("FuelObservedAt");
            document["State"]!.AsObject().Remove("CapacityUpdatedAt");
            File.WriteAllText(path, document.ToJsonString());
        }

        SetUpdatedAt(StatePath(vehicleId, FirstDevice), time.AddDays(2));
        SetUpdatedAt(StatePath(vehicleId, SecondDevice), time.AddDays(1));

        VehicleFuelState actual = firstStore.LoadState(vehicleId);
        Assert.Equal(firstDetector, actual.Detector);
        Assert.Null(actual.FuelObservedAt);
        Assert.Equal(45d, actual.LearnedCapacityLiters);
        Assert.Equal(46d, actual.TankCapacityOverrideLiters);
        Assert.Null(actual.CapacityUpdatedAt);
    }

    [Fact]
    public void SessionCheckpointsPreferNewestDeviceOnLoadAndIncomingOnSave()
    {
        VehicleProfileStore firstStore = new(_folder, FirstDevice);
        VehicleProfileStore secondStore = new(_folder, SecondDevice);
        Guid vehicleId = Guid.NewGuid();
        DateTimeOffset time = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
        ConsumptionBlock priorSession = Session(time.AddDays(-1));
        ConsumptionBlock firstCheckpoint = Session(time);
        ConsumptionBlock secondCheckpoint = firstCheckpoint with { Liters = 2d, Duration = TimeSpan.FromMinutes(20) };
        ConsumptionBlock incomingCheckpoint = firstCheckpoint with { Liters = 3d, Duration = TimeSpan.FromMinutes(30) };
        firstStore.SaveState(vehicleId, new VehicleFuelState { Sessions = [priorSession, firstCheckpoint] });
        secondStore.SaveState(vehicleId, new VehicleFuelState { Sessions = [secondCheckpoint] });
        SetUpdatedAt(StatePath(vehicleId, FirstDevice), time.AddDays(2));
        SetUpdatedAt(StatePath(vehicleId, SecondDevice), time.AddDays(1));

        VehicleFuelState firstWins = secondStore.LoadState(vehicleId);
        Assert.Equal(2, firstWins.Sessions.Length);
        Assert.Contains(firstCheckpoint, firstWins.Sessions);
        Assert.Contains(priorSession, firstWins.Sessions);

        SetUpdatedAt(StatePath(vehicleId, SecondDevice), time.AddDays(3));
        VehicleFuelState secondWins = firstStore.LoadState(vehicleId);
        Assert.Equal(2, secondWins.Sessions.Length);
        Assert.Contains(secondCheckpoint, secondWins.Sessions);
        Assert.Contains(priorSession, secondWins.Sessions);

        firstStore.SaveState(vehicleId, new VehicleFuelState { Sessions = [incomingCheckpoint] });
        VehicleFuelState saved = secondStore.LoadState(vehicleId);
        Assert.Equal(2, saved.Sessions.Length);
        Assert.Contains(incomingCheckpoint, saved.Sessions);
        Assert.Contains(priorSession, saved.Sessions);
    }

    [Fact]
    public void NamedFloatingPointValuesRoundTripAndDeduplicateByValue()
    {
        VehicleProfileStore firstStore = new(_folder, FirstDevice);
        VehicleProfileStore secondStore = new(_folder, SecondDevice);
        Guid vehicleId = Guid.NewGuid();
        ConsumptionBlock session = Session(DateTimeOffset.UtcNow) with
        {
            SportinessPercent = double.NaN,
            BatteryStartPercent = double.PositiveInfinity,
            BatteryEndPercent = double.NegativeInfinity
        };
        firstStore.SaveState(vehicleId, new VehicleFuelState { Sessions = [session] });
        secondStore.SaveState(vehicleId, new VehicleFuelState { Sessions = [session with { }] });

        ConsumptionBlock actual = Assert.Single(firstStore.LoadState(vehicleId).Sessions);
        Assert.Equal(session, actual);
        Assert.True(double.IsNaN(actual.SportinessPercent));
        Assert.Equal(double.PositiveInfinity, actual.BatteryStartPercent);
        Assert.Equal(double.NegativeInfinity, actual.BatteryEndPercent);
        Assert.Equal(TimeSpan.Zero, JsonNode.Parse(File.ReadAllText(StatePath(vehicleId, FirstDevice)))!
            ["UpdatedAt"]!.GetValue<DateTimeOffset>().Offset);
    }

    [Theory]
    [InlineData("..\\escape")]
    [InlineData("device/name")]
    [InlineData("")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public void InvalidDeviceIdentitiesAreRejectedWithoutWriting(string deviceId)
    {
        Assert.Throws<ArgumentException>(() => new VehicleProfileStore(_folder, deviceId));
        Assert.False(Directory.Exists(_folder));
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    private string StatePath(Guid vehicleId, string deviceId)
        => Path.Combine(_folder, vehicleId.ToString("N"), $"state-{deviceId}.json");

    private static void SetUpdatedAt(string path, DateTimeOffset timestamp)
    {
        JsonNode document = JsonNode.Parse(File.ReadAllText(path))!;
        document["UpdatedAt"] = timestamp;
        File.WriteAllText(path, document.ToJsonString());
    }

    private static ConsumptionBlock Session(DateTimeOffset time)
        => new(
            Start: time,
            Duration: TimeSpan.FromMinutes(10),
            Liters: 1d,
            Kilometers: 10d,
            SportinessPercent: double.NaN,
            BatteryStartPercent: double.NaN,
            BatteryEndPercent: double.NaN,
            PureBatteryTime: TimeSpan.Zero,
            Source: ConsumptionSource.FuelRate);
}
