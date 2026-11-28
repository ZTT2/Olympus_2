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

    // ------------------------------------------------------------------ stored op text (WP-64 characterisation)

    /// <summary>
    /// The stored text of every derived op for generated pairs that reach every op kind (add, remove, replace, patch with nested
    /// objects, removed fields, case-only id and kind changes, keyed inputs and inputOrder). An override op is stored override JSON,
    /// so this text is pinned: a refactor of the builder must give it byte for byte.
    /// </summary>
    [Fact]
    public void Stored_op_text_for_generated_pairs_is_unchanged()
    {
        var rnd = new Random(20261127);
        var kinds = new System.Collections.Generic.HashSet<string>();
        var text = new System.Text.StringBuilder();
        for (var i = 0; i < 500; i++)
        {
            var b = rnd.Next(10) == 0 ? null : Varied(rnd, T());
            var e = rnd.Next(10) == 0 ? null : Varied(rnd, b is null ? T("n1") : Copy(b));
            var op = OverrideOpBuilder.Derive(b, e, rnd.Next(2) == 0 ? null : "t0");
            if (op is null) { text.Append("none\n"); continue; }
            kinds.Add(op.Op);
            var stored = new SuiteDefinition { Overrides = { new OverrideLayer { Make = "M", Ops = { op } } } };
            text.Append(stored.ToJson()).Append('\n');
        }
        Assert.Equal(4, kinds.Count);
        Assert.Equal("CBCA5CA7299E32DAF417CC37C99959B0CA79E14559A2827561E600EA2C93071F", Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text.ToString()))));
    }

    private static SuiteTest Varied(Random rnd, SuiteTest e)
    {
        if (rnd.Next(12) == 0) e.Id = e.Id.ToUpperInvariant();
        if (rnd.Next(12) == 0) e.Kind = e.Kind.ToUpperInvariant();
        if (rnd.Next(10) == 0) { e.Kind = SuiteTest.Checklist; e.Formula = null; }
        if (rnd.Next(3) == 0) e.Name = "Renamed " + rnd.Next(4);
        if (rnd.Next(3) == 0) e.Decimals = rnd.Next(4);
        if (rnd.Next(4) == 0) e.Reference = rnd.Next(2) == 0 ? null : "Ref " + rnd.Next(3);
        if (rnd.Next(4) == 0) e.Formula = rnd.Next(2) == 0 ? null : "{a} * " + rnd.Next(1, 4);
        if (rnd.Next(5) == 0) e.When = rnd.Next(2) == 0 ? null : "{a} > " + rnd.Next(2);
        if (rnd.Next(3) == 0)
            e.Limits = rnd.Next(3) == 0 ? null : new SuiteLimits { Min = rnd.Next(2) == 0 ? null : "1", Max = rnd.Next(2) == 0 ? null : "5", Pass = rnd.Next(2) == 0 ? null : "{a} > 0" };
        if (rnd.Next(4) == 0) e.Sample = rnd.Next(3) == 0 ? null : new SuiteSample { Spread = rnd.Next(1, 3) / 10.0, Absolute = rnd.Next(2) == 0 };
        if (rnd.Next(4) == 0) e.Walkthrough.Purpose = rnd.Next(2) == 0 ? null : "Purpose " + rnd.Next(2);
        if (rnd.Next(4) == 0) e.Walkthrough.Steps.Add(new Olympus_2.Models.Testing.WalkthroughStep { Text = "Step " + rnd.Next(3) });
        if (rnd.Next(5) == 0) e.PreviousIds = rnd.Next(2) == 0 ? null : new() { "old" + rnd.Next(2) };
        if (e.Inputs.Count > 0 && rnd.Next(3) == 0) e.Inputs[0].Nominal = rnd.Next(2) == 0 ? null : rnd.Next(1, 5);
        if (e.Inputs.Count > 0 && rnd.Next(4) == 0)
            e.Inputs[^1].Dicom = rnd.Next(2) == 0 ? null : new System.Text.Json.Nodes.JsonObject { ["tag"] = "x" + rnd.Next(2), ["n"] = rnd.Next(2) };
        if (e.Inputs.Count > 0 && rnd.Next(5) == 0) e.Inputs.RemoveAt(rnd.Next(e.Inputs.Count));
        if (rnd.Next(5) == 0) e.Inputs.Add(new SuiteInput { Id = "n" + rnd.Next(3), Label = "New" });
        if (rnd.Next(5) == 0) e.Inputs.Reverse();
        if (e.Inputs.Count > 0 && rnd.Next(10) == 0) e.Inputs[0].Id = e.Inputs[0].Id.ToUpperInvariant();
        return e;
    }
}
