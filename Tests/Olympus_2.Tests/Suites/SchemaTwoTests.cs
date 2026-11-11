using System.Text.Json.Nodes;
using Olympus_2.Data;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using Xunit;

namespace Olympus_2.Tests.Suites;

/// <summary>Suite definition schema version 2 (Stage B spec §7): reading, writing, validation codes S408, S409, W507, W508 and condition checks.</summary>
public class SchemaTwoTests
{
    private static string J(string text) => text.Replace('\'', '"');

    private static string File(string tests, int schema = 2, string constants = "") =>
        J("{'format':'olympus-test-suite','schemaVersion':" + schema + ",'suite':{'modality':'CT','name':'Suite'},'definition':{")
        + constants + J("'tests':[") + tests + "]}}";

    private static string TestJson(string extra = "", string input = "'id':'x','label':'X'") =>
        J("{'id':'a','name':'A','inputs':[{" + input + "}],'formula':'{x}'") + (extra.Length == 0 ? "" : "," + J(extra)) + "}";

    private static SuiteJsonReadResult ReadTest(string extra = "", string input = "'id':'x','label':'X'", int schema = 2) =>
        SuiteJson.Read(File(TestJson(extra, input), schema));

    private static void AssertError(SuiteJsonReadResult result, string path)
    {
        Assert.False(result.Ok);
        Assert.Contains(result.Errors, e => e.Path == path);
    }

    private static SuiteTest T(string id, string formula = "{x}", string? max = "5", string kind = SuiteTest.Numeric) => new()
    {
        Id = id, Name = id.ToUpperInvariant(), Formula = formula, Kind = kind,
        Inputs = { new SuiteInput { Id = "x", Label = "X" } },
        Limits = max is null ? null : new SuiteLimits { Max = max },
        Walkthrough = new Olympus_2.Models.Testing.TestWalkthrough { Steps = { Olympus_2.Models.Testing.WalkthroughStep.From("Do it.") } }
    };

    private static SuiteDefinition Def(params SuiteTest[] tests) => new() { Tests = tests.ToList() };

    private static IReadOnlyDictionary<string, UnitAttributeInfo> Attributes() => new Dictionary<string, UnitAttributeInfo>
    {
        ["make"] = new("Make", UnitAttributeKind.Text),
        ["maxKvp"] = new("Max tube potential", UnitAttributeKind.Number)
    };

    // ---------------------------------------------------------------- version

    [Fact]
    public void The_written_schema_version_is_4()
    {
        Assert.Equal(4, SuiteDefinition.CurrentSchemaVersion);
        Assert.Equal(4, SuiteJson.SchemaVersion);
        var definition = Def(T("a")).ToJson();
        var version = new SuiteVersion { VersionNumber = 1, State = SuiteStates.Draft, Definition = definition };
        var exported = JsonNode.Parse(SuiteJson.Export(new TestSuite { Modality = Modalities.CT, Name = "S" }, version, "Admin"))!;
        Assert.Equal(4, exported["schemaVersion"]!.GetValue<int>());
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void Schema_1_and_2_are_read(int schema)
    {
        var result = ReadTest(schema: schema);
        Assert.True(result.Ok, string.Join("; ", result.Errors.Select(e => e.Path + " " + e.Message)));
        Assert.Equal(schema, result.SchemaVersion);
    }

    [Fact]
    public void Schema_5_is_refused_as_newer()
    {
        var result = ReadTest(schema: 5);
        Assert.False(result.Ok);
        var issue = Assert.Single(result.Errors);
        Assert.Equal("schemaVersion", issue.Path);
        Assert.Equal(SuiteJson.NewerSchemaMessage, issue.Message);
    }

    [Fact]
    public void A_definition_without_the_new_properties_keeps_its_canonical_text()
    {
        var read = ReadTest().Definition!;
        Assert.Equal(
            J("{'tests':[{'id':'a','name':'A','section':'General','kind':'numeric','inputs':[{'id':'x','label':'X'}],'formula':'{x}','decimals':2}]}"),
            SuiteJson.Canonical(read));
        Assert.Equal(SuiteJson.Canonical(read), SuiteJson.CanonicalOfStored(SuiteJson.Canonical(read)));
    }

    // ---------------------------------------------------------------- round trips

    [Fact]
    public void Test_when_and_previous_ids_round_trip()
    {
        var result = ReadTest("'when':'{unit.maxKvp} > 100','previousIds':['kvp','oldKvp']");
        Assert.True(result.Ok);
        var test = result.Definition!.Tests[0];
        Assert.Equal("{unit.maxKvp} > 100", test.When);
        Assert.Equal(new[] { "kvp", "oldKvp" }, test.PreviousIds);

        var again = SuiteJson.Read(File(TestJsonOf(SuiteJson.Canonical(result.Definition))));
        Assert.True(again.Ok);
        Assert.Equal(SuiteJson.Canonical(result.Definition), SuiteJson.Canonical(again.Definition!));
    }

    [Fact]
    public void Informational_kind_is_read()
    {
        var result = ReadTest("'kind':'informational'");
        Assert.True(result.Ok);
        Assert.True(result.Definition!.Tests[0].IsInformational);
    }

    [Fact]
    public void Input_readings_symbol_and_dicom_round_trip()
    {
        var result = ReadTest(input: "'id':'x','label':'X','readings':'3','symbol':'x_0','dicom':{'tag':'0018,0060','list':[1,2]}");
        Assert.True(result.Ok, string.Join("; ", result.Errors.Select(e => e.Path + " " + e.Message)));
        var input = result.Definition!.Tests[0].Inputs[0];
        Assert.Equal("3", input.Readings);
        Assert.Equal("x_0", input.Symbol);
        Assert.Equal(J("{'tag':'0018,0060','list':[1,2]}"), input.Dicom!.ToJsonString());

        var canonical = SuiteJson.Canonical(result.Definition);
        Assert.Contains(J("'readings':'3','symbol':'x_0','dicom':{'tag':'0018,0060','list':[1,2]}"), canonical);
        var again = SuiteJson.Read(File(TestJsonOf(canonical)));
        Assert.True(again.Ok);
        Assert.Equal(canonical, SuiteJson.Canonical(again.Definition!));
    }

    private static string TestJsonOf(string canonicalDefinition) =>
        JsonNode.Parse(canonicalDefinition)!["tests"]![0]!.ToJsonString();

    [Fact]
    public void Readings_n_is_open_ended_and_readings_1_is_the_default_left_absent()
    {
        var open = ReadTest(input: "'id':'x','label':'X','readings':'n'").Definition!.Tests[0].Inputs[0];
        Assert.True(open.IsOpenEnded);
        var one = ReadTest(input: "'id':'x','label':'X','readings':'1'").Definition!.Tests[0].Inputs[0];
        Assert.Null(one.Readings);
        Assert.DoesNotContain("readings", SuiteJson.Canonical(ReadTest(input: "'id':'x','label':'X','readings':'1'").Definition!));
    }

    [Fact]
    public void Constant_symbol_round_trips()
    {
        var result = SuiteJson.Read(File(TestJson(), constants: J("'constants':[{'id':'k','value':2,'symbol':'kappa'}],")));
        Assert.True(result.Ok);
        Assert.Equal("kappa", result.Definition!.Constants[0].Symbol);
        Assert.Contains(J("{'id':'k','value':2,'symbol':'kappa'}"), SuiteJson.Canonical(result.Definition));
    }

    [Fact]
    public void Stored_definition_json_round_trips_the_new_properties()
    {
        var def = Def(T("a"));
        def.Tests[0].When = "{unit.make} = \"Siemens\"";
        def.Tests[0].PreviousIds = new() { "old" };
        def.Tests[0].Inputs[0].Readings = "2";
        def.Tests[0].Inputs[0].Dicom = new JsonObject { ["k"] = 1 };
        var back = SuiteDefinition.FromJson(def.ToJson());
        Assert.Equal(SuiteJson.Canonical(def), SuiteJson.Canonical(back));
        Assert.DoesNotContain("previousIds", Def(T("a")).ToJson());
    }

    // ---------------------------------------------------------------- bad values

    [Theory]
    [InlineData("0")]
    [InlineData("21")]
    [InlineData("abc")]
    public void A_bad_readings_value_is_refused_with_its_path(string readings)
    {
        AssertError(ReadTest(input: $"'id':'x','label':'X','readings':'{readings}'"), "definition.tests[0].inputs[0].readings");
    }

    [Fact]
    public void A_readings_value_that_is_not_text_is_refused()
    {
        AssertError(ReadTest(input: "'id':'x','label':'X','readings':3"), "definition.tests[0].inputs[0].readings");
    }

    [Fact]
    public void A_bad_previous_id_is_refused_with_its_index()
    {
        AssertError(ReadTest("'previousIds':['ok','Bad id']"), "definition.tests[0].previousIds[1]");
        AssertError(ReadTest("'previousIds':'kvp'"), "definition.tests[0].previousIds");
    }

    [Fact]
    public void Unknown_properties_are_still_errors()
    {
        AssertError(ReadTest("'whenever':'x'"), "definition.tests[0].whenever");
        AssertError(ReadTest(input: "'id':'x','label':'X','bogus':1"), "definition.tests[0].inputs[0].bogus");
    }

    [Fact]
    public void A_non_text_when_is_refused()
    {
        AssertError(ReadTest("'when':5"), "definition.tests[0].when");
    }

    // ---------------------------------------------------------------- S408

    [Fact]
    public void S408_a_previous_id_equal_to_a_current_id()
    {
        var a = T("kvpAccuracy");
        a.PreviousIds = new() { "kvp" };
        var problem = Assert.Single(SuiteValidator.Validate(Def(a, T("kvp")), null, null, "CT"), p => p.Code == "S408");
        Assert.Equal(ProblemSeverity.Error, problem.Severity);
        Assert.Equal("kvpAccuracy", problem.TestId);
        Assert.Equal("Previous id 'kvp' is also used by 'kvp'", problem.Message);
    }

    [Fact]
    public void S408_a_previous_id_shared_with_another_test()
    {
        var a = T("a"); a.PreviousIds = new() { "old" };
        var b = T("b"); b.PreviousIds = new() { "old" };
        var problem = Assert.Single(SuiteValidator.Validate(Def(a, b), null, null, "CT"), p => p.Code == "S408");
        Assert.Equal("a", problem.TestId);
        Assert.Equal("Previous id 'old' is also used by 'b'", problem.Message);
    }

    [Fact]
    public void S408_dropping_a_previous_id_the_old_version_had()
    {
        var old = T("kvpAccuracy"); old.PreviousIds = new() { "kvp" };
        var dropped = T("kvpAccuracy");
        var problem = Assert.Single(SuiteValidator.Validate(Def(dropped), Def(old), null, "CT"), p => p.Code == "S408");
        Assert.Equal("kvpAccuracy", problem.TestId);
        Assert.Contains("'kvp'", problem.Message);
    }

    [Fact]
    public void S408_does_not_fire_for_distinct_or_kept_previous_ids()
    {
        var old = T("kvpAccuracy"); old.PreviousIds = new() { "kvp" };
        var kept = T("kvpAccuracy"); kept.PreviousIds = new() { "kvp", "older" };
        Assert.DoesNotContain(SuiteValidator.Validate(Def(kept, T("b")), Def(old), null, "CT"), p => p.Code == "S408");

        // Renamed again: the old id is appended and the earlier previous id kept.
        var renamed = T("kvpAcc"); renamed.PreviousIds = new() { "kvp", "kvpAccuracy" };
        Assert.DoesNotContain(SuiteValidator.Validate(Def(renamed), Def(old), null, "CT"), p => p.Code == "S408");
    }

    [Fact]
    public void S408_dropping_a_previous_id_is_checked_against_the_last_published_version_when_it_is_given()
    {
        var published = T("kvpAccuracy"); published.PreviousIds = new() { "kvp" };
        var dropped = T("kvpAccuracy");

        // Copied from an older version (or imported) that has no previous id: only the last published version shows the drop.
        Assert.DoesNotContain(SuiteValidator.Validate(Def(dropped), Def(T("kvpAccuracy")), null, "CT"), p => p.Code == "S408");
        var problem = Assert.Single(SuiteValidator.Validate(Def(dropped), Def(T("kvpAccuracy")), null, "CT", Def(published)), p => p.Code == "S408");
        Assert.Contains("'kvp'", problem.Message);
        Assert.Single(SuiteValidator.Validate(Def(dropped), null, null, "CT", Def(published)), p => p.Code == "S408");
    }

    [Fact]
    public void S408_a_previous_id_in_a_layer_that_equals_a_current_id()
    {
        var layered = Def(T("a"), T("kvp"));
        var added = T("kvpAccuracy"); added.PreviousIds = new() { "kvp" };
        var layer = new OverrideLayer { Make = "Siemens" };
        layer.Ops.Add(new OverrideOp { Op = OverrideOp.Add, Test = added });
        layered.Overrides.Add(layer);

        var problem = Assert.Single(SuiteValidator.Validate(layered, null, null, "CT"), p => p.Code == "S408");
        Assert.Equal("Siemens", problem.Scope);
        Assert.Equal("kvpAccuracy", problem.TestId);
    }

    // ---------------------------------------------------------------- S413

    [Theory]
    [InlineData("0")]
    [InlineData("21")]
    [InlineData("25")]
    [InlineData("abc")]
    [InlineData("-1")]
    public void S413_a_readings_rule_outside_1_to_20_or_n_is_an_error(string rule)
    {
        var test = T("a");
        test.Inputs[0].Readings = rule;

        var problem = Assert.Single(SuiteValidator.Validate(Def(test), null, null, "CT"), p => p.Code == "S413");
        Assert.Equal(ProblemSeverity.Error, problem.Severity);
        Assert.Equal("a", problem.TestId);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("1")]
    [InlineData("3")]
    [InlineData("20")]
    [InlineData("n")]
    public void S413_does_not_fire_for_a_valid_readings_rule(string? rule)
    {
        var test = T("a");
        test.Inputs[0].Readings = rule;

        Assert.DoesNotContain(SuiteValidator.Validate(Def(test), null, null, "CT"), p => p.Code == "S413");
    }

    [Fact]
    public void S413_a_layer_patch_of_readings_is_checked()
    {
        var layered = Def(T("a"));
        var layer = new OverrideLayer { Make = "Siemens" };
        layer.Ops.Add(new OverrideOp { Op = OverrideOp.Patch, Id = "a", Set = JsonNode.Parse("{\"inputs\":{\"x\":{\"readings\":\"25\"}}}")!.AsObject() });
        layered.Overrides.Add(layer);

        var problem = Assert.Single(SuiteValidator.Validate(layered, null, null, "CT"), p => p.Code == "S413");
        Assert.Equal("Siemens", problem.Scope);
    }

    // ---------------------------------------------------------------- S409, W508

    [Fact]
    public void S409_an_informational_test_with_limits()
    {
        var problem = Assert.Single(SuiteValidator.Validate(Def(T("a", kind: SuiteTest.Informational)), null, null, "CT"));
        Assert.Equal("S409", problem.Code);
        Assert.Equal(ProblemSeverity.Error, problem.Severity);
        Assert.Equal("An Informational test can't have limits.", problem.Message);
    }

    [Fact]
    public void An_informational_test_without_limits_has_no_S409_or_W508()
    {
        Assert.Empty(SuiteValidator.Validate(Def(T("a", max: null, kind: SuiteTest.Informational)), null, null, "CT"));
    }

    [Fact]
    public void W508_a_numeric_test_with_no_limits()
    {
        var problem = Assert.Single(SuiteValidator.Validate(Def(T("output", max: null)), null, null, "CT"));
        Assert.Equal("W508", problem.Code);
        Assert.Equal(ProblemSeverity.Warning, problem.Severity);
        Assert.Equal("'output' has no limits, so it always passes. Make it Informational?", problem.Message);
    }

    [Fact]
    public void W508_does_not_fire_with_limits_or_for_checklists()
    {
        var checklist = new SuiteTest { Id = "c", Name = "C", Walkthrough = new Olympus_2.Models.Testing.TestWalkthrough { Steps = { Olympus_2.Models.Testing.WalkthroughStep.From("Do it.") } }, Kind = SuiteTest.Checklist, Inputs = { new SuiteInput { Id = "i1", Label = "I1" } } };
        Assert.Empty(SuiteValidator.Validate(Def(T("a"), checklist), null, null, "CT"));
    }

    // ---------------------------------------------------------------- W507

    [Fact]
    public void W507_a_test_reads_a_test_with_a_condition()
    {
        var hvl = T("hvl"); hvl.When = "{unit.make} = \"Siemens\"";
        var filtration = T("filtration", "{test.hvl.result}");
        var problem = Assert.Single(SuiteValidator.Validate(Def(hvl, filtration), null, null, "CT"), p => p.Code == "W507");
        Assert.Equal(ProblemSeverity.Warning, problem.Severity);
        Assert.Equal("filtration", problem.TestId);
        Assert.Equal("'filtration' uses 'hvl', which has a condition; it will be Not performed where 'hvl' is left out", problem.Message);
    }

    [Fact]
    public void W507_a_layer_adds_a_condition_to_a_test_that_a_base_test_reads()
    {
        var layered = Def(T("hvl"), T("filtration", "{test.hvl.result}"));
        layered.Overrides.Add(new OverrideLayer
        {
            Make = "Siemens",
            Ops = { new OverrideOp { Op = OverrideOp.Patch, Id = "hvl", Set = new System.Text.Json.Nodes.JsonObject { ["when"] = "{unit.make} = \"Siemens\"" } } }
        });

        var problem = Assert.Single(SuiteValidator.Validate(layered, null, null, "CT"), p => p.Code == "W507");

        Assert.Equal("filtration", problem.TestId);
        Assert.Equal("Siemens", problem.Scope);
        Assert.EndsWith("'filtration' uses 'hvl', which has a condition; it will be Not performed where 'hvl' is left out", problem.Message);
    }

    [Fact]
    public void W507_the_base_warning_is_not_repeated_by_a_layer_that_touches_the_read_test()
    {
        var hvl = T("hvl"); hvl.When = "{unit.make} = \"Siemens\"";
        var layered = Def(hvl, T("filtration", "{test.hvl.result}"));
        layered.Overrides.Add(new OverrideLayer
        {
            Make = "Siemens",
            Ops = { new OverrideOp { Op = OverrideOp.Patch, Id = "hvl", Set = new System.Text.Json.Nodes.JsonObject { ["decimals"] = 1 } } }
        });

        var problem = Assert.Single(SuiteValidator.Validate(layered, null, null, "CT"), p => p.Code == "W507");

        Assert.Equal("base", problem.Scope);
    }

    [Fact]
    public void W507_does_not_fire_when_the_read_test_has_no_condition()
    {
        var filtration = T("filtration", "{test.hvl.result}");
        Assert.DoesNotContain(SuiteValidator.Validate(Def(T("hvl"), filtration), null, null, "CT"), p => p.Code == "W507");
    }

    // ---------------------------------------------------------------- ValidateTests

    [Fact]
    public void ValidateTests_accepts_a_unit_attribute_when_the_attributes_are_passed()
    {
        var tests = new[] { T("a", "{x} * {unit.maxKvp}") };
        Assert.Empty(FormulaValidator.ValidateTests(tests, Array.Empty<SuiteConstant>(), Attributes()));
        Assert.Contains(FormulaValidator.ValidateTests(tests, Array.Empty<SuiteConstant>()), p => p.Error.Code == "F215");
    }

    [Fact]
    public void ValidateTests_accepts_a_reading_of_a_multi_reading_input_and_refuses_one_past_the_count()
    {
        var two = T("a", "{x.2}");
        two.Inputs[0].Readings = "2";
        Assert.Empty(FormulaValidator.ValidateTests(new[] { two }, Array.Empty<SuiteConstant>(), Attributes()));

        var single = T("a", "{x.2}");
        Assert.Contains(FormulaValidator.ValidateTests(new[] { single }, Array.Empty<SuiteConstant>()), p => p.Error.Code == "F213");
    }

    [Fact]
    public void ValidateTests_accepts_a_condition_on_unit_attributes_and_constants()
    {
        var test = T("a");
        test.When = "{unit.make} = \"Siemens\" and {unit.maxKvp} > {const.k}";
        var problems = FormulaValidator.ValidateTests(new[] { test }, new[] { new SuiteConstant { Id = "k", Value = 100 } }, Attributes());
        Assert.Empty(problems);
    }

    [Fact]
    public void ValidateTests_refuses_a_condition_that_reads_an_input()
    {
        var test = T("a");
        test.When = "{x} > 1";
        var problem = Assert.Single(FormulaValidator.ValidateTests(new[] { test }, Array.Empty<SuiteConstant>(), Attributes()));
        Assert.Equal("F216", problem.Error.Code);
        Assert.Equal("a", problem.TestId);
    }

    [Fact]
    public void A_condition_is_checked_on_checklist_tests_too()
    {
        var checklist = new SuiteTest { Id = "c", Name = "C", Walkthrough = new Olympus_2.Models.Testing.TestWalkthrough { Steps = { Olympus_2.Models.Testing.WalkthroughStep.From("Do it.") } }, Kind = SuiteTest.Checklist, When = "{x} > 1", Inputs = { new SuiteInput { Id = "x", Label = "X" } } };
        Assert.Contains(FormulaValidator.ValidateTests(new[] { checklist }, Array.Empty<SuiteConstant>(), Attributes()), p => p.Error.Code == "F216");
    }

    [Fact]
    public void A_condition_adds_no_cycle_and_reading_a_test_from_it_is_refused()
    {
        var a = T("a"); a.When = "{test.b.result} > 1";
        var problems = FormulaValidator.ValidateTests(new[] { a, T("b") }, Array.Empty<SuiteConstant>(), Attributes());
        Assert.Contains(problems, p => p.Error.Code == "F216");
    }
}
