using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.PastResults;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;

namespace Olympus_2.Tests.PastResults;

/// <summary>The preview of Import Past Results: each row is ready, needs a choice, is refused with its reason, or is left out (Q37).</summary>
public class PastResultPlannerTests
{
    private static readonly DateTime Today = new(2026, 12, 15);
    internal static readonly PastUnit Room = new(1, "Siemens Ysio · SN-1", "SN-1", "XR3", "X-Ray Room");
    internal static readonly PastUnit Other = new(2, "GE Optima · SN-2", "SN-2", null, "CT");

    internal static readonly SuiteTest Kvp = new() { Id = "kvp_acc", Name = "kVp accuracy", ResultUnit = "%", Decimals = 1, PreviousIds = new List<string> { "kvp_old" } };
    internal static readonly SuiteTest Hvl = new() { Id = "hvl", Name = "HVL at 80 kVp", ResultUnit = "mm Al", Decimals = 2 };
    internal static readonly SuiteTest Visual = new() { Id = "visual", Name = "Visual inspection", Kind = SuiteTest.Checklist };

    internal static PastResultPlanner Planner(PastUnit? unit = null, params PastStoredResult[] stored) =>
        new(new[] { Room, Other }, id => id == Room.Id ? new PastSuite(new[] { Kvp, Hvl, Visual }) : new PastSuite(Array.Empty<SuiteTest>(), "No test suite is released for CT. Ask an administrator."),
            id => id == Room.Id ? stored : Array.Empty<PastStoredResult>(), unit, Today);

    internal static PastResultLine Line(int row, string? test, string? value, string? status = "Pass", string? date = "2021-04-03") =>
        new(row) { Unit = "SN-1", Date = date, Test = test, Value = value, Status = status };

    private static PastResultRow Only(PastResultLine line, PastResultChoices? choices = null, params PastStoredResult[] stored) =>
        Assert.Single(Planner(null, stored).Plan(new[] { line }, choices ?? new PastResultChoices()).Rows);

    [Fact]
    public void A_complete_row_is_ready_with_the_values_as_given()
    {
        var row = Only(Line(2, "kVp Accuracy", "1.50 %") with { LimitMin = "-5", LimitMax = "5", Physicist = "R. Moss", Note = "Cold tube" });
        Assert.Equal(PastRowState.Ready, row.State);
        var v = row.Value!;
        Assert.Equal((1.5, 2, "%", TestStatus.Pass), (v.Value!.Value, v.Decimals, v.ResultUnit!, v.Status));
        Assert.Equal((-5, 5), (v.LimitMin!.Value, v.LimitMax!.Value));
        Assert.Equal(("R. Moss", "Cold tube", "2021-04-03"), (v.Physicist!, v.Note!, v.DayText));
    }

    [Fact]
    public void Missing_parts_stay_missing_and_the_row_says_so()
    {
        var plan = Planner().Plan(new[] { Line(2, "HVL at 80 kVp", "3.1", status: null) }, new PastResultChoices());
        var v = Assert.Single(plan.Rows).Value!;
        Assert.Equal(TestStatus.Recorded, v.Status);
        Assert.Null(v.LimitMin);
        Assert.Null(v.Physicist);
        Assert.Contains("no pass or fail", v.Note);
        Assert.Contains("taken as mm Al", v.Note);
        var session = Assert.Single(plan.Sessions);
        Assert.Null(session.Physicist);
        Assert.Null(session.Overall);   // never worked out from the results
        Assert.Equal(PastResultImports.DefaultTestType, session.TestType);
    }

    [Theory]
    [InlineData("kVp accuracy", null, null, "No value and no pass or fail")]
    [InlineData("kVp accuracy", "2.1 kVp", "Pass", "Convert it")]
    [InlineData("kVp accuracy", "1,234", "Pass", "two different numbers")]
    [InlineData("Visual inspection", "4", "Pass", "checklist")]
    [InlineData("kVp accuracy", "2.1", "Not performed", "has a value")]
    [InlineData("kVp accuracy", "Pass", "Fail", "The value says Pass")]
    [InlineData(null, "2.1", "Pass", "no test")]
    public void A_row_that_cannot_be_right_is_refused_with_its_reason(string? test, string? value, string? status, string reason)
    {
        var row = Only(Line(2, test, value, status));
        Assert.Equal(PastRowState.Refused, row.State);
        Assert.Contains(reason, row.Reason);
    }

    [Fact]
    public void Limits_the_wrong_way_round_and_units_without_a_suite_are_refused()
    {
        Assert.Contains("above the upper", Only(Line(2, "kVp accuracy", "1") with { LimitMin = "5", LimitMax = "-5" }).Reason);
        Assert.Contains("No test suite is released for CT", Only(Line(2, "kVp accuracy", "1") with { Unit = "SN-2" }).Reason);
    }

    [Fact]
    public void An_unknown_test_needs_a_choice_and_the_answer_is_kept_in_the_note()
    {
        var plan = Planner().Plan(new[] { Line(2, "Tube potential", "1.5"), Line(3, "Tube potential", "1.7", date: "2022-04-03") }, new PastResultChoices());
        Assert.All(plan.Rows, r => Assert.Equal(PastRowState.NeedsChoice, r.State));
        Assert.NotNull(plan.Problem);
        var question = Assert.Single(plan.Questions);
        Assert.Equal((PastQuestionKind.Test, "Tube potential", 2), (question.Kind, question.Text, question.Rows));
        Assert.Equal(new[] { PastOption.LeaveOutLabel, "kVp accuracy (%)", "HVL at 80 kVp (mm Al)", "Visual inspection" }, question.Options.Select(o => o.Label));

        var choices = new PastResultChoices { Answers = { [(question.Kind, question.Key)] = Kvp.Id } };
        plan = Planner().Plan(new[] { Line(2, "Tube potential", "1.5"), Line(3, "Tube potential", "1.7", date: "2022-04-03") }, choices);
        Assert.Equal(2, plan.Ready);
        Assert.Contains("\"Tube potential\"", plan.Rows[0].Value!.Note);
        Assert.Single(plan.Questions);   // still listed, so the answer can be changed

        choices.Answers[(question.Kind, question.Key)] = null;
        plan = Planner().Plan(new[] { Line(2, "Tube potential", "1.5") }, choices);
        Assert.Equal(PastRowState.LeftOut, plan.Rows[0].State);
        Assert.Contains("no row is ready", plan.Problem);
    }

    [Fact]
    public void An_unknown_unit_or_result_word_needs_a_choice()
    {
        var choices = new PastResultChoices();
        var lines = new[] { Line(2, "kVp accuracy", "1.5", "Marginal") with { Unit = "Room 3" } };
        var question = Assert.Single(Planner().Plan(lines, choices).Questions);
        Assert.Equal(PastQuestionKind.Unit, question.Kind);
        choices.Answers[(question.Kind, question.Key)] = "1";
        question = Planner().Plan(lines, choices).Questions.Single(q => q.Kind == PastQuestionKind.Status);
        choices.Answers[(question.Kind, question.Key)] = TestStatus.Recorded;
        var row = Assert.Single(Planner().Plan(lines, choices).Rows);
        Assert.Equal(TestStatus.Recorded, row.Value!.Status);
        Assert.Contains("\"Marginal\"", row.Value.Note);
    }

    [Fact]
    public void An_import_opened_from_a_unit_refuses_another_units_rows()
    {
        var plan = Planner(Room).Plan(new[]
        {
            Line(2, "kVp accuracy", "1.5") with { Unit = null }, Line(3, "HVL at 80 kVp", "3.1 mm Al"), Line(4, "HVL at 80 kVp", "3.1") with { Unit = "SN-2" },
            Line(5, "HVL at 80 kVp", "3.1") with { Unit = "SN-9" }
        }, new PastResultChoices());
        Assert.Equal(new[] { PastRowState.Ready, PastRowState.Ready, PastRowState.Refused, PastRowState.Refused }, plan.Rows.Select(r => r.State));
        Assert.Contains("another unit", plan.Rows[2].Reason);
    }

    [Fact]
    public void Duplicates_are_refused_against_the_store_and_in_the_file()
    {
        var day = new DateTime(2021, 4, 3);
        Assert.Contains("Already imported", Only(Line(2, "kVp accuracy", "1.5"), null, new PastStoredResult(day, "KVP_OLD", true)).Reason);
        Assert.Contains("already has a test of this day", Only(Line(2, "kVp accuracy", "1.5"), null, new PastStoredResult(day, "kvp_acc", false)).Reason);

        var same = Planner().Plan(new[] { Line(2, "kVp accuracy", "1.5"), Line(3, "kVp accuracy", "1.50") }, new PastResultChoices());
        Assert.Equal((1, 1), (same.Ready, same.Refused));
        Assert.Contains("same result as row 2", same.Rows[1].Reason);
        var differ = Planner().Plan(new[] { Line(2, "kVp accuracy", "1.5"), Line(3, "kVp accuracy", "1.7") }, new PastResultChoices());
        Assert.Equal((0, 2), (differ.Ready, differ.Refused));
        Assert.Contains("Rows 2, 3", differ.Rows[0].Reason);
    }

    [Fact]
    public void One_unit_and_day_is_one_imported_test_with_every_given_name()
    {
        var plan = Planner().Plan(new[]
        {
            Line(2, "kVp accuracy", "1.5") with { Physicist = "R. Moss", Overall = "Pass", TestType = "Annual survey" },
            Line(3, "HVL at 80 kVp", "3.1") with { Physicist = "L. Ortiz", Overall = "Pass" }, Line(4, "kVp accuracy", "1.9", date: "2020-04-01") with { Overall = "See letter" }
        }, new PastResultChoices());
        Assert.Equal(new[] { new DateTime(2020, 4, 1), new DateTime(2021, 4, 3) }, plan.Sessions.Select(s => s.Day));
        Assert.Equal(("R. Moss; L. Ortiz", "Pass", "Annual survey"), (plan.Sessions[1].Physicist!, plan.Sessions[1].Overall!, plan.Sessions[1].TestType));
        Assert.Null(plan.Sessions[0].Overall);
        Assert.Equal("See letter", plan.Sessions[0].OverallNote);
        Assert.Equal("3 results ready in 2 tests", plan.Summary);
    }

    [Fact]
    public void A_date_order_is_asked_for_when_no_date_proves_it()
    {
        var lines = new[] { Line(2, "kVp accuracy", "1.5", date: "03/04/2021") };
        var plan = Planner().Plan(lines, new PastResultChoices());
        Assert.True(plan.AsksDateOrder);
        Assert.Equal(PastRowState.NeedsChoice, plan.Rows[0].State);
        plan = Planner().Plan(lines, new PastResultChoices { DateOrder = PastDateOrder.DayFirst });
        Assert.Equal((new DateTime(2021, 4, 3), "03/04/2021"), (plan.Sessions[0].Day, plan.Sessions[0].DayText));
    }

    [Fact]
    public void A_table_with_one_test_per_column_gives_one_line_per_filled_cell()
    {
        var table = CsvReader.Read("Serial,Date,kVp accuracy (%),HVL at 80 kVp,Comments,Room temp\r\nSN-1,2021-04-03,1.5,3.10,ok,21\r\nSN-1,2022-04-03,,3.20,,\r\nSN-1,2023-04-03,,,,");
        var mapping = PastResultLines.Guess(table.Headers, h => PastTestNames.Find(h, new[] { Kvp, Hvl, Visual }, out _) is not null, unitGiven: false);
        Assert.Equal(new[]
        {
            PastResultField.Unit, PastResultField.Date, PastResultField.ResultsOfHeader, PastResultField.ResultsOfHeader, PastResultField.Note, PastResultField.Ignore
        }, mapping);
        Assert.Null(PastResultLines.MappingProblem(mapping, unitGiven: false));
        var plan = Planner().Plan(PastResultLines.From(table, mapping, 100), new PastResultChoices());
        Assert.Equal((3, 1), (plan.Ready, plan.Refused));   // the row without results is named, not dropped
        Assert.Equal("%", plan.Rows[0].Value!.ResultUnit);
        Assert.DoesNotContain("no unit", plan.Rows[0].Value!.Note);
    }

    [Fact]
    public void A_mapping_says_what_is_missing()
    {
        Assert.Contains("serial number", PastResultLines.MappingProblem(new[] { PastResultField.Date }, unitGiven: false));
        Assert.Contains("test date", PastResultLines.MappingProblem(new[] { PastResultField.Test }, unitGiven: true));
        Assert.Contains("value", PastResultLines.MappingProblem(new[] { PastResultField.Date, PastResultField.Test }, unitGiven: true));
        Assert.Contains("not both", PastResultLines.MappingProblem(new[] { PastResultField.Date, PastResultField.Test, PastResultField.Value, PastResultField.ResultsOfHeader }, unitGiven: true));
        Assert.Null(PastResultLines.MappingProblem(new[] { PastResultField.Date, PastResultField.Test, PastResultField.Status }, unitGiven: true));
    }
}
