using System.Globalization;
using System.Text.Json;
using WarpToolkit.Windows.Bluetooth;

namespace Sensored;

/// <summary>
///  Resolves live car identity before assigning fuel readings and persists shared per-car history.
/// </summary>
public partial class MainForm
{
    private const string VehicleFolderKey = "Consumption.VehicleDataFolder";
    private const string VehicleDeviceKey = "Consumption.TrackingDeviceId";
    private const string LegacyVehicleKey = "Consumption.LegacyImportedVehicle";
    private const string LegacyTankOverrideKey = "Consumption.UnassignedTankCapacityOverrideLiters";
    private static readonly TimeSpan s_profileReconnectWindow = TimeSpan.FromMinutes(1);
    private VehicleProfileStore? _vehicleStore;
    private VehicleProfile? _vehicleProfile;
    private VehicleFuelState _vehicleFuelState = new();
    private string _vehicleDeviceId = string.Empty;
    private string? _vehicleFolder;
    private long? _profileConnectionGeneration;
    private bool _profileSelectionAttempted;
    private bool _activeProfileForConnection;
    private bool _vehicleProfileDialogOpen;
    private bool _fuelPersistenceSuspended;
    private bool _legacyFuelStateFrozen;
    private double _legacyTankOverride;
    private DateTimeOffset _lastSharedFuelSave;
    private ConsumptionBlock? _persistedSession;
    private bool _sharedFuelSaveFailed;

    private void SetupVehicleProfiles()
    {
        _legacyTankOverride = _userSettings?.Get(LegacyTankOverrideKey, _options.Consumption.TankCapacityOverrideLiters)
            ?? _options.Consumption.TankCapacityOverrideLiters;
        _userSettings?.Set(LegacyTankOverrideKey, _legacyTankOverride);
        _vehicleDeviceId = _userSettings?.Get(VehicleDeviceKey, string.Empty) ?? string.Empty;
        if (!Guid.TryParseExact(_vehicleDeviceId, "N", out _))
        {
            _vehicleDeviceId = Guid.NewGuid().ToString("N");
            _userSettings?.Set(VehicleDeviceKey, _vehicleDeviceId);
            _userSettings?.Flush();
        }

        _vehicleFolder = _userSettings?.Get<string?>(VehicleFolderKey, null)
            ?? VehicleProfileStore.FindOneDriveFolder();
        if (!string.IsNullOrWhiteSpace(_vehicleFolder))
        {
            _vehicleStore = new(_vehicleFolder, _vehicleDeviceId);
        }

        _consumptionTabHost.PresentProfile(null, _vehicleFolder);
    }

    private bool ResolveVehicleProfile(ObdTelemetrySnapshot snapshot)
    {
        if (!snapshot.Connected)
        {
            return _vehicleProfile is not null;
        }

        if (_profileConnectionGeneration != snapshot.ConnectionGeneration)
        {
            bool resume = _activeProfileForConnection
                && _vehicleProfile is not null
                && _profileConnectionGeneration is { } generation
                && snapshot.ConnectionGeneration == generation + 1
                && snapshot.ReconnectOutage is { } outage
                && outage < s_profileReconnectWindow;

            ObserveConsumptionDisconnected();
            _profileConnectionGeneration = snapshot.ConnectionGeneration;
            _activeProfileForConnection = resume;
            _profileSelectionAttempted = resume;
        }

        if (_vehicleProfileDialogOpen || _fillPromptOpen)
        {
            return false;
        }

        if (_activeProfileForConnection && _vehicleProfile?.Vin is not null && snapshot.Vehicle is null)
        {
            return false;
        }

        if (_activeProfileForConnection && snapshot.Vehicle?.Vin is { } detectedVin
            && _vehicleProfile?.Vin != detectedVin)
        {
            _profileSelectionAttempted = false;
            _activeProfileForConnection = false;
        }

        if (!_profileSelectionAttempted)
        {
            if (snapshot.Vehicle is not { } identity
                || !HasVehicleData(snapshot.Readings) || !Visible || !IsHandleCreated)
            {
                return false;
            }

            _profileSelectionAttempted = true;
            try
            {
                SaveSharedFuelState();
                bool selectByVin = _options.Consumption.AutoSelectProfileByVin
                    && VehicleProfile.NormalizeVin(identity.Vin) is not null;
                VehicleProfile? matched = identity.Vin is null ? null : _vehicleStore?.FindByVin(identity.Vin);
                matched = CompleteProfileFromIdentity(matched, identity, createIncomplete: selectByVin);
                ClearVehicleFuelContext();
                if (matched is not null
                    && (selectByVin
                        || (!string.IsNullOrWhiteSpace(matched.Manufacturer)
                            && !string.IsNullOrWhiteSpace(matched.Model))))
                {
                    ActivateVehicleProfile(matched, identity.Vin);
                }
                else
                {
                    long generation = Interlocked.Read(ref _obdGeneration);
                    BeginInvoke(() =>
                    {
                        if (generation == Interlocked.Read(ref _obdGeneration)
                            && _obdSource?.Latest.Connected == true)
                        {
                            ShowVehicleProfiles(this, identity, matched);
                        }
                        else
                        {
                            _profileSelectionAttempted = false;
                        }
                    });
                }
            }
            catch (Exception exception) when (IsVehicleStorageError(exception))
            {
                _log.Warning($"Cannot load the car's shared fuel data. Use Options > Fuel > Car profiles to retry. {exception.Message}");
            }
        }

        return _activeProfileForConnection && _vehicleProfile is not null;
    }

    /// <summary>
    ///  Creates a profile for a fully identified new car, or fills in missing manufacturer/model of a
    ///  VIN-matched profile. User-entered values are never overwritten. Returns the profile to use, if any.
    /// </summary>
    /// <param name="createIncomplete">
    ///  Whether a car known only by its VIN gets a profile as well; its name can be edited later.
    /// </param>
    private VehicleProfile? CompleteProfileFromIdentity(
        VehicleProfile? matched,
        VehicleIdentification identity,
        bool createIncomplete = false)
    {
        if (_vehicleStore is null || VehicleProfile.NormalizeVin(identity.Vin) is not { } vin)
        {
            return matched;
        }

        if (matched is null)
        {
            if (!identity.IsComplete && !createIncomplete)
            {
                return null;
            }

            VehicleProfile created = new()
            {
                Name = identity.SuggestedName ?? $"Vehicle …{vin[^6..]}",
                Manufacturer = identity.Manufacturer ?? string.Empty,
                Model = identity.Model ?? string.Empty,
                Vin = vin
            };
            _vehicleStore.SaveProfile(created);
            _log.Information($"Vehicle profile created from Bluetooth identification: {created.Name}.");

            return created;
        }

        VehicleProfile completed = matched with
        {
            Manufacturer = string.IsNullOrWhiteSpace(matched.Manufacturer) ? identity.Manufacturer ?? string.Empty : matched.Manufacturer,
            Model = string.IsNullOrWhiteSpace(matched.Model) ? identity.Model ?? string.Empty : matched.Model
        };
        if (completed != matched)
        {
            _vehicleStore.SaveProfile(completed);
        }

        return completed;
    }

    private static bool HasVehicleData(ObdReadings readings)
        => readings.Speed.Status == ObdReadingStatus.Valid
            || readings.Rpm.Status == ObdReadingStatus.Valid
            || readings.FuelLevel.Status == ObdReadingStatus.Valid;

    private static bool IsVehicleStorageError(Exception exception)
        => exception is IOException or InvalidDataException or UnauthorizedAccessException
            or JsonException or ArgumentException or InvalidOperationException;

    private void ShowVehicleProfiles(IWin32Window owner, VehicleIdentification? identity = null, VehicleProfile? suggested = null)
    {
        if (_obdReplayActive || _shutdownStarted || _vehicleProfileDialogOpen || _fillPromptOpen)
        {
            return;
        }

        _vehicleProfileDialogOpen = true;
        long generation = Interlocked.Read(ref _obdGeneration);
        try
        {
            SaveSharedFuelState();
            bool canImport = string.IsNullOrEmpty(_userSettings?.Get(LegacyVehicleKey, string.Empty));
            using VehicleProfileDialog dialog = new(
                _vehicleFolder,
                _vehicleDeviceId,
                identity ?? (_obdSource?.Latest.Connected == true ? _obdSource.Latest.Vehicle : null),
                suggested ?? _vehicleProfile,
                canImport,
                _userSettings);
            if (dialog.ShowDialog(owner) != DialogResult.OK || dialog.Profile is not { } profile || dialog.Store is not { } store)
            {
                return;
            }

            if (generation != Interlocked.Read(ref _obdGeneration))
            {
                _profileSelectionAttempted = false;
                _activeProfileForConnection = false;
                NotifyStatusChange("The OBD connection changed while selecting a car. Please select the car again.");
                return;
            }

            _vehicleStore = store;
            _vehicleFolder = store.Folder;
            _userSettings?.Set(VehicleFolderKey, _vehicleFolder);
            ClearVehicleFuelContext();
            ActivateVehicleProfile(
                profile,
                identity?.Vin ?? (_obdSource?.Latest is { Connected: true } live ? live.Vehicle?.Vin : null));
            if (dialog.ImportLegacy)
            {
                if (!_vehicleFuelState.LegacyImported)
                {
                    ImportLegacyFuelData();
                    SaveSharedFuelState();
                }

                _userSettings?.Set(LegacyVehicleKey, profile.Id.ToString("N"));
            }

            _userSettings?.Flush();
            // Only a selection made on a live connection can carry across a brief reconnect.
            _profileSelectionAttempted = true;
            _profileConnectionGeneration = _obdSource?.Latest is { Connected: true } connected
                ? connected.ConnectionGeneration
                : null;
        }
        catch (Exception exception) when (IsVehicleStorageError(exception))
        {
            ShowError("Cannot open or save the car's shared fuel data", exception);
        }
        finally
        {
            _vehicleProfileDialogOpen = false;
        }
    }

    private void ClearVehicleFuelContext()
    {
        _legacyFuelStateFrozen = true;
        _vehicleProfile = null;
        _activeProfileForConnection = false;
        _vehicleFuelState = new();
        _fuelTank = FuelTank.Unknown;
        _fillDetector = CreateFillDetector(_options.Consumption, double.NaN);
        _pendingFill = null;
        _lastDetectedFill = null;
        _pendingReportedFill = null;
        _lastFuelLevelTimestamp = null;
        _lastFuelLevelPercent = double.NaN;
        _lastConsumptionSample = default;
        _consumptionConnected = false;
        _consumption.Reset();
        _persistedSession = null;
        _presentedConsumptionVersion = -1;
        _lastConsumptionPresent = 0;
        _consumptionTabHost.PresentProfile(null, _vehicleFolder);
        _statusNotification?.Dismiss();
    }

    /// <param name="profile">The profile to activate.</param>
    /// <param name="detectedVin">
    ///  The VIN read from the connected car, which allows continuing the car's previous trip.
    /// </param>
    private void ActivateVehicleProfile(VehicleProfile profile, string? detectedVin = null)
    {
        VehicleFuelState state = _vehicleStore!.LoadState(profile.Id, _log.Warning);
        _vehicleProfile = profile;
        _activeProfileForConnection = true;
        _vehicleFuelState = state;
        _fuelPersistenceSuspended = false;
        _sharedFuelSaveFailed = false;
        _lastSharedFuelSave = DateTimeOffset.UtcNow;
        _fuelTank = new(state.LearnedCapacityLiters ?? double.NaN, state.TankCapacityOverrideLiters);
        _options = _options with
        {
            Consumption = _options.Consumption with { TankCapacityOverrideLiters = state.TankCapacityOverrideLiters }
        };
        _appliedConsumptionOptions = _options.Consumption;
        _fillDetector = CreateFillDetector(_options.Consumption, double.NaN, state.Detector);
        _persistedDetectorState = state.Detector;
        _lastFuelLevelTimestamp = state.FuelObservedAt;
        _lastDetectedFill = state.LastDetectedFill;
        _pendingReportedFill = state.PendingReport;
        _consumptionTabHost.PresentProfile(profile, _vehicleFolder);
        _log.Information($"Vehicle profile selected: {profile.Name}.");
        string? vin = VehicleProfile.NormalizeVin(detectedVin);
        ConsumptionBlock? continued = vin is not null && vin == profile.Vin
            ? StartVehicleTrip(vin, state.Sessions)
            : null;
        _userSettings?.Set(DemoSettings.LastVehicleVinKey, profile.Vin ?? string.Empty);
        _userSettings?.Flush();
        NotifyStatusChange(continued is null
            ? $"Fuel profile: {profile.Name}"
            : string.Create(
                CultureInfo.CurrentCulture,
                $"Fuel profile: {profile.Name}; trip continued ({continued.Kilometers:0.0} km)"));
    }

    /// <summary>
    ///  Continues the car's latest persisted session when it ended within the continuation window and
    ///  no other car was used on this device meanwhile; otherwise starts a new trip.
    /// </summary>
    /// <returns>The continued session, or <see langword="null"/> for a new trip.</returns>
    private ConsumptionBlock? StartVehicleTrip(string vin, ConsumptionBlock[] sessions)
    {
        string? lastVin = _userSettings?.Get<string?>(DemoSettings.LastVehicleVinKey, null);
        ConsumptionBlock? latest = sessions.MaxBy(session => session.Start + session.Duration);
        ConsumptionBlock? continued = latest is not null
            && lastVin == vin
            && IsWithinContinuationWindow(
                ended: latest.Start + latest.Duration,
                now: DateTimeOffset.UtcNow,
                window: TimeSpan.FromMinutes(_options.Consumption.TripContinuationMinutes))
                ? latest
                : null;

        if (continued is null)
        {
            _vehicleTrip.Restart(0d);

            return null;
        }

        _consumption.Continue(continued);
        _persistedSession = continued;
        _presentedConsumptionVersion = -1;
        _vehicleTrip.Restart(double.IsFinite(continued.Kilometers) ? Math.Max(0d, continued.Kilometers) : 0d);
        _log.Information(string.Create(
            CultureInfo.InvariantCulture,
            $"Trip continued from {continued.Start:O}: {continued.Kilometers:0.00} km, {continued.Liters:0.00} L."));

        return continued;
    }

    /// <summary>
    ///  Returns whether a session that ended at <paramref name="ended"/> is still the current trip.
    /// </summary>
    internal static bool IsWithinContinuationWindow(DateTimeOffset ended, DateTimeOffset now, TimeSpan window)
        => now - ended <= window
            && now - ended >= -TimeSpan.FromMinutes(1);

    private void ImportLegacyFuelData()
    {
        (double learned, double level) = DemoSettings.LoadFuelState(_userSettings);
        double legacyOverride = _legacyTankOverride;
        bool capacityImported = (!double.IsFinite(_fuelTank.LearnedLiters) && double.IsFinite(learned))
            || (_fuelTank.OverrideLiters == 0d && legacyOverride > 0d);
        _fuelTank = new(
            double.IsFinite(_fuelTank.LearnedLiters) ? _fuelTank.LearnedLiters : learned,
            _fuelTank.OverrideLiters > 0d ? _fuelTank.OverrideLiters : legacyOverride);
        _options = _options with
        {
            Consumption = _options.Consumption with { TankCapacityOverrideLiters = _fuelTank.OverrideLiters }
        };
        _appliedConsumptionOptions = _options.Consumption;
        if (_vehicleFuelState.Detector is null)
        {
            _fillDetector = CreateFillDetector(_options.Consumption, level,
                _userSettings?.Get<FuelFillDetectorState?>(DemoSettings.FuelFillDetectorStateKey, null));
            _lastDetectedFill = _userSettings?.Get<FuelFillEvent?>(DemoSettings.LastDetectedFillKey, null);
            _pendingReportedFill = _userSettings?.Get<FuelFillReport?>(DemoSettings.PendingFuelFillReportKey, null);
        }

        FuelFillReport[] reports = _userSettings?.Get(DemoSettings.FuelFillReportsKey, Array.Empty<FuelFillReport>()) ?? [];
        _vehicleFuelState = _vehicleFuelState with
        {
            Reports = [.. _vehicleFuelState.Reports.Concat(reports).Distinct()],
            CapacityUpdatedAt = capacityImported ? DateTimeOffset.UtcNow : _vehicleFuelState.CapacityUpdatedAt,
            LegacyImported = true
        };
    }

    private void SaveSharedFuelState()
    {
        if (_obdReplayActive || _fuelPersistenceSuspended || _vehicleProfile is null || _vehicleStore is null)
        {
            return;
        }

        ConsumptionBlock? session = _consumption.Session(_fuelTank.CapacityLiters);
        ConsumptionBlock[] sessions = _vehicleFuelState.Sessions;
        if (_persistedSession is not null)
        {
            sessions = [.. sessions.Where(item => item != _persistedSession)];
        }

        if (session is { Duration: var duration } && duration > TimeSpan.Zero)
        {
            sessions = [.. sessions, session];
            _persistedSession = session;
        }

        _vehicleFuelState = _vehicleFuelState with
        {
            LearnedCapacityLiters = double.IsFinite(_fuelTank.LearnedLiters) ? _fuelTank.LearnedLiters : null,
            TankCapacityOverrideLiters = _fuelTank.OverrideLiters,
            Detector = _fillDetector.CaptureState(),
            FuelObservedAt = _lastFuelLevelTimestamp,
            LastDetectedFill = _lastDetectedFill,
            PendingReport = _pendingReportedFill,
            Sessions = sessions
        };
        _vehicleStore.SaveState(_vehicleProfile.Id, _vehicleFuelState, _log.Warning);
        _lastSharedFuelSave = DateTimeOffset.UtcNow;
    }

    private void CheckpointSharedFuelState(bool force = false)
    {
        if (!force && (_sharedFuelSaveFailed || DateTimeOffset.UtcNow - _lastSharedFuelSave < TimeSpan.FromSeconds(30)))
        {
            return;
        }

        try
        {
            SaveSharedFuelState();
        }
        catch (Exception exception) when (IsVehicleStorageError(exception))
        {
            _sharedFuelSaveFailed = true;
            _log.Warning($"Shared fuel data could not be saved. Data remains in memory; check OneDrive and reselect the car to retry. {exception.Message}");
        }
    }
}
