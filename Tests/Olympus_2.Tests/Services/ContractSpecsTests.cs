using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using TestResult = Olympus_2.Models.Testing.TestResult;

namespace Olympus_2.Tests.Services;

/// <summary>B5.27: contract specifications, their comparison with the acceptance test and the vendor punch list.</summary>
public class ContractSpecsTests
{
    public ContractSpecsTests() => TestEnvironment.UseInvariantNumbers();

    private static ContractSpec Spec(string quantity, double? promised, string? tolerance, bool field = true, string? testId = null, string? unit = "mm") =>
        new(0, 0, quantity, testId, promised, tolerance, unit, "120 kV", field, "4.2", 0);

    private static TestResult Result(string name, double? value, string id = "") => new() { TestId = id.Length > 0 ? id : name.Replace(' ', '-'), TestName = name, ResultValue = value, ResultUnit = "mm" };

    [Theory]
    [InlineData("±5%", ToleranceKind.Within, 5.0, true)]
    [InlineData("+/- 0.5", ToleranceKind.Within, 0.5, false)]
    [InlineData("≤ 2.0", ToleranceKind.AtMost, 2.0, false)]
    [InlineData("<=2", ToleranceKind.AtMost, 2.0, false)]
    [InlineData(">= 30", ToleranceKind.AtLeast, 30.0, false)]
    [InlineData("0.25", ToleranceKind.Within, 0.25, false)]
    public void A_tolerance_reads_the_way_the_contract_writes_it(string text, ToleranceKind kind, double amount, bool percent)
    {
        var t = ContractTolerance.Parse(text);
        Assert.Equal((kind, amount, percent), (t.Kind, t.Amount!.Value, t.Percent));
    }

    [Fact]
    public void A_blank_or_unreadable_tolerance_is_none_and_a_bare_limit_uses_the_promised_value()
    {
        Assert.Equal(ToleranceKind.None, ContractTolerance.Parse("").Kind);
        Assert.Equal(ToleranceKind.None, ContractTolerance.Parse("about right").Kind);
        var bare = ContractTolerance.Parse("≤");
        Assert.True(bare.Meets(1.9, 2.0));
        Assert.False(bare.Meets(2.1, 2.0));
        Assert.True(ContractTolerance.Parse("±10%").Meets(11, 10));      // 10 ± 1
        Assert.False(ContractTolerance.Parse("±10%").Meets(11.2, 10));
        Assert.True(ContractTolerance.Parse("±0.5").Meets(10.5, 10));    // the edge is inside
    }

    [Fact]
    public void Each_promise_is_met_missed_not_tested_or_needs_a_tolerance_and_a_field_miss_stays_off_the_punch_list()
    {
        var specs = new[]
        {
            Spec("Noise", 5, "±10%"),                                // 5.2: met
            Spec("Low contrast", 3, "≤ 3.5"),                         // 4.0: missed
            Spec("Resolution", 8, "≥ 8"),                             // no result: not tested
            Spec("Uniformity", 4, null),                              // no tolerance
            Spec("kV accuracy", 120, "±2", field: false),             // 130: missed but not field comparable
            Spec("Dose by id", 10, "±1", testId: "ctdi-1")            // found by test id, 12: missed
        };
        var results = new[]
        {
            Result("Noise", 5.2), Result("Low contrast", 4.0), Result("Uniformity", 4.1), Result("kV accuracy", 130), Result("Another name", 12, "ctdi-1")
        };
        var lines = ContractSpecs.Compare(specs, results);
        Assert.Equal([ContractVerdict.Met, ContractVerdict.Missed, ContractVerdict.NotTested, ContractVerdict.NeedsTolerance, ContractVerdict.NotComparable, ContractVerdict.Missed],
            lines.Select(l => l.Verdict));
        Assert.Equal(["Low contrast", "Dose by id"], ContractSpecs.PunchList(lines).Select(l => l.Spec.Quantity));
        Assert.Equal("+2 mm (+20 %)", lines[5].DeviationText);
    }

    [Fact]
    public void A_left_out_result_does_not_count_as_measured()
    {
        var left = Result("Noise", 5);
        left.LeftOutByRules = true;
        Assert.Equal(ContractVerdict.NotTested, ContractSpecs.Compare([Spec("Noise", 5, "±1")], [left])[0].Verdict);
    }

    [Fact]
    public void The_csv_holds_invariant_numbers_and_the_result()
    {
        var lines = ContractSpecs.Compare([Spec("Low contrast", 3, "≤ 3.5")], [Result("Low contrast", 4.0)]);
        var csv = CsvWriter.Build(ContractSpecs.CsvHeaders, ContractSpecs.CsvRows(lines));
        Assert.Contains("Low contrast,3,≤ 3.5,mm,4,mm,1,120 kV,4.2,Missed", csv);
    }

    [Fact]
    public void The_acceptance_session_is_the_newest_signed_one_else_the_newest_draft()
    {
        TestSession S(DateTime d, string status, string type = "Acceptance test") => new() { TestDate = d, Status = status, TestType = type };
        var sessions = new[] { S(new DateTime(2026, 1, 1), TestSession.Complete), S(new DateTime(2026, 3, 1), TestSession.Draft), S(new DateTime(2026, 5, 1), TestSession.Complete, "Annual survey") };
        Assert.Equal(new DateTime(2026, 1, 1), ContractSpecs.AcceptanceSession(sessions)!.TestDate);
        Assert.Equal(new DateTime(2026, 3, 1), ContractSpecs.AcceptanceSession(sessions.Skip(1))!.TestDate);
        Assert.Null(ContractSpecs.AcceptanceSession(sessions.Skip(2)));
    }

    [Fact]
    public void Promises_are_stored_per_unit_replaced_as_a_set_and_leave_with_the_unit()
    {
        using var db = TestDatabase.Create();
        TestUsers.SignInAsAdmin(db);
        var (_, unit) = db.AddSiteAndUnit(serial: "CT-1");
        var id = unit.id!.Value;
        ContractSpecs.Replace(id, [Spec("Noise", 5, "±10%"), Spec("  ", 1, null), Spec("Low contrast", 3, "≤ 3.5", field: false)]);
        var stored = ContractSpecs.ForUnit(id);
        Assert.Equal(["Noise", "Low contrast"], stored.Select(s => s.Quantity));
        Assert.False(stored[1].FieldComparable);
        Assert.Equal(5, stored[0].Promised);

        ContractSpecs.Replace(id, [Spec("Noise", 6, "±5%")]);
        Assert.Equal(6, Assert.Single(ContractSpecs.ForUnit(id)).Promised);
        Assert.Contains(Olympus_2.Models.Audit.AuditTrail.For("Unit", id.ToString()), e => e.Field == "Contract specifications");
    }

    [Fact]
    public void The_punch_list_pdf_is_made_without_an_error()
    {
        var lines = ContractSpecs.Compare([Spec("Low contrast", 3, "≤ 3.5"), Spec("Noise", 5, "±1")], [Result("Low contrast", 4.0)]);
        var pdf = ContractPunchListSheet.GeneratePdf("CT Scanner 1", "North Clinic", new DateTime(2026, 5, 1), lines, new ReportLetterhead("Practice", [], null));
        Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
    }
}
