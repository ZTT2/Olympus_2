using Avalonia.Headless.XUnit;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.Integration;

/// <summary>Check sources and meter ranges in the Test Equipment inventory (shielding verification phase 6).</summary>
public class CheckSourceInventoryTests
{
    private static readonly DateTime Survey = new(2026, 11, 7);

    private static TestInstrument CheckSource(string name = "Cs-137 rod", DateTime? due = null) => new()
    {
        Name = name, Category = TestInstrument.CheckSourceCategory, SerialNumber = "CS-1", Nuclide = "Cs-137", Activity = 10,
        ActivityUnit = ActivityUnits.MicroCurie, ActivityReferenceDate = new DateTime(2020, 1, 1), CalibrationDue = due
    };

    [Fact]
    public void Check_source_and_meter_fields_round_trip()
    {
        using var db = TestDatabase.Create();
        var source = CheckSource();
        InstrumentManager.Save(source);
        var meter = new TestInstrument
        {
            Name = "Fluke 451P", Category = TestInstrument.SurveyMeterCategory, MaxReading = 50000, ReadingUnit = ReadingUnits.MicroSievertPerHour
        };
        InstrumentManager.Save(meter);

        var loaded = InstrumentManager.GetInstrument(source.Id!.Value)!;
        Assert.True(loaded.IsCheckSource);
        Assert.Equal("Cs-137", loaded.Nuclide);
        Assert.Equal(10, loaded.Activity);
        Assert.Equal(ActivityUnits.MicroCurie, loaded.ActivityUnit);
        Assert.Equal(new DateTime(2020, 1, 1), loaded.ActivityReferenceDate);
        Assert.Equal(0.37, loaded.ActivityMBq!.Value, 9);

        var loadedMeter = InstrumentManager.GetInstrument(meter.Id!.Value)!;
        Assert.Equal(50000, loadedMeter.MaxReading);
        Assert.Equal(ReadingUnits.MicroSievertPerHour, loadedMeter.ReadingUnit);
        Assert.Null(loadedMeter.Nuclide);

        Assert.Equal(new[] { source.Id }, InstrumentManager.GetCheckSources().Select(s => s.Id));
        source.IsRetired = true;
        InstrumentManager.Save(source);
        Assert.Empty(InstrumentManager.GetCheckSources());
    }

    [Theory]
    [InlineData(0.0, "µCi", null, null)]
    [InlineData(5.0, null, null, null)]
    [InlineData(5.0, "Bq?", null, null)]
    [InlineData(null, null, -1.0, "µSv/h")]
    [InlineData(null, null, 100.0, null)]
    [InlineData(null, null, 100.0, "furlongs")]
    public void Invalid_check_source_or_meter_fields_are_refused(double? activity, string? activityUnit, double? max, string? readingUnit)
    {
        using var db = TestDatabase.Create();
        var instrument = new TestInstrument
        {
            Name = "Bad", Activity = activity, ActivityUnit = activityUnit, MaxReading = max, ReadingUnit = readingUnit
        };
        Assert.NotNull(InstrumentManager.FieldProblem(instrument));
        Assert.Throws<ArgumentException>(() => InstrumentManager.Save(instrument));
    }

    [Fact]
    public void Activity_is_decay_corrected_from_the_reference_date()
    {
        TestEnvironment.UseInvariantNumbers();
        var source = CheckSource();
        var cs137 = RadionuclideDataService.Get("Cs-137")!;
        var expected = 10 * Math.Pow(0.5, (Survey - new DateTime(2020, 1, 1)).TotalHours / cs137.HalfLifeHours);
        Assert.Equal(expected, source.ActivityOn(Survey)!.Value, 9);
        Assert.InRange(source.ActivityOn(Survey)!.Value, 8.5, 8.6);               // 6.85 y of a 30.1 y half-life
        Assert.Equal(expected * 0.037, source.ActivityMBqOn(Survey)!.Value, 9);

        Assert.Equal(10, new TestInstrument { Activity = 10, ActivityUnit = "µCi", Nuclide = "Cs-137" }.ActivityOn(Survey));  // no reference date
        Assert.Null(new TestInstrument { Activity = 10, ActivityUnit = "µCi", Nuclide = "Xx-999", ActivityReferenceDate = Survey.AddYears(-1) }
            .ActivityOn(Survey));
        Assert.StartsWith("Cs-137 · ", source.InventoryDetail);
        Assert.EndsWith("µCi today", source.InventoryDetail);
        Assert.Equal("Max 1,000 µSv/h", new TestInstrument { MaxReading = 1000, ReadingUnit = "µSv/h" }.InventoryDetail);
    }

    [Fact]
    public void Instruments_used_by_a_verification_can_only_be_retired()
    {
        using var db = TestDatabase.Create();
        var source = CheckSource();
        InstrumentManager.Save(source);
        var (_, unit) = db.AddSiteAndUnit("Site", "SN-1");
        var manager = new ShieldingManager();
        var designId = manager.AddDesign(new ShieldingDesign { UnitID = unit.id, Name = "Room", Status = "Approved", DesignType = ShieldingOptions.DesignTypes[0] });

        Assert.Equal(0, InstrumentManager.UsageCount(source.Id!.Value));
        var v = new ShieldingVerification { DesignId = designId, UnitId = unit.id!.Value, Date = Survey };
        v.UseCheckSource(source);
        ShieldingVerificationManager.Save(v);

        Assert.Equal(1, InstrumentManager.UsageCount(source.Id!.Value));
        Assert.Throws<InvalidOperationException>(() => InstrumentManager.Delete(source.Id!.Value));
    }

    [Fact]
    public void Verification_snapshots_the_check_source_and_meter()
    {
        var source = CheckSource(due: new DateTime(2027, 1, 1));
        source.Id = 3;
        var meter = new TestInstrument
        {
            Id = 9, Name = "Fluke 451P", SerialNumber = "451-22", CalibrationDue = new DateTime(2027, 3, 1), MaxReading = 50000,
            ReadingUnit = ReadingUnits.MicroSievertPerHour
        };
        var v = new ShieldingVerification { Date = Survey };
        v.UseCheckSource(source);
        v.UseMeter(meter);

        Assert.Equal(3, v.SourceInstrumentId);
        Assert.Equal("Cs-137 rod (S/N CS-1)", v.SourceName);
        Assert.Equal("Cs-137", v.SourceNuclide);
        Assert.Equal(0.37, v.SourceActivityMBq!.Value, 9);
        Assert.Equal(new DateTime(2027, 1, 1), v.SourceCalibrationDue);
        Assert.Equal(9, v.MeterInstrumentId);
        Assert.Equal(50000, v.MeterMaxReading);
        Assert.Equal(2, v.UsedInstruments.Count());

        v.ReadingUnit = ReadingUnits.CountsPerMinute;      // the meter's maximum is in another unit: not comparable
        v.UseMeter(meter);
        Assert.Null(v.MeterMaxReading);

        v.Method = VerificationMethods.XRayBeam;           // the x-ray method uses no check source
        Assert.Single(v.UsedInstruments);
    }

    [Fact]
    public void Expired_meter_or_check_source_blocks_a_completed_verification()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit("Site", "SN-1");
        var manager = new ShieldingManager();
        var designId = manager.AddDesign(new ShieldingDesign { UnitID = unit.id, Name = "Room", Status = "Approved", DesignType = ShieldingOptions.DesignTypes[0] });

        var v = new ShieldingVerification { DesignId = designId, UnitId = unit.id!.Value, Date = Survey };
        v.UseCheckSource(CheckSource(due: Survey.AddDays(-1)));
        v.UseMeter(new TestInstrument { Name = "Meter", CalibrationDue = Survey.AddYears(1) });

        ShieldingVerificationManager.Save(v);                                  // a draft may use it
        Assert.NotNull(v.Id);

        v.Status = VerificationStatuses.Complete;
        var e = Assert.Throws<InvalidOperationException>(() => ShieldingVerificationManager.Save(v));
        Assert.Contains("before the verification date", e.Message);
        Assert.Contains("Cs-137 rod", e.Message);

        v.UseCheckSource(CheckSource(due: Survey));                          // due on the day: still current
        v.UseMeter(new TestInstrument { Name = "Old meter", CalibrationDue = Survey.AddDays(-30) });
        e = Assert.Throws<InvalidOperationException>(() => ShieldingVerificationManager.Save(v));
        Assert.Contains("Old meter", e.Message);

        v.UseMeter(new TestInstrument { Name = "Meter", CalibrationDue = Survey.AddYears(1) });
        ShieldingVerificationManager.Save(v);
        var loaded = ShieldingVerificationManager.Get(v.Id!.Value)!;
        Assert.Equal(VerificationStatuses.Complete, loaded.Status);
        Assert.Equal(Survey, loaded.SourceCalibrationDue);
    }

    [Fact]
    public void Older_databases_get_the_check_source_columns()
    {
        var path = Path.Combine(TestEnvironment.Root, $"legacy_{Guid.NewGuid():N}.db");
        var previous = GlobalConfig.dbLocation_test;
        GlobalConfig.dbLocation_test = path;
        try
        {
            using (var c = new SqliteConnection(GlobalConfig.ConnectionString))
            {
                c.Open();
                using var cmd = c.CreateCommand();
                cmd.CommandText = """
                                  CREATE TABLE TestInstruments (ID INTEGER PRIMARY KEY AUTOINCREMENT, Name TEXT NOT NULL, Category TEXT, Make TEXT,
                                      Model TEXT, SerialNumber TEXT, CalibrationDate TEXT, CalibrationDue TEXT, CalibratedBy TEXT,
                                      CertificateNumber TEXT, Notes TEXT, Retired INTEGER NOT NULL DEFAULT 0, CreatedDate TEXT, ModifiedDate TEXT);
                                  INSERT INTO TestInstruments (Name) VALUES ('Legacy meter');
                                  CREATE TABLE ShieldingDesigns (ID INTEGER PRIMARY KEY AUTOINCREMENT, UnitID INTEGER NOT NULL, Name TEXT NOT NULL);
                                  CREATE TABLE ShieldingBarriers (ID INTEGER PRIMARY KEY AUTOINCREMENT, DesignID INTEGER NOT NULL, Name TEXT NOT NULL);
                                  CREATE TABLE ShieldingVerifications (ID INTEGER PRIMARY KEY AUTOINCREMENT, DesignID INTEGER NOT NULL, UnitID INTEGER NOT NULL);
                                  """;
                cmd.ExecuteNonQuery();
            }

            InstrumentManager.CreateTables();
            InstrumentManager.CreateTables();                                       // idempotent
            new ShieldingManager().CreateTables();

            using (var c = new SqliteConnection(GlobalConfig.ConnectionString))
            {
                c.Open();
                foreach (var column in new[] { "Nuclide", "Activity", "ActivityUnit", "ActivityReferenceDate", "ActivityReferenceTime", "MaxReading", "ReadingUnit" })
                    Assert.True(Db.HasColumn(c, "TestInstruments", column), column);
                Assert.True(Db.HasColumn(c, "ShieldingVerifications", "SourceCalibrationDue"));
                Assert.True(Db.HasColumn(c, "ShieldingVerifications", "SourceReferenceTime"));
                Assert.True(Db.HasColumn(c, "ShieldingVerifications", "SurveyTime"));
            }

            var legacy = Assert.Single(InstrumentManager.GetInstruments());
            Assert.Equal("Legacy meter", legacy.Name);
            Assert.Null(legacy.Nuclide);
            Assert.Null(legacy.ActivityReferenceTime);                               // an old row reads as "not recorded"
            Assert.Equal(string.Empty, legacy.InventoryDetail);
        }
        finally
        {
            GlobalConfig.dbLocation_test = previous;
            SqliteConnection.ClearAllPools();
        }
    }

    // ------------------------------------------------------------------ the editor

    [AvaloniaFact]
    public void Check_source_dialog_shows_todays_activity_and_saves_to_the_inventory()
    {
        using var db = TestDatabase.Create();
        TestEnvironment.UseInvariantNumbers();
        var vm = InstrumentEditorViewModel.ForCheckSource(new DialogManager(), null);
        Assert.Equal("Add Check Source", vm.DialogTitle);
        Assert.False(vm.CanChooseCategory);
        Assert.True(vm.IsCheckSource);
        Assert.False(vm.ShowMeterFields);
        Assert.Contains("Cs-137", vm.NuclideOptions);

        vm.Today = Survey;
        vm.Name = "Cs-137 rod";
        Assert.StartsWith("Enter the activity", vm.ActivityTodayDisplay);
        vm.Nuclide = "Cs-137";
        vm.ActivityText = "10";
        vm.ActivityUnit = ActivityUnits.MicroCurie;
        Assert.StartsWith("Enter the reference date", vm.ActivityTodayDisplay);
        vm.ActivityReferenceDateText = "2020-01-01";
        Assert.Matches(@"^Activity today: 8\.5\d µCi \(0\.31\d MBq\)$", vm.ActivityTodayDisplay);

        vm.SaveCommand.Execute(null);
        Assert.Null(vm.ValidationMessage);
        var saved = InstrumentManager.GetInstrument(vm.Result!.Id!.Value)!;
        Assert.Equal(TestInstrument.CheckSourceCategory, saved.Category);
        Assert.Equal("Cs-137", saved.Nuclide);
        Assert.Equal(10, saved.Activity);
        Assert.Equal(new DateTime(2020, 1, 1), saved.ActivityReferenceDate);
        Assert.Null(saved.MaxReading);

        var edit = InstrumentEditorViewModel.ForCheckSource(new DialogManager(), saved);
        Assert.Equal("Edit Check Source", edit.DialogTitle);
        Assert.Equal("10", edit.ActivityText);
        edit.ActivityText = "-2";
        edit.SaveCommand.Execute(null);
        Assert.Contains("greater than zero", edit.ValidationMessage);
    }

    [AvaloniaFact]
    public void Instrument_editor_keeps_meter_fields_only_for_meters()
    {
        using var db = TestDatabase.Create();
        TestEnvironment.UseInvariantNumbers();
        var vm = new InstrumentEditorViewModel(new DialogManager(), null) { Name = "Survey meter", Category = TestInstrument.SurveyMeterCategory };
        Assert.True(vm.CanChooseCategory);
        Assert.True(vm.ShowMeterFields);
        Assert.False(vm.IsCheckSource);
        vm.MaxReadingText = "1000";
        vm.ReadingUnit = ReadingUnits.MilliRoentgenPerHour;
        vm.ActivityText = "5";                          // hidden for a meter: not stored
        vm.SaveCommand.Execute(null);
        var saved = InstrumentManager.GetInstrument(vm.Result!.Id!.Value)!;
        Assert.Equal(1000, saved.MaxReading);
        Assert.Equal(ReadingUnits.MilliRoentgenPerHour, saved.ReadingUnit);
        Assert.Null(saved.Activity);

        var phantom = new InstrumentEditorViewModel(new DialogManager(), saved) { Category = "Phantom" };
        Assert.False(phantom.ShowMeterFields);
        phantom.SaveCommand.Execute(null);
        Assert.Null(InstrumentManager.GetInstrument(saved.Id!.Value)!.MaxReading);
    }

    [Fact]
    public void Reference_time_round_trips_null_stays_null_and_is_audited()
    {
        using var db = TestDatabase.Create();
        var source = CheckSource("Tc-99m vial");
        source.Nuclide = "Tc-99m";
        InstrumentManager.Save(source);
        Assert.Null(InstrumentManager.GetInstrument(source.Id!.Value)!.ActivityReferenceTime);

        source.ActivityReferenceTime = new TimeSpan(8, 5, 0);
        InstrumentManager.Save(source);
        var loaded = InstrumentManager.GetInstrument(source.Id.Value)!;
        Assert.Equal(new TimeSpan(8, 5, 0), loaded.ActivityReferenceTime);
        Assert.Equal(new DateTime(2020, 1, 1, 8, 5, 0), loaded.ActivityReferenceMoment);
        Assert.Contains(Olympus_2.Models.Audit.AuditTrail.For(InstrumentManager.Entity, source.Id.Value.ToString()),
            e => e.Field == "ActivityReferenceTime" && e.NewValue == "08:05");

        source.ActivityReferenceTime = TimeSpan.Zero;                           // recorded as 00:00 is not "not recorded"
        InstrumentManager.Save(source);
        Assert.Equal(TimeSpan.Zero, InstrumentManager.GetInstrument(source.Id.Value)!.ActivityReferenceTime);
        source.ActivityReferenceTime = null;
        InstrumentManager.Save(source);
        Assert.Null(InstrumentManager.GetInstrument(source.Id.Value)!.ActivityReferenceTime);
    }

    [Theory]
    [InlineData(24, 0)]
    [InlineData(0, -1)]
    public void A_reference_time_outside_00_00_to_23_59_is_refused(int hours, int minutes)
    {
        using var db = TestDatabase.Create();
        var source = CheckSource();
        source.ActivityReferenceTime = new TimeSpan(hours, minutes, 0);
        Assert.NotNull(InstrumentManager.FieldProblem(source));
        Assert.Throws<ArgumentException>(() => InstrumentManager.Save(source));
    }

    [Fact]
    public void Activity_uses_the_reference_time_and_a_Tc99m_source_halves_in_one_half_life()
    {
        var tc = new TestInstrument
        {
            Activity = 100, ActivityUnit = ActivityUnits.MegaBecquerel, Nuclide = "Tc-99m", ActivityReferenceDate = Survey,
            ActivityReferenceTime = new TimeSpan(8, 0, 0)
        };
        var halfLife = RadionuclideDataService.Get("Tc-99m")!.HalfLifeHours;
        Assert.Equal(50, tc.ActivityOn(Survey.AddHours(8 + halfLife))!.Value, 6);
        Assert.Equal(100, tc.ActivityOn(Survey.AddHours(8))!.Value, 9);
    }

    [Fact]
    public void Activity_without_a_reference_time_decays_to_the_day_not_the_time_of_day()
    {
        var tc = new TestInstrument { Activity = 100, ActivityUnit = ActivityUnits.MegaBecquerel, Nuclide = "Tc-99m", ActivityReferenceDate = Survey };
        Assert.Equal(tc.ActivityOn(Survey.AddDays(1))!.Value, tc.ActivityOn(Survey.AddDays(1).AddHours(15))!.Value, 9);
    }
}
