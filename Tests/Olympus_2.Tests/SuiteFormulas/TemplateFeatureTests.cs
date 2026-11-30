using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using TestResult = Olympus_2.Models.Testing.TestResult;
namespace Olympus_2.Tests.SuiteFormulas;

/// <summary>Strict limits, text calculated columns and tables without a reading column (the practice templates' needs).</summary>
public class TemplateFeatureTests
{
    private static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, string?>> NoReadings =
        new Dictionary<string, IReadOnlyDictionary<string, string?>>();

    private static SuiteTestResult Evaluate(string formula, SuiteLimits limits) =>
        SuiteTestEvaluator.EvaluateSuite(new[] { new SuiteTest { Id = "a", Name = "A", Formula = formula, Decimals = 2, Limits = limits } },
            FormulaTestHelpers.NoConstants, NoReadings).Single();

    // ------------------------------------------------------------------ strict limits

    [Theory]
    [InlineData("250", false, "Pass")]
    [InlineData("250", true, "Fail")]
    [InlineData("249.99", true, "Pass")]
    public void A_strict_maximum_fails_a_result_equal_to_it(string result, bool strict, string status)
    {
        var r = Evaluate(result, new SuiteLimits { Max = "250", MaxExclusive = strict });
        Assert.Equal(status, r.Evaluation.Status);
        Assert.Equal(strict, r.LimitMaxExclusive);
    }

    [Theory]
    [InlineData("1.5", "Fail")]
    [InlineData("1.51", "Pass")]
    public void A_strict_minimum_fails_a_result_equal_to_it(string result, string status) =>
        Assert.Equal(status, Evaluate(result, new SuiteLimits { Min = "1.5", MinExclusive = true }).Evaluation.Status);

    [Fact]
    public void Strict_limits_print_strict_signs()
    {
        Assert.Equal("< 250.00", TestFormat.Limits(null, 250, 2, null, false, false, true));
        Assert.Equal("> 10 %", TestFormat.Limits(10, null, 0, "%", false, true, false));
        Assert.Equal("> -5.0 and ≤ 5.0 %", TestFormat.Limits(-5, 5, 1, "%", false, true, false));
        Assert.Equal("± 5.0 %", TestFormat.Limits(-5, 5, 1, "%"));
    }

    [Fact]
    public void Strict_limits_round_trip_through_the_suite_file_and_are_left_out_when_off()
    {
        var json = "{\"format\":\"olympus-test-suite\",\"schemaVersion\":1,\"suite\":{\"modality\":\"CT\",\"name\":\"S\"},\"definition\":{\"tests\":["
                   + "{\"id\":\"a\",\"name\":\"A\",\"inputs\":[{\"id\":\"x\",\"label\":\"X\"}],\"formula\":\"{x}\",\"limits\":{\"min\":\"1\",\"max\":\"250\",\"maxExclusive\":true}}]}}";
        var read = SuiteJson.Read(json);
        Assert.True(read.Ok, string.Join("; ", read.Errors.Select(e => e.Message)));
        var limits = read.Definition!.Tests[0].Limits!;
        Assert.True(limits.MaxExclusive);
        Assert.False(limits.MinExclusive);
        var canonical = SuiteJson.Canonical(read.Definition);
        Assert.Contains("\"maxExclusive\":true", canonical);
        Assert.DoesNotContain("minExclusive", canonical);
        Assert.True(SuiteDefinition.FromJson(read.Definition.ToJson()).Tests[0].Limits!.MaxExclusive);
    }

    [Fact]
    public void A_strict_flag_without_its_limit_is_an_error_in_the_file_and_a_warning_in_the_designer()
    {
        var json = "{\"format\":\"olympus-test-suite\",\"schemaVersion\":1,\"suite\":{\"modality\":\"CT\",\"name\":\"S\"},\"definition\":{\"tests\":["
                   + "{\"id\":\"a\",\"name\":\"A\",\"inputs\":[{\"id\":\"x\",\"label\":\"X\"}],\"formula\":\"{x}\",\"limits\":{\"max\":\"2\",\"minExclusive\":true}}]}}";
        Assert.Contains(SuiteJson.Read(json).Errors, e => e.Path.EndsWith("limits.minExclusive", StringComparison.Ordinal));

        var definition = new SuiteDefinition { Tests = { new SuiteTest { Id = "a", Name = "A", Formula = "1", Limits = new SuiteLimits { Max = "2", MinExclusive = true } } } };
        Assert.Contains(SuiteValidator.Validate(definition), p => p.Code == "W514");
    }

    [Fact]
    public void A_stored_result_keeps_its_strict_limits_in_its_input_data()
    {
        var result = new TestResult { LimitMax = 10, LimitMaxExclusive = true, Inputs = { ["x"] = "1" } };
        var json = result.InputsJson();
        Assert.Contains(TestResult.StrictLimitsKey, json);
        var inputs = TestResult.InputsFromJson(json);
        var back = new TestResult { LimitMax = 10 }.WithStrictLimits(inputs.Remove(TestResult.StrictLimitsKey, out var strict) ? strict : null);
        Assert.True(back.LimitMaxExclusive);
        Assert.False(back.LimitMinExclusive);
        Assert.Equal("< 10.00", back.LimitDisplay);
        Assert.DoesNotContain(TestResult.StrictLimitsKey, new TestResult { Inputs = { ["x"] = "1" } }.InputsJson());
    }

    [Fact]
    public void The_version_diff_shows_a_strict_limit_change()
    {
        var a = new SuiteTest { Id = "a", Name = "A", Formula = "1", Limits = new SuiteLimits { Max = "2" } };
        var b = new SuiteTest { Id = "a", Name = "A", Formula = "1", Limits = new SuiteLimits { Max = "2", MaxExclusive = true } };
        var diff = SuiteDiff.Compare(new SuiteDefinition { Tests = { a } }, new SuiteDefinition { Tests = { b } });
        Assert.Contains(diff.Changed.SelectMany(t => t.FieldChanges), c => c.Path.EndsWith("limits.maxExclusive", StringComparison.Ordinal));
    }

    // ------------------------------------------------------------------ text calculated columns

    private static SuitePage VerdictPage() => new()
    {
        Id = "p",
        Tables = { new() { Id = "t", Rows = new() { Mode = PageRows.Open, MaxRows = 5 }, Columns =
        {
            new() { Id = "err" },
            new() { Id = "verdict", Label = "Pass/Fail", Kind = PageColumn.Calculated, Formula = "cases(\"Pass\" \"if\" abs({err}) <= 5, \"Fail\" \"otherwise\")" }
        } } },
        Cells = { new() { Id = "overall", Kind = PageColumn.Calculated, Formula = "cases(\"Within limits\" \"if\" max({data.p.t.err}) <= 5, \"Out of limits\" \"otherwise\")" } }
    };

    [Fact]
    public void A_text_calculated_column_and_cell_give_their_text_for_display_without_readers()
    {
        var e = new PageEntries();
        e.TableCell("t", "err", 1, "2");
        e.TableCell("t", "err", 2, "7");
        var p = PageSlots.From(VerdictPage(), e);
        PageEvaluator.Evaluate(p, Array.Empty<SuiteTest>());
        Assert.Equal("Pass", p.Tables["t"].Cell("verdict", 1).Value!.Value.Text);
        Assert.Equal("Fail", p.Tables["t"].Cell("verdict", 2).Value!.Value.Text);
        Assert.Equal("Out of limits", p.Cells["overall"].Value!.Value.Text);
        Assert.Equal("Fail", Olympus_2.Services.Reporting.ReportPageData.CellText(p.Tables["t"].Cell("verdict", 2), PageColumn.Calculated, 2, null));
    }

    [Fact]
    public void The_validator_accepts_a_text_column_rejects_reading_it_and_keeps_test_results_numeric()
    {
        var page = VerdictPage();
        Assert.Empty(FormulaValidator.ValidatePages(new[] { page }, Array.Empty<SuiteConstant>()));
        var pages = PageContext.From(new[] { page });
        var formula = new ValidationContext(FormulaPart.Formula, "a", Array.Empty<string>(), Array.Empty<string>(), new Dictionary<string, bool>()) { Pages = pages };
        Assert.Contains(FormulaValidator.Validate("count({data.p.t.verdict})", formula).Errors, x => x.Code == "F223");
        Assert.Contains(FormulaValidator.Validate("{data.p.overall} = \"Within limits\"", formula).Errors, x => x.Code == "F223");
        Assert.False(FormulaValidator.Validate("cases(\"Pass\" \"if\" 1 < 2, \"Fail\" \"otherwise\")", formula).Ok);
        // A mix of text and number values is still an error in a page column.
        var column = new ValidationContext(FormulaPart.PageColumn, "a", Array.Empty<string>(), Array.Empty<string>(), new Dictionary<string, bool>())
            { Pages = pages, Table = pages["p"].Tables["t"] };
        Assert.False(FormulaValidator.Validate("cases(\"Pass\" \"if\" {err} < 2, 0 \"otherwise\")", column).Ok);
        Assert.True(FormulaValidator.Validate("cases(\"Pass\" \"if\" {err} < 2, \"Fail\" \"otherwise\")", column).Ok);
    }

    // ------------------------------------------------------------------ tables without a reading column

    private static SuitePage ChecklistPage() => new()
    {
        Id = "c",
        Tables = { new() { Id = "items", Rows = new() { Labels = new() { "Door interlock", "Warning light", "Signage" } }, Columns =
        {
            new() { Id = "answer", Kind = PageColumn.Choice, Items = new() { "Pass", "Fail", "N/A" } },
            new() { Id = "note", Kind = PageColumn.Text }
        } } }
    };

    [Fact]
    public void A_table_without_a_reading_column_uses_the_rows_that_have_a_choice_or_text_entry()
    {
        var e = new PageEntries();
        e.TableCell("items", "answer", 1, "Pass");
        e.TableCell("items", "note", 3, "Faded");
        var slots = PageSlots.From(ChecklistPage(), e).Tables["items"];
        Assert.Equal(new[] { 1, 3 }, slots.UsedRows);
        var scope = new FormulaScope();
        scope.Pages["c"] = PageSlots.From(ChecklistPage(), e);
        Assert.True(FormulaEvaluator.Evaluate("{data.c.items.answer.1} = \"Pass\"", scope).Value!.Value.Boolean);
        Assert.NotNull(FormulaEvaluator.Evaluate("{data.c.items.answer.2} = \"Pass\"", scope).Error);   // row 2 has no entry
    }

    [Fact]
    public void A_choice_only_table_is_valid_and_a_calculated_only_table_is_not()
    {
        SuiteDefinition Suite(SuitePage page) => new()
        {
            Pages = { page },
            Tests = { new SuiteTest { Id = "a", Name = "A", Formula = "cases(1 \"if\" {data.c.items.answer.1} = \"Fail\", 0 \"otherwise\")", Limits = new SuiteLimits { Max = "0" } } }
        };
        Assert.DoesNotContain(SuiteValidator.Validate(Suite(ChecklistPage())), p => p.Code == "S415");

        var calculatedOnly = ChecklistPage();
        calculatedOnly.Tables[0].Columns = new() { new() { Id = "k", Kind = PageColumn.Calculated, Formula = "1" } };
        Assert.Contains(SuiteValidator.Validate(Suite(calculatedOnly)), p => p.Code == "S415");
    }
}
