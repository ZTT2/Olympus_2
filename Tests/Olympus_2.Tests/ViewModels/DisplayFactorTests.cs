using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;
using ShadUI;
using static Olympus_2.Tests.TestSupport.TestUsers;
using TestResult = Olympus_2.Models.Testing.TestResult;

namespace Olympus_2.Tests.ViewModels;

/// <summary>B3.07: the units' KAP and Ka,r display factors: from the test, kept per unit, applied in Dose Monitoring and offered in the worksheet.</summary>
public class DisplayFactorTests
{
    /// <summary>A percent-error result: the meter's reading as the value, the console's displayed value as its target.</summary>
    private static TestResult Result(string id, string name, double value, string unit) => new()
    {
        TestId = id, TestName = name, ResultValue = value, ResultUnit = unit, Status = TestStatus.Pass, Method = TestMethods.PercentError,
        Inputs = new(StringComparer.OrdinalIgnoreCase) { ["r1"] = "10.8", ["r1:target"] = "10" }
    };

    private static TestSession Signed(params TestResult[] results) => new()
    {
        Id = 4, UnitId = 1, TestDate = new DateTime(2026, 6, 12), SignedDate = new DateTime(2026, 6, 13), Results = results.ToList()
    };

    [Theory]
    [InlineData("kapAccuracy", "Displayed air kerma accuracy", "Ka,r")]
    [InlineData("dapCheck", "KAP display accuracy", "KAP")]
    [InlineData("x", "Kerma-area product display accuracy", "KAP")]
    [InlineData("rateDisplay", "Displayed air kerma rate accuracy", null)]
    [InlineData("ctdi", "CTDIvol display accuracy", null)]
    [InlineData("kar", "Air kerma at the reference point", null)]
    public void A_test_of_a_display_names_its_quantity_and_rates_limits_and_plain_readings_do_not(string id, string name, string? quantity) =>
        Assert.Equal(quantity, MeasuredUnitValues.DisplayQuantityOf(id, name));

    [Fact]
    public void A_signed_tests_percent_error_becomes_measured_over_displayed()
    {
        var session = Signed(Result("kapAccuracy", "Displayed air kerma accuracy", 8, "%"), Result("dap", "KAP display accuracy", -10, "%"));

        Assert.Equal(8, MeasuredUnitValues.DisplayAccuracy(session, DisplayFactors.Kar)!.Value);
        Assert.Equal(-10, MeasuredUnitValues.DisplayAccuracy(session, DisplayFactors.Kap)!.Value);
        Assert.Equal(1.08, DisplayFactors.FromPercentError(8), 9);
        Assert.Null(MeasuredUnitValues.DisplayAccuracy(new TestSession { Id = 1, Results = session.Results }, DisplayFactors.Kap));   // not signed
    }

    [Fact]
    public void Only_a_percent_error_of_measured_against_displayed_suggests_a_factor()
    {
        TestResult Kap(Action<TestResult> change) { var r = Result("dap", "KAP display accuracy", -10, "%"); change(r); return r; }

        Assert.True(MeasuredUnitValues.MeasuresAgainstDisplay(Kap(_ => { })));
        var averaged = Kap(r => r.Method = TestMethods.Value);                                                   // a typed-in percentage
        var noTarget = Kap(r => r.Inputs.Remove("r1:target"));                                                   // nothing to compare with
        var displayAsReading = Kap(r => r.Inputs = new(StringComparer.OrdinalIgnoreCase) { ["displayed"] = "10", ["displayed:target"] = "10.8" });
        var noReadings = Kap(r => r.Inputs = new(StringComparer.OrdinalIgnoreCase));
        foreach (var r in new[] { averaged, noTarget, displayAsReading, noReadings })
        {
            Assert.False(MeasuredUnitValues.MeasuresAgainstDisplay(r));
            Assert.Null(MeasuredUnitValues.DisplayAccuracy(Signed(r), DisplayFactors.Kap));                     // the box is left for typing
        }
    }

    [Fact]
    public void A_factor_outside_half_to_one_and_a_half_is_refused()
    {
        Assert.Null(DisplayFactors.Problem(DisplayFactors.Kap, 1.2));
        Assert.NotNull(DisplayFactors.Problem(DisplayFactors.Kap, 0.4));
        Assert.NotNull(DisplayFactors.Problem(DisplayFactors.Kar, 1.6));
        Assert.NotNull(DisplayFactors.Problem("DLP", 1));
    }

    [Fact]
    public void A_factor_is_kept_per_unit_and_quantity_replaced_audited_and_cleared_with_its_unit()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        SignInAsAdmin();
        try
        {
            var (_, unit) = db.AddSiteAndUnit();
            var id = unit.id!.Value;
            DisplayFactors.Set(new DisplayFactor(id, DisplayFactors.Kap, 1.08, new DateTime(2026, 6, 12), null, ""), DateTime.UtcNow);
            DisplayFactors.Set(new DisplayFactor(id, DisplayFactors.Kap, 0.95, new DateTime(2026, 7, 1), null, "Bench check"), DateTime.UtcNow);

            var kept = DisplayFactors.For(id, DisplayFactors.Kap)!;
            Assert.Equal(0.95, kept.Factor, 9);
            Assert.Equal("Bench check", kept.Source);
            Assert.Null(DisplayFactors.For(id, DisplayFactors.Kar));
            Assert.Equal(2, AuditTrail.Recent().Count(e => e.Entity == "UnitDisplayFactor"));
            Assert.Throws<ArgumentException>(() => DisplayFactors.Set(new DisplayFactor(id, DisplayFactors.Kar, 3, DateTime.Today, null, ""), DateTime.UtcNow));

            EquipmentManager.DeleteUnit(id);
            Assert.Empty(DisplayFactors.ForUnits(new[] { id }));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Fact]
    public void A_client_account_can_not_set_a_factor()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        var (_, unit) = db.AddSiteAndUnit();
        GlobalConfig.currentUser = new User { Username = "client", AccessLevel = AccessLevels.Client };
        try
        {
            Assert.ThrowsAny<UnauthorizedAccessException>(() =>
                DisplayFactors.Set(new DisplayFactor(unit.id!.Value, DisplayFactors.Kap, 1.1, DateTime.Today, null, ""), DateTime.UtcNow));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Fact]
    public void Monitoring_studies_get_their_own_units_factors_and_the_stored_study_is_unchanged()
    {
        var factors = new Dictionary<(int, string), DisplayFactor>
        {
            [(1, DisplayFactors.Kap)] = new(1, DisplayFactors.Kap, 0.9, new DateTime(2026, 6, 12), null, "x"),
            [(1, DisplayFactors.Kar)] = new(1, DisplayFactors.Kar, 1.1, new DateTime(2026, 3, 1), null, "x")
        };
        var study = new DoseMonitoringStudy { UnitId = 1, Kind = "Projection", StudyDate = new DateTime(2026, 6, 12, 9, 30, 0), KapGyCm2 = 10, AirKermaMgy = 100 };
        var other = study with { UnitId = 2 };

        var corrected = DisplayFactors.Apply(study, factors);

        Assert.Equal(9, corrected.KapGyCm2!.Value, 9);
        Assert.Equal(110, corrected.AirKermaMgy!.Value, 9);
        Assert.Equal(10, study.KapGyCm2);
        Assert.Equal(other, DisplayFactors.Apply(other, factors));

        var earlier = DisplayFactors.Apply(study with { StudyDate = new DateTime(2026, 6, 11) }, factors);   // before the KAP factor was measured
        Assert.Equal(10, earlier.KapGyCm2);
        Assert.Equal(110, earlier.AirKermaMgy!.Value, 9);
        Assert.Equal(study with { StudyDate = null }, DisplayFactors.Apply(study with { StudyDate = null }, factors));   // no date: as displayed
    }

    [Fact]
    public void The_fluoroscopy_worksheet_corrects_Kar_and_KAP_shows_the_working_and_keeps_the_displayed_values()
    {
        TestEnvironment.UseInvariantNumbers();
        var inputs = new Dictionary<string, string?>
        {
            ["kar"] = "1000", ["kap"] = "50", ["firp"] = "60", ["fsd"] = "60", ["bsf"] = "1", ["table"] = "1",
            [DoseWorksheet.KarFactorKey] = "1.1", [DoseWorksheet.KapFactorKey] = "0.9", [DoseWorksheet.FactorSourceKey] = "Annual test 2026"
        };

        var corrected = DoseWorksheet.Calculate(DoseReport.Fluoroscopy, DoseWorksheet.FluoroReferenceKerma, inputs);
        inputs.Remove(DoseWorksheet.KarFactorKey);
        inputs.Remove(DoseWorksheet.KapFactorKey);
        var plain = DoseWorksheet.Calculate(DoseReport.Fluoroscopy, DoseWorksheet.FluoroReferenceKerma, inputs);

        Assert.Equal(1100, corrected.Results[DoseWorksheet.SkinDose]!.Value, 6);
        Assert.Equal(45, corrected.Results[DoseWorksheet.KapCorrected]!.Value, 6);
        Assert.Contains(corrected.Steps, s => s.Contains("1000 mGy displayed × 1.1 display factor (Annual test 2026)"));
        Assert.Equal(1000, plain.Results[DoseWorksheet.SkinDose]!.Value, 6);
        Assert.False(plain.Results.ContainsKey(DoseWorksheet.KapCorrected));
        inputs[DoseWorksheet.KarFactorKey] = "2";
        Assert.Contains("Ka,r display factor", DoseWorksheet.Calculate(DoseReport.Fluoroscopy, DoseWorksheet.FluoroReferenceKerma, inputs).Problem);
    }

    [AvaloniaFact]
    public void The_editor_offers_the_units_factor_and_Use_Value_fills_the_box_and_its_source()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        SignInAsAdmin();
        try
        {
            var (site, unit) = db.AddSiteAndUnit();
            var stored = new DisplayFactor(unit.id!.Value, DisplayFactors.Kar, 1.08, new DateTime(2026, 6, 12), 7, "Displayed air kerma accuracy");
            var existing = new DoseReport { SiteId = site.SiteID!.Value, ExamType = DoseReport.Fluoroscopy, Method = DoseWorksheet.FluoroReferenceKerma, UnitIds = { unit.id!.Value } };
            var editor = new DoseReportEditorViewModel(new DialogManager(), site, new[] { unit }, existing, copy: true)
            {
                DisplayFactorOf = (_, q) => q == DisplayFactors.Kar ? stored : null
            };
            var karFactor = editor.Fields.Single(f => f.Field.Key == DoseWorksheet.KarFactorKey);

            Assert.True(karFactor.HasSuggestion);
            Assert.Equal("From test " + new DateTime(2026, 6, 12).ToString("d"), karFactor.Suggestion!.ChipText);
            Assert.False(editor.Fields.Single(f => f.Field.Key == DoseWorksheet.KapFactorKey).HasSuggestion);
            Assert.Null(karFactor.Value);   // nothing changes until Use Value

            karFactor.UseSuggestionCommand.Execute(null);

            Assert.Equal("1.08", karFactor.Value);
            Assert.StartsWith("Displayed air kerma accuracy, signed test of", editor.Fields.Single(f => f.Field.Key == DoseWorksheet.FactorSourceKey).Value);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void The_dialog_lists_the_xray_units_uses_the_tests_factor_and_saves_only_what_changed()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        SignInAsAdmin();
        try
        {
            var (_, unit) = db.AddSiteAndUnit();
            var id = unit.id!.Value;
            DisplayFactors.Set(new DisplayFactor(id, DisplayFactors.Kap, 1.2, DateTime.Today, null, ""), DateTime.UtcNow);
            var rows = DisplayFactorsViewModel.Read(new[] { unit, new Units { id = 999, Modality = Modalities.CT } }, u => u.Model ?? "");
            var fromTest = new DisplayFactor(id, DisplayFactors.Kar, 1.05, new DateTime(2026, 6, 12), 3, "Displayed air kerma accuracy");
            var row = Assert.Single(rows) with { KarFromTest = fromTest };
            var set = new List<DisplayFactor>();
            var dialog = new DisplayFactorsViewModel(new DialogManager(), new[] { row }) { Set = set.Add, Clear = (_, _) => throw new InvalidOperationException() };
            var cells = dialog.Rows.Single();

            Assert.Equal("1.2", cells.Kap.Text);
            Assert.True(cells.Kar.HasFromTest);
            cells.Kar.UseFromTestCommand.Execute(null);
            dialog.SaveCommand.Execute(null);

            var saved = Assert.Single(set);
            Assert.Equal((DisplayFactors.Kar, 1.05, 3), (saved.Quantity, saved.Factor, saved.SessionId!.Value));

            cells.Kap.Text = "9";
            dialog.SaveCommand.Execute(null);
            Assert.NotNull(cells.Kap.Error);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
