using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Olympus_2.Models.Reporting;

namespace Olympus_2.Tests.Reporting;

/// <summary>Checks <see cref="TemplateDiff"/>: what changed between two template versions' layouts (spec §7.3).</summary>
public class TemplateDiffTests
{
    private static ReportBlock B(string id, string type = "text", string? title = null)
    {
        var block = new ReportBlock { Id = id, Type = type };
        if (title is not null) block.Props["title"] = title;
        return block;
    }

    private static ReportBlock Columns(string id, params List<ReportBlock>[] columns) =>
        new() { Id = id, Type = "columns", Children = columns.ToList() };

    private static List<ReportBlock> L(params ReportBlock[] blocks) => blocks.ToList();

    private static ReportLayout Body(params ReportBlock[] blocks) => new() { Body = L(blocks) };

    [Fact]
    public void Identical_layouts_have_no_changes()
    {
        var diff = TemplateDiff.Compare(Body(B("b1", title: "A"), B("b2")), Body(B("b1", title: "A"), B("b2")));

        Assert.True(diff.IsEmpty);
        Assert.Equal("No changes", diff.Summary());
        Assert.Empty(diff.Added);
        Assert.Empty(diff.Removed);
        Assert.Empty(diff.Moved);
        Assert.Empty(diff.Changed);
    }

    [Fact]
    public void Page_changes_name_the_settings_that_differ()
    {
        var a = new ReportLayout();
        var b = new ReportLayout();
        b.Page.Margins = 30;
        b.Page.Size = "A4";
        b.Page.BaseSize = 10;
        b.Page.Orientation = "landscape";
        b.Page.Font = "Arial";

        var diff = TemplateDiff.Compare(a, b);

        Assert.Equal(new[] { "baseSize", "font", "margins", "orientation", "size" }, diff.PageChanges);
        Assert.Empty(diff.StyleChanges);
        Assert.False(diff.IsEmpty);
        Assert.Equal("page: baseSize, font, margins, orientation, size", diff.Summary());
    }

    [Fact]
    public void Style_changes_name_the_settings_that_differ()
    {
        var a = new ReportLayout();
        var b = new ReportLayout();
        b.Styles.Accent = "#FF0000";
        b.Styles.TableStripe = false;

        var diff = TemplateDiff.Compare(a, b);

        Assert.Equal(new[] { "accent", "tableStripe" }, diff.StyleChanges);
        Assert.Empty(diff.PageChanges);
        Assert.Equal("style: accent, tableStripe", diff.Summary());
    }

    [Fact]
    public void Added_and_removed_blocks_are_found_by_id_across_regions()
    {
        var a = new ReportLayout { Header = L(B("h1")), Body = L(B("b1"), B("b2")), Footer = L(B("f1")) };
        var b = new ReportLayout { Header = L(B("h1")), Body = L(B("b1"), B("b3")), Footer = L(B("f1"), B("f2")) };

        var diff = TemplateDiff.Compare(a, b);

        Assert.Equal(new[] { "b3", "f2" }, diff.Added.Select(x => x.Id));
        Assert.Equal(new[] { "b2" }, diff.Removed.Select(x => x.Id));
        Assert.Empty(diff.Moved);
        Assert.Empty(diff.Changed);
        Assert.Equal("2 added, 1 removed", diff.Summary());
    }

    [Fact]
    public void Summary_counts_blocks_changed_and_adds_the_page_part()
    {
        var a = Body(B("b1", title: "One"), B("b2"), B("b3"), B("b4"), B("b5"));
        var b = Body(B("b1", title: "Uno"), B("b3"), B("b4"), B("b5"), B("b6"), B("b7"));
        b.Body[0].Props["size"] = 12;           // b1: a second changed value in the same block
        b.Body[1].When = "result == \"Fail\"";  // b3
        b.Body[2].Tags.Add("internal");         // b4
        b.Page.Margins = 30;

        var diff = TemplateDiff.Compare(a, b);

        Assert.Equal(4, diff.Changed.Count);
        Assert.Equal(3, diff.Changed.Select(c => c.BlockId).Distinct().Count());
        Assert.Empty(diff.Moved);
        Assert.Equal("2 added, 1 removed, 3 changed; page: margins", diff.Summary());
    }

    [Fact]
    public void Summary_lists_moved_between_removed_and_changed_and_joins_page_and_style_with_semicolons()
    {
        var a = Body(B("b1"), B("b2"), B("b3", title: "x"));
        var b = new ReportLayout { Body = L(B("b1"), B("b3", title: "y")), Footer = L(B("b2")) };
        b.Page.Size = "A4";
        b.Page.Margins = 20;
        b.Styles.Accent = "#000000";

        var diff = TemplateDiff.Compare(a, b);

        Assert.Equal("1 moved, 1 changed; page: margins, size; style: accent", diff.Summary());
    }

    [Fact]
    public void Changed_gives_one_entry_per_changed_value_with_compact_json_text()
    {
        var oldBlock = B("b1", title: "A");
        oldBlock.Props["count"] = 5;
        oldBlock.Props["gone"] = new JsonArray(1, 2);
        oldBlock.When = "a";
        oldBlock.Tags.Add("x");
        var newBlock = B("b1", type: "heading", title: "B");
        newBlock.Props["count"] = 5;
        newBlock.Props["fresh"] = true;
        newBlock.When = null;
        newBlock.Tags.AddRange(new[] { "x", "internal" });

        var diff = TemplateDiff.Compare(Body(oldBlock), Body(newBlock));

        Assert.Equal(new[] { "type", "props.title", "props.fresh", "props.gone", "when", "tags" }, diff.Changed.Select(c => c.Path));
        Assert.All(diff.Changed, c => Assert.Equal("b1", c.BlockId));
        Assert.Equal(new BlockChange("b1", "type", "text", "heading"), diff.Changed[0]);
        Assert.Equal(new BlockChange("b1", "props.title", "\"A\"", "\"B\""), diff.Changed[1]);
        Assert.Equal(new BlockChange("b1", "props.fresh", null, "true"), diff.Changed[2]);
        Assert.Equal(new BlockChange("b1", "props.gone", "[1,2]", null), diff.Changed[3]);
        Assert.Equal(new BlockChange("b1", "when", "a", null), diff.Changed[4]);
        Assert.Equal(new BlockChange("b1", "tags", "x", "x,internal"), diff.Changed[5]);
        Assert.Equal("1 changed", diff.Summary());
    }

    [Fact]
    public void A_block_added_before_another_does_not_mark_it_moved()
    {
        var a = Body(B("b1"), B("b2"), B("b3"));
        var b = Body(B("b9"), B("b8"), B("b1"), B("b2"), B("b3"));

        var diff = TemplateDiff.Compare(a, b);

        Assert.Equal(new[] { "b9", "b8" }, diff.Added.Select(x => x.Id));
        Assert.Empty(diff.Moved);
        Assert.Equal("2 added", diff.Summary());
    }

    [Fact]
    public void A_block_removed_before_another_does_not_mark_it_moved()
    {
        var a = Body(B("b1"), B("b2"), B("b3"));
        var b = Body(B("b3"));
        var diff = TemplateDiff.Compare(a, Body(B("b2"), B("b3")));

        Assert.Empty(diff.Moved);
        Assert.Equal(new[] { "b1" }, diff.Removed.Select(x => x.Id));
        Assert.Empty(TemplateDiff.Compare(a, b).Moved);
    }

    [Fact]
    public void Reordering_one_block_marks_only_that_block_moved_with_both_paths()
    {
        var a = Body(B("x"), B("y"), B("z"));
        var b = Body(B("y"), B("z"), B("x"));

        var diff = TemplateDiff.Compare(a, b);

        var move = Assert.Single(diff.Moved);
        Assert.Equal(new BlockMove("x", "body[0]", "body[2]"), move);
        Assert.Empty(diff.Added);
        Assert.Empty(diff.Removed);
        Assert.Empty(diff.Changed);
        Assert.False(diff.IsEmpty);
        Assert.Equal("1 moved", diff.Summary());
    }

    [Fact]
    public void Swapping_two_blocks_marks_one_of_them_moved()
    {
        var diff = TemplateDiff.Compare(Body(B("x"), B("y")), Body(B("y"), B("x")));

        var move = Assert.Single(diff.Moved);
        Assert.Equal(new BlockMove("x", "body[0]", "body[1]"), move);
    }

    [Fact]
    public void A_block_in_another_region_is_moved()
    {
        var a = new ReportLayout { Header = L(B("h1")), Body = L(B("b1"), B("b2")) };
        var b = new ReportLayout { Header = L(B("h1"), B("b2")), Body = L(B("b1")) };

        var diff = TemplateDiff.Compare(a, b);

        Assert.Equal(new[] { new BlockMove("b2", "body[1]", "header[1]") }, diff.Moved);
    }

    [Fact]
    public void Nested_column_blocks_are_matched_and_moved_between_columns_with_readable_paths()
    {
        var a = Body(B("b1"), Columns("c1", L(B("n1"), B("n2")), L(B("n3"))));
        var b = Body(B("b1"), Columns("c1", L(B("n1")), L(B("n2"), B("n3"))));

        var diff = TemplateDiff.Compare(a, b);

        Assert.Equal(new[] { new BlockMove("n2", "body[1].columns[0][1]", "body[1].columns[1][0]") }, diff.Moved);
        Assert.Empty(diff.Added);
        Assert.Empty(diff.Removed);
        Assert.Empty(diff.Changed);
    }

    [Fact]
    public void Moving_a_columns_block_does_not_mark_its_children_moved()
    {
        var a = Body(B("b1"), Columns("c1", L(B("n1")), L(B("n2"))));
        var b = Body(Columns("c1", L(B("n1")), L(B("n2"))), B("b1"));

        var diff = TemplateDiff.Compare(a, b);

        var move = Assert.Single(diff.Moved);
        Assert.Equal("b1", move.BlockId);
    }

    [Fact]
    public void Adding_a_columns_block_lists_it_and_its_nested_blocks_once()
    {
        var a = Body(B("b1"));
        var b = Body(B("b1"), Columns("c1", L(B("n1"), B("n2")), L(B("n3"))));

        var diff = TemplateDiff.Compare(a, b);

        Assert.Equal(new[] { "c1", "n1", "n2", "n3" }, diff.Added.Select(x => x.Id));
        Assert.Empty(diff.Removed);
        Assert.Empty(diff.Moved);
        Assert.Equal("4 added", diff.Summary());
    }

    [Fact]
    public void Removing_a_columns_block_lists_it_and_its_nested_blocks_once()
    {
        var a = Body(B("b1"), Columns("c1", L(B("n1")), L(B("n2"), B("n3"))));
        var b = Body(B("b1"));

        var diff = TemplateDiff.Compare(a, b);

        Assert.Equal(new[] { "c1", "n1", "n2", "n3" }, diff.Removed.Select(x => x.Id));
        Assert.Empty(diff.Added);
        Assert.Equal("4 removed", diff.Summary());
    }

    [Fact]
    public void A_changed_property_of_a_nested_block_is_found_and_the_column_count_is_a_change()
    {
        var a = Body(Columns("c1", L(B("n1", title: "A")), L(B("n2"))));
        var b = Body(Columns("c1", L(B("n1", title: "B")), L(B("n2")), L()));

        var diff = TemplateDiff.Compare(a, b);

        Assert.Equal(new BlockChange("n1", "props.title", "\"A\"", "\"B\""), diff.Changed.Single(c => c.BlockId == "n1"));
        Assert.Equal(new BlockChange("c1", "columns", "2", "3"), diff.Changed.Single(c => c.BlockId == "c1"));
        Assert.Equal("2 changed", diff.Summary());
    }
}
