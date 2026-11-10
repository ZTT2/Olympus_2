using System.Text.Json.Nodes;
using Olympus_2.Models.Testing.Suites;
using Xunit;

namespace Olympus_2.Tests.Suites;

/// <summary>The suite validator: each scope checked as a whole suite, override conflicts and base changes (spec §3.2, §4.5).</summary>
public class SuiteValidatorTests
{
    private static SuiteTest T(string id, string section = "Alpha", string formula = "{x}", string max = "5") => new()
    {
        Id = id, Name = id.ToUpperInvariant(), Section = section, Formula = formula,
        Inputs = new() { new SuiteInput { Id = "x", Label = "X" } },
        Limits = new SuiteLimits { Min = "1", Max = max },
        Walkthrough = new Olympus_2.Models.Testing.TestWalkthrough { Steps = { Olympus_2.Models.Testing.WalkthroughStep.From("Do it.") } }
    };

    [Fact]
    public void A_removed_test_id_that_returns_warns_W503()
    {
        var older = new SuiteDefinition { Tests = { T("a"), T("b"), T("c") } };
        var basedOn = new SuiteDefinition { Tests = { T("a"), T("b") } };
        var draft = new SuiteDefinition { Tests = { T("a"), T("b"), T("c") } };
        var problem = Assert.Single(SuiteValidator.Validate(draft, basedOn, new[] { older, basedOn }));
        Assert.Equal("W503", problem.Code);
        Assert.Equal(ProblemSeverity.Warning, problem.Severity);
        Assert.Equal("base", problem.Scope);
        Assert.Equal("c", problem.TestId);
        Assert.Empty(SuiteValidator.Validate(draft, basedOn, new[] { basedOn }));
        Assert.Empty(SuiteValidator.Validate(draft, basedOn));
    }

    private static SuiteDefinition Def(params OverrideLayer[] layers)
    {
        var d = new SuiteDefinition { Tests = { T("a"), T("b") } };
        d.Overrides.AddRange(layers);
        return d;
    }

    private static OverrideLayer Layer(string make, string? model, params OverrideOp[] ops)
    {
        var l = new OverrideLayer { Make = make, Model = model };
        l.Ops.AddRange(ops);
        return l;
    }

    private static OverrideOp Remove(string id) => new() { Op = OverrideOp.Remove, Id = id };
    private static OverrideOp Replace(SuiteTest t) => new() { Op = OverrideOp.Replace, Id = t.Id, Test = t };
    private static OverrideOp Patch(string id, string json) => new() { Op = OverrideOp.Patch, Id = id, Set = JsonNode.Parse(json)!.AsObject() };

    [Fact]
    public void A_clean_suite_has_no_problems()
    {
        var def = Def(Layer("Siemens", null, Remove("b")), Layer("Siemens", "Ysio", Patch("a", "{\"name\":\"New\"}")));
        Assert.Empty(SuiteValidator.Validate(def));
        Assert.Empty(SuiteValidator.Validate(def, Def(Layer("Siemens", null, Remove("b")), Layer("Siemens", "Ysio", Patch("a", "{\"name\":\"New\"}")))));
    }

    [Fact]
    public void S401_an_op_on_a_missing_test_is_an_error_in_its_scope()
    {
        var problem = Assert.Single(SuiteValidator.Validate(Def(Layer("Siemens", null, Remove("zz")))));
        Assert.Equal("S401", problem.Code);
        Assert.Equal(ProblemSeverity.Error, problem.Severity);
        Assert.Equal("Siemens", problem.Scope);
        Assert.Equal("zz", problem.TestId);
    }

    [Fact]
    public void S402_two_ops_on_one_id()
    {
        var problem = Assert.Single(SuiteValidator.Validate(Def(Layer("Siemens", "Ysio", Remove("a"), Patch("a", "{\"name\":\"N\"}")))));
        Assert.Equal("S402", problem.Code);
        Assert.Equal("Siemens / Ysio", problem.Scope);
    }

    [Fact]
    public void S403_an_add_of_an_existing_id()
    {
        var def = Def(Layer("Siemens", null, new OverrideOp { Op = OverrideOp.Add, Test = T("a") }));
        var problem = Assert.Single(SuiteValidator.Validate(def));
        Assert.Equal("S403", problem.Code);
        Assert.Equal("Siemens", problem.Scope);
        Assert.Equal(ProblemSeverity.Error, problem.Severity);
    }

    [Fact]
    public void S403_a_duplicate_test_id_in_the_base()
    {
        var def = Def();
        def.Tests.Add(T("a"));
        var problem = Assert.Single(SuiteValidator.Validate(def));
        Assert.Equal("S403", problem.Code);
        Assert.Equal("base", problem.Scope);
    }

    [Fact]
    public void S404_a_duplicate_layer_ignoring_case_and_spaces()
    {
        var def = Def(Layer("Siemens", "Ysio Max", Remove("a")), Layer(" siemens ", "ysio  max", Remove("b")));
        var problem = Assert.Single(SuiteValidator.Validate(def));
        Assert.Equal("S404", problem.Code);
        Assert.Equal(ProblemSeverity.Error, problem.Severity);
    }

    [Fact]
    public void S405_a_layer_without_a_make()
    {
        var problem = Assert.Single(SuiteValidator.Validate(Def(Layer("", "Ysio", Remove("a")))));
        Assert.Equal("S405", problem.Code);
        Assert.Equal(ProblemSeverity.Error, problem.Severity);
    }

    [Fact]
    public void S406_a_malformed_op()
    {
        var problem = Assert.Single(SuiteValidator.Validate(Def(Layer("Siemens", null, new OverrideOp { Op = "bogus", Id = "a" }))));
        Assert.Equal("S406", problem.Code);
        Assert.Equal("Siemens", problem.Scope);
    }

    [Fact]
    public void S407_an_add_after_a_test_in_another_section()
    {
        var def = Def(Layer("Siemens", null, new OverrideOp { Op = OverrideOp.Add, Test = T("n", "Beta"), After = "a" }));
        var problem = Assert.Single(SuiteValidator.Validate(def));
        Assert.Equal("S407", problem.Code);
        Assert.Equal("Siemens", problem.Scope);
        Assert.Equal("n", problem.TestId);
    }

    [Fact]
    public void A_layer_that_removes_a_referenced_test_is_a_formula_error_in_that_scope()
    {
        var def = Def(Layer("Siemens", null, Remove("a")));
        def.Tests[1].Formula = "{test.a.result}";
        var problem = Assert.Single(SuiteValidator.Validate(def), p => p.IsError);
        Assert.Equal("F206", problem.Code);
        Assert.Equal(ProblemSeverity.Error, problem.Severity);
        Assert.Equal("Siemens", problem.Scope);
        Assert.Equal("b", problem.TestId);
        Assert.StartsWith("Siemens: ", problem.Message);
    }

    [Fact]
    public void A_layer_that_creates_a_cycle_is_a_formula_error_in_that_scope()
    {
        var def = Def(Layer("Siemens", null, Replace(T("a", formula: "{test.b.result}"))));
        def.Tests[1].Formula = "{test.a.result}";
        var cycle = Assert.Single(SuiteValidator.Validate(def), p => p.Code == "F209");
        Assert.Equal("Siemens", cycle.Scope);
        Assert.Equal(ProblemSeverity.Error, cycle.Severity);
    }

    [Fact]
    public void A_model_layer_sees_the_removal_of_its_make_layer()
    {
        var def = Def(Layer("Siemens", null, Remove("a")), Layer("Siemens", "Ysio", Patch("a", "{\"name\":\"N\"}")));
        var problem = Assert.Single(SuiteValidator.Validate(def));
        Assert.Equal("S401", problem.Code);
        Assert.Equal("Siemens / Ysio", problem.Scope);
    }

    [Fact]
    public void The_base_losing_a_test_an_op_targets_is_S401()
    {
        var old = Def();
        var draft = Def(Layer("Siemens", null, Remove("a")));
        draft.Tests.RemoveAt(0);
        var problem = Assert.Single(SuiteValidator.Validate(draft, old));
        Assert.Equal("S401", problem.Code);
        Assert.Equal("Siemens", problem.Scope);
        Assert.Equal("a", problem.TestId);
    }

    [Fact]
    public void The_base_gaining_the_id_of_an_add_is_S403()
    {
        var old = Def();
        var draft = Def(Layer("Siemens", null, new OverrideOp { Op = OverrideOp.Add, Test = T("n") }));
        draft.Tests.Add(T("n"));
        var problem = Assert.Single(SuiteValidator.Validate(draft, old));
        Assert.Equal("S403", problem.Code);
        Assert.Equal("n", problem.TestId);
    }

    [Fact]
    public void W504_the_base_changed_a_field_a_patch_also_sets()
    {
        var old = Def();
        var draft = Def(Layer("Siemens", null, Patch("a", "{\"limits\":{\"max\":\"6\"},\"name\":\"Same\"}")));
        draft.Tests[0].Limits!.Max = "4";
        var problem = Assert.Single(SuiteValidator.Validate(draft, old));
        Assert.Equal("W504", problem.Code);
        Assert.Equal(ProblemSeverity.Warning, problem.Severity);
        Assert.Equal("Siemens", problem.Scope);
        Assert.Equal("a", problem.TestId);
    }

    [Fact]
    public void A_patch_of_other_fields_than_the_base_changed_gives_no_warning()
    {
        var old = Def();
        var draft = Def(Layer("Siemens", null, Patch("a", "{\"name\":\"Other\"}")));
        draft.Tests[0].Limits!.Max = "4";
        Assert.Empty(SuiteValidator.Validate(draft, old));
    }

    [Fact]
    public void W505_the_base_changed_a_test_a_replace_covers()
    {
        var old = Def();
        var draft = Def(Layer("Siemens", "Ysio", Replace(T("a", max: "9"))));
        draft.Tests[0].Name = "Changed";
        var problem = Assert.Single(SuiteValidator.Validate(draft, old));
        Assert.Equal("W505", problem.Code);
        Assert.Equal(ProblemSeverity.Warning, problem.Severity);
        Assert.Equal("Siemens / Ysio", problem.Scope);
    }

    [Fact]
    public void I506_the_base_changed_a_test_a_layer_removes()
    {
        var old = Def();
        var draft = Def(Layer("Siemens", null, Remove("a")));
        draft.Tests[0].Limits!.Max = "4";
        var problem = Assert.Single(SuiteValidator.Validate(draft, old));
        Assert.Equal("I506", problem.Code);
        Assert.Equal(ProblemSeverity.Info, problem.Severity);
        Assert.Equal("Siemens", problem.Scope);
        Assert.Equal("The base changed a, which Siemens removes.", problem.Message);
    }

    [Fact]
    public void W502_is_not_reported_for_a_formula_that_does_not_parse()
    {
        var def = Def();
        def.Tests[0].Inputs.Add(new SuiteInput { Id = "water", Label = "Water" });
        def.Tests[0].Formula = "(1 + {water}) / watr";

        var problems = SuiteValidator.Validate(def);

        Assert.Contains(problems, p => p.Code == "F101" && p.TestId == "a");
        Assert.DoesNotContain(problems, p => p.Code == "W502");
    }

    [Fact]
    public void W502_an_input_no_formula_or_limit_uses()
    {
        var def = Def();
        def.Tests[0].Inputs.Add(new SuiteInput { Id = "y", Label = "Y" });
        var problem = Assert.Single(SuiteValidator.Validate(def));
        Assert.Equal("W502", problem.Code);
        Assert.Equal(ProblemSeverity.Warning, problem.Severity);
        Assert.Equal("base", problem.Scope);
        Assert.Equal("a", problem.TestId);
        Assert.Equal("Input 'y' isn't used by the formula or limits.", problem.Message);
    }

    [Fact]
    public void An_input_used_only_by_a_limit_is_used_and_checklists_are_skipped()
    {
        var def = Def();
        def.Tests[0].Inputs.Add(new SuiteInput { Id = "y", Label = "Y" });
        def.Tests[0].Limits!.Max = "{y}";
        def.Tests.Add(new SuiteTest { Id = "c", Name = "C", Walkthrough = new Olympus_2.Models.Testing.TestWalkthrough { Steps = { Olympus_2.Models.Testing.WalkthroughStep.From("Do it.") } }, Kind = SuiteTest.Checklist, Inputs = { new SuiteInput { Id = "i1", Label = "I1" } } });
        Assert.Empty(SuiteValidator.Validate(def));
    }

    [Fact]
    public void Base_problems_come_before_layer_problems()
    {
        var def = Def(Layer("Siemens", null, Remove("zz")));
        def.Tests[0].Inputs.Add(new SuiteInput { Id = "y", Label = "Y" });
        Assert.Equal(new[] { "W502", "S401" }, SuiteValidator.Validate(def).Select(p => p.Code));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("1abc")]
    [InlineData("Abc")]
    [InlineData("has space")]
    [InlineData("a-b")]
    public void S408_a_blank_or_malformed_test_id_is_an_error(string id)
    {
        var def = new SuiteDefinition { Tests = { T("ok") } };
        def.Tests[0].Id = id;
        var problems = SuiteValidator.Validate(def);
        Assert.Contains(problems, p => p.Code == "S408" && p.Severity == ProblemSeverity.Error);
    }

    [Fact]
    public void S408_a_valid_id_and_a_too_long_id()
    {
        Assert.DoesNotContain(SuiteValidator.Validate(new SuiteDefinition { Tests = { T("ctNumber2") } }), p => p.Code == "S408");
        Assert.Contains(SuiteValidator.Validate(new SuiteDefinition { Tests = { T("a" + new string('b', 40)) } }), p => p.Code == "S408");
    }
}
