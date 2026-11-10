using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Xunit;

namespace Olympus_2.Tests.Suites;

/// <summary>Walkthrough steps at publish (S410, S411, S412) and in the version diff (spec Stage C §1 and §5).</summary>
public class WalkthroughValidationTests
{
    private const string Picture = "TestSuites/images/3fa2c9.png";

    private static SuiteTest T(string id, params WalkthroughStep[] steps)
    {
        var test = new SuiteTest
        {
            Id = id, Name = id.ToUpperInvariant(), Section = "Alpha", Formula = "{x}",
            Inputs = new() { new SuiteInput { Id = "x", Label = "X" } },
            Limits = new SuiteLimits { Min = "1", Max = "5" }
        };
        test.Walkthrough.Steps.AddRange(steps);
        return test;
    }

    private static WalkthroughStep Step(string? text, string? image = null, string? caption = null) =>
        new() { Text = text, Image = image, Caption = caption };

    private static SuiteDefinition Def(params SuiteTest[] tests)
    {
        var d = new SuiteDefinition();
        d.Tests.AddRange(tests);
        return d;
    }

    private static List<SuiteProblem> Codes(SuiteDefinition d, Func<string, bool>? imageExists = null, params string[] codes) =>
        SuiteValidator.Validate(d, imageExists: imageExists).Where(p => codes.Contains(p.Code)).ToList();

    // S410

    [Fact]
    public void S410_a_missing_picture_is_reported_with_step_number_and_file_name()
    {
        var def = Def(T("kvpAccuracy", Step("Set up"), Step("Expose"), Step("Check", Picture)));
        var problem = Assert.Single(Codes(def, _ => false, "S410", "S411", "S412"));
        Assert.Equal("S410", problem.Code);
        Assert.Equal(ProblemSeverity.Error, problem.Severity);
        Assert.Equal("base", problem.Scope);
        Assert.Equal("kvpAccuracy", problem.TestId);
        Assert.Equal("Step 3 of 'kvpAccuracy' names a picture that is missing: 3fa2c9.png", problem.Message);
    }

    [Fact]
    public void S410_a_present_picture_is_fine()
    {
        var def = Def(T("kvpAccuracy", Step("Check", Picture)));
        var checkedPaths = new List<string>();
        Assert.Empty(Codes(def, p => { checkedPaths.Add(p); return true; }, "S410", "S411", "S412"));
        Assert.Equal(new[] { Picture }, checkedPaths);
    }

    [Fact]
    public void S410_is_not_checked_when_there_is_no_image_check()
    {
        var def = Def(T("kvpAccuracy", Step("Check", Picture)));
        Assert.Empty(Codes(def, null, "S410", "S411", "S412"));
    }

    [Fact]
    public void S410_a_picture_only_step_with_a_missing_picture_is_S410_not_S412()
    {
        var def = Def(T("a", Step(null, Picture)));
        var problem = Assert.Single(Codes(def, _ => false, "S410", "S412"));
        Assert.Equal("S410", problem.Code);
    }

    // S411

    [Fact]
    public void S411_a_test_with_no_steps_needs_at_least_one()
    {
        var def = Def(T("kvpAccuracy"), T("b", Step("Do it")));
        var problem = Assert.Single(Codes(def, null, "S411"));
        Assert.Equal(ProblemSeverity.Error, problem.Severity);
        Assert.Equal("base", problem.Scope);
        Assert.Equal("kvpAccuracy", problem.TestId);
        Assert.Equal("'kvpAccuracy' needs at least one walkthrough step", problem.Message);
    }

    [Fact]
    public void S411_applies_to_a_test_added_by_an_override_layer()
    {
        var def = Def(T("a", Step("Do it")));
        var layer = new OverrideLayer { Make = "Siemens" };
        layer.Ops.Add(new OverrideOp { Op = OverrideOp.Add, Test = T("extra") });
        def.Overrides.Add(layer);

        var problem = Assert.Single(Codes(def, null, "S411"));
        Assert.Equal("Siemens", problem.Scope);
        Assert.Equal("extra", problem.TestId);
        Assert.Equal("Siemens: 'extra' needs at least one walkthrough step", problem.Message);
    }

    [Fact]
    public void S411_an_untouched_base_test_is_not_repeated_in_a_layer()
    {
        var def = Def(T("a", Step("Do it")), T("b"));
        var layer = new OverrideLayer { Make = "Siemens" };
        layer.Ops.Add(new OverrideOp { Op = OverrideOp.Remove, Id = "a" });
        def.Overrides.Add(layer);

        var problem = Assert.Single(Codes(def, null, "S411"));
        Assert.Equal("base", problem.Scope);
        Assert.Equal("b", problem.TestId);
    }

    // S412

    [Fact]
    public void S412_a_step_with_neither_text_nor_picture()
    {
        var def = Def(T("kvpAccuracy", Step("Set up"), Step("   ", null, "A caption only")));
        var problem = Assert.Single(Codes(def, _ => true, "S410", "S411", "S412"));
        Assert.Equal("S412", problem.Code);
        Assert.Equal(ProblemSeverity.Error, problem.Severity);
        Assert.Equal("kvpAccuracy", problem.TestId);
        Assert.Equal("Step 2 of 'kvpAccuracy' has no text and no picture", problem.Message);
    }

    [Fact]
    public void S412_a_null_text_step_is_reported_and_a_blank_image_counts_as_no_picture()
    {
        var def = Def(T("a", Step(null), Step(null, " ")));
        var problems = Codes(def, _ => true, "S412");
        Assert.Equal(2, problems.Count);
        Assert.Contains("Step 1 of 'a'", problems[0].Message);
        Assert.Contains("Step 2 of 'a'", problems[1].Message);
    }

    [Fact]
    public void S412_a_picture_only_step_and_a_text_only_step_are_fine()
    {
        var def = Def(T("a", Step(null, Picture), Step("Just text")));
        Assert.Empty(Codes(def, _ => true, "S410", "S411", "S412"));
    }

    // Diff

    private static TestChange Only(SuiteDiffResult r) => Assert.Single(r.Changed);

    private static SuiteDefinition Two(params WalkthroughStep[] steps) => Def(T("a", steps));

    [Fact]
    public void Diff_a_changed_text_is_reported_by_position()
    {
        var r = SuiteDiff.Compare(Two(Step("One"), Step("Two"), Step("Three")), Two(Step("One"), Step("Two"), Step("Three, again")));
        var change = Assert.Single(Only(r).FieldChanges);
        Assert.Equal(new FieldChange("walkthrough.steps[3].text", "Three", "Three, again"), change);
        Assert.Equal("step 3: text changed", SuiteDiffResult.DescribeStepChange(change));
        Assert.Equal("1 changed (walkthrough 1)", r.Summary());
    }

    [Fact]
    public void Diff_a_changed_image_is_reported_by_position()
    {
        var r = SuiteDiff.Compare(Two(Step("One"), Step("Two", "TestSuites/images/old.png")), Two(Step("One"), Step("Two", "TestSuites/images/new.png")));
        var change = Assert.Single(Only(r).FieldChanges);
        Assert.Equal(new FieldChange("walkthrough.steps[2].image", "TestSuites/images/old.png", "TestSuites/images/new.png"), change);
        Assert.Equal("step 2: image changed", SuiteDiffResult.DescribeStepChange(change));
        Assert.Equal("1 changed (walkthrough 1)", r.Summary());
    }

    [Fact]
    public void Diff_a_picture_added_to_a_step_is_an_image_change()
    {
        var r = SuiteDiff.Compare(Two(Step("One")), Two(Step("One", Picture)));
        var change = Assert.Single(Only(r).FieldChanges);
        Assert.Equal(new FieldChange("walkthrough.steps[1].image", null, Picture), change);
    }

    [Fact]
    public void Diff_a_changed_caption_is_reported_by_position()
    {
        var r = SuiteDiff.Compare(Two(Step("One", Picture, "Before")), Two(Step("One", Picture, "After")));
        var change = Assert.Single(Only(r).FieldChanges);
        Assert.Equal(new FieldChange("walkthrough.steps[1].caption", "Before", "After"), change);
        Assert.Equal("step 1: caption changed", SuiteDiffResult.DescribeStepChange(change));
    }

    [Fact]
    public void Diff_text_image_and_caption_of_one_step_are_reported_separately()
    {
        var r = SuiteDiff.Compare(Two(Step("One", "a.png", "x")), Two(Step("Uno", "b.png", "y")));
        var paths = Only(r).FieldChanges.Select(f => f.Path).ToList();
        Assert.Equal(new[] { "walkthrough.steps[1].text", "walkthrough.steps[1].image", "walkthrough.steps[1].caption" }, paths);
        Assert.Equal("1 changed (walkthrough 1)", r.Summary());
    }

    [Fact]
    public void Diff_an_added_step_is_reported_with_its_number()
    {
        var r = SuiteDiff.Compare(Two(Step("One"), Step("Two")), Two(Step("One"), Step("Two"), Step("Three")));
        var changes = Only(r).FieldChanges.ToDictionary(f => f.Path);
        Assert.Equal(new FieldChange("walkthrough.steps[3]", null, "Three"), changes["walkthrough.steps[3]"]);
        Assert.Equal("step 3 added", SuiteDiffResult.DescribeStepChange(changes["walkthrough.steps[3]"]));
        Assert.Equal(new FieldChange("walkthrough.steps", "[One, Two]", "[One, Two, Three]"), changes["walkthrough.steps"]);
        Assert.Equal("1 changed (walkthrough 1)", r.Summary());
    }

    [Fact]
    public void Diff_a_removed_step_is_reported_with_its_number()
    {
        var r = SuiteDiff.Compare(Two(Step("One"), Step("Two"), Step(null, Picture)), Two(Step("One"), Step("Two")));
        var changes = Only(r).FieldChanges.ToDictionary(f => f.Path);
        Assert.Equal(new FieldChange("walkthrough.steps[3]", "3fa2c9.png", null), changes["walkthrough.steps[3]"]);
        Assert.Equal("step 3 removed", SuiteDiffResult.DescribeStepChange(changes["walkthrough.steps[3]"]));
        Assert.Equal("1 changed (walkthrough 1)", r.Summary());
    }

    [Fact]
    public void Diff_a_test_with_changes_in_several_steps_counts_once_under_walkthrough()
    {
        var r = SuiteDiff.Compare(Two(Step("One"), Step("Two")), Two(Step("Uno"), Step("Two", Picture, "Cap")));
        Assert.True(Only(r).FieldChanges.Count >= 3);
        Assert.Equal("1 changed (walkthrough 1)", r.Summary());
    }

    [Fact]
    public void Diff_identical_steps_have_no_changes()
    {
        var r = SuiteDiff.Compare(Two(Step("One", Picture, "Cap")), Two(Step("One", Picture, "Cap")));
        Assert.True(r.IsEmpty);
    }

    [Fact]
    public void DescribeStepChange_is_null_for_other_paths()
    {
        Assert.Null(SuiteDiffResult.DescribeStepChange(new FieldChange("walkthrough.steps", "[]", "[One]")));
        Assert.Null(SuiteDiffResult.DescribeStepChange(new FieldChange("walkthrough.purpose", null, "x")));
    }
}
