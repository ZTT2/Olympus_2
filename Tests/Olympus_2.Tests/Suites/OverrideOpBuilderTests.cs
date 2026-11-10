using System;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Olympus_2.Models.Testing.Suites;
using Xunit;

namespace Olympus_2.Tests.Suites;

/// <summary>Deriving the override op from a base test and an edited test (Stage B spec §8.2).</summary>
public class OverrideOpBuilderTests
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private static string S(SuiteTest t) => JsonSerializer.Serialize(t, Json);

    private static SuiteTest Copy(SuiteTest t) => JsonSerializer.Deserialize<SuiteTest>(S(t), Json)!;

    private static SuiteTest T(string id = "t1") => new()
    {
        Id = id, Name = "Test " + id, Section = "General", Decimals = 2, Formula = "{a}",
        Inputs = { new SuiteInput { Id = "a", Label = "A", Nominal = 1 }, new SuiteInput { Id = "b", Label = "B", Unit = "mm" } },
        Limits = new SuiteLimits { Min = "0", Max = "5" }
    };

    private static SuiteTest Resolved(SuiteTest? baseTest, SuiteTest? edited, string? after, string id)
    {
        var def = new SuiteDefinition();
        def.Tests.Add(T("t0"));
        if (baseTest != null) def.Tests.Add(Copy(baseTest));
        var op = OverrideOpBuilder.Derive(baseTest, edited, after);
        var layer = new OverrideLayer { Make = "M" };
        if (op != null) layer.Ops.Add(op);
        def.Overrides.Add(layer);
        var resolved = SuiteResolver.Resolve(def, "M", null);
        Assert.Empty(resolved.Problems);
        return resolved.Tests.Select(t => t.Test).FirstOrDefault(t => t.Id == id)!;
    }

    [Fact]
    public void Equal_tests_give_no_op()
    {
        Assert.Null(OverrideOpBuilder.Derive(T(), T(), null));
        Assert.Null(OverrideOpBuilder.Derive(null, null, null));
    }

    [Fact]
    public void Same_id_and_kind_with_different_fields_gives_the_smallest_patch()
    {
        var edited = T();
        edited.Decimals = 4;
        var op = OverrideOpBuilder.Derive(T(), edited, null)!;
        Assert.Equal(OverrideOp.Patch, op.Op);
        Assert.Equal("t1", op.Id);
        Assert.Equal(new[] { "decimals" }, op.Set!.Select(p => p.Key).ToArray());
    }

    [Fact]
    public void Patch_keys_inputs_by_id_and_nulls_removed_fields()
    {
        var edited = T();
        edited.Inputs[0].Nominal = null;
        edited.Inputs.RemoveAt(1);
        edited.Limits!.Max = null;
        var op = OverrideOpBuilder.Derive(T(), edited, null)!;
        var inputs = op.Set!["inputs"]!.AsObject();
        Assert.Null(inputs["b"]);
        Assert.True(inputs.ContainsKey("b"));
        Assert.Null(inputs["a"]!["nominal"]);
        Assert.True(inputs["a"]!.AsObject().ContainsKey("nominal"));
        Assert.True(op.Set["limits"]!.AsObject().ContainsKey("max"));
    }

    [Fact]
    public void A_different_kind_gives_replace()
    {
        var edited = T();
        edited.Kind = SuiteTest.Checklist;
        edited.Formula = null;
        var op = OverrideOpBuilder.Derive(T(), edited, null)!;
        Assert.Equal(OverrideOp.Replace, op.Op);
        Assert.Equal("t1", op.Id);
        Assert.Equal(SuiteTest.Checklist, op.Test!.Kind);
    }

    [Fact]
    public void An_absent_edited_test_gives_remove()
    {
        var op = OverrideOpBuilder.Derive(T(), null, null)!;
        Assert.Equal(OverrideOp.Remove, op.Op);
        Assert.Equal("t1", op.Id);
    }

    [Fact]
    public void An_absent_base_test_gives_add_with_after()
    {
        var op = OverrideOpBuilder.Derive(null, T("n1"), "t0")!;
        Assert.Equal(OverrideOp.Add, op.Op);
        Assert.Equal("t0", op.After);
        Assert.Equal("n1", op.Test!.Id);
    }

    [Fact]
    public void Resolving_base_plus_derived_op_gives_the_edited_test_for_generated_pairs()
    {
        var rnd = new Random(20261109);
        for (var i = 0; i < 300; i++)
        {
            var b = T();
            var e = Copy(b);
            if (rnd.Next(3) == 0) e.Name = "Renamed " + rnd.Next(100);
            if (rnd.Next(3) == 0) e.Decimals = rnd.Next(6);
            if (rnd.Next(3) == 0) e.Criteria = rnd.Next(2) == 0 ? null : "Within " + rnd.Next(10);
            if (rnd.Next(3) == 0) e.Formula = rnd.Next(2) == 0 ? null : "{a} * " + rnd.Next(1, 9);
            if (rnd.Next(3) == 0) e.Limits = rnd.Next(2) == 0 ? null : new SuiteLimits { Min = rnd.Next(2) == 0 ? null : "1", Pass = rnd.Next(2) == 0 ? null : "{a} > 0" };
            if (rnd.Next(3) == 0) e.Inputs[0].Nominal = rnd.Next(2) == 0 ? null : rnd.Next(1, 100);
            if (rnd.Next(4) == 0) e.Inputs.RemoveAt(rnd.Next(e.Inputs.Count));
            if (rnd.Next(4) == 0) e.Inputs.Add(new SuiteInput { Id = "n" + rnd.Next(5), Label = "New", Unit = "x" });
            if (rnd.Next(4) == 0) e.Inputs.Reverse();
            if (rnd.Next(5) == 0) { e.Kind = SuiteTest.Checklist; e.Formula = null; }

            Assert.Equal(S(e), S(Resolved(b, e, null, "t1")));
        }

        var added = T("n1");
        Assert.Equal(S(added), S(Resolved(null, added, "t0", "n1")));
        Assert.Null(Resolved(T(), null, null, "t1"));
    }
}
