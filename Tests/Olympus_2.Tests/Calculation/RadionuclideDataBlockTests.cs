using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;
using ShadUI;
using static Olympus_2.Tests.Calculation.RadionuclideDataFileTests;

namespace Olympus_2.Tests.Calculation;

/// <summary>
/// radionuclide-data.json review fixes (A14-22): null shapes never break the load, every bad field skips its whole entry,
/// the block stops every calculation that uses radionuclide data and every NM design write, Reload in Settings lifts it,
/// and the changes list only what is applied.
/// </summary>
public class RadionuclideDataBlockTests
{
    private const string Blocked = "{ not json";

    [Theory]
    [InlineData("""{ "Nuclides": null }""", 6.015)]
    [InlineData("""{ "Nuclides": [ null ] }""", 6.015)]
    [InlineData("""{ "Nuclides": [ { "Name": "Tc-99m", "HalfLifeHours": 7, "Fits": null } ] }""", 7.0)]
    [InlineData("""{ "Nuclides": [ { "Name": "Tc-99m", "HalfLifeHours": 7, "Lead": null } ] }""", 7.0)]
    [InlineData("""{ "Nuclides": [ { "Name": "Tc-99m", "HalfLifeHours": 7, "Fits": { "Lead": null } } ] }""", 6.015)]
    public void Json_nulls_never_break_the_load(string text, double halfLife)
    {
        var legacy = RadionuclideDataService.LegacyRead(text);
        var ex = Record.Exception(() => RadionuclideDataService.Build(legacy ?? new RadionuclideDataFile()));
        Assert.Null(ex);
        WithFile(text, () =>
        {
            Assert.False(RadionuclideDataService.FileStatus.Blocked);
            Assert.Equal(halfLife, RadionuclideDataService.Get("Tc-99m")!.HalfLifeHours);
            Assert.Equal(RadionuclideTable.Entries.Count, RadionuclideDataService.All.Count);
        });
    }

    [Fact]
    public void Any_bad_field_skips_the_whole_entry()
    {
        const string text = """
            {
              "Nuclides": [
                { "Name": "Tc-99m", "ExposureRateConstant": 0.8, "Fits": { "Steel": { "Alpha": 0.2 } } },
                { "Name": "I-131", "ExposureRateConstant": 2.5, "Fits": { "Unobtainium": { "Alpha": 0.1, "Beta": 0, "Gamma": 1 } } },
                { "Name": "F-18", "ExposureRateConstant": 6, "Fits": { "Wood": { "Alpha": 0.01, "Beta": 0, "Gamma": 1 },
                                                                        "wood": { "Alpha": 0.02, "Beta": 0, "Gamma": 1 } } },
                { "Name": "Cs-137", "Fits": { " Wood ": { "Alpha": 0.01, "Beta": -0.005, "Gamma": 1 } } }
              ]
            }
            """;
        WithFile(text, () =>
        {
            Assert.Equal(0.795, RadionuclideDataService.Get("Tc-99m")!.ExposureRateConstant);
            Assert.NotEqual(2.5, RadionuclideDataService.Get("I-131")!.ExposureRateConstant);
            Assert.NotEqual(6, RadionuclideDataService.Get("F-18")!.ExposureRateConstant);
            Assert.Contains("user-entered", RadionuclideDataService.Get("Cs-137")!.DataSource("Wood"));
            var problems = string.Join("\n", RadionuclideDataService.FileStatus.Problems);
            Assert.Contains("Nuclides[0] (Tc-99m): Fits.Steel needs Alpha, Beta and Gamma", problems);
            Assert.Contains("Nuclides[0] (Tc-99m) was skipped", problems);
            Assert.Contains("Nuclides[1] (I-131): Fits.Unobtainium: there is no barrier material 'Unobtainium'", problems);
            Assert.Contains("Nuclides[1] (I-131) was skipped", problems);
            Assert.Contains("Nuclides[2] (F-18): Fits.wood repeats Fits.Wood", problems);
            Assert.Contains("Nuclides[2] (F-18) was skipped", problems);
            Assert.Equal(1, RadionuclideDataService.FileStatus.AppliedEntries);
        });
    }

    [Fact]
    public void A_value_the_old_reader_applied_and_the_new_one_rejects_is_listed_as_no_longer_applied()
    {
        // Strict JSON the old reader applied whole; the unknown material now skips the entry, so Tc-99m is back to the built-ins.
        const string text = """{ "Nuclides": [ { "Name": "Tc-99m", "HalfLifeHours": 7.0, "Fits": { "Unobtainium": { "Alpha": 0.1, "Beta": 0, "Gamma": 1 } } } ] }""";
        WithFile(text, () =>
        {
            Assert.Equal(6.015, RadionuclideDataService.Get("Tc-99m")!.HalfLifeHours);
            var change = Assert.Single(RadionuclideDataService.FileStatus.Changes);
            Assert.Empty(change.Fields);
            Assert.Equal(new[] { "HalfLifeHours", "Fits.Unobtainium" }, change.NoLongerApplied);
            Assert.Equal("Tc-99m (no longer applied: HalfLifeHours, Fits.Unobtainium)", change.Text);
            Assert.Null(RadionuclideDataService.AppliedNoteFor(["Tc-99m"]));   // the report names only values actually applied
        });
    }

    [Fact]
    public void While_blocked_check_source_evaluation_is_incomplete_with_the_block_message()
    {
        var v = new ShieldingVerification
        {
            Method = VerificationMethods.CheckSource, SourceNuclide = "Cs-137", SourceActivity = 100, SourceActivityUnit = ActivityUnits.MegaBecquerel,
            SourceReferenceDate = new DateTime(2020, 1, 1), Date = new DateTime(2026, 11, 7), ReadingUnit = ReadingUnits.MicroGrayPerHour,
            Barriers = { new ShieldingVerificationBarrier { BarrierKey = "w1", BarrierName = "North", Material = "Lead", SpecifiedThickness = "2" } }
        };
        v.Points.Add(new ShieldingVerificationPoint { BarrierKey = "w1", Label = "N1", OpenReading = 100, ShieldedReading = 10 });
        var source = new TestInstrument { Nuclide = "Cs-137", Activity = 5, ActivityUnit = ActivityUnits.MilliCurie, ActivityReferenceDate = new DateTime(2019, 3, 1) };

        WithFile(Blocked, () =>
        {
            var blocked = RadionuclideDataService.BlockedMessage!;
            Assert.Null(ShieldingVerificationCalculator.EnergyFor(v, out var problem));
            Assert.Equal(blocked, problem);
            Assert.Null(ShieldingVerificationCalculator.DecayCorrectedActivityMBq(v));
            Assert.Null(ShieldingVerificationCalculator.ExpectedOpenReading(v, 1));
            ShieldingVerificationCalculator.Evaluate(v, null);
            Assert.Equal((VerificationResults.Incomplete, blocked), (v.Points[0].Result, v.Points[0].ResultReason));

            var plan = SurveyPlanner.Plan(v.Barriers[0], PlannerSource.From(source), new PlannerSettings());
            Assert.Equal(blocked, plan.Problem);
            Assert.Null(source.ActivityOn(new DateTime(2026, 11, 7)));
            var editor = new InstrumentEditorViewModel(new DialogManager(), source);
            Assert.Equal(blocked, editor.ActivityTodayDisplay);
        });

        Assert.NotNull(ShieldingVerificationCalculator.EnergyFor(v, out _));   // removed: calculated again
    }

    [Fact]
    public void Demo_data_uses_the_built_in_table_explicitly()
    {
        WithFile(Blocked, () =>
        {
            Assert.NotNull(RadionuclideDataService.BlockedMessage);
            using (RadionuclideDataService.UseBuiltInTable())
            {
                Assert.Null(RadionuclideDataService.BlockedMessage);
                Assert.Equal(6.015, RadionuclideDataService.Get("Tc-99m")!.HalfLifeHours);
            }

            Assert.NotNull(RadionuclideDataService.BlockedMessage);
        });
    }

    [AvaloniaFact]
    public void Demo_data_adds_while_the_file_is_blocked()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        TestingTestData.AddSite(DemoDataService.MainSite);
        TestingTestData.AddSite(DemoDataService.SecondSite);
        try
        {
            WithFile(Blocked, () =>
            {
                var result = DemoDataService.Add(new DateTime(2026, 11, 7), includeImages: false);
                Assert.True(result.Units > 0);
                Assert.Contains(ShieldingManager.GetDesignCountsByUnit().Keys.SelectMany(u => ShieldingManager.GetDesignsForUnit(u)), d => d.IsNm);
            });
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void While_blocked_an_nm_design_is_not_saved_and_its_stored_results_stay()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        try
        {
            var (site, unit) = db.AddSiteAndUnit();
            unit.Modality = Modalities.NMPET;
            var id = ShieldingManager.AddDesign(new ShieldingDesign
            {
                UnitID = unit.id, Name = "PET", Status = "Draft", DesignType = ShieldingOptions.DesignTypes[0],
                CalculationMethod = ShieldingOptions.MethodNuclearMedicine,
                Barriers = { new ShieldingBarrier { Name = "North", BarrierType = "Secondary", Material = "Lead", RequiredThickness = 3, RequiredLeadEquivalent = 3 } }
            });

            WithFile(Blocked, () =>
            {
                var blocked = RadionuclideDataService.BlockedMessage!;
                var design = ShieldingManager.GetDesign(id)!;
                design.Status = "Approved";
                Assert.Equal(blocked, Assert.Throws<InvalidOperationException>(() => ShieldingManager.UpdateDesign(design)).Message);
                Assert.Equal(blocked, Assert.Throws<InvalidOperationException>(() => ShieldingManager.AddDesign(new ShieldingDesign
                {
                    UnitID = unit.id, Name = "PET 2", CalculationMethod = ShieldingOptions.MethodNuclearMedicine
                })).Message);

                var editor = new ShieldingDesignEditorViewModel(ShieldingEditorMode.Edit, site, unit, ShieldingManager.GetDesign(id), new DialogManager());
                editor.Status = "Approved";
                editor.SaveCommand.Execute(null);
                Assert.Equal(blocked, editor.ValidationMessage);

                var stored = ShieldingManager.GetDesign(id)!;
                Assert.Equal("Draft", stored.Status);
                Assert.Equal((3.0, 3.0), (stored.Barriers[0].RequiredThickness, stored.Barriers[0].RequiredLeadEquivalent));
            });
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Reload_in_settings_lifts_the_block()
    {
        try
        {
            File.WriteAllText(RadionuclideDataService.FilePath, Blocked);
            RadionuclideDataService.Reload();
            Assert.Contains("Fix or remove the file, then press Reload in Settings › About (or restart Olympus).", RadionuclideDataService.BlockedMessage);
            var settings = new SettingsViewModel();
            Assert.True(settings.HasRadionuclideDataNotice);
            var changed = new List<string?>();
            settings.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

            File.WriteAllText(RadionuclideDataService.FilePath, """{ "Nuclides": [] }""");
            settings.ReloadRadionuclideDataCommand.Execute(null);

            Assert.Null(RadionuclideDataService.BlockedMessage);
            Assert.False(settings.HasRadionuclideDataNotice);
            Assert.Contains(nameof(SettingsViewModel.HasRadionuclideDataNotice), changed);
            Assert.Contains(nameof(SettingsViewModel.RadionuclideDataStatus), changed);
        }
        finally
        {
            File.Delete(RadionuclideDataService.FilePath);
            RadionuclideDataService.Reload();
        }
    }

    [Fact]
    public void Concurrent_first_loads_and_reloads_do_not_throw()
    {
        var errors = new System.Collections.Concurrent.ConcurrentBag<Exception>();
        Parallel.For(0, 64, i =>
        {
            try
            {
                if (i % 8 == 0) RadionuclideDataService.Reload();
                Assert.NotNull(RadionuclideDataService.Get("Tc-99m"));
                _ = RadionuclideDataService.FileStatus;
            }
            catch (Exception e)
            {
                errors.Add(e);
            }
        });
        Assert.Empty(errors);
    }

    [AvaloniaFact]
    public void A_design_whose_floorplan_cannot_be_read_is_skipped_by_the_review()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        try
        {
            var (_, unit) = db.AddSiteAndUnit();
            int Design(string plan) => ShieldingManager.AddDesign(new ShieldingDesign
            {
                UnitID = unit.id, Name = "NM", Status = "Approved", DesignType = ShieldingOptions.DesignTypes[0],
                CalculationMethod = ShieldingOptions.MethodNuclearMedicine, FloorplanData = plan
            });
            Design("""{ "Sources": null }""");
            Design("{ corrupt");
            var good = new FloorplanModel();
            good.Sources.Add(new FloorplanSource { Kind = FloorplanSourceKinds.NmSourceLocation, Nuclide = "Tc-99m" });
            var id = Design(good.ToJson());

            WithFile(Commented, () => Assert.Equal(new int?[] { id }, RadionuclideDataReview.Scan().Select(e => (int?)e.DesignId)));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
