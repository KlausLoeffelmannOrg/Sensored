using WarpToolkit.ComponentModel;
using WarpToolkit.Sensors;
using WarpToolkit.Sensors.Presentation;
using WarpToolkit.Windows.Sensors;
using WarpToolkit.Windows.Bluetooth;

namespace Sensored;

/// <summary>
///  Loads and saves the demo choices that are not already stored by the map and replay keys.
/// </summary>
internal static class DemoSettings
{
    internal const string DampingMillisecondsKey = "Display.DampingMilliseconds";
    internal const string AccelerationDampingKey = "Display.SpeedometerAccelerationDamping";
    internal const string ObdSpeedDampingKey = "Display.ObdSpeedDampingMilliseconds";
    internal const string ObdSpeedBridgeKey = "Display.ObdSpeedBridgeSeconds";
    internal const string GScaleKey = "Display.GScale";
    internal const string BaseFontPointSizeKey = "Display.BaseFontPointSize";
    internal const string SourceKindKey = "Source.Kind";
    internal const string SerialPortNameKey = "Source.SerialPortName";
    internal const string SerialDeviceInstanceIdKey = "Source.SerialDeviceInstanceId";
    internal const string SerialGnssProfileKey = "Source.SerialGnssProfile";
    internal const string AccelerationDigitsKey = "Display.AccelerationDigits";
    internal const string GpsDigitsKey = "Display.GpsDigits";
    internal const string SpeedDigitsKey = "Display.SpeedDigits";
    internal const string RestDigitsKey = "Display.RestDigits";
    internal const string SpeedometerKey = "Display.Speedometer";
    internal const string RouteFilePathKey = "Map.RouteFilePath";
    internal const string FollowCurrentPositionKey = "Map.FollowCurrentPosition";
    internal const string AllowOnlineMapTilesKey = "Map.AllowOnlineTiles";
    internal const string RecordingRootFolderKey = "Recording.RootFolder";
    internal const string RecordingFormatsKey = "Recording.Formats";
    internal const string RawSnapshotRateKey = "Recording.RawSnapshotsPerSecond";
    internal const string RecordingMarkerLabelKey = "Recording.MarkerLabel";
    internal const string ReplayDirectoryKey = "Dialogs.ReplayDirectory";
    internal const string RouteDirectoryKey = "Dialogs.RouteDirectory";
    internal const string RecordingFolderDirectoryKey = "Dialogs.RecordingFolderDirectory";
    internal const string RawLogDirectoryKey = "Dialogs.RawLogDirectory";
    internal const string FrameModeKey = "Calibration.FrameMode";
    internal const string AssumeStaticMountedDeviceKey = "Calibration.AssumeStaticMountedDevice";
    internal const string VehicleMountKey = "Calibration.VehicleMount";
    internal const string UseObdKey = "Source.UseObd";
    internal const string SensorSourceKey = "Source.SensorDisplaySource";
    internal const string BluetoothSensorSearchMinutesKey = "Source.BluetoothSensorSearchMinutes";
    internal const string InternalSensorFrameKey = "Source.InternalSensorFrame";
    internal const string BluetoothSensorFrameKey = "Source.BluetoothSensorFrame";
    internal const string SphericalHorizonKey = "Display.SphericalHorizon";
    internal const string AlwaysOnKey = "Display.AlwaysOn";
    internal const string ObdAdapterKey = "Source.ObdAdapter";
    internal const string ObdDeviceKey = "Bluetooth.ObdDevice";
    internal const string BluetoothSensorDeviceKey = "Bluetooth.SensorDevice";
    internal const string HideUnnamedBluetoothDevicesKey = "Bluetooth.HideUnnamedDevices";
    internal const string ForceObdGaugesOnKey = "Display.ForceObdGaugesOn";
    internal const string MaximumRpmKey = "Display.MaximumRpm";
    internal const string ObdSearchMinutesKey = "Source.ObdSearchMinutes";
    internal const string BlueDriverMultiPidKey = "Source.BlueDriverMultiPid";
    internal const string ExceptionPopupSecondsKey = "Display.ExceptionPopupSeconds";
    internal const string GpsTargetIntervalKey = "Source.TargetGpsFixIntervalMilliseconds";
    internal const string WindowsGpsIntervalKey = "Source.WindowsGpsReportIntervalMilliseconds";
    internal const string ConfirmGpsReceiverChangesKey = "Source.ConfirmGpsReceiverChanges";
    internal const string ConfirmSensorStartKey = "Source.ConfirmSensorStart";
    internal const string ToolbarCommandTimeoutKey = "Display.ToolbarCommandTimeoutSeconds";
    internal const string ToolbarIdleTimeoutKey = "Display.ToolbarIdleTimeoutSeconds";
    internal const string AutoEvaluateKey = "Learning.AutoEvaluate";
    internal const string EvaluationRequireAcPowerKey = "Learning.RequireAcPower";
    internal const string EvaluationIdleMinutesKey = "Learning.IdleMinutes";
    internal const string EvaluationThrottlePercentKey = "Learning.ThrottlePercent";
    internal const string EvaluationPriorityKey = "Learning.Priority";
    internal const string ApplyLearnedModelKey = "Learning.ApplyLearnedModel";
    internal const string FuelUnitKey = "Consumption.FuelUnit";
    internal const string ConsumptionBlockMinutesKey = "Consumption.BlockMinutes";
    internal const string FillThresholdPercentKey = "Consumption.FillThresholdPercent";
    internal const string FillSettleSecondsKey = "Consumption.FillSettleSeconds";
    internal const string TankCapacityOverrideKey = "Consumption.TankCapacityOverrideLiters";
    internal const string LearnedTankCapacityKey = "Consumption.LearnedTankCapacityLiters";
    internal const string LastFuelLevelKey = "Consumption.LastFuelLevelPercent";
    internal const string FuelFillDetectorStateKey = "Consumption.FillDetectorState";
    internal const string LastDetectedFillKey = "Consumption.LastDetectedFill";
    internal const string FuelFillReportsKey = "Consumption.FillReports";
    internal const string PendingFuelFillReportKey = "Consumption.PendingFillReport";
    internal const string ConsumptionSummaryWidthKey = "Consumption.SummaryColumnWidth";
    internal const string AutoSelectProfileByVinKey = "Consumption.AutoSelectProfileByVin";
    internal const string TripContinuationMinutesKey = "Consumption.TripContinuationMinutes";
    internal const string LastVehicleVinKey = "Consumption.LastVehicleVin";
    internal const string LastVehicleUsedAtKey = "Consumption.LastVehicleUsedAt";

    /// <summary>
    ///  Applies saved display, source, route, and recording choices onto <paramref name="options"/>.
    /// </summary>
    internal static DemoOptions Load(IUserSettingsService? settings, DemoOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (settings is null)
        {
            return options;
        }

        int damping = settings.Get(DampingMillisecondsKey, options.DampingMilliseconds);

        if (damping is < 0 or > 2000)
        {
            damping = options.DampingMilliseconds;
        }

        double gScale = settings.Get(GScaleKey, options.GScale);
        SpeedometerAccelerationDamping accelerationDamping = settings.Get(
            AccelerationDampingKey, options.AccelerationDamping);

        if (!Enum.IsDefined(accelerationDamping))
        {
            accelerationDamping = options.AccelerationDamping;
        }

        if (!double.IsFinite(gScale) || gScale is <= 0d or > 10d)
        {
            gScale = options.GScale;
        }

        float fontSize = settings.Get(BaseFontPointSizeKey, options.BaseFontPointSize);

        if (!float.IsFinite(fontSize) || fontSize is < 8f or > 36f)
        {
            fontSize = options.BaseFontPointSize;
        }

        WindowsSensorSourceKind sourceKind = settings.Get(SourceKindKey, options.SourceKind);

        if (!Enum.IsDefined(sourceKind))
        {
            sourceKind = options.SourceKind;
        }

        string? serialPort = NormalizeOptional(settings.Get(
            SerialPortNameKey,
            options.SerialPortName));
        SerialGnssProfile profile = settings.Get(SerialGnssProfileKey, options.SerialGnssProfile);
        if (!Enum.IsDefined(profile))
        {
            profile = SerialGnssProfile.Passive;
        }

        string? routePath = NormalizeOptional(settings.Get(
            RouteFilePathKey,
            options.RouteFilePath));
        string recordingFolder = settings.Get(
            RecordingRootFolderKey,
            options.RecordingRootFolder);

        if (string.IsNullOrWhiteSpace(recordingFolder))
        {
            recordingFolder = options.RecordingRootFolder;
        }

        SensorRecordingFormats recordingFormats = settings.Get(
            RecordingFormatsKey,
            options.RecordingFormats);

        if (recordingFormats == SensorRecordingFormats.None)
        {
            recordingFormats = options.RecordingFormats;
        }

        ReadingFormats formats = new ReadingFormats(
            settings.Get(AccelerationDigitsKey, options.ReadingFormats.AccelerationDigits),
            settings.Get(GpsDigitsKey, options.ReadingFormats.GpsDigits),
            settings.Get(SpeedDigitsKey, options.ReadingFormats.SpeedDigits),
            settings.Get(RestDigitsKey, options.ReadingFormats.RestDigits)).Normalized();
        var speedometer = settings.Get(SpeedometerKey, options.Speedometer);
        ArgumentNullException.ThrowIfNull(speedometer);
        speedometer.Validate();
        ObdAdapterKind adapter = settings.Get(ObdAdapterKey, options.ObdAdapter);
        _ = ObdAdapters.GetName(adapter);
        BackgroundEvaluationOptions evaluation = options.Evaluation;
        EvaluationPriority priority = settings.Get(EvaluationPriorityKey, evaluation.Priority);

        return options with
        {
            DampingMilliseconds = damping,
            AccelerationDamping = accelerationDamping,
            ObdSpeedDampingMilliseconds = Math.Clamp(
                settings.Get(ObdSpeedDampingKey, options.ObdSpeedDampingMilliseconds), 0, 2000),
            ObdSpeedBridgeSeconds = Math.Clamp(
                settings.Get(ObdSpeedBridgeKey, options.ObdSpeedBridgeSeconds), 0, 30),
            GScale = gScale,
            BaseFontPointSize = fontSize,
            SourceKind = sourceKind,
            UseObd = settings.Get(UseObdKey, false),
            SensorSource = ReadSensorSource(settings, options.SensorSource),
            BluetoothSensorSearchMinutes = Math.Clamp(settings.Get(
                BluetoothSensorSearchMinutesKey, options.BluetoothSensorSearchMinutes), 1, 15),
            InternalSensorFrame = ReadSensorFrame(settings, InternalSensorFrameKey, options.InternalSensorFrame),
            BluetoothSensorFrame = ReadSensorFrame(settings, BluetoothSensorFrameKey, options.BluetoothSensorFrame),
            UseSphericalHorizon = settings.Get(SphericalHorizonKey, options.UseSphericalHorizon),
            AlwaysOn = settings.Get(AlwaysOnKey, options.AlwaysOn),
            ObdAdapter = adapter,
            ObdDevice = settings.Get(ObdDeviceKey, options.ObdDevice),
            BluetoothSensorDevice = settings.Get(BluetoothSensorDeviceKey, options.BluetoothSensorDevice),
            HideUnnamedBluetoothDevices = settings.Get(HideUnnamedBluetoothDevicesKey, options.HideUnnamedBluetoothDevices),
            ForceObdGaugesOn = settings.Get(ForceObdGaugesOnKey, options.ForceObdGaugesOn),
            ObdSearchMinutes = Math.Clamp(settings.Get(ObdSearchMinutesKey, options.ObdSearchMinutes), 1, 15),
            BlueDriverMultiPid = settings.Get(BlueDriverMultiPidKey, options.BlueDriverMultiPid),
            ExceptionPopupSeconds = Math.Clamp(settings.Get(ExceptionPopupSecondsKey, options.ExceptionPopupSeconds), 1, 300),
            ConfirmGpsReceiverChanges = settings.Get(ConfirmGpsReceiverChangesKey, options.ConfirmGpsReceiverChanges),
            ConfirmSensorStart = settings.Get(ConfirmSensorStartKey, options.ConfirmSensorStart),
            ToolbarCommandTimeoutSeconds = Math.Clamp(settings.Get(
                ToolbarCommandTimeoutKey, options.ToolbarCommandTimeoutSeconds), 1, 300),
            ToolbarIdleTimeoutSeconds = Math.Clamp(settings.Get(
                ToolbarIdleTimeoutKey, options.ToolbarIdleTimeoutSeconds), 1, 300),
            TargetGpsFixIntervalMilliseconds = settings.Get(GpsTargetIntervalKey, 0) is int interval
                && interval is 100 or 200 or 500 or 1000 ? interval : null,
            WindowsGpsReportIntervalMilliseconds = Math.Clamp(
                settings.Get(WindowsGpsIntervalKey, options.WindowsGpsReportIntervalMilliseconds), 100u, 60000u),
            MaximumRpm = Math.Clamp(settings.Get(MaximumRpmKey, options.MaximumRpm), 1000, 20000),
            SerialPortName = serialPort,
            SerialDeviceInstanceId = serialPort is null ? null : NormalizeOptional(settings.Get(
                SerialDeviceInstanceIdKey, options.SerialDeviceInstanceId)),
            SerialGnssProfile = profile,
            AllowReceiverCommandsThisSession = false,
            ReadingFormats = formats,
            Speedometer = speedometer,
            RouteFilePath = routePath,
            FollowCurrentPosition = settings.Get(
                FollowCurrentPositionKey,
                options.FollowCurrentPosition),
            AllowOnlineMapTiles = settings.Get(AllowOnlineMapTilesKey, false),
            RecordingRootFolder = recordingFolder,
            RecordingFormats = recordingFormats,
            RawSnapshotsPerSecond = Math.Clamp(settings.Get(RawSnapshotRateKey, 10), 1, 20),
            RecordingMarkerLabel = settings.Get(RecordingMarkerLabelKey, "Marker"),
            FrameMode = ReadFrameMode(settings, options.FrameMode),
            AssumeStaticMountedDevice = settings.Get(
                AssumeStaticMountedDeviceKey,
                options.AssumeStaticMountedDevice),
            VehicleMount = settings.Get(VehicleMountKey, options.VehicleMount),
            Evaluation = evaluation with
            {
                Automatic = settings.Get(AutoEvaluateKey, evaluation.Automatic),
                RequireAcPower = settings.Get(EvaluationRequireAcPowerKey, evaluation.RequireAcPower),
                IdleMinutes = Math.Clamp(settings.Get(EvaluationIdleMinutesKey, evaluation.IdleMinutes), 1, 120),
                ThrottlePercent = Math.Clamp(settings.Get(EvaluationThrottlePercentKey, evaluation.ThrottlePercent), 5, 100),
                Priority = Enum.IsDefined(priority) ? priority : evaluation.Priority,
                ApplyLearnedModel = settings.Get(ApplyLearnedModelKey, evaluation.ApplyLearnedModel)
            },
            Consumption = ReadConsumption(settings, options.Consumption)
        };
    }

    /// <summary>
    ///  Writes the user-owned choices in <paramref name="options"/>.
    /// </summary>
    internal static void Save(IUserSettingsService? settings, DemoOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (settings is null)
        {
            return;
        }

        settings.Set(DampingMillisecondsKey, options.DampingMilliseconds);
        settings.Set(AccelerationDampingKey, options.AccelerationDamping);
        settings.Set(ObdSpeedDampingKey, options.ObdSpeedDampingMilliseconds);
        settings.Set(ObdSpeedBridgeKey, options.ObdSpeedBridgeSeconds);
        settings.Set(GScaleKey, options.GScale);
        settings.Set(BaseFontPointSizeKey, options.BaseFontPointSize);
        settings.Set(SourceKindKey, options.SourceKind);
        settings.Set(UseObdKey, options.UseObd);
        settings.Set(SensorSourceKey, options.SensorSource);
        settings.Set(BluetoothSensorSearchMinutesKey, options.BluetoothSensorSearchMinutes);
        settings.Set(InternalSensorFrameKey, options.InternalSensorFrame);
        settings.Set(BluetoothSensorFrameKey, options.BluetoothSensorFrame);
        settings.Set(SphericalHorizonKey, options.UseSphericalHorizon);
        settings.Set(AlwaysOnKey, options.AlwaysOn);
        settings.Set(ObdAdapterKey, options.ObdAdapter);
        settings.Set(ObdDeviceKey, options.ObdDevice);
        settings.Set(BluetoothSensorDeviceKey, options.BluetoothSensorDevice);
        settings.Set(HideUnnamedBluetoothDevicesKey, options.HideUnnamedBluetoothDevices);
        settings.Set(ForceObdGaugesOnKey, options.ForceObdGaugesOn);
        settings.Set(ObdSearchMinutesKey, options.ObdSearchMinutes);
        settings.Set(BlueDriverMultiPidKey, options.BlueDriverMultiPid);
        settings.Set(ExceptionPopupSecondsKey, options.ExceptionPopupSeconds);
        settings.Set(ConfirmGpsReceiverChangesKey, options.ConfirmGpsReceiverChanges);
        settings.Set(ConfirmSensorStartKey, options.ConfirmSensorStart);
        settings.Set(ToolbarCommandTimeoutKey, options.ToolbarCommandTimeoutSeconds);
        settings.Set(ToolbarIdleTimeoutKey, options.ToolbarIdleTimeoutSeconds);
        settings.Set(GpsTargetIntervalKey, options.TargetGpsFixIntervalMilliseconds ?? 0);
        settings.Set(WindowsGpsIntervalKey, options.WindowsGpsReportIntervalMilliseconds);
        settings.Set(MaximumRpmKey, options.MaximumRpm);
        settings.Set(SerialPortNameKey, options.SerialPortName ?? string.Empty);
        settings.Set(SerialDeviceInstanceIdKey, options.SerialDeviceInstanceId ?? string.Empty);
        settings.Set(SerialGnssProfileKey, options.SerialGnssProfile);
        settings.Set(AccelerationDigitsKey, options.ReadingFormats.AccelerationDigits);
        settings.Set(GpsDigitsKey, options.ReadingFormats.GpsDigits);
        settings.Set(SpeedDigitsKey, options.ReadingFormats.SpeedDigits);
        settings.Set(RestDigitsKey, options.ReadingFormats.RestDigits);
        settings.Set(SpeedometerKey, options.Speedometer);
        settings.Set(RouteFilePathKey, options.RouteFilePath ?? string.Empty);
        settings.Set(FollowCurrentPositionKey, options.FollowCurrentPosition);
        settings.Set(AllowOnlineMapTilesKey, options.AllowOnlineMapTiles);
        settings.Set(RecordingRootFolderKey, options.RecordingRootFolder);
        settings.Set(RecordingFormatsKey, options.RecordingFormats);
        settings.Set(RawSnapshotRateKey, options.RawSnapshotsPerSecond);
        settings.Set(RecordingMarkerLabelKey, options.RecordingMarkerLabel);
        settings.Set(FrameModeKey, options.FrameMode.ToString());
        settings.Set(AssumeStaticMountedDeviceKey, options.AssumeStaticMountedDevice);
        settings.Set(VehicleMountKey, options.VehicleMount);
        settings.Set(AutoEvaluateKey, options.Evaluation.Automatic);
        settings.Set(EvaluationRequireAcPowerKey, options.Evaluation.RequireAcPower);
        settings.Set(EvaluationIdleMinutesKey, options.Evaluation.IdleMinutes);
        settings.Set(EvaluationThrottlePercentKey, options.Evaluation.ThrottlePercent);
        settings.Set(EvaluationPriorityKey, options.Evaluation.Priority);
        settings.Set(ApplyLearnedModelKey, options.Evaluation.ApplyLearnedModel);
        settings.Set(FuelUnitKey, options.Consumption.FuelUnit);
        settings.Set(ConsumptionBlockMinutesKey, options.Consumption.BlockMinutes);
        settings.Set(FillThresholdPercentKey, options.Consumption.FillThresholdPercent);
        settings.Set(FillSettleSecondsKey, options.Consumption.FillSettleSeconds);
        settings.Set(TankCapacityOverrideKey, options.Consumption.TankCapacityOverrideLiters);
        settings.Set(AutoSelectProfileByVinKey, options.Consumption.AutoSelectProfileByVin);
        settings.Set(TripContinuationMinutesKey, options.Consumption.TripContinuationMinutes);
    }

    /// <summary>
    ///  Reads the learned tank capacity and the last stable fuel level; zero means unknown.
    /// </summary>
    internal static (double LearnedCapacityLiters, double LastFuelLevelPercent) LoadFuelState(
        IUserSettingsService? settings)
    {
        if (settings is null)
        {
            return (double.NaN, double.NaN);
        }

        double learned = settings.Get(LearnedTankCapacityKey, 0d);
        double level = settings.Get(LastFuelLevelKey, -1d);

        return (
            double.IsFinite(learned) && learned > 0d ? learned : double.NaN,
            double.IsFinite(level) && level is >= 0d and <= 100d ? level : double.NaN);
    }

    /// <summary>
    ///  Writes the learned tank capacity and the last stable fuel level.
    /// </summary>
    internal static void SaveFuelState(
        IUserSettingsService? settings, double learnedCapacityLiters, double lastFuelLevelPercent)
    {
        if (settings is null)
        {
            return;
        }

        settings.Set(
            LearnedTankCapacityKey,
            double.IsFinite(learnedCapacityLiters) ? learnedCapacityLiters : 0d);
        settings.Set(
            LastFuelLevelKey,
            double.IsFinite(lastFuelLevelPercent) ? lastFuelLevelPercent : -1d);
    }

    private static ConsumptionOptions ReadConsumption(IUserSettingsService settings, ConsumptionOptions fallback)
    {
        WarpToolkit.WinForms.DirectX.Gauges.D2DFuelUnit unit = settings.Get(FuelUnitKey, fallback.FuelUnit);
        double threshold = settings.Get(FillThresholdPercentKey, fallback.FillThresholdPercent);
        double capacity = settings.Get(TankCapacityOverrideKey, fallback.TankCapacityOverrideLiters);

        return fallback with
        {
            FuelUnit = Enum.IsDefined(unit) ? unit : fallback.FuelUnit,
            BlockMinutes = Math.Clamp(
                settings.Get(ConsumptionBlockMinutesKey, fallback.BlockMinutes),
                ConsumptionOptions.MinimumBlockMinutes,
                ConsumptionOptions.MaximumBlockMinutes),
            FillThresholdPercent = double.IsFinite(threshold)
                ? Math.Clamp(threshold, 1d, 50d)
                : fallback.FillThresholdPercent,
            FillSettleSeconds = Math.Clamp(settings.Get(FillSettleSecondsKey, fallback.FillSettleSeconds), 10, 600),
            TankCapacityOverrideLiters = double.IsFinite(capacity)
                && capacity is >= FuelTank.MinimumCapacityLiters and <= FuelTank.MaximumCapacityLiters
                    ? capacity
                    : 0d,
            AutoSelectProfileByVin = settings.Get(AutoSelectProfileByVinKey, fallback.AutoSelectProfileByVin),
            TripContinuationMinutes = Math.Clamp(
                settings.Get(TripContinuationMinutesKey, fallback.TripContinuationMinutes),
                ConsumptionOptions.MinimumContinuationMinutes,
                ConsumptionOptions.MaximumContinuationMinutes)
        };
    }

    private static SensorReferenceFrame ReadSensorFrame(
        IUserSettingsService settings, string key, SensorReferenceFrame fallback)
    {
        SensorReferenceFrame frame = settings.Get(key, fallback);
        if (!frame.IsFinite)
        {
            throw new InvalidDataException($"Saved sensor reference '{key}' must contain finite angles.");
        }

        return frame;
    }

    private static SensorDisplaySource ReadSensorSource(IUserSettingsService settings, SensorDisplaySource fallback)
    {
        SensorDisplaySource saved = settings.Get(SensorSourceKey, fallback);

        return Enum.IsDefined(saved) ? saved : fallback;
    }

    private static TabletFrameMode ReadFrameMode(IUserSettingsService settings, TabletFrameMode fallback)
    {
        string saved = settings.Get(FrameModeKey, fallback.ToString());

        return Enum.TryParse(saved, out TabletFrameMode mode) && Enum.IsDefined(mode)
            ? mode
            : fallback;
    }

    /// <summary>
    ///  Returns a directory that still exists, preferring the saved picker directory.
    /// </summary>
    internal static string ResolveInitialDirectory(
        IUserSettingsService? settings,
        string key,
        string fallback)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        string? saved = settings?.Get(key, string.Empty);

        if (!string.IsNullOrWhiteSpace(saved) && Directory.Exists(saved))
        {
            return saved;
        }

        if (!string.IsNullOrWhiteSpace(fallback) && Directory.Exists(fallback))
        {
            return fallback;
        }

        return Environment.CurrentDirectory;
    }

    /// <summary>
    ///  Remembers the directory of a chosen file, or the chosen folder itself.
    /// </summary>
    internal static void RememberPath(IUserSettingsService? settings, string key, string? path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        if (settings is null || string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        string directory = Directory.Exists(path)
            ? path
            : Path.GetDirectoryName(path) ?? string.Empty;

        if (Directory.Exists(directory))
        {
            settings.Set(key, directory);
        }
    }

    private static string? NormalizeOptional(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
