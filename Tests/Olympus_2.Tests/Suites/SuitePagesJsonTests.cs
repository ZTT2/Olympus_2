using System.Text.Json.Nodes;
using Olympus_2.Models.Testing.Suites;
using Xunit;
namespace Olympus_2.Tests.Suites;
public class SuitePagesJsonTests
{
    [Fact] public void The_D2_example_without_applies_round_trips()
    {
        var read = SuiteJson.Read(PageFixtures.D2Example); Assert.True(read.Ok, string.Join("; ", read.Errors));
        var def = read.Definition!; Assert.Single(def.Pages);
        var v = new SuiteVersion { State = SuiteStates.Draft, Definition = def.ToJson() };
        var again = SuiteJson.Read(SuiteJson.Export(new TestSuite { Modality = "CT", Name = "Pages" }, v, "Admin"));
        Assert.True(again.Ok, string.Join("; ", again.Errors)); Assert.Equal(SuiteJson.Canonical(def), SuiteJson.Canonical(again.Definition!));
    }
    [Theory] [InlineData("pages[0]", "definition.pages[0].typo")] [InlineData("pages[0].tables[0]", "definition.pages[0].tables[0].typo")]
    [InlineData("pages[0].tables[0].rows", "definition.pages[0].tables[0].rows.typo")] [InlineData("pages[0].tables[0].import", "definition.pages[0].tables[0].import.typo")]
    [InlineData("pages[0].tables[0].columns[0]", "definition.pages[0].tables[0].columns[0].typo")] [InlineData("pages[0].cells[0]", "definition.pages[0].cells[0].typo")]
    public void Unknown_property_under_pages_is_an_error_at_its_path(string where, string path)
    {
        var root = JsonNode.Parse(PageFixtures.D2Example)!; JsonNode n = root["definition"]!;
        foreach (var part in where.Replace("[", ".").Replace("]", "").Split('.')) n = int.TryParse(part, out var i) ? n[i]! : n[part]!;
        n["typo"] = true; Assert.Contains(SuiteJson.Read(root.ToJsonString()).Errors, e => e.Path == path);
    }
    [Fact] public void A_test_with_empty_inputs_is_accepted_when_the_definition_has_pages() => Assert.True(SuiteJson.Read(PageFixtures.D2Example).Ok);
    [Fact] public void A_test_with_empty_inputs_is_refused_when_the_definition_has_no_pages()
    {
        var n = JsonNode.Parse(PageFixtures.D2Example)!; n["definition"]!["pages"] = new JsonArray();
        Assert.Contains(SuiteJson.Read(n.ToJsonString()).Errors, e => e.Path.EndsWith(".inputs"));
    }
    [Fact] public void The_applies_property_is_read()
    {
        var n = JsonNode.Parse(PageFixtures.D2Example)!; n["definition"]!["tests"]![0]!["applies"] = "true";
        var read = SuiteJson.Read(n.ToJsonString()); Assert.True(read.Ok); Assert.Equal("true",read.Definition!.Tests[0].Applies);
    }
    [Theory] [InlineData("patchPage", "set")] [InlineData("addPage", "page")] [InlineData("removePage", "id")]
    public void A_page_op_requires_its_fields(string op, string field)
    {
        var n = JsonNode.Parse(PageFixtures.D2Example)!;
        n["definition"]!["overrides"]![0]!["ops"] = new JsonArray(new JsonObject { ["op"] = op, ["id"] = field == "id" ? null : "kvpRun" });
        Assert.Contains(SuiteJson.Read(n.ToJsonString()).Errors, e => e.Path.EndsWith("." + field));
    }
    [Theory] [InlineData("bad", "kind")] [InlineData("calculatedd", "kind")]
    public void An_unknown_column_kind_is_an_error(string value, string prop)
    {
        var n = JsonNode.Parse(PageFixtures.D2Example)!; n["definition"]!["pages"]![0]!["tables"]![0]!["columns"]![0]![prop] = value;
        Assert.Contains(SuiteJson.Read(n.ToJsonString()).Errors, e => e.Path.EndsWith(".kind"));
    }
    [Fact] public void Canonical_text_of_a_definition_without_pages_is_unchanged()
    {
        var d = new SuiteDefinition(); Assert.Equal("{\"tests\":[]}", SuiteJson.Canonical(d));
    }

    [Fact] public void Canonical_import_mapping_is_independent_of_dictionary_insertion_order()
    {
        var a = PageFixtures.Definition(); var b = SuiteDefinition.FromJson(a.ToJson());
        b.Pages[0].Tables[0].Import!.Columns = b.Pages[0].Tables[0].Import!.Columns!.Reverse().ToDictionary(x => x.Key,x => x.Value);
        Assert.Equal(SuiteJson.Canonical(a),SuiteJson.Canonical(b));
    }
    [Fact] public void The_three_page_ops_are_read_and_written()
    {
        var d = PageFixtures.Definition(); d.Overrides[0].Ops.Add(new() { Op = OverrideOp.RemovePage, Id = "kvpRun" });
        var file = SuiteJson.Export(new TestSuite { Modality = "CT", Name = "Pages" },new SuiteVersion { State = SuiteStates.Draft, Definition = d.ToJson() },"Admin");
        var read = SuiteJson.Read(file); Assert.True(read.Ok); Assert.Equal(new[] { "patchPage", "removePage", "addPage" },read.Definition!.Overrides.SelectMany(l => l.Ops).Select(o => o.Op));
    }
    [Fact] public void A_misspelled_page_op_is_an_error()
    {
        var read = SuiteJson.Read(PageFixtures.D2Example.Replace("patchPage","patchPages")); Assert.Contains(read.Errors,e => e.Path.EndsWith(".op"));
    }

    [Fact] public void Numeric_demo_on_a_calculated_column_is_a_structure_error_not_a_reader_error()
    {
        var n = JsonNode.Parse(PageFixtures.D2Example)!; n["definition"]!["pages"]![0]!["tables"]![0]!["columns"]![6]!["demo"] = new JsonArray(1);
        var read = SuiteJson.Read(n.ToJsonString()); Assert.True(read.Ok,string.Join("; ",read.Errors)); Assert.Contains(SuiteValidator.Validate(read.Definition!),p => p.Code == "S415");
    }
}
