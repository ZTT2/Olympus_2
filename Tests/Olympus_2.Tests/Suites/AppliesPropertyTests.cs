using System.Text.Json.Nodes;
using Olympus_2.Models.Testing.Suites;
namespace Olympus_2.Tests.Suites;
public class AppliesPropertyTests
{
    [Fact] public void Applies_round_trips_through_the_writer_and_reader()
    {
        var n = JsonNode.Parse(PageFixtures.D2Example)!; n["definition"]!["tests"]![0]!["applies"] = "{data.kvpRun.exposures.filter.1} = \"None\"";
        var read = SuiteJson.Read(n.ToJsonString()); Assert.True(read.Ok); var definition = read.Definition!;
        var exported = SuiteJson.Export(new TestSuite { Modality = "CT",Name = "Page" },new SuiteVersion { Definition = definition.ToJson() },"Admin");
        Assert.Equal(definition.Tests[0].Applies,SuiteJson.Read(exported).Definition!.Tests[0].Applies);
    }
    [Fact] public void A_misspelled_applies_is_an_unknown_property()
    {
        var n = JsonNode.Parse(PageFixtures.D2Example)!; n["definition"]!["tests"]![0]!["appliesWhen"] = "true"; Assert.Contains(SuiteJson.Read(n.ToJsonString()).Errors,e => e.Path.EndsWith(".appliesWhen"));
    }
    [Fact] public void SuiteDiff_reports_a_changed_applies()
    {
        var a = new SuiteDefinition { Tests = { new() { Id = "a",Applies = "1 = 1" } } }; var b = SuiteDefinition.FromJson(a.ToJson()); b.Tests[0].Applies = "1 = 2"; Assert.Contains(Assert.Single(SuiteDiff.Compare(a,b).Changed).FieldChanges,c => c.Path == "applies");
    }
    [Fact] public void The_copy_guard_refuses_a_test_with_applies() => Assert.True(PageGuard.UsesPages(new(),new() { Applies = "1 = 1" }));
    [Fact] public void A_layer_patch_of_applies_reads_its_unit_attributes()
    {
        var d = new SuiteDefinition { Overrides = { new() { Make = "Acme",Ops = { new() { Op = OverrideOp.Patch,Id = "a",Set = new JsonObject { ["applies"] = "{unit.make} = \"Acme\"" } } } } } };
        Assert.Contains("make",UnitAttributeReader.UsedKeys(d));
    }

    [Fact] public void Page_formulas_capture_their_unit_attributes_in_the_snapshot_key_list()
    {
        var d = new SuiteDefinition { Pages = { new() { Id = "p",Cells = { new() { Id = "c",Kind = PageColumn.Calculated,Formula = "{unit.make}" } } } },Overrides = { new() { Make = "Acme",Ops = { new() { Op = OverrideOp.AddPage,Page = new() { Id = "q",Cells = { new() { Id = "c",Kind = PageColumn.Calculated,Formula = "{unit.model}" } } } } } } } };
        Assert.Equal(new[] { "make","model" },UnitAttributeReader.UsedKeys(d));
    }
}
