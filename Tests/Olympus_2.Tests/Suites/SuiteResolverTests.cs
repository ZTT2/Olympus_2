using System.Text.Json.Nodes;
using Olympus_2.Models.Testing.Suites;
using Xunit;

namespace Olympus_2.Tests.Suites;

/// <summary>Override layers applied to a suite definition: ops, origins, ordering and problems (spec §3).</summary>
public class SuiteResolverTests
{
    private static SuiteTest T(string id, string section = "Alpha", string? label = null) => new()
    {
        Id = id, Name = id.ToUpperInvariant(), Section = section,
        Inputs = new() { new SuiteInput { Id = "kv80", Label = "At 80", Nominal = 80 }, new SuiteInput { Id = "kv60", Label = "At 60", Nominal = 60 } },
        Limits = new SuiteLimits { Min = "1", Max = "5" },
        Decimals = 3
    };

    private static SuiteDefinition Def(params OverrideLayer[] layers)
    {
        var d = new SuiteDefinition
        {
            Equipment = { "Meter" }, GeneralNotes = { "Note" },
            Constants = { new SuiteConstant { Id = "c", Value = 2 } },
            Tests = { T("a1"), T("a2"), T("b1", "Beta"), T("a3") }
        };
        d.Overrides.AddRange(layers);
        return d;
    }

    private static OverrideLayer Layer(string make, string? model, params OverrideOp[] ops) =>
        new() { Make = make, Model = model, Ops = ops.ToList() };

    private static OverrideOp Patch(string id, string json) => new() { Op = OverrideOp.Patch, Id = id, Set = JsonNode.Parse(json)!.AsObject() };
    private static OverrideOp Remove(string id) => new() { Op = OverrideOp.Remove, Id = id };
    private static OverrideOp Add(SuiteTest t, string? after = null) => new() { Op = OverrideOp.Add, Test = t, After = after };

    private static string[] Ids(ResolvedSuite s) => s.Tests.Select(t => t.Test.Id).ToArray();

    [Fact]
    public void NoLayerMatching_LeavesBaseUnchanged()
    {
        var r = SuiteResolver.Resolve(Def(Layer("Siemens", null, Remove("a1"))), "GE", "X");
        Assert.Equal(new[] { "a1", "a2", "b1", "a3" }, Ids(r));
        Assert.All(r.Tests, t => Assert.Equal(ResolvedOrigin.Base, t.Origin));
        Assert.Equal("base", r.Scope);
        Assert.Empty(r.Problems);
        Assert.Equal(new[] { "Meter" }, r.Equipment);
        Assert.Equal(new[] { "Note" }, r.GeneralNotes);
        Assert.Single(r.Constants);
    }

    [Fact]
    public void MakeMatch_IsCaseAndWhitespaceInsensitive()
    {
        var r = SuiteResolver.Resolve(Def(Layer("Siemens", null, Remove("a1"))), "  siemens ", null);
        Assert.Equal(new[] { "a2", "b1", "a3" }, Ids(r));
        Assert.Equal("Siemens", r.Scope);
        var r2 = SuiteResolver.Resolve(Def(Layer("Ysio  Max Co", null, Remove("a1"))), " ysio   MAX co", null);
        Assert.Equal(3, r2.Tests.Count);
    }

    [Fact]
    public void Remove_DropsTest()
    {
        var r = SuiteResolver.ResolveLayers(Def(), Layer("S", null, Remove("a2")), null);
        Assert.Equal(new[] { "a1", "b1", "a3" }, Ids(r));
    }

    [Fact]
    public void Replace_KeepsPositionAndSetsOriginMake()
    {
        var replacement = T("a2");
        replacement.Name = "Replaced";
        var r = SuiteResolver.ResolveLayers(Def(), Layer("S", null, new OverrideOp { Op = OverrideOp.Replace, Id = "a2", Test = replacement }), null);
        Assert.Equal(new[] { "a1", "a2", "b1", "a3" }, Ids(r));
        Assert.Equal("Replaced", r.Find("a2")!.Test.Name);
        Assert.Equal(ResolvedOrigin.Make, r.Find("a2")!.Origin);
        Assert.Equal(ResolvedOrigin.Base, r.Find("a1")!.Origin);
    }

    [Fact]
    public void Add_NullAfter_GoesToEndOfSection()
    {
        var r = SuiteResolver.ResolveLayers(Def(), Layer("S", null, Add(T("a9"))), null);
        Assert.Equal(new[] { "a1", "a2", "a3", "a9", "b1" }.Length, r.Tests.Count);
        Assert.Equal(new[] { "a1", "a2", "b1", "a3", "a9" }, Ids(r));
        Assert.Equal(ResolvedOrigin.Make, r.Find("a9")!.Origin);
    }

    [Fact]
    public void Add_NewSection_GoesToEndOfSuite()
    {
        var r = SuiteResolver.ResolveLayers(Def(), Layer("S", null, Add(T("g1", "Gamma"))), null);
        Assert.Equal(new[] { "a1", "a2", "b1", "a3", "g1" }, Ids(r));
    }

    [Fact]
    public void Add_After_InsertsRightAfter()
    {
        var r = SuiteResolver.ResolveLayers(Def(), Layer("S", null, Add(T("a9"), "a1")), null);
        Assert.Equal(new[] { "a1", "a9", "a2", "b1", "a3" }, Ids(r));
    }

    [Fact]
    public void Add_AfterInOtherSection_IsS407()
    {
        var r = SuiteResolver.ResolveLayers(Def(), Layer("S", null, Add(T("a9"), "b1")), null);
        var p = Assert.Single(r.Problems);
        Assert.Equal("S407", p.Code);
        Assert.Equal("'after' names a test in section Beta; the added test is in Alpha", p.Message);
        Assert.Equal("S", p.Scope);
        Assert.Equal(new[] { "a1", "a2", "b1", "a3" }, Ids(r));
    }

    [Fact]
    public void Add_ExistingId_IsS403()
    {
        var r = SuiteResolver.ResolveLayers(Def(), Layer("S", null, Add(T("a2"))), null);
        Assert.Equal("S403", Assert.Single(r.Problems).Code);
        Assert.Equal(4, r.Tests.Count);
    }

    [Fact]
    public void Op_OnMissingTarget_IsS401_AndSkipped()
    {
        var r = SuiteResolver.ResolveLayers(Def(), Layer("S", null, Remove("zz"), Patch("yy", "{\"decimals\":1}")), null);
        Assert.Equal(new[] { "S401", "S401" }, r.Problems.Select(p => p.Code).ToArray());
        Assert.Equal(4, r.Tests.Count);
    }

    [Fact]
    public void ModelLayer_TargetRemovedByMakeLayer_IsS401()
    {
        var r = SuiteResolver.Resolve(Def(Layer("S", null, Remove("a1")), Layer("S", "M", Patch("a1", "{\"decimals\":1}"))), "S", "M");
        var p = Assert.Single(r.Problems);
        Assert.Equal("S401", p.Code);
        Assert.Equal("S / M", p.Scope);
    }

    [Fact]
    public void TwoOpsOnOneId_SecondIsS402()
    {
        var r = SuiteResolver.ResolveLayers(Def(), Layer("S", null, Patch("a1", "{\"decimals\":1}"), Remove("a1")), null);
        Assert.Equal("S402", Assert.Single(r.Problems).Code);
        Assert.Equal(1, r.Find("a1")!.Test.Decimals);
    }

    [Fact]
    public void MakeAndModel_ModelOnTopOfMake_WithOrigins()
    {
        var def = Def(
            Layer("S", null, Patch("a1", "{\"decimals\":1}"), Remove("a2")),
            Layer("S", "M", Patch("a1", "{\"decimals\":4}"), Patch("a3", "{\"decimals\":5}")));
        var r = SuiteResolver.Resolve(def, "s", " m ");
        Assert.Equal("S / M", r.Scope);
        Assert.Equal(new[] { "a1", "b1", "a3" }, Ids(r));
        Assert.Equal(4, r.Find("a1")!.Test.Decimals);
        Assert.Equal(ResolvedOrigin.Model, r.Find("a1")!.Origin);
        Assert.Equal(ResolvedOrigin.Model, r.Find("a3")!.Origin);
        Assert.Equal(ResolvedOrigin.Base, r.Find("b1")!.Origin);

        var makeOnly = SuiteResolver.Resolve(def, "S", "Other");
        Assert.Equal(1, makeOnly.Find("a1")!.Test.Decimals);
        Assert.Equal(ResolvedOrigin.Make, makeOnly.Find("a1")!.Origin);
        Assert.Equal(3, makeOnly.Tests.Count);
    }

    [Fact]
    public void Patch_NullRemovesField_RevertsToDefault()
    {
        var r = SuiteResolver.ResolveLayers(Def(), Layer("S", null, Patch("a1", "{\"decimals\":null,\"limits\":{\"min\":null},\"name\":\"New\"}")), null);
        var t = r.Find("a1")!.Test;
        Assert.Equal(2, t.Decimals);
        Assert.Null(t.Limits!.Min);
        Assert.Equal("5", t.Limits.Max);
        Assert.Equal("New", t.Name);
        Assert.Equal(ResolvedOrigin.Make, r.Find("a1")!.Origin);
    }

    [Fact]
    public void Patch_NestedLimits_MergeKeepsMin()
    {
        var r = SuiteResolver.ResolveLayers(Def(), Layer("S", null, Patch("a1", "{\"limits\":{\"max\":\"4\"}}")), null);
        Assert.Equal("1", r.Find("a1")!.Test.Limits!.Min);
        Assert.Equal("4", r.Find("a1")!.Test.Limits!.Max);
    }

    [Fact]
    public void Patch_InputsKeyed_MergeAppendRemove()
    {
        var set = "{\"inputs\":{\"kv80\":{\"nominal\":81},\"kv150\":{\"label\":\"At 150\",\"unit\":\"kVp\",\"nominal\":150},\"kv60\":null}}";
        var r = SuiteResolver.ResolveLayers(Def(), Layer("S", null, Patch("a1", set)), null);
        var inputs = r.Find("a1")!.Test.Inputs;
        Assert.Equal(new[] { "kv80", "kv150" }, inputs.Select(i => i.Id).ToArray());
        Assert.Equal(81, inputs[0].Nominal);
        Assert.Equal("At 80", inputs[0].Label);
        Assert.Equal("At 150", inputs[1].Label);
        Assert.Equal("kVp", inputs[1].Unit);
        Assert.Equal(150, inputs[1].Nominal);
    }

    [Fact]
    public void Patch_InputOrder_Reorders()
    {
        var set = "{\"inputs\":{\"kv150\":{\"label\":\"At 150\"}},\"inputOrder\":[\"kv150\",\"kv60\",\"kv80\"]}";
        var r = SuiteResolver.ResolveLayers(Def(), Layer("S", null, Patch("a1", set)), null);
        Assert.Equal(new[] { "kv150", "kv60", "kv80" }, r.Find("a1")!.Test.Inputs.Select(i => i.Id).ToArray());
    }

    [Fact]
    public void Patch_NewInputWithoutLabel_OrIdChange_IsProblemAndSkipped()
    {
        var r = SuiteResolver.ResolveLayers(Def(), Layer("S", null,
            Patch("a1", "{\"inputs\":{\"x\":{\"unit\":\"mm\"}}}"),
            Patch("a2", "{\"id\":\"zz\"}"),
            Patch("a3", "{\"kind\":\"checklist\"}")), null);
        Assert.Equal(3, r.Problems.Count);
        Assert.All(r.Problems, p => Assert.Equal("S406", p.Code));
        Assert.Equal(2, r.Find("a1")!.Test.Inputs.Count);
        Assert.Equal("a2", r.Find("a2")!.Test.Id);
        Assert.Equal(ResolvedOrigin.Base, r.Find("a1")!.Origin);
    }

    [Fact]
    public void Patch_ArraysReplacedWhole()
    {
        var def = Def();
        def.Tests[0].Walkthrough.Steps = new() { new Olympus_2.Models.Testing.WalkthroughStep { Text = "one" }, new Olympus_2.Models.Testing.WalkthroughStep { Text = "two" } };
        var r = SuiteResolver.ResolveLayers(def, Layer("S", null, Patch("a1", "{\"walkthrough\":{\"steps\":[\"only\"],\"purpose\":\"P\"}}")), null);
        var w = r.Find("a1")!.Test.Walkthrough;
        Assert.Equal(new[] { "only" }, w.Steps.Select(s => s.Text).ToArray());
        Assert.Equal("P", w.Purpose);
    }

    [Fact]
    public void Resolve_DoesNotMutateSource()
    {
        var def = Def(Layer("S", null,
            Patch("a1", "{\"limits\":{\"max\":\"9\"},\"inputs\":{\"kv60\":null}}"),
            Remove("a2"),
            Add(T("n1"))));
        var before = def.ToJson();
        var r = SuiteResolver.Resolve(def, "S", null);
        Assert.Equal(before, def.ToJson());
        Assert.Equal("5", def.Tests[0].Limits!.Max);
        Assert.Equal(2, def.Tests[0].Inputs.Count);
        Assert.NotSame(def.Tests[2], r.Find("b1")!.Test);
        r.Find("b1")!.Test.Name = "Changed";
        Assert.Equal("B1", def.Tests[2].Name);
    }

    [Fact]
    public void ApplyMergePatch_DoesNotChangeOriginal()
    {
        var t = T("a1");
        var patched = SuiteResolver.ApplyMergePatch(t, JsonNode.Parse("{\"decimals\":7}")!.AsObject());
        Assert.Equal(7, patched.Decimals);
        Assert.Equal(3, t.Decimals);
    }
}
