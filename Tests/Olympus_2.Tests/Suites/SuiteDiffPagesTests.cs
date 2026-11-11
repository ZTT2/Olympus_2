using System.Text.Json.Nodes;
using Olympus_2.Models.Testing.Suites;
using Xunit;
namespace Olympus_2.Tests.Suites;
public class SuiteDiffPagesTests
{
    private static (SuiteDefinition, SuiteDefinition) Pair() { var a = PageFixtures.Definition(); return (a, SuiteDefinition.FromJson(a.ToJson())); }
    [Fact] public void A_page_added_or_removed_is_reported_by_id()
    {
        var d = new SuiteDefinition { Pages = { new() { Id = "Kvp_Run" } } }; var diff = SuiteDiff.Compare(new(), d); Assert.Contains("pages[Kvp_Run]", Assert.Single(diff.PageChanges!).Path); Assert.Contains("pages 1", diff.Summary()); Assert.False(diff.IsEmpty);
        Assert.Null(Assert.Single(SuiteDiff.Compare(d, new()).PageChanges!).New);
    }
    [Fact] public void A_changed_column_label_is_reported_with_the_property()
    {
        var (a,b) = Pair(); b.Pages[0].Tables[0].Columns[0].Label = "New"; Assert.EndsWith("columns[set].label", Assert.Single(SuiteDiff.Compare(a,b).PageChanges!).Path);
    }
    [Theory] [InlineData("labels")] [InlineData("defaults")] [InlineData("demo")]
    public void Arrays_without_ids_are_compared_by_position(string property)
    {
        var (a,b) = Pair(); if (property == "labels") b.Pages[0].Tables[0].Rows.Labels!.Reverse();
        else if (property == "defaults") b.Pages[0].Tables[0].Columns[0].Defaults!.Reverse();
        else b.Pages[0].Tables[0].Columns[0].Demo = new() { JsonValue.Create(5) };
        Assert.Contains(SuiteDiff.Compare(a,b).PageChanges!, c => c.Path.EndsWith(property));
    }
    [Fact] public void A_moved_column_is_reported_with_both_places()
    {
        var (a,b) = Pair(); var cols = b.Pages[0].Tables[0].Columns; var c = cols[1]; cols.RemoveAt(1); cols.Insert(3,c);
        Assert.Contains(SuiteDiff.Compare(a,b).PageChanges!, c => c.Path.EndsWith("position") && c.Old == "2" && c.New == "4");
    }
    [Fact] public void An_inserted_choice_item_is_item_added()
    {
        var (a,b) = Pair(); b.Pages[0].Tables[0].Columns[4].Items!.Add("Cu"); var d = SuiteDiff.Compare(a,b); Assert.Contains("item added: Cu", d.Summary());
    }
    [Fact] public void A_removed_choice_item_is_item_removed()
    {
        var (a,b) = Pair(); b.Pages[0].Tables[0].Columns[4].Items!.RemoveAt(0); Assert.Contains("item removed: None", SuiteDiff.Compare(a,b).Summary());
    }
    [Fact] public void A_pure_reorder_of_items_is_items_reordered()
    {
        var (a,b) = Pair(); b.Pages[0].Tables[0].Columns[4].Items!.Reverse(); Assert.Contains("items reordered", SuiteDiff.Compare(a,b).Summary());
    }
    [Fact] public void statColumns_are_compared_by_column_id()
    {
        var (a,b) = Pair(); b.Pages[0].Tables[0].StatColumns!.Reverse(); Assert.True(SuiteDiff.Compare(a,b).IsEmpty);
    }
    [Fact] public void An_import_header_change_is_reported_by_text()
    {
        var (a,b) = Pair(); b.Pages[0].Tables[0].Import!.Columns!["kv1"] = new() { "Other" }; Assert.Equal(2, SuiteDiff.Compare(a,b).PageChanges!.Count);
    }
    [Fact] public void A_patch_and_a_patchPage_of_one_id_do_not_collide()
    {
        var a = new SuiteDefinition { Overrides = { new() { Make = "Acme", Ops = { new() { Op = OverrideOp.Patch, Id = "p", Set = JsonNode.Parse("{\"name\":\"A\"}")!.AsObject() }, new() { Op = OverrideOp.PatchPage, Id = "p", Set = JsonNode.Parse("{\"name\":\"B\"}")!.AsObject() } } } } };
        var b = SuiteDefinition.FromJson(a.ToJson()); b.Overrides[0].Ops[1].Set!["name"] = "C";
        Assert.Contains(Assert.Single(SuiteDiff.Compare(a,b).OverrideChanges).Changes, c => c.Path.Contains("page:p"));
    }
    [Fact] public void A_definition_without_pages_diffs_as_before() => Assert.True(SuiteDiff.Compare(new(), new()).IsEmpty);

    [Fact] public void Page_formula_spacing_counts_as_formatting_only()
    {
        var (a,b) = Pair(); b.Pages[0].Tables[0].Columns[6].Formula = " ( {row.mean} - {set} ) / {set} times 100 ";
        var diff = SuiteDiff.Compare(a,b); Assert.True(diff.IsEmpty); Assert.Equal(1,diff.FormattingOnlyCount);
    }
    [Fact] public void A_layer_patchPage_is_reported_per_page_and_child()
    {
        var (a,b) = Pair(); b.Overrides[0].Ops[0].Set!["tables"]!["exposures"]!["rows"]!["labels"] = new JsonArray("New");
        var summary = SuiteDiff.Compare(a,b).Summary(); Assert.Contains("layer Acme",summary); Assert.Contains("page kvpRun",summary); Assert.Contains("table exposures",summary); Assert.Contains("row labels replaced",summary);
    }
    [Fact] public void A_layer_addPage_and_removePage_are_reported()
    {
        var a = new SuiteDefinition(); var b = new SuiteDefinition { Overrides = { new() { Make = "Acme", Ops = { new() { Op = OverrideOp.AddPage, Page = new() { Id = "extra" } },new() { Op = OverrideOp.RemovePage, Id = "old" } } } } };
        var diff = SuiteDiff.Compare(a,b); Assert.Equal(2,Assert.Single(diff.OverrideChanges).Changes.Count); Assert.Contains("page extra",diff.Summary());
        // A changed layer reports each page op independently.
        var c = SuiteDefinition.FromJson(b.ToJson()); c.Overrides[0].Ops.Clear(); Assert.Equal(2,Assert.Single(SuiteDiff.Compare(c,b).OverrideChanges).Changes.Count);
    }

    [Fact] public void A_layer_choice_item_change_is_reported_by_text()
    {
        var (a,b) = Pair(); a.Overrides[0].Ops[0].Set!["tables"]!["exposures"]!["columns"]!["filter"]!["items"] = new JsonArray("None","Al");
        b = SuiteDefinition.FromJson(a.ToJson()); b.Overrides[0].Ops[0].Set!["tables"]!["exposures"]!["columns"]!["filter"]!["items"] = new JsonArray("None","Cu");
        var summary = SuiteDiff.Compare(a,b).Summary(); Assert.Contains("item added: Cu",summary); Assert.Contains("item removed: Al",summary);
    }
}
