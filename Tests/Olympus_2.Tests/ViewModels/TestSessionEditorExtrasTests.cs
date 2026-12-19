using Avalonia.Headless.XUnit;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.ViewModels;
using ShadUI;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// The testing dialog's extras on the view model: Next problem (TST.04), review flags (TST.05), room conditions and Fill k_TP (TST.06),
/// the test timer (TST.03), the test plan's skips (TST.14), the Why text (TST.09) and a dictated row (TST.11).
/// </summary>
public class TestSessionEditorExtrasTests
{
    private static SuiteAssignment Assignment()
    {
        var definition = new SuiteDefinition
        {
            Tests =
            {
                new SuiteTest
                {
                    Id = "a", Name = "Output", Section = "Dose", Formula = "{x}", ResultUnit = "mGy", Decimals = 1,
                    Limits = new SuiteLimits { Min = "0", Max = "10" }, Inputs = { new SuiteInput { Id = "x", Label = "Output" } }
                },
                new SuiteTest
                {
                    Id = "b", Name = "Noise", Section = "Image quality", Formula = "({p} + {q}) / 2", Decimals = 1,
                    Limits = new SuiteLimits { Max = "5" }, Inputs = { new SuiteInput { Id = "p", Label = "First" }, new SuiteInput { Id = "q", Label = "Second" } }
                },
                new SuiteTest
                {
                    Id = "k", Name = "Chamber", Section = "Dose", Formula = "{ktp}", Decimals = 3,
                    Inputs = { new SuiteInput { Id = "ktp", Label = "k_TP" } }
                }
            }
        };
        return new SuiteAssignment(
            new SuiteVersion { Id = 30, VersionNumber = 3, State = SuiteStates.Published, Definition = definition.ToJson() },
            new Release { Id = 7, Name = "Spring", ReportTemplate = "standard" },
            AssignmentSources.Default, null, null, null, new TestSuite { Name = "CT annual survey" },
            SuiteResolver.Resolve(definition, null, null));
    }

    private static TestSessionEditorViewModel OpenNew(Sites site, Units unit) =>
        new(new DialogManager(), site, unit, Assignment().Resolved!,
            TestSessionFactory.NewFromSuite(unit.id!.Value, "CT", "Annual survey", new DateTime(2026, 3, 1), "Physicist", Assignment()), false);

    private static TestEntryViewModel Test(TestSessionEditorViewModel editor, string id) => editor.Tests.Single(t => t.Definition.Id == id);

    [AvaloniaFact]
    public void Next_problem_goes_to_failed_then_empty_tests_and_wraps()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var editor = OpenNew(site, unit);
            Test(editor, "a").Inputs[0].Readings[0].Value = "12";   // fails (max 10)

            Assert.Equal("a", editor.NextProblem(null)!.Definition.Id);
            Assert.Equal("b", editor.NextProblem(Test(editor, "a"))!.Definition.Id);
            Assert.Equal("k", editor.NextProblem(Test(editor, "b"))!.Definition.Id);
            Assert.Equal("a", editor.NextProblem(Test(editor, "k"))!.Definition.Id);
        }
    }

    [AvaloniaFact]
    public void A_review_flag_is_listed_and_cleared()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var editor = OpenNew(site, unit);
            var test = Test(editor, "a");

            test.FlagCommand.Execute("Check the phantom position");

            Assert.True(editor.HasFlaggedTests);
            Assert.Same(test, Assert.Single(editor.FlaggedTests));
            test.ClearFlagCommand.Execute(null);
            Assert.False(editor.HasFlaggedTests);
        }
    }

    [AvaloniaFact]
    public void Room_conditions_fill_the_empty_ktp_reading()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var editor = OpenNew(site, unit);
            editor.RoomTemperatureText = "22";
            editor.RoomPressureText = "101.325";

            Assert.Equal(1, editor.FillKtpReadings());
            Assert.Equal(1.0, double.Parse(Test(editor, "k").Inputs[0].Readings[0].Value!), 4);
            Assert.Equal(new RoomConditions(22, 101.325, null), editor.RoomConditionsNow());
            Assert.Equal(0, editor.FillKtpReadings());   // no empty k_TP reading is left
        }
    }

    [AvaloniaFact]
    public void The_test_timer_counts_the_section_on_screen()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var editor = OpenNew(site, unit);
            var now = new DateTime(2026, 3, 1, 9, 0, 0, DateTimeKind.Utc);
            editor.TimerClock = () => now;
            editor.SelectedGroup = editor.TestGroups.First(g => g.Name == "Dose");

            editor.IsTimerOn = true;
            now = now.AddMinutes(3);
            editor.SelectedGroup = editor.TestGroups.First(g => g.Name == "Image quality");
            now = now.AddMinutes(2);
            editor.IsTimerOn = false;

            Assert.Equal("0:05:00", editor.TimerText);
            Assert.Contains(editor.SectionTimes, s => s.Section == "Dose" && s.Time == "3 min");
            Assert.Contains(editor.SectionTimes, s => s.Section == "Image quality" && s.Time == "2 min");
        }
    }

    [AvaloniaFact]
    public void Skipping_a_test_in_the_plan_marks_it_not_performed_with_the_reason()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var editor = OpenNew(site, unit);
            var rows = editor.PlanRows();
            rows.Single(r => r.TestId == "b").Skip = true;
            rows.Single(r => r.TestId == "b").Reason = "Vendor did it";

            Assert.Equal(1, editor.ApplySkips(rows));
            Assert.True(Test(editor, "b").NotPerformed);
            Assert.Contains("Skipped before the test: Vendor did it", Test(editor, "b").Notes);
            Assert.DoesNotContain(editor.PlanRows(), r => r.TestId == "b");
        }
    }

    [AvaloniaFact]
    public void Why_explains_the_result_with_the_numbers()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var editor = OpenNew(site, unit);
            var noise = Test(editor, "b");
            noise.Inputs[0].Readings[0].Value = "4";
            noise.Inputs[1].Readings[0].Value = "6";

            Assert.Contains("(4 + 6) / 2", noise.WhyText);
            Assert.Contains("Pass: 5 is at most 5.", noise.WhyText);
        }
    }

    [AvaloniaFact]
    public void Review_mode_shows_only_the_tests_to_look_at_and_approve_waits_for_the_checklist()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var editor = OpenNew(site, unit);
            Test(editor, "a").Inputs[0].Readings[0].Value = "12";   // fails
            Test(editor, "b").Inputs[0].Readings[0].Value = "1";
            Test(editor, "b").Inputs[1].Readings[0].Value = "1";    // passes well inside the limit

            editor.ReviewFocusOnly = true;

            Assert.True(Test(editor, "a").IsShownInReview);
            Assert.False(Test(editor, "b").IsShownInReview);
            Assert.False(editor.ApproveReviewCommand.CanExecute(null));
            foreach (var check in editor.ReviewChecklist) check.IsChecked = true;
            Assert.True(editor.ApproveReviewCommand.CanExecute(null));
        }
    }

    [AvaloniaFact]
    public void A_dose_report_fills_the_displayed_reading()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var editor = OpenNew(site, unit);
            var study = new Olympus_2.Models.Dosimetry.RdsrStudy
            {
                Acquisitions = [new Olympus_2.Models.Dosimetry.RdsrAcquisition { CtdivolMgy = 12.4, DlpMgyCm = 400 }]
            };
            var preview = editor.DoseReportPreview(study, "report.dcm");
            var row = preview.Rows.Single(r => r.Value.Key == DoseReportPrefill.Dlp);
            row.Target = row.Targets.Single(t => t.Target.Label == "Output · Output");
            row.Use = true;

            Assert.Equal(1, editor.ApplyDoseReport(preview.Rows.Where(r => r == row)));
            Assert.Equal("400", Test(editor, "a").Inputs[0].Readings[0].Value);
        }
    }

    [AvaloniaFact]
    public void A_kV_waveform_is_attached_to_the_chosen_test_with_its_measures_in_the_notes()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var editor = OpenNew(site, unit);
            Assert.Null(editor.KvWaveformPreview("Time,Dose\n1,2", "bad.csv", out var problem));
            Assert.Contains("bad.csv", problem, StringComparison.Ordinal);

            var path = Path.Combine(Path.GetTempPath(), $"waveform-{Guid.NewGuid():N}.csv");
            File.WriteAllText(path, Olympus_2.Tests.Calculation.KvWaveformTests.Csv());
            try
            {
                var preview = editor.KvWaveformPreview(File.ReadAllText(path), "waveform.csv", out _)!;
                Assert.Equal(5, preview.Rows.Count);
                Assert.Equal(2, preview.Series.Length);
                Assert.False(preview.AttachCommand.CanExecute(null));
                preview.Target = Test(editor, "a");
                Assert.True(preview.AttachCommand.CanExecute(null));

                editor.AttachKvWaveform(preview, path);

                Assert.StartsWith("kV waveform: mean 80", Test(editor, "a").Notes, StringComparison.Ordinal);
                Assert.Single(Test(editor, "a").Photos);
            }
            finally
            {
                File.Delete(path);
            }
        }
    }

    [AvaloniaFact]
    public void A_dictated_row_fills_the_test_readings_in_order()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var editor = OpenNew(site, unit);
            var noise = Test(editor, "b");
            editor.SetVoiceField(VoiceField.ForReading(noise.Inputs[0].Readings[0]));

            var said = editor.VoiceFieldNow!.Fill("four point one, four point three");

            Assert.StartsWith("Filled 2 boxes", said);
            Assert.Equal("4.1", noise.Inputs[0].Readings[0].Value);
            Assert.Equal("4.3", noise.Inputs[1].Readings[0].Value);
        }
    }
}
