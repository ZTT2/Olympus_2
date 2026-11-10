using System.Linq;
using System.Text.Json.Nodes;
using Olympus_2.Models.Testing.Suites;
using Xunit;

namespace Olympus_2.Tests.Suites;

/// <summary>Version diff: renamed tests matched by previous id, and the schema-2 fields (spec §6, §7).</summary>
public class SuiteDiffRenameTests
{
    private static SuiteTest T(string id, string name = "Test", params string[] previous) => new()
    {
        Id = id,
        Name = name,
        Formula = "1",
        PreviousIds = previous.Length == 0 ? null : previous.ToList(),
        Inputs = { new SuiteInput { Id = "kv80", Label = "At 80", Nominal = 80 } }
    };

    private static SuiteDefinition D(params SuiteTest[] tests)
    {
        var d = new SuiteDefinition();
        d.Tests.AddRange(tests);
        return d;
    }

    private static SuiteDiffResult Diff(SuiteDefinition a, SuiteDefinition b) => SuiteDiff.Compare(a, b);

    [Fact]
    public void A_rename_is_reported_once_with_the_exact_text()
    {
        var r = Diff(D(T("kvp")), D(T("kvpAccuracy", previous: "kvp")));
        Assert.Empty(r.Added);
        Assert.Empty(r.Removed);
        var c = Assert.Single(r.Changed);
        Assert.Equal("kvpAccuracy", c.Id);
        Assert.Equal("renamed kvp → kvpAccuracy", c.RenameText);
        Assert.Equal("kvp", c.RenamedFrom);
    }

    [Fact]
    public void A_rename_plus_a_field_change_reports_both()
    {
        var after = T("kvpAccuracy", "Tube voltage", "kvp");
        var r = Diff(D(T("kvp", "Test")), D(after));
        var c = Assert.Single(r.Changed);
        Assert.Equal("renamed kvp → kvpAccuracy", c.RenameText);
        Assert.Contains(c.FieldChanges, f => f.Path == "name" && f.Old == "Test" && f.New == "Tube voltage");
        Assert.Empty(r.Added);
        Assert.Empty(r.Removed);
    }

    [Fact]
    public void Only_the_renamed_test_of_two_is_marked_renamed()
    {
        var r = Diff(D(T("kvp"), T("hvl")), D(T("kvpAccuracy", previous: "kvp"), T("hvl")));
        var c = Assert.Single(r.Changed);
        Assert.Equal("kvpAccuracy", c.Id);
        Assert.Empty(r.Added);
        Assert.Empty(r.Removed);
    }

    [Fact]
    public void A_removal_that_is_not_a_rename_is_still_removed()
    {
        var r = Diff(D(T("kvp"), T("hvl")), D(T("hvl"), T("other", previous: "unrelated")));
        Assert.Equal("kvp", Assert.Single(r.Removed).Id);
        Assert.Equal("other", Assert.Single(r.Added).Id);
        Assert.Empty(r.Changed);
    }

    [Fact]
    public void When_is_compared()
    {
        var b = T("a");
        b.When = "{unit.model} == \"X\"";
        var c = Assert.Single(Diff(D(T("a")), D(b)).Changed);
        Assert.Contains(c.FieldChanges, f => f.Path == "when" && f.Old is null && f.New == "{unit.model} == \"X\"");
    }

    [Fact]
    public void Input_readings_symbol_and_dicom_are_compared()
    {
        var b = T("a");
        b.Inputs[0].Readings = "3";
        b.Inputs[0].Symbol = "V_80";
        b.Inputs[0].Dicom = new JsonObject { ["tag"] = "0018,0060" };
        var c = Assert.Single(Diff(D(T("a")), D(b)).Changed);
        Assert.Contains(c.FieldChanges, f => f.Path == "inputs[kv80].readings" && f.Old == "1" && f.New == "3");
        Assert.Contains(c.FieldChanges, f => f.Path == "inputs[kv80].symbol" && f.Old is null && f.New == "V_80");
        Assert.Contains(c.FieldChanges, f => f.Path == "inputs[kv80].dicom" && f.Old is null && f.New!.Contains("0018,0060"));
    }

    [Fact]
    public void Constant_symbol_is_compared()
    {
        var a = D();
        a.Constants.Add(new SuiteConstant { Id = "k", Value = 1 });
        var b = D();
        b.Constants.Add(new SuiteConstant { Id = "k", Value = 1, Symbol = "kappa" });
        var f = Assert.Single(Diff(a, b).HeaderChanges);
        Assert.Equal("constants[k].symbol", f.Path);
        Assert.Null(f.Old);
        Assert.Equal("kappa", f.New);
    }
}
