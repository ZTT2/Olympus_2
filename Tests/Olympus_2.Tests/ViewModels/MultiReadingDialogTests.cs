using System.Globalization;
using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;
using TestResult = Olympus_2.Models.Testing.TestResult;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The testing dialog with multi-reading inputs, Informational tests and comma-decimal readings (Stage B spec §3, §4).</summary>
public class MultiReadingDialogTests
{
    private static readonly DateTime LastDate = new(2025, 3, 12);
    private static readonly DateTime NewDate = new(2025, 9, 1);

    private static SuiteTest Test(string id, string formula, string readings, string? max = "100", string? kind = null,
        string inputId = "x", IEnumerable<string>? previousIds = null) => new()
    {
        Id = id, Name = "Test " + id, Section = "Section", Formula = formula, ResultUnit = "mGy", Decimals = 2,
        Kind = kind ?? SuiteTest.Numeric,
        Limits = max is null ? null : new SuiteLimits { Min = "0", Max = max },
        PreviousIds = previousIds?.ToList(),
        Inputs = { new SuiteInput { Id = inputId, Label = "Output " + inputId, Readings = readings } }
    };

    private static SuiteAssignment Assignment(params SuiteTest[] tests)
    {
        var definition = new SuiteDefinition { Tests = tests.ToList() };
        return new SuiteAssignment(
            new SuiteVersion { Id = 30, VersionNumber = 3, State = SuiteStates.Published, Definition = definition.ToJson() },
            new Release { Id = 7, Name = "Spring", ReportTemplate = "standard" },
            AssignmentSources.Default, null, null, null, new TestSuite { Name = "CT annual survey" },
            SuiteResolver.Resolve(definition, null, null));
    }

    private static (TestDatabase Db, Sites Site, Units Unit) Setup()
    {
        var db = TestDatabase.Create(includeSuites: true);
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        TestEnvironment.UseInvariantNumbers();
        var (site, unit) = db.AddSiteAndUnit();
        return (db, site, unit);
    }

    private static TestSessionEditorViewModel Open(Sites site, Units unit, SuiteAssignment assignment, TestSession session) =>
        new(new DialogManager(), site, unit, assignment.Resolved!, session);

    private static TestSessionEditorViewModel OpenNew(Sites site, Units unit, SuiteAssignment assignment) =>
        Open(site, unit, assignment, TestSessionFactory.NewFromSuite(unit.id!.Value, "CT", "Annual survey", NewDate, "Physicist", assignment));

    private static TestEntryViewModel Entry(TestSessionEditorViewModel editor, string id) => editor.Tests.Single(t => t.Definition.Id == id);

    private static TestResult Saved(TestSessionEditorViewModel editor, string id) =>
        editor.BuildSession(TestSession.Draft).Results.Single(r => r.TestId == id);

    private static void SaveCompleted(Units unit, params TestResult[] rows)
    {
        var session = new TestSession
        {
            UnitId = unit.id!.Value, UnitType = "CT", ProtocolName = "CT annual survey", ProtocolVersion = 2, TestDate = LastDate,
            TestType = "Annual survey", Status = TestSession.Complete, SuiteVersionId = 20, Results = rows.ToList()
        };
        TestManager.SaveSession(session);
    }

    private static TestResult Row(string id, params (string Key, string? Value)[] inputs)
    {
        var result = new TestResult
        {
            TestId = id, TestName = "Old " + id, Section = "Section", Method = "formula", ResultValue = 1, ResultUnit = "mGy",
            Status = TestStatus.Pass, Decimals = 2
        };
        foreach (var (key, text) in inputs) result.Inputs[key] = text;
        return result;
    }

    // ------------------------------------------------------------------ boxes

    [AvaloniaFact]
    public void A_fixed_count_input_has_that_many_boxes_and_is_incomplete_until_every_one_has_a_value()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var editor = OpenNew(site, unit, Assignment(Test("t", "{x.average}", "3")));
            var input = Entry(editor, "t").Inputs.Single();

            Assert.Equal(3, input.Readings.Count);
            Assert.True(input.IsMultiReading);
            Assert.False(input.IsOpenEnded);
            Assert.Equal(new[] { 1, 2, 3 }, input.Readings.Select(r => r.Index));

            input.Readings[0].Value = "10";
            input.Readings[1].Value = "12";
            Assert.Equal(TestStatus.Incomplete, Entry(editor, "t").Status);
            Assert.Equal(3, input.Readings.Count);

            input.Readings[2].Value = "11";
            Assert.Equal(TestStatus.Pass, Entry(editor, "t").Status);
            Assert.Equal(11, Entry(editor, "t").Evaluation.Value);
        }
    }

    [AvaloniaFact]
    public void A_single_reading_input_keeps_one_box_and_the_plain_key()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var editor = OpenNew(site, unit, Assignment(Test("t", "{x}", "1")));
            var input = Entry(editor, "t").Inputs.Single();

            Assert.False(input.IsMultiReading);
            Assert.Single(input.Readings);
            input.Value = "5";

            Assert.Equal("5", input.Readings[0].Value);
            Assert.Equal(new[] { "x" }, Saved(editor, "t").Inputs.Keys);
            Assert.Equal("5", Saved(editor, "t").Inputs["x"]);
        }
    }

    [AvaloniaFact]
    public void An_n_input_shows_one_empty_box_after_the_last_filled_one_up_to_50()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var editor = OpenNew(site, unit, Assignment(Test("t", "{x.sum}", "n")));
            var input = Entry(editor, "t").Inputs.Single();

            Assert.Single(input.Readings);
            Assert.True(input.Readings[0].IsEmpty);

            input.Readings[0].Value = "1";
            Assert.Equal(2, input.Readings.Count);
            input.Readings[1].Value = "2";
            Assert.Equal(3, input.Readings.Count);
            Assert.True(input.Readings[^1].IsEmpty);
            Assert.Equal(TestStatus.Pass, Entry(editor, "t").Status);
            Assert.Equal(3, Entry(editor, "t").Evaluation.Value);

            for (var i = 0; i < 60; i++) input.Readings[^1].Value = "1";

            Assert.Equal(ReadingKeys.MaxOpenReadings, input.Readings.Count);
            Assert.All(input.Readings, r => Assert.False(r.IsEmpty));

            // Clearing the last box takes away the extra empty box again.
            input.Readings[^1].Value = "";
            input.Readings[^2].Value = "";
            Assert.Equal(ReadingKeys.MaxOpenReadings - 1, input.Readings.Count);
        }
    }

    [AvaloniaFact]
    public void Readings_are_saved_under_flat_keys_and_empties_above_the_highest_reading_are_not_stored()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var editor = OpenNew(site, unit, Assignment(Test("fixed", "{x.average}", "3"), Test("open", "{x.average}", "n", inputId: "y")));
            var fixedInput = Entry(editor, "fixed").Inputs.Single();
            fixedInput.Readings[0].Value = "1";
            fixedInput.Readings[2].Value = "3";
            var openInput = Entry(editor, "open").Inputs.Single();
            openInput.Readings[0].Value = "4";
            openInput.Readings[1].Value = "5";

            var fixedKeys = Saved(editor, "fixed").Inputs;
            Assert.Equal(new[] { "x#1", "x#3" }, fixedKeys.Keys.OrderBy(k => k));
            Assert.Equal("1", fixedKeys["x#1"]);
            Assert.Equal("3", fixedKeys["x#3"]);

            var openKeys = Saved(editor, "open").Inputs;
            Assert.Equal(new[] { "y#1", "y#2" }, openKeys.Keys.OrderBy(k => k));
            Assert.Equal(2, openInput.Readings.Count(r => !r.IsEmpty));
        }
    }

    [AvaloniaFact]
    public void Saved_readings_come_back_in_their_boxes()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var assignment = Assignment(Test("fixed", "{x.average}", "3"), Test("open", "{y.average}", "n", inputId: "y"));
            var editor = OpenNew(site, unit, assignment);
            var fixedInput = Entry(editor, "fixed").Inputs.Single();
            fixedInput.Readings[0].Value = "1";
            fixedInput.Readings[1].Value = "2";
            fixedInput.Readings[2].Value = "3";
            var openInput = Entry(editor, "open").Inputs.Single();
            openInput.Readings[0].Value = "4";
            openInput.Readings[1].Value = "6";

            var session = editor.BuildSession(TestSession.Draft);
            TestManager.SaveSession(session);
            var reopened = Open(site, unit, assignment, TestManager.GetSession(session.Id!.Value)!);

            Assert.Equal(new[] { "1", "2", "3" }, Entry(reopened, "fixed").Inputs.Single().Readings.Select(r => r.Value));
            var openBoxes = Entry(reopened, "open").Inputs.Single().Readings;
            Assert.Equal(3, openBoxes.Count);
            Assert.Equal(new[] { "4", "6" }, openBoxes.Where(r => !r.IsEmpty).Select(r => r.Value));
            Assert.Equal(TestStatus.Pass, Entry(reopened, "fixed").Status);
            Assert.Equal(2, Entry(reopened, "fixed").Evaluation.Value);
            Assert.Equal(5, Entry(reopened, "open").Evaluation.Value);
        }
    }

    [AvaloniaFact]
    public void A_saved_test_session_keeps_its_unit_attribute_snapshot_and_reopens_with_the_same_tests_and_values()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            const string snapshot = "{\"make\":\"GE\"}";
            var siemensOnly = Test("siemens", "{y}", "1", inputId: "y");
            siemensOnly.When = "{unit.make} = \"Siemens\"";
            var definition = new SuiteDefinition { Tests = new List<SuiteTest> { Test("always", "{x}", "1"), siemensOnly } };
            var assignment = new SuiteAssignment(
                new SuiteVersion { Id = 30, VersionNumber = 3, State = SuiteStates.Published, Definition = definition.ToJson() },
                new Release { Id = 7, Name = "Spring", ReportTemplate = "standard" },
                AssignmentSources.Default, null, null, null, new TestSuite { Name = "CT annual survey" },
                SuiteResolver.Resolve(definition, null, null, UnitAttributeReader.FromSnapshot(snapshot, "CT")), snapshot);

            var editor = OpenNew(site, unit, assignment);
            Assert.Equal(new[] { "always" }, editor.Tests.Select(t => t.Definition.Id));
            Entry(editor, "always").Inputs.Single().Value = "5";

            var session = editor.BuildSession(TestSession.Draft);
            Assert.Equal(snapshot, session.UnitAttributes);
            TestManager.SaveSession(session);
            var stored = TestManager.GetSession(session.Id!.Value)!;
            Assert.Equal(snapshot, stored.UnitAttributes);

            // Opened again from the stored snapshot: the left-out test stays out and the value comes back.
            var resolved = SuiteResolver.Resolve(definition, null, null, UnitAttributeReader.FromSnapshot(stored.UnitAttributes, stored.UnitType));
            var reopened = new TestSessionEditorViewModel(new DialogManager(), site, unit, resolved, stored);
            Assert.Equal(new[] { "always" }, reopened.Tests.Select(t => t.Definition.Id));
            Assert.Equal("5", Entry(reopened, "always").Inputs.Single().Value);
            Assert.Equal(snapshot, reopened.BuildSession(TestSession.Draft).UnitAttributes);
        }
    }

    // ------------------------------------------------------------------ meter import

    [AvaloniaFact]
    public void Meter_import_fills_the_first_empty_reading_of_the_matching_input()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var editor = OpenNew(site, unit, Assignment(Test("output", "{x.average}", "3")));
            var readings = Entry(editor, "output").Inputs.Single().Readings;
            readings[0].Value = "12.1";

            var (filled, unmatched) = editor.ApplyReadings(new[] { new MeterReading("Output x", 12.3, "mGy"), new MeterReading("Nothing", 1, null) });

            Assert.Equal(1, filled);
            Assert.Equal(new[] { "Nothing" }, unmatched);
            Assert.Equal(new[] { "12.1", "12.3", null }, readings.Select(r => r.Value));
        }
    }

    [AvaloniaFact]
    public void Meter_import_into_a_full_multi_reading_input_reports_it_unmatched_and_changes_nothing()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var editor = OpenNew(site, unit, Assignment(Test("output", "{x.average}", "2")));
            var readings = Entry(editor, "output").Inputs.Single().Readings;
            readings[0].Value = "1";
            readings[1].Value = "2";

            var (filled, unmatched) = editor.ApplyReadings(new[] { new MeterReading("Output x", 9, "mGy") });

            Assert.Equal(0, filled);
            Assert.Equal(new[] { "Output x" }, unmatched);
            Assert.Equal(new[] { "1", "2" }, readings.Select(r => r.Value));
        }
    }

    // ------------------------------------------------------------------ Enter order

    [AvaloniaFact]
    public void Enter_moves_to_the_next_reading_then_the_next_input_and_skips_a_test_not_performed()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var editor = OpenNew(site, unit, Assignment(
                Test("a", "{x.average}", "2"), Test("b", "{y}", "1", inputId: "y"), Test("c", "{z}", "1", inputId: "z")));
            var a = Entry(editor, "a").Inputs.Single();
            var b = Entry(editor, "b").Inputs.Single();
            var c = Entry(editor, "c").Inputs.Single();

            Assert.Same(a.Readings[0], editor.FirstEmptyReading());
            Assert.Same(a.Readings[1], editor.NextReading(a.Readings[0]));
            Assert.Same(b.Readings[0], editor.NextReading(a.Readings[1]));
            Assert.Same(c.Readings[0], editor.NextReading(b.Readings[0]));
            Assert.Null(editor.NextReading(c.Readings[0]));

            Entry(editor, "b").NotPerformed = true;
            Assert.Same(c.Readings[0], editor.NextReading(a.Readings[1]));

            a.Readings[0].Value = "1";
            Assert.Same(a.Readings[1], editor.FirstEmptyReading());
        }
    }

    [AvaloniaFact]
    public void Enter_from_a_filled_n_reading_goes_to_the_new_empty_box_then_to_the_next_input()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var editor = OpenNew(site, unit, Assignment(Test("a", "{x.sum}", "n"), Test("b", "{y}", "1", inputId: "y")));
            var a = Entry(editor, "a").Inputs.Single();
            var b = Entry(editor, "b").Inputs.Single();

            a.Readings[0].Value = "3";

            Assert.Same(a.Readings[1], editor.NextReading(a.Readings[0]));
            Assert.Same(b.Readings[0], editor.NextReading(a.Readings[1]));
        }
    }

    // ------------------------------------------------------------------ Recorded

    [AvaloniaFact]
    public void An_informational_test_is_recorded_not_passed_and_is_counted_apart()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var editor = OpenNew(site, unit, Assignment(
                Test("info", "{x.average}", "2", max: null, kind: SuiteTest.Informational), Test("t", "{y}", "1", inputId: "y")));
            var info = Entry(editor, "info");

            Assert.Equal(TestStatus.Incomplete, info.Status);
            Assert.True(info.IsInformational);
            Assert.False(info.HasLimits);
            Assert.Equal(string.Empty, info.LimitText);

            info.Inputs.Single().Readings[0].Value = "4";
            info.Inputs.Single().Readings[1].Value = "6";
            Entry(editor, "t").Inputs.Single().Value = "7";

            Assert.Equal(TestStatus.Recorded, info.Status);
            Assert.True(info.IsRecorded);
            Assert.False(info.IsPass);
            Assert.False(info.IsFail);
            Assert.False(info.IsPending);
            Assert.Equal(5, info.Evaluation.Value);
            Assert.Equal(1, editor.RecordedCount);
            Assert.Equal(1, editor.PassCount);
            Assert.Equal(0, editor.FailCount);
            Assert.Equal(0, editor.IncompleteCount);
            Assert.Equal(TestStatus.Pass, editor.OverallResult);
        }
    }

    [AvaloniaFact]
    public void An_informational_result_is_stored_with_the_method_informational()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var assignment = Assignment(Test("info", "{x}", "1", max: null, kind: SuiteTest.Informational), Test("t", "{y}", "1", inputId: "y"));
            var editor = OpenNew(site, unit, assignment);
            Entry(editor, "info").Inputs.Single().Value = "2.5";
            Entry(editor, "t").Inputs.Single().Value = "7";

            var info = Saved(editor, "info");
            Assert.Equal("informational", info.Method);
            Assert.Equal(TestStatus.Recorded, info.Status);
            Assert.Equal(2.5, info.ResultValue);
            Assert.Null(info.LimitMin);
            Assert.Null(info.LimitMax);
            Assert.Equal("formula", Saved(editor, "t").Method);
            Assert.Equal(TestStatus.Pass, editor.BuildSession(TestSession.Draft).OverallResult);

            // A stored Recorded result reopens as Recorded.
            var session = editor.BuildSession(TestSession.Draft);
            TestManager.SaveSession(session);
            var reopened = Open(site, unit, assignment, TestManager.GetSession(session.Id!.Value)!);
            Assert.Equal(TestStatus.Recorded, Entry(reopened, "info").Status);
            Assert.Equal(1, reopened.RecordedCount);
        }
    }

    // ------------------------------------------------------------------ Fill From Previous

    [AvaloniaFact]
    public void Fill_from_previous_copies_by_test_id_input_id_and_reading_index_and_keeps_typed_readings()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            SaveCompleted(unit,
                Row("fixed", ("x#1", "1"), ("x#2", "2"), ("x#3", "3")),
                Row("open", ("y#1", "4"), ("y#2", "5"), ("y#3", "6")),
                Row("single", ("z", "7")),
                Row("widened", ("w", "8")));
            var editor = OpenNew(site, unit, Assignment(
                Test("fixed", "{x.average}", "3"),
                Test("open", "{y.sum}", "n", inputId: "y"),
                Test("single", "{z}", "1", inputId: "z"),
                Test("widened", "{w.average}", "2", inputId: "w")));
            var fixedInput = Entry(editor, "fixed").Inputs.Single();
            fixedInput.Readings[1].Value = "9";

            Assert.True(editor.CanFillFromPrevious);
            editor.FillFromPreviousCommand.Execute(null);

            Assert.Equal(new[] { "1", "9", "3" }, fixedInput.Readings.Select(r => r.Value));
            var openBoxes = Entry(editor, "open").Inputs.Single().Readings;
            Assert.Equal(new[] { "4", "5", "6" }, openBoxes.Where(r => !r.IsEmpty).Select(r => r.Value));
            Assert.Equal(4, openBoxes.Count);
            Assert.Equal("7", Entry(editor, "single").Inputs.Single().Value);
            // A single-reading result fills reading 1 of an input that now takes several.
            Assert.Equal(new[] { "8", null }, Entry(editor, "widened").Inputs.Single().Readings.Select(r => r.Value));
            Assert.Equal(TestStatus.Pass, Entry(editor, "fixed").Status);
        }
    }

    [AvaloniaFact]
    public void Fill_from_previous_finds_the_earlier_result_through_a_previous_id()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            SaveCompleted(unit, Row("old_output", ("x#1", "1"), ("x#2", "2")));
            var editor = OpenNew(site, unit, Assignment(Test("output", "{x.average}", "2", previousIds: new[] { "old_output" })));

            editor.FillFromPreviousCommand.Execute(null);

            var input = Entry(editor, "output").Inputs.Single();
            Assert.Equal(new[] { "1", "2" }, input.Readings.Select(r => r.Value));
            Assert.Equal(1.5, Entry(editor, "output").Evaluation.Value);
            Assert.True(Entry(editor, "output").HasPrevious);
        }
    }

    // ------------------------------------------------------------------ comma decimals

    [AvaloniaFact]
    public void A_reading_typed_with_a_comma_in_a_comma_decimal_culture_is_evaluated_and_stored_with_a_point()
    {
        var (db, site, unit) = Setup();
        var previous = CultureInfo.CurrentCulture;
        using (db)
        {
            try
            {
                var assignment = Assignment(Test("m", "{x.average}", "2"), Test("s", "{y} * 2", "1", inputId: "y"));
                var editor = OpenNew(site, unit, assignment);
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");

                var input = Entry(editor, "m").Inputs.Single();
                input.Readings[0].Value = "1,5";
                input.Readings[1].Value = "2,5";
                Entry(editor, "s").Inputs.Single().Value = "1,25";

                Assert.False(input.IsInvalid);
                Assert.Equal(TestStatus.Pass, Entry(editor, "m").Status);
                Assert.Equal(2, Entry(editor, "m").Evaluation.Value);
                Assert.Equal(2.5, Entry(editor, "s").Evaluation.Value);

                var stored = Saved(editor, "m").Inputs;
                Assert.Equal("1.5", stored["x#1"]);
                Assert.Equal("2.5", stored["x#2"]);
                Assert.Equal("1.25", Saved(editor, "s").Inputs["y"]);
                Assert.All(editor.BuildSession(TestSession.Draft).Results.SelectMany(r => r.Inputs.Values), v => Assert.DoesNotContain(",", v!));
                Assert.Equal(1.5, ReadingKeys.ParseNumber(stored["x#1"]));

                // The stored point text reads back the same when the dialog is opened again.
                var session = editor.BuildSession(TestSession.Draft);
                TestManager.SaveSession(session);
                var reopened = Open(site, unit, assignment, TestManager.GetSession(session.Id!.Value)!);
                Assert.Equal(2, Entry(reopened, "m").Evaluation.Value);
                Assert.False(Entry(reopened, "m").Inputs.Single().IsInvalid);
            }
            finally
            {
                CultureInfo.CurrentCulture = previous;
            }
        }
    }

    [AvaloniaFact]
    public void A_reading_with_a_point_is_still_read_in_a_comma_decimal_culture()
    {
        var (db, site, unit) = Setup();
        var previous = CultureInfo.CurrentCulture;
        using (db)
        {
            try
            {
                var editor = OpenNew(site, unit, Assignment(Test("s", "{y}", "1", inputId: "y")));
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");

                Entry(editor, "s").Inputs.Single().Value = "1.5";

                Assert.Equal(1.5, Entry(editor, "s").Evaluation.Value);
                Assert.Equal("1.5", Saved(editor, "s").Inputs["y"]);
            }
            finally
            {
                CultureInfo.CurrentCulture = previous;
            }
        }
    }

    [AvaloniaFact]
    public void In_en_US_a_comma_reading_is_not_a_number_and_never_becomes_15()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var editor = OpenNew(site, unit, Assignment(Test("s", "{y}", "1", inputId: "y")));
            var input = Entry(editor, "s").Inputs.Single();

            input.Value = "1,5";

            Assert.True(input.IsInvalid);
            Assert.True(input.Readings[0].IsInvalid);
            Assert.NotEqual(TestStatus.Pass, Entry(editor, "s").Status);
            Assert.NotEqual(15, Entry(editor, "s").Evaluation.Value);
            Assert.NotEqual(1.5, Entry(editor, "s").Evaluation.Value);

            // The text is kept as typed so it can be corrected, and no later invariant read turns it into a number.
            var stored = Saved(editor, "s").Inputs["y"];
            Assert.Equal("1,5", stored);
            Assert.Null(ReadingKeys.ParseNumber(stored));
            Assert.Null(Saved(editor, "s").ResultValue);

            input.Value = "1.5";
            Assert.False(input.IsInvalid);
            Assert.Equal(1.5, Entry(editor, "s").Evaluation.Value);
        }
    }
}
