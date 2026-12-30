using System.Reflection;
using Sensored;
using WarpToolkit.ComponentModel;
using WarpToolkit.Sensors;
using WarpToolkit.WinForms.AppServices;
using WarpToolkit.Windows.Bluetooth;

namespace Sensored.Tests;

[Collection(nameof(SensoredUiTestCollection))]
public sealed class VehicleProfileFlowTests
{
    [Fact]
    public void SwitchingCarsKeepsPendingFillsCapacitiesAndSessionsSeparate()
        => WithFolder(folder => D2DTestEnvironment.RunOnSta(() =>
        {
            VehicleProfileStore store = new(folder, Guid.NewGuid().ToString("N"));
            VehicleProfile first = new() { Name = "First car", Manufacturer = "Make", Model = "First" };
            VehicleProfile second = new() { Name = "Second car", Manufacturer = "Make", Model = "Second" };
            store.SaveProfile(first);
            store.SaveProfile(second);
            SensorService service = new(new DelegateSensorSourceFactory("no-hardware", _ =>
                new SensorSourceSet(NoSensorImuSource.Instance, NoSensorGpsSource.Instance)));
            try
            {
                using MainForm form = new(service);
                SetField(form, "_vehicleStore", store);
                Invoke(form, "ActivateVehicleProfile", first);
                FuelFillEvent fill = new(DateTimeOffset.UtcNow, 30, 30);
                Invoke(form, "SavePendingFillReport", fill, 12d);
                ConsumptionTracker tracker = Field<ConsumptionTracker>(form, "_consumption");
                DateTimeOffset start = DateTimeOffset.UtcNow;
                tracker.Observe(Sample(start));
                tracker.Observe(Sample(start.AddSeconds(1)));
                Invoke(form, "SaveSharedFuelState");
                Invoke(form, "ClearVehicleFuelContext");
                Invoke(form, "ActivateVehicleProfile", second);
                Assert.Null(Field<FuelFillReport?>(form, "_pendingReportedFill"));
                Assert.False(tracker.HasData);
                Assert.True(double.IsNaN(Field<FuelTank>(form, "_fuelTank").CapacityLiters));
                Assert.Empty(store.LoadState(second.Id).Reports);
                Assert.Empty(store.LoadState(second.Id).Sessions);

                Invoke(form, "ClearVehicleFuelContext");
                Invoke(form, "ActivateVehicleProfile", first);
                Assert.Equal(12d, Field<FuelFillReport>(form, "_pendingReportedFill").FilledLiters);
                Assert.Single(store.LoadState(first.Id).Sessions);
                Assert.Equal(30d, Field<FuelFillDetector>(form, "_fillDetector").BaselinePercent);
            }
            finally
            {
                service.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
        }));

    [Fact]
    public void UnresolvedFirstTelemetryDoesNotAssignFuelDataToAPreviousCar()
        => WithFolder(folder => D2DTestEnvironment.RunOnSta(() =>
        {
            VehicleProfileStore store = new(folder, Guid.NewGuid().ToString("N"));
            VehicleProfile car = new() { Name = "Previous car" };
            store.SaveProfile(car);
            SensorService service = new(new DelegateSensorSourceFactory("no-hardware", _ =>
                new SensorSourceSet(NoSensorImuSource.Instance, NoSensorGpsSource.Instance)));
            try
            {
                using MainForm form = new(service);
                SetField(form, "_vehicleStore", store);
                Invoke(form, "ActivateVehicleProfile", car);
                ObdMetric metric = new(50, DateTimeOffset.UtcNow, ObdReadingStatus.Valid);
                ObdTelemetrySnapshot pendingIdentity = new(true, true, new(metric, metric, metric, metric)
                {
                    FuelLevel = metric
                }, "connected");
                Invoke(form, "ObserveConsumption", pendingIdentity, DateTimeOffset.UtcNow);
                Assert.False(Field<ConsumptionTracker>(form, "_consumption").HasData);
                Assert.True(double.IsNaN(Field<FuelFillDetector>(form, "_fillDetector").BaselinePercent));
                Assert.False(Field<bool>(form, "_activeProfileForConnection"));
            }
            finally
            {
                service.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
        }));

    [Theory]
    [InlineData(59, true)]
    [InlineData(60, false)]
    public void ReconnectResumesAnUnidentifiedCarsSessionOnlyWithinOneMinute(int outageSeconds, bool resumes)
        => WithFolder(folder => D2DTestEnvironment.RunOnSta(() =>
        {
            VehicleProfileStore store = new(folder, Guid.NewGuid().ToString("N"));
            VehicleProfile car = new() { Name = "Selected car" };
            store.SaveProfile(car);
            SensorService service = new(new DelegateSensorSourceFactory("no-hardware", _ =>
                new SensorSourceSet(NoSensorImuSource.Instance, NoSensorGpsSource.Instance)));
            try
            {
                using MainForm form = new(service);
                SetField(form, "_vehicleStore", store);
                SetField(form, "_profileConnectionGeneration", 1L);
                Invoke(form, "ActivateVehicleProfile", car);

                DateTimeOffset start = DateTimeOffset.UtcNow;
                ConsumptionTracker tracker = Field<ConsumptionTracker>(form, "_consumption");
                tracker.Observe(Sample(start));
                tracker.Observe(Sample(start.AddSeconds(1)));
                ConsumptionBlock original = tracker.Session(double.NaN)!;
                SetField(form, "_consumptionConnected", true);

                DateTimeOffset reconnectedAt = start.AddSeconds(2 + outageSeconds);
                ObdMetric speed = new(50, reconnectedAt, ObdReadingStatus.Valid);
                ObdTelemetrySnapshot reconnected = new(true, true, new(speed, speed, speed, speed), "connected")
                {
                    ConnectionGeneration = 2,
                    ReconnectOutage = TimeSpan.FromSeconds(outageSeconds),
                    Vehicle = new(null, "VIN unavailable")
                };
                Invoke(form, "ObserveConsumption", reconnected, reconnectedAt);
                tracker.Observe(Sample(reconnectedAt.AddSeconds(1)));

                Assert.Equal(resumes, Field<bool>(form, "_activeProfileForConnection"));
                Assert.Equal(start, tracker.Session(double.NaN)!.Start);
                if (resumes)
                {
                    Invoke(form, "SaveSharedFuelState");
                    Assert.Equal(start, Assert.Single(store.LoadState(car.Id).Sessions).Start);
                }
                else
                {
                    Assert.Equal(original, Assert.Single(store.LoadState(car.Id).Sessions));
                }
            }
            finally
            {
                service.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
        }));

    [Fact]
    public void PickerCanSelectAnExistingCarOrCreateOneAndRetainsExplicitLegacyImport()
        => WithFolder(folder => D2DTestEnvironment.RunOnSta(() =>
        {
            string device = Guid.NewGuid().ToString("N");
            VehicleProfileStore store = new(folder, device);
            VehicleProfile car = new() { Name = "Shared car", Manufacturer = "Make", Model = "Model", Vin = "1HGCM82633A004352" };
            store.SaveProfile(car);
            using VehicleProfileDialog select = new(folder, device, null, car, canImportLegacy: true);
            Assert.Equal(2, Field<ComboBox>(select, "_profiles").Items.Count);
            Field<CheckBox>(select, "_importLegacy").Checked = true;
            Invoke(select, "OnSave", null, EventArgs.Empty);
            Assert.Equal(DialogResult.OK, select.DialogResult);
            Assert.Equal(car.Id, select.Profile!.Id);
            Assert.True(select.ImportLegacy);

            using VehicleProfileDialog create = new(folder, device, null, null, canImportLegacy: false);
            Field<TextBox>(create, "_name").Text = "Manual car";
            Field<TextBox>(create, "_manufacturer").Text = "Manual make";
            Field<TextBox>(create, "_model").Text = "Manual model";
            Invoke(create, "OnSave", null, EventArgs.Empty);
            Assert.Equal(DialogResult.OK, create.DialogResult);
            Assert.Null(create.Profile!.Vin);
            Assert.Equal("Manual make", create.Profile.Manufacturer);
            Assert.Equal(2, store.LoadProfiles().Count);
        }));

    [Fact]
    public void FullyIdentifiedCarGetsAProfileAutomaticallyAndPartialDataPrefillsThePicker()
        => WithFolder(folder => D2DTestEnvironment.RunOnSta(() =>
        {
            string device = Guid.NewGuid().ToString("N");
            VehicleProfileStore store = new(folder, device);
            SensorService service = new(new DelegateSensorSourceFactory("no-hardware", _ =>
                new SensorSourceSet(NoSensorImuSource.Instance, NoSensorGpsSource.Instance)));
            try
            {
                using MainForm form = new(service);
                SetField(form, "_vehicleStore", store);
                VehicleIdentification complete = new("1HGCM82633A004352", "decoded")
                {
                    Manufacturer = "Honda", Model = "Accord", ModelYear = 2003
                };
                VehicleProfile created = (VehicleProfile)Invoke(form, "CompleteProfileFromIdentity", null, complete)!;
                Assert.Equal("2003 Honda Accord", created.Name);
                Assert.Equal(created, store.FindByVin("1HGCM82633A004352"));

                VehicleProfile manual = new() { Name = "Mine", Vin = "WVWZZZ1KZ6W000001" };
                store.SaveProfile(manual);
                VehicleProfile completed = (VehicleProfile)Invoke(form, "CompleteProfileFromIdentity", manual,
                    new VehicleIdentification(manual.Vin, "decoded") { Manufacturer = "Volkswagen", Model = "Golf" })!;
                Assert.Equal(("Mine", "Volkswagen", "Golf"), (completed.Name, completed.Manufacturer, completed.Model));
                Assert.Equal("Golf", store.FindByVin(manual.Vin)!.Model);
            }
            finally
            {
                service.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }

            VehicleIdentification partial = new("WBA00000000000001", "partial") { Manufacturer = "BMW" };
            using VehicleProfileDialog dialog = new(folder, device, partial, null, canImportLegacy: false);
            Assert.Equal("BMW", Field<TextBox>(dialog, "_manufacturer").Text);
            Assert.Equal(string.Empty, Field<TextBox>(dialog, "_model").Text);
            Assert.Equal("BMW", Field<TextBox>(dialog, "_name").Text);
        }));

    [Fact]
    public void ExplicitLegacyImportCopiesFuelDataWithoutOverwritingAnExistingSharedCapacity()
        => WithFolder(folder => D2DTestEnvironment.RunOnSta(() =>
        {
            using WinFormsUserSettingsService settings = new(new()
            {
                SettingsFileProvider = () => new FileInfo(Path.Combine(folder, "settings.json")),
                SaveMode = UserSettingsSaveMode.ExplicitFlush
            });
            DemoSettings.SaveFuelState(settings, 62d, 25d);
            FuelFillEvent fill = new(DateTimeOffset.UtcNow, 25, 50);
            settings.Set(DemoSettings.FuelFillReportsKey, new[] { new FuelFillReport(fill, 15.5, fill.DetectedAt) });
            VehicleProfileStore store = new(folder, Guid.NewGuid().ToString("N"));
            VehicleProfile car = new() { Name = "Imported car" };
            store.SaveProfile(car);
            store.SaveState(car.Id, new VehicleFuelState { LearnedCapacityLiters = 55d });
            SensorService service = new(new DelegateSensorSourceFactory("no-hardware", _ =>
                new SensorSourceSet(NoSensorImuSource.Instance, NoSensorGpsSource.Instance)));
            try
            {
                using MainForm form = new(service, settings);
                SetField(form, "_vehicleStore", store);
                Invoke(form, "ActivateVehicleProfile", car);
                Invoke(form, "ImportLegacyFuelData");
                Invoke(form, "SaveSharedFuelState");
                VehicleFuelState imported = store.LoadState(car.Id);
                Assert.True(imported.LegacyImported);
                Assert.Equal(55d, imported.LearnedCapacityLiters);
                Assert.Equal(25d, imported.Detector!.BaselinePercent);
                Assert.Equal(15.5, Assert.Single(imported.Reports).FilledLiters);
                Invoke(form, "ClearVehicleFuelContext");
                Invoke(form, "PersistFuelState", true);
                Assert.Equal((62d, 25d), DemoSettings.LoadFuelState(settings));
            }
            finally
            {
                service.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
        }));

    [Fact]
    public void ReplayAndTheUnresolvedReturnToLiveDoNotWriteCarState()
        => WithFolder(folder => D2DTestEnvironment.RunOnSta(() =>
        {
            VehicleProfileStore store = new(folder, Guid.NewGuid().ToString("N"));
            VehicleProfile car = new() { Name = "Live car" };
            store.SaveProfile(car);
            store.SaveState(car.Id, new VehicleFuelState { LearnedCapacityLiters = 55 });
            SensorService service = new(new DelegateSensorSourceFactory("no-hardware", _ =>
                new SensorSourceSet(NoSensorImuSource.Instance, NoSensorGpsSource.Instance)));
            try
            {
                using MainForm form = new(service);
                SetField(form, "_vehicleStore", store);
                Invoke(form, "ActivateVehicleProfile", car);
                SetField(form, "_fuelTank", new FuelTank(90, 0));
                SetField(form, "_obdReplayActive", true);
                Invoke(form, "SaveSharedFuelState");
                Assert.Equal(55d, store.LoadState(car.Id).LearnedCapacityLiters);
                SetField(form, "_obdReplayActive", false);
                SetField(form, "_fuelPersistenceSuspended", true);
                Invoke(form, "SaveSharedFuelState");
                Assert.Equal(55d, store.LoadState(car.Id).LearnedCapacityLiters);
                Invoke(form, "ActivateVehicleProfile", car);
                Assert.Equal(55d, Field<FuelTank>(form, "_fuelTank").LearnedLiters);
            }
            finally
            {
                service.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
        }));

    [Theory]
    [InlineData(9f)]
    [InlineData(18f)]
    public void ProfileActionsStayOutsideTheScrollingContentAtLargerFonts(float points)
        => WithFolder(folder => D2DTestEnvironment.RunOnSta(() =>
        {
            using VehicleProfileDialog dialog = new(folder, Guid.NewGuid().ToString("N"), null, null, false);
            using Font font = new(SystemFonts.MessageBoxFont!.FontFamily, points);
            dialog.Font = font;
            dialog.CreateControl();
            object layout = Field<object>(dialog, "_dialogLayout");
            Invoke(layout, "FitToWorkingArea", new Rectangle(0, 0, 800, 600));
            Panel viewport = Field<Panel>(dialog, "_viewport");
            TableLayoutPanel footer = Field<TableLayoutPanel>(dialog, "_footer");
            Assert.False(viewport.Contains(footer));
            Assert.True(viewport.AutoScroll);
            Assert.True(footer.Bottom <= dialog.ClientSize.Height);
            Assert.True(viewport.Height > 0);
            Assert.True(dialog.Width <= 800 && dialog.Height <= 600);
        }));

    private static ConsumptionSample Sample(DateTimeOffset time)
        => new(time, 50, 2000, 40, 5, double.NaN, 20, 20, double.NaN);

    private static void WithFolder(Action<string> test)
    {
        string folder = Path.Combine(Path.GetTempPath(), "sensored-profile-flow-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            test(folder);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private static T Field<T>(object target, string name)
        => (T)target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(target)!;

    private static void SetField(object target, string name, object value)
        => target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(target, value);

    private static object? Invoke(object target, string name, params object?[] arguments)
    {
        MethodInfo method = target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!;
        object?[] padded =
        [
            .. arguments,
            .. Enumerable.Repeat(Type.Missing, method.GetParameters().Length - arguments.Length)
        ];

        return method.Invoke(
            obj: target,
            invokeAttr: BindingFlags.OptionalParamBinding,
            binder: null,
            parameters: padded,
            culture: null);
    }
}
