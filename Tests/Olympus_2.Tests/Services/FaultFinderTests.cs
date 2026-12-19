using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Faults;
using TestResult = Olympus_2.Models.Testing.TestResult;

namespace Olympus_2.Tests.Services;

/// <summary>Fault-finder across a visit (B4.09): the shipped rules, the ranking, the next measurement and the practice's own file.</summary>
public class FaultFinderTests
{
    private static TestResult Pass(string id, string name, double value, double? min = null, double? max = null) =>
        new() { TestId = id, TestName = name, Status = TestStatus.Pass, ResultValue = value, LimitMin = min, LimitMax = max };

    private static TestResult Fail(string id, string name, double value, double? min = null, double? max = null) =>
        new() { TestId = id, TestName = name, Status = TestStatus.Fail, ResultValue = value, LimitMin = min, LimitMax = max };

    private static FaultFinding Find(string group, params TestResult[] results) => FaultFinder.Find(results, group, FaultRuleLibrary.BuiltIn);

    [Fact]
    public void The_shipped_rules_are_coherent_and_cover_the_four_modality_groups()
    {
        var set = FaultRuleLibrary.BuiltIn;
        Assert.True(set.Rules.Count >= 30);
        Assert.Equal(set.Rules.Count, set.Rules.Select(r => r.Id).Distinct().Count());
        foreach (var rule in set.Rules)
        {
            Assert.NotEmpty(rule.Requires!);
            Assert.NotEmpty(rule.Groups!);
            Assert.False(string.IsNullOrWhiteSpace(rule.Fault), rule.Id);
            Assert.True(rule.Weight > 0, rule.Id);
            var conditions = rule.Requires!.Concat(rule.Supports ?? []).Concat(rule.Against ?? []);
            foreach (var c in conditions)
            {
                Assert.True(set.Kinds.ContainsKey(c.Test), rule.Id + ": kind " + c.Test);
                Assert.Contains(c.State, new[] { "ok", "pass", "marginal", "fail", "low", "high", "off" });
            }
            Assert.All(rule.Predicts!.Keys, k => Assert.True(set.Checks.ContainsKey(k), rule.Id + ": check " + k));
        }
        foreach (var group in new[] { "X-Ray", "Fluoroscopy", "Mammography", "CT" })
            Assert.Contains(set.Rules, r => r.Groups!.Contains(group));
    }

    [Fact]
    public void Output_low_with_kVp_and_HVL_in_limits_points_to_tube_output_or_calibration_first()
    {
        var found = Find("X-Ray",
            Fail("kvpVsOutput", "kVp vs. mR/mAs", 3.1, 4.0, 6.0),
            Pass("kvpAccuracy", "kVp Accuracy", 0.5, -5, 5),
            Pass("hvl", "Half-Value Layer (HVL)", 3.2, 2.5, 4.0));
        Assert.True(found.AnyFailure);
        Assert.Equal("output-low-all-kv", found.Candidates[0].Rule.Id);
        Assert.Contains("filament", found.Candidates[0].Rule.Fault);
        Assert.Contains(found.Candidates, c => c.Rule.Id == "output-low-meter");
        Assert.True(found.Candidates[0].Score > found.Candidates.Single(c => c.Rule.Id == "output-low-meter").Score);
        Assert.NotNull(found.Next);
    }

    [Fact]
    public void A_minimum_only_HVL_pass_is_not_an_unchanged_beam_so_the_kV_meter_is_not_blamed()
    {
        var found = Find("X-Ray",
            Fail("kvpAccuracy", "kVp Accuracy", 7.4, -5, 5),
            Pass("hvl", "Half-Value Layer (HVL)", 3.2, 2.5));
        Assert.DoesNotContain(found.Candidates, c => c.Rule.Id == "kvp-off-hvl-ok");
        var hvl = FaultFinder.ReadKinds([Pass("hvl", "HVL", 3.2, 2.5)], FaultRuleLibrary.BuiltIn)["hvl"];
        Assert.Equal(FaultReading.PassOneSided, hvl.Reading);
        // A one-sided pass on a kind that does not need both sides stays ok.
        Assert.Equal(FaultReading.Ok, FaultFinder.ReadKinds([Pass("kvpAccuracy", "kVp Accuracy", 1, -5)], FaultRuleLibrary.BuiltIn)["kvp"].Reading);
        // The HVL rules that need an HVL above a limit are gone: an HVL has only a minimum.
        Assert.DoesNotContain(FaultRuleLibrary.BuiltIn.Rules, r => r.Id is "kvp-high-hvl-high" or "hvl-high-kvp-ok");
    }

    [Fact]
    public void kVp_off_with_a_normal_HVL_points_to_the_meter_not_the_generator()
    {
        var found = Find("X-Ray",
            Fail("kvpAccuracy", "kVp Accuracy", 7.4, -5, 5),
            Pass("hvl", "Half-Value Layer (HVL)", 3.2, 2.5, 4.0));
        Assert.Equal("kvp-off-hvl-ok", found.Candidates[0].Rule.Id);
    }

    [Fact]
    public void The_direction_of_a_failure_comes_from_the_side_of_the_limit()
    {
        var rules = FaultRuleLibrary.BuiltIn;
        var low = FaultFinder.ReadKinds([Fail("hvl", "HVL", 1.9, 2.5, 4.0)], rules)["hvl"];
        var high = FaultFinder.ReadKinds([Fail("hvl", "HVL", 4.4, 2.5, 4.0)], rules)["hvl"];
        var none = FaultFinder.ReadKinds([Fail("hvl", "HVL", 3.0)], rules)["hvl"];
        Assert.Equal(FaultReading.Low, low.Reading);
        Assert.Equal(FaultReading.High, high.Reading);
        Assert.Equal(FaultReading.Fail, none.Reading);
    }

    [Fact]
    public void A_pass_within_ten_percent_of_a_limit_is_marginal_and_a_clean_pass_is_ok()
    {
        var rules = FaultRuleLibrary.BuiltIn;
        Assert.Equal(FaultReading.Marginal, FaultFinder.ReadKinds([Pass("hvl", "HVL", 3.9, 2.5, 4.0)], rules)["hvl"].Reading);
        Assert.Equal(FaultReading.Ok, FaultFinder.ReadKinds([Pass("hvl", "HVL", 3.2, 2.5, 4.0)], rules)["hvl"].Reading);
    }

    [Fact]
    public void A_kind_is_found_by_id_or_by_words_in_the_name_and_unfinished_tests_are_ignored()
    {
        var rules = FaultRuleLibrary.BuiltIn;
        var byName = FaultFinder.ReadKinds([Fail("custom1", "Beam Quality Assessment: Half-Value Layer", 4.4, 2.5, 4.0)], rules);
        Assert.Equal(FaultReading.High, byName["hvl"].Reading);
        var pending = new TestResult { TestId = "hvl", TestName = "HVL", Status = TestStatus.Incomplete };
        Assert.Empty(FaultFinder.ReadKinds([pending, new TestResult { TestId = "hvl", Status = TestStatus.NotPerformed }], rules));
    }

    [Fact]
    public void A_session_without_a_failure_gives_nothing_and_the_modality_group_limits_the_rules()
    {
        Assert.False(Find("X-Ray", Pass("hvl", "HVL", 3.2, 2.5, 4.0)).AnyFailure);
        Assert.Empty(Find("X-Ray", Pass("hvl", "HVL", 3.2, 2.5, 4.0)).Candidates);
        // A CT rule never fires for an X-ray unit even when the kinds match.
        var ct = Find("X-Ray", Fail("ctNumbers", "CT Number Accuracy", 9, -5, 5));
        Assert.Empty(ct.Candidates);
        var onCt = Find("CT", Fail("ctNumbers", "CT Number Accuracy", 9, -5, 5), Pass("uniformity", "CT Number Uniformity", 2, -5, 5));
        Assert.Equal("ct-number-offset", onCt.Candidates[0].Rule.Id);
    }

    [Fact]
    public void An_against_condition_lowers_the_rank_and_a_missing_test_is_listed_as_not_measured()
    {
        var withoutLinearity = Find("X-Ray", Fail("timerAccuracy", "Timer Accuracy", 12, -5, 5));
        var timerOnly = withoutLinearity.Candidates.Single(c => c.Rule.Id == "timer-fail-only");
        Assert.Contains("linearity", timerOnly.NotMeasured);
        var withLinearityFail = Find("X-Ray", Fail("timerAccuracy", "Timer Accuracy", 12, -5, 5), Fail("linearity", "Exposure Linearity", 0.2, 0, 0.1));
        Assert.Equal("timer-fail-linearity-fail", withLinearityFail.Candidates[0].Rule.Id);
        var lowered = withLinearityFail.Candidates.Single(c => c.Rule.Id == "timer-fail-only");
        Assert.True(lowered.Score < timerOnly.Score);
        Assert.Single(lowered.Contradicting);
    }

    [Fact]
    public void The_next_measurement_is_the_check_that_splits_the_top_candidates_most_evenly()
    {
        FaultRule Rule(string id, double weight, params (string Check, string Outcome)[] predicts) => new()
        {
            Id = id, Fault = id, Weight = weight, Requires = [new FaultCondition("a", "fail")],
            Predicts = predicts.ToDictionary(p => p.Check, p => p.Outcome)
        };
        var rules = new FaultRuleSet(
            new Dictionary<string, FaultKind> { ["a"] = new(["a"], null) },
            new Dictionary<string, string> { ["same"] = "No help", ["split"] = "Splits them", ["half"] = "Half" },
            [
                Rule("one", 1.0, ("same", "x"), ("split", "p"), ("half", "q")),
                Rule("two", 1.0, ("same", "x"), ("split", "r"), ("half", "q"))
            ]);
        var found = FaultFinder.Find([Fail("a", "A", 9, 0, 1)], "X-Ray", rules with { Rules = rules.Rules.Select(r => r with { Groups = ["X-Ray"] }).ToList() });
        Assert.Equal(2, found.Candidates.Count);
        Assert.Equal("split", found.Next!.Key);
        Assert.Equal(2, found.Next.Outcomes.Count);
        Assert.Equal("Splits them", found.Next.Text);
    }

    [Fact]
    public void A_single_candidate_gets_its_first_check_to_confirm_it()
    {
        var found = Find("CT", Fail("tableTravel", "Table Travel Accuracy", 4, -1, 1));
        Assert.Single(found.Candidates);
        Assert.Equal("tableEncoder", found.Next!.Key);
    }

    [Fact]
    public void The_note_text_names_the_fault_the_evidence_and_the_next_measurement_without_claiming_AI()
    {
        var found = Find("X-Ray", Fail("kvpAccuracy", "kVp Accuracy", -7.4, -5, 5), Fail("hvl", "HVL", 1.9, 2.5, 4.0));
        var text = FaultFinder.NoteText(found.Candidates[0], found.Next);
        Assert.StartsWith("Fault-finder (", text);
        Assert.Contains("kVp Accuracy", text);
        Assert.Contains("Next measurement:", text);
        Assert.DoesNotContain("AI", text);
    }

    [Fact]
    public void A_practice_file_replaces_adds_and_disables_rules_and_a_broken_file_is_ignored()
    {
        var dir = Directory.CreateTempSubdirectory("faultrules").FullName;
        var path = Path.Combine(dir, "fault-rules.json");
        var before = FaultRuleLibrary.PracticePath;
        FaultRuleLibrary.PracticePath = () => path;
        try
        {
            Assert.Equal(FaultRuleLibrary.BuiltIn.Rules.Count, FaultRuleLibrary.Current().Rules.Count);

            File.WriteAllText(path, """
                { "rules": [
                  { "id": "kvp-off-hvl-ok", "disabled": true },
                  { "id": "our-rule", "groups": ["X-Ray"], "title": "Ours", "fault": "Our fault", "requires": [ { "test": "ese", "state": "fail" } ], "weight": 2 },
                  { "id": "timer-fail-only", "groups": ["X-Ray"], "title": "T", "fault": "Changed", "requires": [ { "test": "timer", "state": "fail" } ] }
                ] }
                """);
            var merged = FaultRuleLibrary.Current();
            Assert.DoesNotContain(merged.Rules, r => r.Id == "kvp-off-hvl-ok");
            Assert.Equal("Changed", merged.Rules.Single(r => r.Id == "timer-fail-only").Fault);
            Assert.True(merged.Rules.Single(r => r.Id == "our-rule").FromPractice);
            Assert.Null(FaultRuleLibrary.PracticeProblem);

            File.WriteAllText(path, "{ not json");
            Assert.Equal(FaultRuleLibrary.BuiltIn.Rules.Count, FaultRuleLibrary.Current().Rules.Count);
            Assert.NotNull(FaultRuleLibrary.PracticeProblem);
        }
        finally
        {
            FaultRuleLibrary.PracticePath = before;
            Directory.Delete(dir, true);
        }
    }

    [Theory]
    [InlineData("""{ "rules": [ { "id": "a", "fault": "F", "requires": [ { "test": "kvp" } ] } ] }""")]                    // no state
    [InlineData("""{ "rules": [ { "id": "a", "fault": "F", "requires": [ { "state": "fail" } ] } ] }""")]                  // no test
    [InlineData("""{ "rules": [ { "id": "a", "fault": "F", "requires": [ null ] } ] }""")]                                // null condition
    [InlineData("""{ "kinds": { "kvp": null }, "rules": [] }""")]                                                        // null kind
    public void A_practice_file_with_an_incomplete_rule_or_kind_is_refused_and_the_finder_still_runs(string json)
    {
        Assert.Throws<InvalidDataException>(() => FaultRuleLibrary.Parse(json, practice: true));
        var dir = Directory.CreateTempSubdirectory("faultrules").FullName;
        var path = Path.Combine(dir, "fault-rules.json");
        var before = FaultRuleLibrary.PracticePath;
        FaultRuleLibrary.PracticePath = () => path;
        try
        {
            File.WriteAllText(path, json);
            var vm = new Olympus_2.ViewModels.FaultFinderViewModel(() => [Fail("timerAccuracy", "Timer Accuracy", 12, -5, 5)], Olympus_2.Data.Modalities.XRayRoom, _ => { }, (_, _) => { });
            vm.Refresh();
            Assert.NotNull(vm.Problem);
            Assert.NotEmpty(vm.Candidates);
        }
        finally
        {
            FaultRuleLibrary.PracticePath = before;
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void Ensuring_the_practice_file_never_overwrites_it_and_leaves_the_shipped_copy_beside_it()
    {
        var dir = Directory.CreateTempSubdirectory("faultrules").FullName;
        var path = Path.Combine(dir, "sub", "fault-rules.json");
        var before = FaultRuleLibrary.PracticePath;
        FaultRuleLibrary.PracticePath = () => path;
        try
        {
            Assert.Equal(path, FaultRuleLibrary.EnsurePracticeFile());
            Assert.Empty(FaultRuleLibrary.Parse(File.ReadAllText(path)).Rules);
            Assert.Equal(FaultRuleLibrary.BuiltIn.Rules.Count, FaultRuleLibrary.Parse(File.ReadAllText(Path.Combine(dir, "sub", FaultRuleLibrary.ShippedCopyName))).Rules.Count);
            File.WriteAllText(path, "{ \"rules\": [ { \"id\": \"x\" } ] }");
            FaultRuleLibrary.EnsurePracticeFile();
            Assert.Contains("\"x\"", File.ReadAllText(path));
        }
        finally
        {
            FaultRuleLibrary.PracticePath = before;
            Directory.Delete(dir, true);
        }
    }
}
