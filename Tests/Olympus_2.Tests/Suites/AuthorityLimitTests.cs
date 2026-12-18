using System.Text.Json.Nodes;
using Olympus_2.Models.Testing;
using TestResult = Olympus_2.Models.Testing.TestResult;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using static Olympus_2.Tests.SuiteFormulas.FormulaTestHelpers;

namespace Olympus_2.Tests.Suites;

/// <summary>Authority limits (regulatory limits per authority): the suite file, the resolver and the verdicts.</summary>
public class AuthorityLimitTests
{
    private static SuiteAuthorityLimit Texas(string? min = null, string? max = null, bool regulatory = true) => new()
    {
        Authority = "Texas", Jurisdiction = "US-TX", Citation = "25 TAC 289.227", Limits = new SuiteLimits { Min = min, Max = max }, Regulatory = regulatory
    };

    private static SuiteAuthorityLimit Acr(string? min = null, string? max = null) => new()
    {
        Authority = "ACR", Limits = new SuiteLimits { Min = min, Max = max }, Regulatory = false
    };

    private static SuiteDefinition Suite(params SuiteAuthorityLimit[] limits)
    {
        var test = T("kvp", "{x}", min: "75", max: "85");
        test.AuthorityLimits = limits.ToList();
        return new SuiteDefinition { Tests = { test } };
    }

    private static Dictionary<string, UnitAttributeValue> Unit(string? code) =>
        UnitAttributeReader.JurisdictionValues(code).ToDictionary(kv => kv.Key, kv => kv.Value);

    private static SuiteJsonReadResult RoundTrip(SuiteDefinition definition) =>
        SuiteJson.Read(SuiteJson.Export(new TestSuite { Modality = "CT", Name = "Rad" }, new SuiteVersion { Definition = definition.ToJson() }, "Admin"));

    // ------------------------------------------------------------------ suite file

    [Fact]
    public void Authority_limits_round_trip_through_the_suite_file()
    {
        var read = RoundTrip(Suite(Texas(max: "90"), Acr(min: "70")));
        Assert.True(read.Ok, string.Join("; ", read.Errors.Select(e => e.Message)));
        var limits = read.Definition!.Tests[0].AuthorityLimits!;
        Assert.Equal(2, limits.Count);
        Assert.Equal(("Texas", "US-TX", "25 TAC 289.227", "90", true), (limits[0].Authority, limits[0].Jurisdiction, limits[0].Citation, limits[0].Limits.Max, limits[0].Regulatory));
        Assert.Equal(("ACR", (string?)null, "70", false), (limits[1].Authority, limits[1].Jurisdiction, limits[1].Limits.Min, limits[1].Regulatory));
    }

    [Fact]
    public void A_suite_without_authority_limits_writes_no_key()
    {
        var test = T("kvp", "{x}", min: "75");
        var exported = SuiteJson.Export(new TestSuite { Modality = "CT", Name = "Rad" }, new SuiteVersion { Definition = new SuiteDefinition { Tests = { test } }.ToJson() }, "Admin");
        Assert.DoesNotContain("authorityLimits", exported);
    }

    [Theory]
    [InlineData("{\"authority\":\"Texas\",\"jurisdiction\":\"US-ZZ\",\"max\":\"1\"}", ".jurisdiction")]
    [InlineData("{\"authority\":\"Texas\"}", "authorityLimits[0]")]
    [InlineData("{\"authority\":\"Texas\",\"max\":\"1\",\"pass\":\"true\"}", ".pass")]
    [InlineData("{\"authority\":\"Texas\",\"max\":\"1\",\"minExclusive\":true}", ".minExclusive")]
    [InlineData("{\"authority\":\"Texas\",\"max\":\"1\",\"limit\":\"1\"}", ".limit")]
    public void A_bad_authority_limit_is_an_error_at_its_path(string limit, string pathEnd)
    {
        var node = JsonNode.Parse(SuiteJson.Export(new TestSuite { Modality = "CT", Name = "Rad" },
            new SuiteVersion { Definition = new SuiteDefinition { Tests = { T("kvp", "{x}", min: "75") } }.ToJson() }, "Admin"))!;
        node["definition"]!["tests"]![0]!["authorityLimits"] = new JsonArray(JsonNode.Parse(limit));
        var read = SuiteJson.Read(node.ToJsonString());
        Assert.Contains(read.Errors, e => e.Path.EndsWith(pathEnd, StringComparison.Ordinal));
    }

    [Fact]
    public void A_test_with_only_authority_limits_is_not_warned_as_limitless()
    {
        var test = T("kvp", "{x}");
        test.AuthorityLimits = new List<SuiteAuthorityLimit> { Texas(max: "90") };
        var problems = SuiteValidator.Validate(new SuiteDefinition { Tests = { test } });
        Assert.DoesNotContain(problems, p => p.Code == "W508");
    }

    [Fact]
    public void An_authority_limit_with_no_value_is_S429_and_gives_no_verdict()
    {
        var test = T("kvp", "{x}", min: "75");
        test.AuthorityLimits = new List<SuiteAuthorityLimit> { new() { Authority = "Texas", Jurisdiction = "US-TX" } };
        Assert.Contains(SuiteValidator.Validate(new SuiteDefinition { Tests = { test } }), p => p.Code == "S429");
        Assert.Empty(SuiteTestEvaluator.Evaluate(test, V("x=80"), NoConstants).Verdicts);
    }

    [Fact]
    public void A_test_held_only_to_another_states_limits_records_its_result()
    {
        var test = T("kvp", "{x}");
        test.AuthorityLimits = new List<SuiteAuthorityLimit> { Texas(max: "90") };
        var resolved = SuiteResolver.Resolve(new SuiteDefinition { Tests = { test } }, null, null, Unit("US-NV"));
        Assert.True(resolved.Tests[0].Test.IsInformational);
        Assert.Equal(TestStatus.Recorded, SuiteTestEvaluator.Evaluate(resolved.Tests[0].Test, V("x=95"), NoConstants).Evaluation.Status);
    }

    [Fact]
    public void A_state_limit_patched_in_by_a_layer_snapshots_the_jurisdiction()
    {
        var definition = new SuiteDefinition { Tests = { T("kvp", "{x}", min: "75") } };
        definition.Overrides.Add(new() { Make = "Acme", Ops = { new() { Op = OverrideOp.Patch, Id = "kvp", Set = new JsonObject
        {
            ["authorityLimits"] = new JsonArray(new JsonObject { ["authority"] = "Texas", ["jurisdiction"] = "US-TX", ["max"] = "90" })
        } } } });
        Assert.Contains(UnitAttributeReader.JurisdictionKey, UnitAttributeReader.UsedKeys(definition));
    }

    [Fact]
    public void A_state_limit_makes_the_suite_snapshot_the_jurisdiction()
    {
        Assert.Contains(UnitAttributeReader.JurisdictionKey, UnitAttributeReader.UsedKeys(Suite(Texas(max: "90"))));
        Assert.DoesNotContain(UnitAttributeReader.JurisdictionKey, UnitAttributeReader.UsedKeys(Suite(Acr(min: "70"))));
    }

    // ------------------------------------------------------------------ resolver

    [Fact]
    public void The_resolver_keeps_the_limits_of_the_units_jurisdiction_chain()
    {
        var florida = new SuiteAuthorityLimit { Authority = "Florida", Jurisdiction = "US-FL", Limits = new SuiteLimits { Max = "88" } };
        var federal = new SuiteAuthorityLimit { Authority = "United States", Jurisdiction = "US", Limits = new SuiteLimits { Max = "95" } };
        var definition = Suite(Texas(max: "90"), florida, federal, Acr(min: "70"));
        var resolved = SuiteResolver.Resolve(definition, null, null, Unit("US-TX"));
        Assert.Equal(new[] { "Texas", "United States", "ACR" }, resolved.Tests[0].Test.AuthorityLimits!.Select(a => a.Authority));
        Assert.Equal(4, definition.Tests[0].AuthorityLimits!.Count);   // the definition itself is untouched
        Assert.DoesNotContain(SuiteResolver.NoStateNotice, resolved.Notices);
    }

    [Fact]
    public void A_unit_without_a_state_keeps_its_countrys_limits_and_says_so()
    {
        var federal = new SuiteAuthorityLimit { Authority = "United States", Jurisdiction = "US", Limits = new SuiteLimits { Max = "95" } };
        var resolved = SuiteResolver.Resolve(Suite(Texas(max: "90"), federal), null, null, Unit("US"));
        Assert.Equal(new[] { "United States" }, resolved.Tests[0].Test.AuthorityLimits!.Select(a => a.Authority));
        Assert.Contains(SuiteResolver.NoStateNotice, resolved.Notices);
    }

    [Fact]
    public void A_unit_with_no_jurisdiction_keeps_only_limits_that_apply_everywhere()
    {
        var resolved = SuiteResolver.Resolve(Suite(Texas(max: "90"), Acr(min: "70")), null, null, Unit(null));
        Assert.Equal(new[] { "ACR" }, resolved.Tests[0].Test.AuthorityLimits!.Select(a => a.Authority));
    }

    // ------------------------------------------------------------------ verdicts

    private static SuiteTestResult Run(double reading, params SuiteAuthorityLimit[] limits)
    {
        var test = T("kvp", "{x}", min: "75", max: "85");
        test.AuthorityLimits = limits.ToList();
        return SuiteTestEvaluator.Evaluate(test, V("x=" + reading.ToString(System.Globalization.CultureInfo.InvariantCulture)), NoConstants);
    }

    [Fact]
    public void A_regulatory_limit_that_is_met_gives_Meets_and_the_practice_decides()
    {
        var result = Run(80, Texas(min: "70", max: "90"));
        Assert.Equal(TestStatus.Pass, result.Evaluation.Status);
        var verdict = Assert.Single(result.Verdicts);
        Assert.Equal(AuthorityVerdict.Meets, verdict.Verdict);
        Assert.Equal("Meets Texas, 25 TAC 289.227", verdict.Text);
    }

    [Fact]
    public void A_regulatory_limit_that_is_not_met_fails_the_result_and_tightens_the_stored_limits()
    {
        var result = Run(83, Texas(max: "82"));
        Assert.Equal(TestStatus.Fail, result.Evaluation.Status);
        Assert.Equal(AuthorityVerdict.DoesNotMeet, Assert.Single(result.Verdicts).Verdict);
        Assert.Equal(75, result.LimitMin);
        Assert.Equal(82, result.LimitMax);
    }

    [Fact]
    public void An_advisory_limit_that_is_not_met_does_not_fail_the_result()
    {
        var result = Run(80, Texas(max: "79", regulatory: false));
        Assert.Equal(TestStatus.Pass, result.Evaluation.Status);
        var verdict = Assert.Single(result.Verdicts);
        Assert.Equal(AuthorityVerdict.DoesNotMeet, verdict.Verdict);
        Assert.EndsWith("(advisory)", verdict.Text);
        Assert.Equal(85, result.LimitMax);   // advisory limits don't change the stored ones
    }

    [Fact]
    public void A_result_close_to_an_authority_limit_is_Marginal()
    {
        var result = Run(84.5, Texas(min: "70", max: "85"));
        Assert.Equal(AuthorityVerdict.Marginal, Assert.Single(result.Verdicts).Verdict);
    }

    [Fact]
    public void A_test_with_only_authority_limits_passes_or_fails_on_them()
    {
        var test = T("kvp", "{x}");
        test.AuthorityLimits = new List<SuiteAuthorityLimit> { Texas(max: "90") };
        Assert.Equal(TestStatus.Pass, SuiteTestEvaluator.Evaluate(test, V("x=80"), NoConstants).Evaluation.Status);
        var failed = SuiteTestEvaluator.Evaluate(test, V("x=95"), NoConstants);
        Assert.Equal(TestStatus.Fail, failed.Evaluation.Status);
        Assert.Equal(90, failed.LimitMax);
    }

    [Fact]
    public void A_test_without_authority_limits_has_no_verdicts()
    {
        Assert.Empty(Run(80).Verdicts);
    }

    // ------------------------------------------------------------------ suite editor

    [Fact]
    public void Picking_a_state_names_the_authority_until_the_author_renames_it()
    {
        var limit = new SuiteAuthorityLimit { Authority = "State" };
        var edits = 0;
        var row = new Olympus_2.ViewModels.AuthorityLimitRow(limit, () => edits++, _ => { });
        row.Jurisdiction = Olympus_2.ViewModels.LimitJurisdiction.All.Single(j => j.Code == "US-TX");
        Assert.Equal(("US-TX", "Texas"), (limit.Jurisdiction, limit.Authority));
        row.Authority = "Texas DSHS";
        row.Jurisdiction = Olympus_2.ViewModels.LimitJurisdiction.All.Single(j => j.Code == "US-NM");
        Assert.Equal("Texas DSHS", limit.Authority);
        row.Max = " 90 ";
        row.Advisory = true;
        Assert.Equal(("90", false), (limit.Limits.Max, limit.Regulatory));
        Assert.Equal(5, edits);
        Assert.Equal(Olympus_2.ViewModels.LimitJurisdiction.Everywhere, Olympus_2.ViewModels.LimitJurisdiction.All[0].Title);
    }

    // ------------------------------------------------------------------ stored with the result

    [Fact]
    public void Verdicts_are_kept_in_the_results_input_data_and_read_back()
    {
        var verdicts = Run(83, Texas(max: "82"), Acr(min: "70")).Verdicts.ToList();
        var stored = new TestResult { ResultValue = 83, Inputs = { ["x"] = "83" }, Verdicts = verdicts }.InputsJson();
        var inputs = TestResult.InputsFromJson(stored);
        var back = new TestResult();
        back.TakeReservedKeys(inputs);
        Assert.Equal(verdicts, back.Verdicts);
        Assert.Equal(new[] { "x" }, inputs.Keys);
        Assert.True(back.HasUnmetVerdict);
        Assert.Equal("Authority verdicts", AmendmentDiff.ReadingLabel(TestResult.VerdictsKey));
    }

    [Fact]
    public void A_result_without_verdicts_stores_none()
    {
        Assert.DoesNotContain(TestResult.VerdictsKey, new TestResult { Inputs = { ["x"] = "1" } }.InputsJson());
        Assert.Empty(AuthorityVerdict.FromStored("not json"));
    }

    [Fact]
    public void The_report_lists_each_verdict_on_its_own_line()
    {
        var result = new TestResult { ResultValue = 83, Verdicts = Run(83, Texas(max: "82"), Acr(min: "70")).Verdicts.ToList() };
        Assert.Equal("Does not meet Texas, 25 TAC 289.227\nMeets ACR (advisory)", Olympus_2.Services.Reporting.Blocks.SummaryTableBlock.VerdictsText(result));
        Assert.Equal("—", Olympus_2.Services.Reporting.Blocks.SummaryTableBlock.VerdictsText(new TestResult { ResultValue = 1 }));
    }
}
