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

    private static TestResult Result(string name, double? value, string id = "", string unit = "mm") =>
        new() { TestId = id.Length > 0 ? id : name.Replace(' ', '-'), TestName = name, ResultValue = value, ResultUnit = unit };

    private static ContractVerdict Verdict(ContractSpec spec, TestResult result) => ContractSpecs.Compare([spec], [result])[0].Verdict;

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

    [Theory]
    [InlineData("≤ 2.0 mm", ToleranceKind.AtMost, 2.0, false, "mm")]
    [InlineData("±0.5 mm", ToleranceKind.Within, 0.5, false, "mm")]
    [InlineData("max 2", ToleranceKind.AtMost, 2.0, false, null)]
    [InlineData("Min. 30 kV", ToleranceKind.AtLeast, 30.0, false, "kV")]
    [InlineData("< 3", ToleranceKind.LessThan, 3.0, false, null)]
    [InlineData("> 1 %", ToleranceKind.GreaterThan, 1.0, true, null)]
    [InlineData("±0,5", ToleranceKind.Within, 0.5, false, null)]
    public void A_tolerance_may_end_in_a_unit_or_start_with_max_or_min(string text, ToleranceKind kind, double amount, bool percent, string? unit)
    {
        var t = ContractTolerance.Parse(text);
        Assert.Equal((kind, amount, percent, unit), (t.Kind, t.Amount!.Value, t.Percent, t.Unit));
    }

    [Fact]
    public void An_asymmetric_tolerance_has_its_own_minus_side()
    {
        var t = ContractTolerance.Parse("+5/−10 %");
        Assert.Equal((ToleranceKind.Within, 5.0, 10.0, true), (t.Kind, t.Amount!.Value, t.MinusAmount!.Value, t.Percent));
        Assert.True(t.Meets(91, 100));    // 100 − 10 %
        Assert.False(t.Meets(89, 100));
        Assert.True(t.Meets(105, 100));
        Assert.False(t.Meets(106, 100));
    }

    [Fact]
    public void Strict_limits_exclude_the_limit_itself()
    {
        Assert.False(ContractTolerance.Parse("< 3").Meets(3, null));
        Assert.True(ContractTolerance.Parse("< 3").Meets(2.99, null));
        Assert.False(ContractTolerance.Parse("> 30").Meets(30, null));
        Assert.True(ContractTolerance.Parse("≤ 3").Meets(3, null));
    }

    [Fact]
    public void A_one_sided_percent_with_a_promised_value_is_the_deviation_and_a_promised_zero_needs_a_tolerance()
    {
        // "≤ 5 %" of a promised 100: the deviation |m − p| / |p| · 100 is at most 5, so 94 misses although it is below 100.
        var atMost = ContractTolerance.Parse("≤ 5%");
        Assert.True(atMost.Meets(104, 100));
        Assert.True(atMost.Meets(96, 100));
        Assert.False(atMost.Meets(94, 100));
        Assert.False(atMost.Meets(106, 100));
        // "≥ 10 %": m ≥ p · (1 − 10/100) = 90.
        var atLeast = ContractTolerance.Parse("≥ 10%");
        Assert.True(atLeast.Meets(90, 100));
        Assert.False(atLeast.Meets(89.9, 100));
        Assert.True(atLeast.Meets(150, 100));
        Assert.Equal(ContractVerdict.NeedsTolerance, Verdict(Spec("Offset", 0, "±5%"), Result("Offset", 0.1)));
        Assert.Equal(ContractVerdict.NeedsTolerance, Verdict(Spec("Offset", 0, "≤ 5%"), Result("Offset", 0.1)));
        Assert.Equal(ContractVerdict.NeedsTolerance, Verdict(Spec("Offset", null, "≥ 5%"), Result("Offset", 0.1)));
    }

    [Fact]
    public void A_result_in_another_unit_is_converted_when_known_and_otherwise_the_units_differ()
    {
        Assert.Equal(ContractVerdict.Met, Verdict(Spec("Dose", 2, "±0.1", unit: "mGy"), Result("Dose", 2000, unit: "µGy")));
        Assert.Equal(ContractVerdict.Missed, Verdict(Spec("Dose", 2, "±0.1", unit: "mGy"), Result("Dose", 2500, unit: "µGy")));
        Assert.Equal(ContractVerdict.Met, Verdict(Spec("Slice", 5, "≤ 5 mm", unit: "mm"), Result("Slice", 0.45, unit: "cm")));
        Assert.Equal(ContractVerdict.Met, Verdict(Spec("Voltage", 120, "±2", unit: "kV"), Result("Voltage", 121, unit: "kVp")));
        Assert.Equal(ContractVerdict.UnitsDiffer, Verdict(Spec("Dose", 2, "±0.1", unit: "mGy"), Result("Dose", 2, unit: "mm")));
        Assert.Equal("Units differ", ContractSpecs.Compare([Spec("Dose", 2, "±0.1", unit: "mGy")], [Result("Dose", 2, unit: "lux")])[0].VerdictText);
        Assert.Equal(ContractVerdict.Missed, Verdict(Spec("Slice", 5, "±0.5 mm", unit: "cm"), Result("Slice", 5.3, unit: "cm")));   // 0.5 mm = 0.05 cm: 5.3 misses
        Assert.Equal(ContractVerdict.Met, Verdict(Spec("Slice", 5, "±0.5 mm", unit: "cm"), Result("Slice", 5.04, unit: "cm")));
    }

    [Fact]
    public void A_pass_or_fail_without_a_value_is_used_and_the_latest_of_several_results_wins()
    {
        var pass = Result("Checklist", null);
        pass.Status = TestStatus.Pass;
        var fail = Result("Checklist", null);
        fail.Status = TestStatus.Fail;
        Assert.Equal(ContractVerdict.Met, Verdict(Spec("Checklist", null, null), pass));
        Assert.Equal(ContractVerdict.Missed, Verdict(Spec("Checklist", null, null), fail));
        Assert.Equal(ContractVerdict.NotComparable, Verdict(Spec("Checklist", null, null, field: false), fail));
        Assert.Equal(ContractVerdict.NotTested, Verdict(Spec("Checklist", null, null), Result("Checklist", null)));

        var first = Result("Noise", 9, id: "n1");
        first.SortOrder = 1;
        var again = Result("Noise", 5.1, id: "n1");
        again.SortOrder = 2;
        var line = Assert.Single(ContractSpecs.Compare([Spec("Whatever", 5, "±0.5", testId: "n1")], [again, first]));
        Assert.Equal((ContractVerdict.Met, 5.1), (line.Verdict, line.Measured!.Value));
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
    public void The_acceptance_session_is_a_signed_one_before_a_complete_one_before_a_draft()
    {
        TestSession S(DateTime d, string status, string type = "Acceptance test", DateTime? signed = null) => new() { TestDate = d, Status = status, TestType = type, SignedDate = signed };
        var signedOld = S(new DateTime(2026, 1, 1), TestSession.Complete, signed: new DateTime(2026, 1, 2));
        var completeNewer = S(new DateTime(2026, 2, 1), TestSession.Complete);
        var draftNewest = S(new DateTime(2026, 3, 1), TestSession.Draft);
        var other = S(new DateTime(2026, 5, 1), TestSession.Complete, "Annual survey", new DateTime(2026, 5, 2));
        Assert.Same(signedOld, ContractSpecs.AcceptanceSession([signedOld, completeNewer, draftNewest, other]));
        Assert.Same(completeNewer, ContractSpecs.AcceptanceSession([completeNewer, draftNewest, other]));
        Assert.Same(draftNewest, ContractSpecs.AcceptanceSession([draftNewest, other]));
        Assert.Null(ContractSpecs.AcceptanceSession([other]));
    }

    [Fact]
    public void An_unsigned_acceptance_test_puts_the_draft_banner_in_the_csv_rows()
    {
        var lines = ContractSpecs.Compare([Spec("Low contrast", 3, "≤ 3.5")], [Result("Low contrast", 4.0)]);
        Assert.EndsWith("Missed,DRAFT – acceptance test not signed", CsvWriter.Build(ContractSpecs.CsvHeaders, ContractSpecs.CsvRows(lines, signed: false)).Split('\n')[1].TrimEnd());
        Assert.EndsWith("Missed,Signed", CsvWriter.Build(ContractSpecs.CsvHeaders, ContractSpecs.CsvRows(lines)).Split('\n')[1].TrimEnd());
    }

    [Fact]
    public void Saving_again_updates_rows_in_place_inserts_only_new_ones_and_audits_each_change()
    {
        using var db = TestDatabase.Create();
        TestUsers.SignInAsAdmin(db);
        var (_, unit) = db.AddSiteAndUnit(serial: "CT-2");
        var id = unit.id!.Value;
        ContractSpecs.Replace(id, [Spec("Noise", 5, "±10%"), Spec("Resolution", 8, "≥ 8"), Spec("Dose", 10, "±1")]);
        var before = ContractSpecs.ForUnit(id);
        var edit = before.Select(s => s.Quantity == "Noise" ? s with { Promised = 6, Tolerance = "±5%" } : s)
            .Where(s => s.Quantity != "Dose").Append(Spec("Uniformity", 4, "±1")).ToList();
        ContractSpecs.Replace(id, edit);
        var after = ContractSpecs.ForUnit(id);
        Assert.Equal(["Noise", "Resolution", "Uniformity"], after.Select(s => s.Quantity));
        Assert.Equal(before[0].Id, after[0].Id);      // updated in place, not deleted and inserted
        Assert.Equal(before[1].Id, after[1].Id);
        Assert.Equal(6, after[0].Promised);
        var log = Olympus_2.Models.Audit.AuditTrail.For("Unit", id.ToString()).Where(e => e.Field?.StartsWith("Contract specification: ") == true).ToList();
        Assert.Contains(log, e => e.Field == "Contract specification: Noise" && e.OldValue == "5 mm ±10% @ 120 kV" && e.NewValue == "6 mm ±5% @ 120 kV");
        Assert.Contains(log, e => e.Field == "Contract specification: Dose" && e.NewValue is null or "");
        Assert.Contains(log, e => e.Field == "Contract specification: Uniformity");
        Assert.Single(log, e => e.Field == "Contract specification: Resolution");   // only its creation: the edit left it alone
    }

    [Fact]
    public void A_database_without_the_table_has_no_promises()
    {
        using var db = TestDatabase.Create();
        using (var c = Olympus_2.Data.Db.Open()) Olympus_2.Data.Db.Execute(c, "DROP TABLE IF EXISTS ContractSpecs");
        Assert.Empty(ContractSpecs.ForUnit(1));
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
        Assert.Contains(Olympus_2.Models.Audit.AuditTrail.For("Unit", id.ToString()), e => e.Field == "Contract specification: Noise");
    }

    [Fact]
    public void The_punch_list_pdf_is_made_without_an_error()
    {
        var lines = ContractSpecs.Compare([Spec("Low contrast", 3, "≤ 3.5"), Spec("Noise", 5, "±1")], [Result("Low contrast", 4.0)]);
        var pdf = ContractPunchListSheet.GeneratePdf("CT Scanner 1", "North Clinic", new DateTime(2026, 5, 1), lines, new ReportLetterhead("Practice", [], null));
        Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
        Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString(ContractPunchListSheet.GeneratePdf("CT Scanner 1", "North Clinic", null, lines, new ReportLetterhead("Practice", [], null), signed: false), 0, 4));
    }
}
