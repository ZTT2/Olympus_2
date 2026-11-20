using System.Text.Json.Nodes;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Suites;

/// <summary>Per-component (for-each) tests and component and hybrid formula variables (architecture.md D119).</summary>
public class ForEachTests
{
    // ------------------------------------------------------------- formula language

    [Theory]
    [InlineData("{probe.freqMax}", VariableKind.Component, "freqMax", "probe")]
    [InlineData("{detector.pixelPitch}", VariableKind.Component, "pixelPitch", "detector")]
    [InlineData("{collimator.sensitivity}", VariableKind.Component, "sensitivity", "collimator")]
    [InlineData("{hybrid.sliceCount}", VariableKind.Hybrid, "sliceCount", null)]
    public void Parser_reads_component_and_hybrid_variables(string text, VariableKind kind, string name, string? property)
    {
        var v = Assert.IsType<VariableExpr>(FormulaParser.Parse(text).Root);
        Assert.Equal(kind, v.Kind);
        Assert.Equal(name, v.Name);
        Assert.Equal(property, v.Property);
    }

    private static ValidationContext Context(string? forEach, IReadOnlyDictionary<string, UnitAttributeInfo>? hybrid = null, params string[] inputs) =>
        new(FormulaPart.Formula, "t", inputs, Array.Empty<string>(), new Dictionary<string, bool> { ["t"] = false })
        {
            ForEach = forEach,
            ComponentAttributes = forEach is null ? ForEachKeys.None : ForEachExpander.ComponentKeys(forEach),
            HybridAttributes = hybrid
        };

    [Fact]
    public void A_component_variable_needs_the_matching_for_each()
    {
        Assert.True(FormulaValidator.Validate("{probe.freqMax} * 2", Context(ForEachKinds.Transducer)).Ok);
        Assert.Contains(FormulaValidator.Validate("{probe.freqMax}", Context(null)).Errors, e => e.Code == "F228");
        Assert.Contains(FormulaValidator.Validate("{detector.make} = \"GE\"", Context(ForEachKinds.Transducer)).Errors, e => e.Code == "F228");
    }

    [Fact]
    public void Unknown_component_and_hybrid_keys_are_F229_and_a_missing_hybrid_link_is_F230()
    {
        var unknown = Assert.Single(FormulaValidator.Validate("{probe.freqMaxx}", Context(ForEachKinds.Transducer)).Errors);
        Assert.Equal("F229", unknown.Code);
        Assert.Contains("freqMax", unknown.Message);
        Assert.Equal("F230", Assert.Single(FormulaValidator.Validate("{hybrid.detectorRows}", Context(null)).Errors).Code);
        var ctKeys = ForEachExpander.HybridKeys(Modalities.NMGammaCamera)!;
        Assert.True(FormulaValidator.Validate("{hybrid.detectorRows} * 2", Context(null, ctKeys)).Ok);
        Assert.Equal("F229", Assert.Single(FormulaValidator.Validate("{hybrid.nope}", Context(null, ctKeys)).Errors).Code);
    }

    [Fact]
    public void An_input_named_like_a_prefix_keeps_its_meaning()
    {
        Assert.True(FormulaValidator.Validate("{probe.average}", Context(null, null, "probe")).Ok);
        var scope = new FormulaScope();
        scope.Inputs["probe"] = new InputSlot("probe", "Probe", 4.0, null);
        Assert.Equal(4.0, FormulaEvaluator.Evaluate("{probe.average}", scope).Value!.Value.Number);
    }

    [Fact]
    public void The_evaluator_reads_only_the_component_under_test()
    {
        var unit = new Dictionary<string, UnitAttributeValue>
        {
            ["make"] = new("Make", FormulaValue.Of("GE")),
            [ForEachKinds.ComponentValueKey("a", "freqMax")] = new("Highest frequency", FormulaValue.Of(6.0)),
            [ForEachKinds.ComponentValueKey("b", "freqMax")] = new("Highest frequency", FormulaValue.Of(12.0)),
            [ForEachKinds.HybridValueKey("sliceCount")] = new("Slices", FormulaValue.Of(64.0))
        };
        var scope = new FormulaScope();
        scope.AddUnitValues(unit, "b");
        Assert.Equal(12.0, FormulaEvaluator.Evaluate("{probe.freqMax}", scope).Value!.Value.Number);
        Assert.Equal(64.0, FormulaEvaluator.Evaluate("{hybrid.sliceCount}", scope).Value!.Value.Number);
        Assert.True(FormulaEvaluator.Evaluate("{unit.make} = \"GE\"", scope).Value!.Value.Boolean);
        Assert.False(scope.Unit.ContainsKey(ForEachKinds.ComponentValueKey("a", "freqMax")));

        var noComponent = new FormulaScope();
        noComponent.AddUnitValues(unit);
        Assert.Equal("E300", FormulaEvaluator.Evaluate("{probe.freqMax}", noComponent).Error!.Code);
    }

    // ------------------------------------------------------------- suite format and validation

    [Fact]
    public void ForEach_round_trips_through_the_suite_file_and_a_bad_kind_is_refused()
    {
        var file = "{\"format\":\"olympus-test-suite\",\"schemaVersion\":5,\"suite\":{\"modality\":\"Ultrasound\",\"name\":\"US\"},\"definition\":{\"tests\":[" +
                   "{\"id\":\"depth\",\"name\":\"Depth\",\"forEach\":\"transducer\",\"inputs\":[{\"id\":\"d\",\"label\":\"D\"}],\"formula\":\"{d} / {probe.freqMax}\"}]}}";
        var read = SuiteJson.Read(file);
        Assert.True(read.Ok, string.Join("; ", read.Errors.Select(e => e.Message)));
        Assert.Equal(ForEachKinds.Transducer, read.Definition!.Tests.Single().ForEach);
        Assert.Contains("\"forEach\":\"transducer\"", SuiteJson.Canonical(read.Definition));

        var bad = SuiteJson.Read(file.Replace("\"transducer\"", "\"probe\""));
        Assert.Contains(bad.Errors, e => e.Path.EndsWith(".forEach", StringComparison.Ordinal));
    }

    [Fact]
    public void An_ordinary_test_keeps_its_hash_shape()
    {
        var definition = new SuiteDefinition { Tests = { Test(null, "{d}") } };
        Assert.DoesNotContain("forEach", SuiteJson.Canonical(definition));
    }

    private static SuiteTest Test(string? forEach, string formula, string id = "depth") => new()
    {
        Id = id, Name = "Depth of penetration", Section = "Probes", ForEach = forEach,
        Inputs = { new SuiteInput { Id = "d", Label = "Depth", Unit = "cm" } },
        Formula = formula, ResultUnit = "cm", Limits = new SuiteLimits { Min = "2" }
    };

    [Fact]
    public void The_validator_checks_the_kind_against_the_modality_and_warns_when_no_formula_reads_the_component()
    {
        var wrong = new SuiteDefinition { Tests = { Test(ForEachKinds.Transducer, "{d}") } };
        Assert.Contains(SuiteValidator.Validate(wrong, modality: Modalities.CT), p => p.Code == "S426");
        Assert.Contains(SuiteValidator.Validate(wrong, modality: Modalities.Ultrasound), p => p.Code == "W513");

        var good = new SuiteDefinition { Tests = { Test(ForEachKinds.Transducer, "{d} * {probe.freqMax} / {probe.freqMax}") } };
        Assert.DoesNotContain(SuiteValidator.Validate(good, modality: Modalities.Ultrasound), p => p.Code is "S426" or "W513" or "F228");
        var reads = new SuiteDefinition { Tests = { Test(ForEachKinds.Transducer, "{d} * {probe.freqMax}"), Test(null, "{test.depth.result}", "twice") } };
        Assert.Contains(SuiteValidator.Validate(reads, modality: Modalities.Ultrasound), p => p.Code == "S427" && p.TestId == "twice");
        Assert.Equal(new[] { ForEachKinds.Collimator }, ForEachExpander.KindsFor(Modalities.NMGammaCamera));
        Assert.Empty(ForEachExpander.KindsFor(Modalities.NMPET));
        Assert.Equal(new[] { ForEachKinds.Detector }, ForEachExpander.KindsFor(Modalities.XRayPortable));
    }

    // ------------------------------------------------------------- sessions

    private static (TestDatabase Db, Units Unit, int Fitted1, int Fitted2) UltrasoundUnit(int probes)
    {
        var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        unit.Modality = Modalities.Ultrasound;
        var fitted = new List<int>();
        var models = new[] { ("C1-6", "6"), ("L3-12", "12") };
        for (var i = 0; i < probes; i++)
        {
            var c = new ReferenceComponent { Kind = ReferenceComponentKind.Transducer, Make = "GE", Model = models[i].Item1 };
            c.Values["freqMax"] = models[i].Item2;
            var id = ReferenceComponents.AddComponent(c);
            fitted.Add(ReferenceComponents.Fit(unit.id!.Value, id, "SN-" + (i + 1), i == 0 ? "Abdomen probe" : null));
        }

        return (db, unit, fitted.ElementAtOrDefault(0), fitted.ElementAtOrDefault(1));
    }

    private static SuiteAssignment Assignment(Units unit, SuiteDefinition definition)
    {
        var resolved = SuiteResolver.Resolve(definition, null, null);
        var snapshot = ForEachExpander.WithComponents(null, unit, resolved, definition, new Dictionary<string, UnitAttributeValue>());
        return new SuiteAssignment(
            new SuiteVersion { Id = 1, VersionNumber = 1, State = SuiteStates.Published, Definition = definition.ToJson() },
            null, AssignmentSources.Default, null, null, null, new TestSuite { Name = "US" },
            ForEachExpander.Expand(resolved, snapshot), snapshot);
    }

    private static SuiteDefinition ProbeSuite() => new()
    {
        Tests = { Test(ForEachKinds.Transducer, "{d} * {probe.freqMax}"), Test(null, "{d}", "general") }
    };

    [Fact]
    public void Two_fitted_probes_give_two_rows_in_one_session()
    {
        var (db, unit, _, _) = UltrasoundUnit(2);
        using (db)
        {
            var session = TestSessionFactory.NewFromSuite(unit.id!.Value, Modalities.Ultrasound, "Annual survey", new DateTime(2026, 11, 20), "Tester",
                Assignment(unit, ProbeSuite()));
            Assert.Equal(3, session.Results.Count);
            var rows = session.Results.Where(r => ForEachKinds.BaseId(r.TestId) == "depth").ToList();
            Assert.Equal(2, rows.Count);
            Assert.All(rows, r => Assert.StartsWith("depth@", r.TestId, StringComparison.Ordinal));
            Assert.Equal("Depth of penetration — Abdomen probe (SN-1)", rows[0].TestName);
            Assert.Equal("Depth of penetration — GE L3-12 (SN-2)", rows[1].TestName);
            Assert.All(rows, r => Assert.Equal(TestStatus.Incomplete, r.Status));
        }
    }

    [Fact]
    public void No_fitted_probe_gives_one_not_performed_row()
    {
        var (db, unit, _, _) = UltrasoundUnit(0);
        using (db)
        {
            var assignment = Assignment(unit, ProbeSuite());
            var session = TestSessionFactory.NewFromSuite(unit.id!.Value, Modalities.Ultrasound, "Annual survey", new DateTime(2026, 11, 20), "Tester", assignment);
            var row = Assert.Single(session.Results, r => r.TestId == "depth");
            Assert.Equal(TestStatus.NotPerformed, row.Status);
            Assert.Equal("No transducers fitted.", row.Notes);

            var evaluated = SuiteTestEvaluator.Evaluate(assignment.Resolved!.Find("depth")!.Test, new Dictionary<string, string?>(), Array.Empty<SuiteConstant>());
            Assert.Equal(TestStatus.NotPerformed, evaluated.Evaluation.Status);
            Assert.False(evaluated.MarkedNotPerformed);
        }
    }

    [Fact]
    public void Reopening_after_a_probe_is_removed_gives_the_same_rows_and_values()
    {
        var (db, unit, first, _) = UltrasoundUnit(2);
        using (db)
        {
            var assignment = Assignment(unit, ProbeSuite());
            var stored = assignment.UnitAttributes;
            ReferenceComponents.RemoveFitted(first);
            Assert.Single(ReferenceComponents.GetFitted(unit.id!.Value));

            var reopened = ForEachExpander.Expand(SuiteResolver.Resolve(ProbeSuite(), null, null), stored);
            var instances = reopened.TestList.Where(t => t.IsInstance).ToList();
            Assert.Equal(2, instances.Count);
            var values = UnitAttributeReader.FromSnapshot(stored, Modalities.Ultrasound);
            var results = instances.Select(t => SuiteTestEvaluator.Evaluate(t, new Dictionary<string, string?> { ["d"] = "1" },
                Array.Empty<SuiteConstant>(), unit: values).StoredValue).ToList();
            Assert.Equal(new double?[] { 6, 12 }, results);
        }
    }

    // ------------------------------------------------------------- statistics

    [Fact]
    public void Fleet_values_and_averages_pool_the_components_under_the_base_test()
    {
        ResultPoint Point(int unit, string id, double value) => new(unit, unit, new DateTime(2026, 1, 1), id, $"Depth — probe {id}", "Probes",
            "formula", value, "cm", 1, TestStatus.Pass, null, null);
        var points = new[] { Point(1, "depth@a", 4), Point(1, "depth@b", 6), Point(2, "depth@c", 8) };

        var average = Assert.Single(TestStatistics.Summarize(points));
        Assert.Equal("depth", average.TestId);
        Assert.Equal("Depth", average.TestName);
        Assert.Equal(6, average.Mean);

        var fleet = FleetAverages.FromResults(points);
        Assert.Equal(3, fleet[FleetAverages.Key("depth", "count")].Value!.Value.Number);
    }
}
