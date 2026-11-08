using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Models.Testing.Suites;
using static Olympus_2.Tests.SuiteFormulas.FormulaTestHelpers;

namespace Olympus_2.Tests.SuiteFormulas;

/// <summary>Cross-test results: order, cycles and propagation (spec §4.8, carried-forward item N5).</summary>
public class CrossTestTests
{
    private static SuiteDependencyGraph Graph(params SuiteTest[] tests) => SuiteDependencyGraph.Build(tests);

    private static Dictionary<string, string[]> Readings(params (string Test, string[] Pairs)[] entries) =>
        entries.ToDictionary(e => e.Test, e => e.Pairs);

    // ------------------------------------------------------------------ order

    [Fact]
    public void Order_puts_every_test_after_the_tests_it_reads()
    {
        var graph = Graph(T("b", "{test.a.result}"), T("a", "{x}"));
        Assert.Equal(new[] { "a", "b" }, graph.Order);
        Assert.Empty(graph.Cycles);
        Assert.Empty(graph.Unordered);
    }

    [Fact]
    public void Order_breaks_ties_by_suite_position()
    {
        var graph = Graph(T("e", "{test.c.result}"), T("c", "{x}"), T("d", "{x}"));
        Assert.Equal(new[] { "c", "e", "d" }, graph.Order);
        Assert.Equal(new[] { "p", "q", "r" }, Graph(T("p", "{x}"), T("q", "{x}"), T("r", "{x}")).Order);
    }

    [Fact]
    public void A_diamond_is_ordered_top_down()
    {
        var graph = Graph(T("d", "{test.b.result} + {test.c.result}"), T("c", "{test.a.result}"), T("b", "{test.a.result}"), T("a", "{x}"));
        Assert.Equal(new[] { "a", "c", "b", "d" }, graph.Order);
    }

    [Fact]
    public void Edges_come_from_formulas_and_from_all_three_kinds_of_limit()
    {
        var graph = Graph(T("a", "{x}"), T("b", "{x}"), T("c", "{x}"), T("d", "{x}"),
            T("z", "{test.a.result}", min: "{test.b.result}", max: "{test.c.result}"),
            T("y", "{x}", pass: "{result} < {test.d.result}"));
        Assert.Equal(new[] { "a", "b", "c" }, graph.DependsOn("z"));
        Assert.Equal(new[] { "d" }, graph.DependsOn("y"));
        Assert.Empty(graph.DependsOn("a"));
        Assert.Empty(graph.DependsOn("unknown"));
    }

    [Fact]
    public void A_formula_that_does_not_parse_adds_no_edges()
    {
        var graph = Graph(T("a", "{x}"), T("b", "{test.a.result} +"));
        Assert.Empty(graph.DependsOn("b"));
        Assert.Equal(new[] { "a", "b" }, graph.Order);
    }

    [Fact]
    public void Dependants_and_affected_tests_follow_evaluation_order()
    {
        var graph = Graph(T("a", "{x}"), T("c", "{test.b.result}"), T("b", "{test.a.result}"), T("d", "{x}"));
        Assert.Equal(new[] { "b" }, graph.DirectDependants("a"));
        Assert.Equal(new[] { "a", "b", "c" }, graph.AffectedBy("a"));
        Assert.Equal(new[] { "b", "c" }, graph.AffectedBy("b"));
        Assert.Equal(new[] { "d" }, graph.AffectedBy("d"));
        Assert.Empty(graph.AffectedBy("nope"));
    }

    [Fact]
    public void A_suite_is_evaluated_in_dependency_order_and_returned_in_suite_order()
    {
        var results = SuiteTestEvaluator.EvaluateSuite(
            new[] { T("b", "{test.a.result} + {y}", "y"), T("a", "{x}") }, NoConstants,
            new Dictionary<string, IReadOnlyDictionary<string, string?>> { ["a"] = V("x=2"), ["b"] = V("y=3") });
        Assert.Equal(new[] { "b", "a" }, results.Select(r => r.TestId));
        Assert.Equal(5, results[0].Evaluation.Value);
        Assert.Equal(2, results[1].Evaluation.Value);
    }

    // ------------------------------------------------------------------ cycles

    [Fact]
    public void A_direct_cycle_is_reported_and_nothing_loops()
    {
        var tests = new[] { T("a", "{test.b.result}"), T("b", "{test.a.result}") };
        var graph = SuiteDependencyGraph.Build(tests);
        var cycle = Assert.Single(graph.Cycles);
        Assert.Equal(new[] { "a", "b", "a" }, cycle);
        Assert.Equal(new[] { "a", "b" }, graph.CyclicTests.OrderBy(i => i));
        Assert.Empty(graph.Order);

        var results = SuiteTestEvaluator.EvaluateSuite(tests, NoConstants, new Dictionary<string, IReadOnlyDictionary<string, string?>>());
        Assert.All(results, r =>
        {
            Assert.Equal("Incomplete", r.Evaluation.Status);
            Assert.Equal("E306", r.Error!.Code);
            Assert.Contains("Circular reference: a → b → a", r.Evaluation.Detail);
        });
    }

    [Fact]
    public void An_indirect_cycle_lists_its_path_in_suite_order()
    {
        var graph = Graph(T("c", "{test.a.result}"), T("a", "{test.b.result}"), T("b", "{test.c.result}"));
        // Positions: c = 0, a = 1, b = 2; the edges are c → a → b → c.
        Assert.Equal(new[] { "c", "a", "b", "c" }, Assert.Single(graph.Cycles));
    }

    [Fact]
    public void A_cycle_through_limits_is_found()
    {
        var graph = Graph(T("a", "{x}", max: "{test.b.result}"), T("b", "{x}", pass: "{result} < {test.a.result}"));
        Assert.Equal(new[] { "a", "b", "a" }, Assert.Single(graph.Cycles));
    }

    [Fact]
    public void A_self_reference_is_a_cycle_of_one_test()
    {
        var graph = Graph(T("a", "{test.a.result} + 1"));
        Assert.Equal(new[] { "a", "a" }, Assert.Single(graph.Cycles));
        Assert.Contains("a", graph.CyclicTests);
        Assert.Empty(graph.Order);
    }

    [Fact]
    public void A_test_that_reads_a_cycle_cannot_be_ordered_but_is_not_on_the_cycle()
    {
        var tests = new[] { T("a", "{test.b.result}"), T("b", "{test.a.result}"), T("c", "{test.a.result}"), T("d", "{x}") };
        var graph = SuiteDependencyGraph.Build(tests);
        Assert.Equal(new[] { "d" }, graph.Order);
        Assert.Equal(new[] { "a", "b", "c" }, graph.Unordered);
        Assert.DoesNotContain("c", graph.CyclicTests);

        var results = SuiteTestEvaluator.EvaluateSuite(tests, NoConstants,
            new Dictionary<string, IReadOnlyDictionary<string, string?>> { ["d"] = V("x=1") });
        Assert.Equal("Pass", results[3].Evaluation.Status);
        Assert.Equal("Incomplete", results[2].Evaluation.Status);
        Assert.Equal("E306", results[2].Error!.Code);
    }

    [Fact]
    public void Two_cycles_sharing_a_test_report_a_cycle_through_every_test()
    {
        var graph = Graph(T("a", "{test.b.result} + {test.c.result}"), T("b", "{test.a.result}"), T("c", "{test.a.result}"));
        Assert.Equal(2, graph.Cycles.Count);
        Assert.Equal(new[] { "a", "b", "c" }, graph.CyclicTests.OrderBy(i => i));
        Assert.Contains(graph.Cycles, c => c.SequenceEqual(new[] { "a", "b", "a" }));
        Assert.Contains(graph.Cycles, c => c.SequenceEqual(new[] { "a", "c", "a" }));
    }

    [Fact]
    public void A_self_reference_is_F208_a_checklist_target_F207_and_a_missing_test_F206()
    {
        var problems = FormulaValidator.ValidateTests(new[]
        {
            T("a", "{test.a.result}"), T("b", "{test.c.result}"), Checklist("c", "i1"), T("d", "{test.zz.result}")
        }, NoConstants);
        Assert.Equal(new[] { "F208", "F207", "F206" }, problems.Select(p => p.Error.Code));
    }

    // ------------------------------------------------------------------ states of the referenced test

    private static SuiteTest[] AB(string? limitForB = null) => new[]
    {
        T("a", "{x}", max: "10", name: "Output A"),
        T("b", "{test.a.result} + {y}", "y", max: limitForB, name: "Output B")
    };

    [Fact]
    public void A_dependant_of_an_incomplete_test_is_incomplete_with_E306()
    {
        var results = RunSuite(AB(), Readings(("b", new[] { "y=1" })));
        Assert.Equal("Incomplete", results["a"].Evaluation.Status);
        Assert.Equal("Incomplete", results["b"].Evaluation.Status);
        Assert.Equal("E306", results["b"].Error!.Code);
        Assert.Equal("Needs the result of \"Output A\" first", results["b"].Evaluation.Detail);
    }

    [Fact]
    public void A_dependant_of_an_evaluation_error_is_incomplete_too()
    {
        var results = RunSuite(new[] { T("a", "1 / {x}"), T("b", "{test.a.result}", "y") },
            Readings(("a", new[] { "x=0" }), ("b", new[] { "y=1" })));
        Assert.Equal("E302", results["a"].Error!.Code);
        Assert.Equal("E306", results["b"].Error!.Code);
    }

    [Fact]
    public void A_failed_result_is_still_a_measurement_for_its_dependants()
    {
        var results = RunSuite(AB("20"), Readings(("a", new[] { "x=12" }), ("b", new[] { "y=1" })));
        Assert.Equal("Fail", results["a"].Evaluation.Status);
        Assert.Equal("Pass", results["b"].Evaluation.Status);
        Assert.Equal(13, results["b"].Evaluation.Value);
    }

    [Fact]
    public void A_test_marked_not_performed_makes_its_dependants_not_performed_with_E307()
    {
        var results = RunSuite(AB(), Readings(("a", new[] { "x=4" }), ("b", new[] { "y=1" })), "a");
        Assert.Equal(TestStatus.NotPerformed, results["a"].Evaluation.Status);
        Assert.True(results["a"].MarkedNotPerformed);

        var b = results["b"];
        Assert.Equal(TestStatus.NotPerformed, b.Evaluation.Status);
        Assert.Equal("E307", b.Error!.Code);
        Assert.Equal("Not performed: needs \"Output A\", which was not performed", b.Evaluation.Detail);
        Assert.False(b.MarkedNotPerformed);
        Assert.Equal("Output A", b.PropagatedFrom);
        Assert.Null(b.Evaluation.Value);
        Assert.Null(b.StoredValue);
    }

    private static SuiteTest[] Chain(int length)
    {
        var tests = new List<SuiteTest> { T("t0", "{x}", name: "Output 0") };
        for (var i = 1; i < length; i++) tests.Add(T("t" + i, $"{{test.t{i - 1}.result}}", "y", name: "Output " + i));
        return tests.ToArray();
    }

    private static Dictionary<string, string[]> ChainReadings(int length) =>
        Enumerable.Range(0, length).ToDictionary(i => "t" + i, i => new[] { i == 0 ? "x=4" : "y=1" });

    [Fact]
    public void Not_performed_passes_on_along_a_chain_and_names_the_marked_test()
    {
        var tests = new[] { T("a", "{x}", name: "Output A"), T("b", "{test.a.result}", "y", name: "Output B"), T("c", "{test.b.result}", "z", name: "Output C") };
        var results = RunSuite(tests, Readings(("a", new[] { "x=4" }), ("b", new[] { "y=1" }), ("c", new[] { "z=1" })), "a");
        foreach (var id in new[] { "b", "c" })
        {
            Assert.Equal("E307", results[id].Error!.Code);
            Assert.Equal(TestStatus.NotPerformed, results[id].Evaluation.Status);
            Assert.Equal("Not performed: needs \"Output A\", which was not performed", results[id].Evaluation.Detail);
            Assert.Equal("Output A", results[id].PropagatedFrom);
        }

        Assert.DoesNotContain(results.Values, r => r.TestId != "a" && r.MarkedNotPerformed);
    }

    [Fact]
    public void Not_performed_passes_on_through_a_chain_four_deep()
    {
        var results = RunSuite(Chain(5), ChainReadings(5), "t0");
        for (var i = 1; i < 5; i++)
        {
            Assert.Equal(TestStatus.NotPerformed, results["t" + i].Evaluation.Status);
            Assert.Equal("E307", results["t" + i].Error!.Code);
            Assert.Contains("\"Output 0\"", results["t" + i].Evaluation.Detail);
            Assert.False(results["t" + i].MarkedNotPerformed);
        }
    }

    [Fact]
    public void Not_performed_passes_on_down_a_diamond_with_two_paths_to_the_marked_test()
    {
        var tests = new[]
        {
            T("a", "{x}", name: "Output A"),
            T("b", "{test.a.result}", "y", name: "Output B"),
            T("c", "{test.a.result}", "y", name: "Output C"),
            T("d", "{test.b.result} + {test.c.result}", "y", name: "Output D")
        };
        var values = Readings(("a", new[] { "x=4" }), ("b", new[] { "y=1" }), ("c", new[] { "y=1" }), ("d", new[] { "y=1" }));
        var results = RunSuite(tests, values, "a");
        foreach (var id in new[] { "b", "c", "d" })
        {
            Assert.Equal(TestStatus.NotPerformed, results[id].Evaluation.Status);
            Assert.Equal("Output A", results[id].PropagatedFrom);
            Assert.False(results[id].MarkedNotPerformed);
        }
    }

    [Fact]
    public void A_dependant_that_reads_one_marked_and_one_normal_test_is_not_performed()
    {
        var tests = new[] { T("a", "{x}", name: "Output A"), T("n", "{x}", name: "Output N"), T("d", "{test.n.result} + {test.a.result}", "y", name: "Output D") };
        var results = RunSuite(tests, Readings(("a", new[] { "x=4" }), ("n", new[] { "x=2" }), ("d", new[] { "y=1" })), "a");
        Assert.Equal(TestStatus.NotPerformed, results["d"].Evaluation.Status);
        Assert.Equal("Output A", results["d"].PropagatedFrom);
    }

    [Fact]
    public void A_dependant_of_a_not_performed_test_with_no_readings_is_not_performed()
    {
        var results = RunSuite(AB(), Readings(("a", new[] { "x=4" })), "a");
        var b = results["b"];
        Assert.Equal(TestStatus.NotPerformed, b.Evaluation.Status);
        Assert.Equal("E307", b.Error!.Code);
        Assert.Equal("Not performed: needs \"Output A\", which was not performed", b.Evaluation.Detail);
        Assert.Equal("Output A", b.PropagatedFrom);
        Assert.False(b.MarkedNotPerformed);
    }

    [Fact]
    public void Not_performed_passes_on_through_a_dependant_with_no_readings()
    {
        var tests = new[] { T("a", "{x}", name: "Output A"), T("b", "{test.a.result}", "y", name: "Output B"), T("c", "{test.b.result}", "z", name: "Output C") };
        var results = RunSuite(tests, Readings(("a", new[] { "x=4" })), "a");
        foreach (var id in new[] { "b", "c" })
        {
            Assert.Equal(TestStatus.NotPerformed, results[id].Evaluation.Status);
            Assert.Equal("E307", results[id].Error!.Code);
            Assert.Equal("Output A", results[id].PropagatedFrom);
            Assert.Contains("\"Output A\"", results[id].Evaluation.Detail);
            Assert.False(results[id].MarkedNotPerformed);
        }
    }

    [Fact]
    public void A_dependant_with_no_readings_whose_sources_are_all_normal_is_still_incomplete()
    {
        var results = RunSuite(AB(), Readings(("a", new[] { "x=4" })));
        Assert.Equal(TestStatus.Incomplete, results["b"].Evaluation.Status);
        Assert.Equal("E301", results["b"].Error!.Code);
        Assert.Null(results["b"].PropagatedFrom);
    }

    [Fact]
    public void A_not_performed_test_read_only_by_a_limit_makes_the_dependant_not_performed()
    {
        var tests = new[] { T("a", "{x}", name: "Output A"), T("b", "{y}", "y", max: "{test.a.result}", name: "Output B") };
        var results = RunSuite(tests, Readings(("a", new[] { "x=4" })), "a");
        Assert.Equal(TestStatus.NotPerformed, results["b"].Evaluation.Status);
        Assert.Equal("Output A", results["b"].PropagatedFrom);
    }

    [Fact]
    public void The_marked_source_is_found_by_test_not_by_name_when_two_tests_share_a_name()
    {
        var tests = new[]
        {
            T("a1", "{x}", name: "Same"), T("a2", "{x}", name: "Same"),
            T("b1", "{test.a1.result}", "y", name: "Dep 1"), T("b2", "{test.a2.result}", "y", name: "Dep 2")
        };
        var values = Readings(("a1", new[] { "x=4" }), ("a2", new[] { "x=4" }), ("b1", new[] { "y=1" }), ("b2", new[] { "y=1" }));
        var first = RunSuite(tests, values, "a1");
        Assert.Equal(TestStatus.NotPerformed, first["b1"].Evaluation.Status);
        Assert.Equal("Same", first["b1"].PropagatedFrom);
        Assert.Equal(TestStatus.Pass, first["b2"].Evaluation.Status);
        Assert.Null(first["b2"].PropagatedFrom);

        var second = RunSuite(tests, values, "a2");
        Assert.Equal(TestStatus.Pass, second["b1"].Evaluation.Status);
        Assert.Equal(TestStatus.NotPerformed, second["b2"].Evaluation.Status);
        Assert.Equal("Same", second["b2"].PropagatedFrom);
    }

    [Fact]
    public void A_session_with_a_marked_test_and_its_dependants_is_not_held_up_by_them()
    {
        var tests = new[] { T("a", "{x}", name: "Output A"), T("b", "{test.a.result}", "y", name: "Output B"), T("p", "{x}", max: "10", name: "Output P") };
        var values = Readings(("a", new[] { "x=4" }), ("b", new[] { "y=1" }), ("p", new[] { "x=2" }));
        var results = RunSuite(tests, values, "a");
        Assert.Equal(TestStatus.Pass, TestStatus.Overall(results.Values.Select(r => r.Evaluation.Status)));

        // The physicist marking the dependant too changes nothing but who marked it.
        var marked = RunSuite(tests, values, "a", "b");
        Assert.True(marked["b"].MarkedNotPerformed);
        Assert.Null(marked["b"].PropagatedFrom);
        Assert.Equal(TestStatus.Pass, TestStatus.Overall(marked.Values.Select(r => r.Evaluation.Status)));

        // A dependant with no readings at all is Not performed too, so the session can still be finished.
        var empty = RunSuite(tests, Readings(("a", new[] { "x=4" }), ("p", new[] { "x=2" })), "a");
        Assert.Equal(TestStatus.NotPerformed, empty["b"].Evaluation.Status);
        Assert.Equal(TestStatus.Pass, TestStatus.Overall(empty.Values.Select(r => r.Evaluation.Status)));

        // With nothing else that passed, a session of not performed tests is Incomplete.
        var only = RunSuite(AB(), Readings(("a", new[] { "x=4" }), ("b", new[] { "y=1" })), "a");
        Assert.Equal(TestStatus.Incomplete, TestStatus.Overall(only.Values.Select(r => r.Evaluation.Status)));
    }

    [Fact]
    public void Incomplete_still_passes_on_as_E306()
    {
        var tests = new[] { T("a", "{x}"), T("b", "{test.a.result}", "y"), T("c", "{test.b.result}", "z") };
        var results = RunSuite(tests, Readings(("b", new[] { "y=1" }), ("c", new[] { "z=1" })));
        Assert.Equal("E306", results["b"].Error!.Code);
        Assert.Equal(TestStatus.Incomplete, results["b"].Evaluation.Status);
        Assert.Equal("E306", results["c"].Error!.Code);
    }

    [Fact]
    public void The_dependant_clears_when_the_test_gets_a_result_again()
    {
        var tests = AB();
        var values = Readings(("a", new[] { "x=4" }), ("b", new[] { "y=1" }));
        Assert.Equal("E307", RunSuite(tests, values, "a")["b"].Error!.Code);
        var cleared = RunSuite(tests, values);
        Assert.Equal("Pass", cleared["b"].Evaluation.Status);
        Assert.Null(cleared["b"].Error);
        Assert.Equal(5, cleared["b"].Evaluation.Value);
    }

    [Fact]
    public void A_missing_reading_in_the_dependant_comes_before_the_cross_test_check()
    {
        var results = RunSuite(AB(), Readings(("a", new[] { "x=4" })));
        Assert.Equal("E301", results["b"].Error!.Code);
        Assert.Equal("No readings entered yet.", results["b"].Evaluation.Detail);
    }

    [Fact]
    public void A_dependant_sees_the_stored_value_not_the_compared_one()
    {
        var tests = new[]
        {
            T("a", "{x}", decimals: 0),
            T("b", "{test.a.result}", "y", decimals: 2)
        };
        var results = RunSuite(tests, Readings(("a", new[] { "x=2.6" }), ("b", new[] { "y=1" })));
        Assert.Equal(3, results["a"].CompareValue);      // a's own limits would compare 3
        Assert.Equal(2.6, results["a"].StoredValue);     // the stored value (d + 2 = 2 decimals) is what b reads
        Assert.Equal(2.6, results["b"].Evaluation.Value);
    }

    [Fact]
    public void Stored_values_are_rounded_to_two_more_decimals_before_use()
    {
        var tests = new[] { T("a", "{x}", decimals: 1), T("b", "{test.a.result} times 1000", "y") };
        var results = RunSuite(tests, Readings(("a", new[] { "x=1.23456" }), ("b", new[] { "y=1" })));
        Assert.Equal(1.235, results["a"].StoredValue);
        Assert.Equal(1235, results["b"].Evaluation.Value!.Value, 9);
    }

    [Fact]
    public void A_cross_test_result_can_be_used_in_min_max_and_pass()
    {
        var tests = new[]
        {
            T("a", "{x}", name: "A"),
            T("lim", "{y}", "y", min: "{test.a.result} - 1", max: "{test.a.result} + 1"),
            T("pas", "{z}", "z", pass: "abs({result} - {test.a.result}) <= 0.5")
        };
        var results = RunSuite(tests, Readings(("a", new[] { "x=10" }), ("lim", new[] { "y=10.5" }), ("pas", new[] { "z=10.6" })));
        Assert.Equal("Pass", results["lim"].Evaluation.Status);
        Assert.Equal((9.0, 11.0), (results["lim"].LimitMin!.Value, results["lim"].LimitMax!.Value));
        Assert.Equal("Fail", results["pas"].Evaluation.Status);
        var changed = RunSuite(tests, Readings(("a", new[] { "x=10.3" }), ("lim", new[] { "y=10.5" }), ("pas", new[] { "z=10.6" })));
        Assert.Equal("Pass", changed["pas"].Evaluation.Status);
    }

    [Fact]
    public void A_dangling_reference_and_a_checklist_target_are_guarded_at_run_time()
    {
        var tests = new[] { Checklist("c", "i1"), T("b", "{test.c.result}", "y"), T("d", "{test.gone.result}", "y") };
        var results = RunSuite(tests, Readings(("c", new[] { "i1=Pass" }), ("b", new[] { "y=1" }), ("d", new[] { "y=1" })));
        Assert.Equal("Pass", results["c"].Evaluation.Status);
        Assert.Equal("E306", results["b"].Error!.Code);
        Assert.Equal("E306", results["d"].Error!.Code);
    }

    [Fact]
    public void Several_references_to_the_same_test_are_fine()
    {
        var tests = new[] { T("a", "{x}"), T("b", "{test.a.result} times {test.a.result}", "y") };
        var results = RunSuite(tests, Readings(("a", new[] { "x=3" }), ("b", new[] { "y=1" })));
        Assert.Equal(9, results["b"].Evaluation.Value);
    }

    [Fact]
    public void Test_ids_in_references_are_case_sensitive()
    {
        var tests = new[] { T("hvl", "{x}"), T("b", "{test.HVL.result}", "y") };
        var graph = SuiteDependencyGraph.Build(tests);
        Assert.Empty(graph.DependsOn("b"));
        Assert.Equal("F206", Assert.Single(FormulaValidator.ValidateTests(tests, NoConstants)).Error.Code);
    }
}
