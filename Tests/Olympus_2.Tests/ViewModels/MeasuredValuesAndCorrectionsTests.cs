using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.ViewModels;
using ShadUI;
using static Olympus_2.Tests.TestSupport.TestUsers;
using TestResult = Olympus_2.Models.Testing.TestResult;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// Calibration factors on the testing dialog's readings (TST.07), the radiography worksheet's tube output from the last signed test
/// (DOS.12) and the CT console's CTDIvol display error beside monitored studies (DOS.17).
/// </summary>
public class MeasuredValuesAndCorrectionsTests
{
    private static readonly InstrumentCorrectionFactors Meter = new(1.02, "mGy/mGy", null, null, Array.Empty<QualityFactor>());

    private static TestSession Signed(params TestResult[] results) => new()
    {
        Id = 4, UnitId = 1, TestDate = new DateTime(2026, 6, 12), SignedDate = new DateTime(2026, 6, 13), Results = results.ToList()
    };

    private static TestResult Result(string id, string name, double value, string unit) =>
        new() { TestId = id, TestName = name, ResultValue = value, ResultUnit = unit, Status = TestStatus.Pass };

    // ------------------------------------------------------------------ TST.07 pure

    [Fact]
    public void A_coefficient_applies_to_readings_in_its_denominator_and_gives_its_numerator()
    {
        Assert.True(ReadingCorrection.AppliesTo("mGy", Meter));
        Assert.True(ReadingCorrection.AppliesTo("mGy/s", Meter));
        Assert.False(ReadingCorrection.AppliesTo("kVp", Meter));
        Assert.False(ReadingCorrection.AppliesTo("nC", Meter));
        Assert.Equal("mGy/s", ReadingCorrection.CorrectedUnit("mGy/s", Meter));

        var chamber = new InstrumentCorrectionFactors(4.8e7, "Gy/C", null, null, Array.Empty<QualityFactor>());
        Assert.True(ReadingCorrection.AppliesTo("C", chamber));
        Assert.Equal("Gy", ReadingCorrection.CorrectedUnit("C", chamber));

        var ktpOnly = new InstrumentCorrectionFactors(null, null, 20, 101.325, Array.Empty<QualityFactor>());
        Assert.True(ReadingCorrection.AppliesTo("µGy", ktpOnly));
        Assert.False(ReadingCorrection.AppliesTo("HU", ktpOnly));
        Assert.False(ReadingCorrection.AppliesTo("mGy", InstrumentCorrectionFactors.None));
    }

    [Fact]
    public void Readings_are_corrected_and_written_beside_the_raw_value()
    {
        var corrected = ReadingCorrection.Correct([1.0, 2.0], "mGy", Meter, new ReadingConditions())!;

        Assert.Equal(1.02, corrected[0].Value, 9);
        Assert.Equal(2.04, corrected[1].Value, 9);
        Assert.Equal("Corrected 1.02 · 2.04 mGy", ReadingCorrection.Text(corrected, "mGy"));
        Assert.Null(ReadingCorrection.Correct([1.0], "HU", Meter, new ReadingConditions()));
    }

    // ------------------------------------------------------------------ TST.07 in the testing dialog

    private static SuiteAssignment DoseAssignment()
    {
        var definition = new SuiteDefinition
        {
            Tests =
            {
                new SuiteTest
                {
                    Id = "out", Name = "Output", Section = "Dose", Formula = "{dose}", ResultUnit = "mGy", Decimals = 3,
                    Inputs = { new SuiteInput { Id = "dose", Label = "Dose", Unit = "mGy" }, new SuiteInput { Id = "kvp", Label = "Tube voltage", Unit = "kVp" } }
                }
            }
        };
        return new SuiteAssignment(
            new SuiteVersion { Id = 30, VersionNumber = 3, State = SuiteStates.Published, Definition = definition.ToJson() },
            new Release { Id = 7, Name = "Spring", ReportTemplate = "standard" },
            AssignmentSources.Default, null, null, null, new TestSuite { Name = "X-ray survey" },
            SuiteResolver.Resolve(definition, null, null));
    }

    [AvaloniaFact]
    public void Ticking_an_instrument_with_factors_shows_the_corrected_reading_and_the_switch_hides_it()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            InstrumentManager.Save(new TestInstrument
            {
                Name = "Dose meter", Category = "Other", CalibrationDue = new DateTime(2027, 1, 1), CalibrationCoefficient = 1.02, CoefficientUnit = "mGy/mGy"
            });
            var editor = new TestSessionEditorViewModel(new DialogManager(), site, unit, DoseAssignment().Resolved!,
                TestSessionFactory.NewFromSuite(unit.id!.Value, "XR", "Annual survey", new DateTime(2026, 3, 1), "Physicist", DoseAssignment()), false);
            var dose = editor.Tests.Single().Inputs.Single(i => i.Input.Id == "dose");
            dose.Readings[0].Value = "1.5";
            Assert.False(dose.HasCorrected);   // no instrument ticked

            editor.SessionEquipment.Instruments.Single(i => i.Name == "Dose meter").IsSelected = true;

            Assert.Equal("Corrected 1.53 mGy", dose.CorrectedText);
            Assert.Contains("Ncal 1.02", dose.CorrectedTip);
            Assert.StartsWith("Readings corrected with Dose meter", editor.CorrectionSummary);
            Assert.False(editor.Tests.Single().Inputs.Single(i => i.Input.Id == "kvp").HasCorrected);
            Assert.Equal("1.5", dose.Value);   // the reading stays as typed

            editor.ShowCorrectedReadings = false;
            Assert.False(dose.HasCorrected);
        }
    }

    // ------------------------------------------------------------------ DOS.12

    [Fact]
    public void The_tube_output_of_a_signed_test_is_read_in_mGy_per_mAs_at_80_kVp()
    {
        var session = Signed(
            Result("o60", "Output at 60 kVp", 0.03, "mGy/mAs"),
            Result("o80", "Output at 80 kVp", 0.062, "mGy/mAs"),
            Result("slope", "Output slope", 0.001, "mR/mAs per kV"));

        var output = MeasuredUnitValues.TubeOutput(session)!;

        Assert.Equal(0.062, output.Value, 9);
        Assert.Equal(80, output.Kvp);
        Assert.Equal(new DateTime(2026, 6, 12), output.TestDate);
        Assert.Null(MeasuredUnitValues.TubeOutput(new TestSession { Id = 5, Results = session.Results }));   // not signed
    }

    [Fact]
    public void An_output_in_mR_per_mAs_is_converted()
    {
        var output = MeasuredUnitValues.TubeOutput(Signed(Result("out", "Output", 7.0, "mR/mAs")))!;

        Assert.Equal(7.0 * MeasuredUnitValues.MilliGrayPerMilliRoentgen, output.Value, 9);
        Assert.Contains("converted from 7 mR/mAs", output.SourceText);
        Assert.Null(MeasuredUnitValues.ToMilliGrayPerMas(1, "mR/mAs per kV"));
    }

    [AvaloniaFact]
    public void The_worksheet_offers_the_output_and_Use_Value_fills_it_with_its_kVp()
    {
        var site = new Sites { SiteID = 1, Name = "Test site" };
        var units = new List<Units> { new() { id = 1, SiteID = 1, Modality = Modalities.XRayRoom, Make = "Make", Model = "Model" } };
        var report = new Olympus_2.Models.Dosimetry.DoseReport { SiteId = 1, ExamType = Olympus_2.Models.Dosimetry.DoseReport.Radiography, UnitIds = { 1 } };
        var measured = new MeasuredUnitValue(0.062, MeasuredUnitValues.OutputUnit, 80, new DateTime(2026, 6, 12), 4, "Output at 80 kVp");
        var editor = new DoseReportEditorViewModel(new DialogManager(), site, units, report) { TubeOutputOf = _ => measured };
        var output = editor.Fields.Single(f => f.Field.Key == "output");

        Assert.Same(measured, output.Suggestion);
        Assert.Equal("0.062 mGy/mAs at 80 kVp", measured.ValueText);
        output.UseSuggestionCommand.Execute(null);

        Assert.Equal("0.062", output.Value);
        Assert.Equal("80", editor.Fields.Single(f => f.Field.Key == "kvp").Value);
        Assert.False(output.HasSuggestion);
    }

    [AvaloniaFact]
    public void Type_My_Own_hides_the_offer()
    {
        var site = new Sites { SiteID = 1, Name = "Test site" };
        var units = new List<Units> { new() { id = 1, SiteID = 1, Modality = Modalities.XRayRoom, Make = "Make", Model = "Model" } };
        var report = new Olympus_2.Models.Dosimetry.DoseReport { SiteId = 1, ExamType = Olympus_2.Models.Dosimetry.DoseReport.Radiography, UnitIds = { 1 } };
        var editor = new DoseReportEditorViewModel(new DialogManager(), site, units, report)
        {
            TubeOutputOf = _ => new MeasuredUnitValue(0.05, MeasuredUnitValues.OutputUnit, null, DateTime.Today, 1, "Output")
        };
        var output = editor.Fields.Single(f => f.Field.Key == "output");

        output.DismissSuggestionCommand.Execute(null);

        Assert.False(output.HasSuggestion);
        Assert.Null(output.Value);
    }

    // ------------------------------------------------------------------ TST.15 comments pinned to a test

    [Fact]
    public void A_pinned_comment_keeps_its_test_and_shows_without_the_marker()
    {
        var stored = TestComments.Pin("ctdi", "  Recheck the chamber @Dana Lee ");

        Assert.Equal("[test:ctdi] Recheck the chamber @Dana Lee", stored);
        Assert.Equal(("ctdi", "Recheck the chamber @Dana Lee"), TestComments.Split(stored));
        Assert.Equal((null, "On the whole test"), TestComments.Split("On the whole test"));

        var comments = new[]
        {
            new Olympus_2.Models.Records.RecordComment(1, "TestSession", 4, Olympus_2.Models.Records.CommentKind.Comment, 1, "A", new DateTime(2026, 1, 1), stored),
            new Olympus_2.Models.Records.RecordComment(2, "TestSession", 4, Olympus_2.Models.Records.CommentKind.Comment, 1, "A", new DateTime(2026, 1, 2), "No test")
        };
        var grouped = TestComments.Group(comments);
        Assert.Equal("Recheck the chamber @Dana Lee", Assert.Single(grouped["CTDI"]).Body);
        Assert.Single(grouped);
    }

    [AvaloniaFact]
    public void Comments_are_stored_on_the_session_and_go_when_it_is_deleted()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var session = TestSessionFactory.NewFromSuite(unit.id!.Value, "XR", "Annual survey", new DateTime(2026, 3, 1), "Physicist", DoseAssignment());
            TestManager.SaveSession(session);
            var me = GlobalConfig.currentUser!;

            TestComments.Add(session.Id!.Value, "out", "Recheck the output", me);

            Assert.Equal("Recheck the output", Assert.Single(TestComments.ForSession(session.Id.Value, me.UserId)["out"]).Body);
            TestManager.DeleteSession(session.Id.Value);
            Assert.Empty(TestComments.ForSession(session.Id.Value, me.UserId));
        }
    }

    [AvaloniaFact]
    public void A_mention_notice_names_the_test_instead_of_the_marker()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var session = TestSessionFactory.NewFromSuite(unit.id!.Value, "XR", "Annual survey", new DateTime(2026, 3, 1), "Physicist", DoseAssignment());
            TestManager.SaveSession(session);
            var me = GlobalConfig.currentUser!;
            var test = TestManager.GetSession(session.Id!.Value)!.Results.First(r => !string.IsNullOrWhiteSpace(r.TestName));

            TestComments.Add(session.Id.Value, test.TestId, "Recheck @Dana Lee", me);
            var stored = Assert.Single(Olympus_2.Models.Records.RecordComments.Get(TestComments.Entity, session.Id.Value, me.UserId));

            Assert.Equal($"{test.TestName}: Recheck @Dana Lee", TestComments.ForNotice(stored).Body);
            var other = stored with { Entity = "Conversation", Body = "[test:x] kept" };
            Assert.Equal("[test:x] kept", TestComments.ForNotice(other).Body);
        }
    }

    // ------------------------------------------------------------------ TST.17 guidance

    [AvaloniaFact]
    public void Guidance_comes_from_the_walkthrough_and_follows_the_switch()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var definition = new SuiteDefinition
            {
                Tests =
                {
                    new SuiteTest
                    {
                        Id = "out", Name = "Output", Section = "Dose", Formula = "{dose}", ResultUnit = "mGy", Decimals = 3,
                        Inputs = { new SuiteInput { Id = "dose", Label = "Dose", Unit = "mGy" } },
                        Walkthrough = new TestWalkthrough
                        {
                            Equipment = { "Dose meter" }, Steps = { WalkthroughStep.From("Put the chamber at 100 cm") }, Notes = { "Keep the chamber out of the heel" }
                        }
                    }
                }
            };
            var assignment = new SuiteAssignment(
                new SuiteVersion { Id = 31, VersionNumber = 1, State = SuiteStates.Published, Definition = definition.ToJson() },
                new Release { Id = 8, Name = "Spring", ReportTemplate = "standard" },
                AssignmentSources.Default, null, null, null, new TestSuite { Name = "X-ray survey" },
                SuiteResolver.Resolve(definition, null, null));
            var editor = new TestSessionEditorViewModel(new DialogManager(), site, unit, assignment.Resolved!,
                TestSessionFactory.NewFromSuite(unit.id!.Value, "XR", "Annual survey", new DateTime(2026, 3, 1), "Physicist", assignment), false);
            var test = editor.Tests.Single();

            Assert.True(editor.HasAnyGuidance);
            Assert.False(test.ShowGuidance);   // Admin is not a trainee: off by default
            editor.ShowTraineeGuidance = true;

            Assert.True(test.ShowGuidance);
            Assert.Equal("You need: Dose meter", test.GuidanceEquipment);
            Assert.Equal("1. Put the chamber at 100 cm", Assert.Single(test.GuidanceSteps));
            Assert.Equal("Keep the chamber out of the heel", Assert.Single(test.GuidanceWatchOut));
            Assert.False(test.HasGuidanceImage);
        }
    }

    // ------------------------------------------------------------------ DOS.17

    [Fact]
    public void The_CTDIvol_display_error_comes_from_the_dosimetry_test_not_the_dose_limit()
    {
        var session = Signed(
            Result("doseLimit", "CTDIvol Within ACR Dose Limits", 60, "% of ACR pass/fail limit"),
            Result("dosimetry", "Dosimetry", 9.4, "% difference"));

        var error = MeasuredUnitValues.CtdiDisplayError(session)!;

        Assert.Equal(9.4, error.Value, 9);
        Assert.Equal("CT 1 off by up to 9.4 % (" + error.DateText + ")", DosimetryViewModel.CorrectionText("CT 1", error));
        Assert.Null(MeasuredUnitValues.CtdiDisplayError(Signed(Result("noise", "Noise", 3, "%"))));
    }
}
