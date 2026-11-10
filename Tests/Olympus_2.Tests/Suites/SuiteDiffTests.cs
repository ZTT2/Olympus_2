using System.Text.Json.Nodes;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Xunit;

namespace Olympus_2.Tests.Suites;

/// <summary>Version diff and release diff (spec §7).</summary>
public class SuiteDiffTests
{
    private static SuiteTest T(string id, string? formula = "1", string section = "General", string name = "") => new()
    {
        Id = id,
        Name = name.Length == 0 ? id.ToUpperInvariant() : name,
        Section = section,
        Formula = formula,
        Inputs = { new SuiteInput { Id = "kv80", Label = "At 80", Nominal = 80 } }
    };

    private static SuiteDefinition D(params SuiteTest[] tests)
    {
        var d = new SuiteDefinition();
        d.Tests.AddRange(tests);
        return d;
    }

    private static SuiteDiffResult Diff(SuiteDefinition a, SuiteDefinition b) => SuiteDiff.Compare(a, b);

    private static TestChange Only(SuiteDiffResult r) => Assert.Single(r.Changed);

    [Fact]
    public void Identical_definitions_have_no_changes()
    {
        var r = Diff(D(T("a"), T("b")), D(T("a"), T("b")));
        Assert.True(r.IsEmpty);
        Assert.Equal("No changes", r.Summary());
        Assert.Equal(0, r.FormattingOnlyCount);
    }

    [Fact]
    public void Added_and_removed_tests_carry_id_name_and_section()
    {
        var r = Diff(D(T("a"), T("b", section: "Tube", name: "Bee")), D(T("a"), T("c", section: "Gen", name: "Sea")));
        Assert.Equal(new TestRef("c", "Sea", "Gen"), Assert.Single(r.Added));
        Assert.Equal(new TestRef("b", "Bee", "Tube"), Assert.Single(r.Removed));
        Assert.Empty(r.Changed);
        Assert.Equal("1 added, 1 removed", r.Summary());
    }

    [Fact]
    public void Swapping_the_sides_mirrors_added_and_removed()
    {
        var a = D(T("a"), T("b"));
        var b = D(T("a"), T("c"));
        var ab = Diff(a, b);
        var ba = Diff(b, a);
        Assert.Equal("c", Assert.Single(ab.Added).Id);
        Assert.Equal("b", Assert.Single(ab.Removed).Id);
        Assert.Equal("b", Assert.Single(ba.Added).Id);
        Assert.Equal("c", Assert.Single(ba.Removed).Id);
    }

    [Fact]
    public void Name_section_kind_reference_criteria_unit_and_decimals_are_reported_with_old_and_new()
    {
        var x = T("a");
        var y = T("a", name: "New", section: "Tube");
        y.Kind = SuiteTest.Checklist;
        y.Reference = "AAPM 74";
        y.Criteria = "Within 5 %";
        y.ResultUnit = "%";
        y.Decimals = 3;
        var c = Only(Diff(D(x), D(y)));
        var by = c.FieldChanges.ToDictionary(f => f.Path);
        Assert.Equal(new FieldChange("name", "A", "New"), by["name"]);
        Assert.Equal(new FieldChange("section", "General", "Tube"), by["section"]);
        Assert.Equal(new FieldChange("kind", "numeric", "checklist"), by["kind"]);
        Assert.Equal(new FieldChange("reference", null, "AAPM 74"), by["reference"]);
        Assert.Equal(new FieldChange("criteria", null, "Within 5 %"), by["criteria"]);
        Assert.Equal(new FieldChange("resultUnit", null, "%"), by["resultUnit"]);
        Assert.Equal(new FieldChange("decimals", "2", "3"), by["decimals"]);
        Assert.Equal(7, c.FieldChanges.Count);
    }

    [Fact]
    public void Formula_change_is_reported()
    {
        var c = Only(Diff(D(T("a", "{kv80} + 1")), D(T("a", "{kv80} + 2"))));
        Assert.Equal(new FieldChange("formula", "{kv80} + 1", "{kv80} + 2"), Assert.Single(c.FieldChanges));
    }

    [Fact]
    public void Whitespace_only_formula_edit_is_formatting_only()
    {
        var r = Diff(D(T("a", "{kv80}+1")), D(T("a", "  {kv80}   +   1 ")));
        Assert.True(r.IsEmpty);
        Assert.Equal(1, r.FormattingOnlyCount);
    }

    [Fact]
    public void Five_and_five_point_zero_are_equal()
    {
        var a = D(T("a", "{kv80} * 5"));
        a.Tests[0].Limits = new SuiteLimits { Max = "5" };
        var b = D(T("a", "{kv80} * 5.0"));
        b.Tests[0].Limits = new SuiteLimits { Max = "5.0" };
        var r = Diff(a, b);
        Assert.True(r.IsEmpty);
        Assert.Equal(2, r.FormattingOnlyCount);
    }

    [Fact]
    public void Limits_min_max_and_pass_are_reported_separately()
    {
        var a = D(T("a"));
        a.Tests[0].Limits = new SuiteLimits { Min = "-5", Max = "5" };
        var b = D(T("a"));
        b.Tests[0].Limits = new SuiteLimits { Min = "-4", Max = "5", Pass = "{kv80} > 1" };
        var c = Only(Diff(a, b));
        Assert.Equal(new[]
        {
            new FieldChange("limits.min", "-5", "-4"),
            new FieldChange("limits.pass", null, "{kv80} > 1")
        }, c.FieldChanges);
    }

    [Fact]
    public void Moved_test_reports_position_and_neighbours_are_untouched()
    {
        var r = Diff(D(T("x"), T("y"), T("z")), D(T("y"), T("z"), T("x")));
        var c = Only(r);
        Assert.Equal("x", c.Id);
        Assert.Equal(new FieldChange("position", "1", "3"), Assert.Single(c.FieldChanges));
        Assert.Equal("1 changed (other 1)", r.Summary());
    }

    [Fact]
    public void Dependants_change_when_a_cross_test_reference_is_added()
    {
        var a = D(T("ctdiW"), T("pitchCheck", "1"));
        var b = D(T("ctdiW"), T("pitchCheck", "{test.ctdiW.result} * 2"));
        var r = Diff(a, b);
        var c = Only(r);
        Assert.Equal("pitchCheck", c.Id);
        Assert.Equal(new FieldChange("formula", "1", "{test.ctdiW.result} * 2"), c.FieldChanges[0]);
        Assert.Equal(new FieldChange("dependsOn", "[]", "[ctdiW]"), c.FieldChanges[1]);
        Assert.Equal("1 changed (formula 1, references 1)", r.Summary());
    }

    [Fact]
    public void Input_changes_are_keyed_by_input_id()
    {
        var a = D(T("a"));
        var b = D(T("a"));
        b.Tests[0].Inputs[0].Nominal = 81;
        var c = Only(Diff(a, b));
        Assert.Equal(new FieldChange("inputs[kv80].nominal", "80", "81"), Assert.Single(c.FieldChanges));
    }

    [Fact]
    public void Inputs_added_removed_and_reordered_are_reported()
    {
        var a = D(T("a"));
        a.Tests[0].Inputs.Add(new SuiteInput { Id = "kv100", Label = "At 100" });
        a.Tests[0].Inputs.Add(new SuiteInput { Id = "old", Label = "Old one" });
        var b = D(T("a"));
        b.Tests[0].Inputs.Insert(0, new SuiteInput { Id = "kv100", Label = "At 100" });
        b.Tests[0].Inputs.Add(new SuiteInput { Id = "kv120", Label = "At 120" });
        var c = Only(Diff(a, b));
        Assert.Equal(new[]
        {
            new FieldChange("inputs[kv120]", null, "At 120"),
            new FieldChange("inputs[old]", "Old one", null),
            new FieldChange("inputs.order", "[kv80, kv100]", "[kv100, kv80]")
        }, c.FieldChanges);
    }

    [Fact]
    public void Walkthrough_manufacturer_notes_and_sample_are_reported()
    {
        var a = D(T("a"));
        var b = D(T("a"));
        b.Tests[0].Walkthrough.Purpose = "Check kVp";
        b.Tests[0].Walkthrough.Steps.Add(new WalkthroughStep { Text = "Expose" });
        b.Tests[0].Walkthrough.ManufacturerNotes.Add(new ManufacturerNote { Make = "Siemens", Model = "Ysio", Note = "Use service mode" });
        b.Tests[0].Sample = new SuiteSample { Spread = 0.1 };
        var paths = Only(Diff(a, b)).FieldChanges.ToDictionary(f => f.Path);
        Assert.Equal(new FieldChange("walkthrough.purpose", null, "Check kVp"), paths["walkthrough.purpose"]);
        Assert.Equal(new FieldChange("walkthrough.steps", "[]", "[Expose]"), paths["walkthrough.steps"]);
        Assert.Equal(new FieldChange("manufacturerNotes", "[]", "[Siemens Ysio: Use service mode]"), paths["manufacturerNotes"]);
        Assert.Equal(new FieldChange("sample.spread", null, "0.1"), paths["sample.spread"]);
        Assert.Equal(new FieldChange("sample.scale", null, "1"), paths["sample.scale"]);
    }

    [Fact]
    public void Header_changes_cover_equipment_notes_and_constants()
    {
        var a = new SuiteDefinition();
        a.Constants.Add(new SuiteConstant { Id = "gone", Value = 1 });
        a.Constants.Add(new SuiteConstant { Id = "k", Value = 30.5 });
        var b = new SuiteDefinition();
        b.Equipment.Add("Dosimeter");
        b.GeneralNotes.Add("Warm up");
        b.Constants.Add(new SuiteConstant { Id = "k", Value = 31 });
        b.Constants.Add(new SuiteConstant { Id = "new", Value = 2 });
        var r = Diff(a, b);
        Assert.Equal(new[]
        {
            new FieldChange("equipment", "[]", "[Dosimeter]"),
            new FieldChange("generalNotes", "[]", "[Warm up]"),
            new FieldChange("constants[new]", null, "2"),
            new FieldChange("constants[gone]", "1", null),
            new FieldChange("constants[k].value", "30.5", "31")
        }, r.HeaderChanges);
        Assert.Equal("header changed", r.Summary());
    }

    private static OverrideLayer Layer(string make, string? model, params OverrideOp[] ops)
    {
        var l = new OverrideLayer { Make = make, Model = model };
        l.Ops.AddRange(ops);
        return l;
    }

    private static OverrideOp Patch(string id, string max) => new()
    {
        Op = OverrideOp.Patch,
        Id = id,
        Set = new JsonObject { ["limits"] = new JsonObject { ["max"] = max } }
    };

    [Fact]
    public void Override_layers_added_and_removed_are_matched_case_insensitively()
    {
        var a = D(T("a"));
        a.Overrides.Add(Layer("Siemens", null));
        a.Overrides.Add(Layer("GE", "Revolution"));
        var b = D(T("a"));
        b.Overrides.Add(Layer("SIEMENS", null));
        b.Overrides.Add(Layer("Philips", null));
        var r = Diff(a, b);
        Assert.Equal(new[]
        {
            new OverrideChange("GE", "Revolution", "removed", Array.Empty<FieldChange>()),
            new OverrideChange("Philips", null, "added", Array.Empty<FieldChange>())
        }, r.OverrideChanges);
        Assert.Equal("overrides: GE Revolution removed, Philips added", r.Summary());
    }

    [Fact]
    public void Override_ops_are_matched_by_target_and_report_patch_paths()
    {
        var a = D(T("a"), T("b"), T("c"));
        a.Overrides.Add(Layer("Siemens", null, Patch("a", "4"), Patch("b", "1")));
        var b = D(T("a"), T("b"), T("c"));
        b.Overrides.Add(Layer("Siemens", null, Patch("a", "3"), Patch("c", "2")));
        var r = Diff(a, b);
        var o = Assert.Single(r.OverrideChanges);
        Assert.Equal("changed", o.Kind);
        Assert.Equal(new[]
        {
            new FieldChange("ops[c]", null, "patch"),
            new FieldChange("ops[b]", "patch", null),
            new FieldChange("ops[a].set.limits.max", "4", "3")
        }, o.Changes);
        Assert.Equal("overrides: Siemens changed", r.Summary());
    }

    [Fact]
    public void Summary_matches_the_spec_example()
    {
        var a = D(T("f", "1"), T("l1"), T("l2"), T("r", "1"), T("gone"));
        var b = D(T("f", "2"), T("l1"), T("l2"), T("r", "1"), T("n1"), T("n2"));
        a.Tests[1].Limits = new SuiteLimits { Max = "1" };
        b.Tests[1].Limits = new SuiteLimits { Max = "2" };
        a.Tests[2].Limits = new SuiteLimits { Min = "1" };
        b.Tests[2].Limits = new SuiteLimits { Min = "2" };
        b.Tests[3].Reference = "AAPM 74";
        a.Overrides.Add(Layer("Siemens", null, Patch("f", "1")));
        b.Overrides.Add(Layer("Siemens", null, Patch("f", "2")));
        Assert.Equal("2 added, 1 removed, 4 changed (formula 1, limits 2, references 1); overrides: Siemens changed", Diff(a, b).Summary());
    }

    [Fact]
    public void Release_diff_lists_added_removed_and_changed_modalities()
    {
        var a = new List<ReleaseItem>
        {
            new() { Modality = "CT", SuiteVersionId = 1 },
            new() { Modality = "MRI", SuiteVersionId = 2 },
            new() { Modality = "X-Ray (Room)", SuiteVersionId = 3 }
        };
        var b = new List<ReleaseItem>
        {
            new() { Modality = "CT", SuiteVersionId = 1 },
            new() { Modality = "ct-extra", SuiteVersionId = 9 },
            new() { Modality = "X-Ray (Room)", SuiteVersionId = 4 }
        };
        Assert.Equal(new[]
        {
            new ReleaseItemChange("ct-extra", null, 9),
            new ReleaseItemChange("MRI", 2, null),
            new ReleaseItemChange("X-Ray (Room)", 3, 4)
        }, ReleaseDiff.Compare(a, b));
        Assert.Empty(ReleaseDiff.Compare(a, a));
    }
}
