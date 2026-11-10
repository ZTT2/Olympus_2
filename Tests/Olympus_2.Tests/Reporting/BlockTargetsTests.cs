using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models.Reporting;

namespace Olympus_2.Tests.Reporting;

/// <summary>BlockTargets: finding a block and building the targets for "after", "end of region" and one step up or down.</summary>
public class BlockTargetsTests
{
    private static ReportBlock B(string type, string id, params List<ReportBlock>[] columns) =>
        new() { Type = type, Id = id, Children = columns.Length > 0 ? columns.ToList() : null };

    /// <summary>Header h1; body b1, b2 (columns: [b3, b4] and an empty column), b5, b6; footer f1.</summary>
    private static ReportLayout Layout() => new()
    {
        Header = { B("text", "h1") },
        Body =
        {
            B("text", "b1"),
            B("columns", "b2", new List<ReportBlock> { B("text", "b3"), B("text", "b4") }, new List<ReportBlock>()),
            B("summaryTable", "b5"),
            B("pageBreak", "b6"),
        },
        Footer = { B("text", "f1") },
    };

    private static string Ids(IEnumerable<ReportBlock> blocks) => string.Join(",", blocks.Select(b => b.Id));

    [Fact]
    public void Locate_finds_top_level_and_nested_blocks_and_null_for_an_unknown_id()
    {
        var layout = Layout();

        Assert.Equal(new BlockLocation("header", null, 0, 0), BlockTargets.Locate(layout, "h1"));
        Assert.Equal(new BlockLocation("body", null, 0, 2), BlockTargets.Locate(layout, "b5"));
        Assert.Equal(new BlockLocation("body", "b2", 0, 1), BlockTargets.Locate(layout, "b4"));
        Assert.Equal(new BlockLocation("footer", null, 0, 0), BlockTargets.Locate(layout, "f1"));
        Assert.Null(BlockTargets.Locate(layout, "zz"));
        Assert.Null(BlockTargets.Locate(layout, ""));
    }

    [Fact]
    public void After_targets_the_place_just_after_the_block_in_its_own_list()
    {
        var layout = Layout();

        Assert.Equal(new BlockTarget("body", null, 0, 1), BlockTargets.After(layout, "b1"));
        Assert.Equal(new BlockTarget("body", "b2", 0, 1), BlockTargets.After(layout, "b3"));
        Assert.Null(BlockTargets.After(layout, "zz"));
    }

    [Fact]
    public void EndOf_targets_the_end_of_each_region()
    {
        var layout = Layout();

        Assert.Equal(new BlockTarget("header", null, 0, 1), BlockTargets.EndOf(layout, BlockTarget.Header));
        Assert.Equal(new BlockTarget("body", null, 0, 4), BlockTargets.EndOf(layout, BlockTarget.Body));
        Assert.Equal(new BlockTarget("footer", null, 0, 1), BlockTargets.EndOf(layout, BlockTarget.Footer));
    }

    [Fact]
    public void Inserting_after_a_block_puts_the_new_block_right_behind_it()
    {
        var layout = Layout();

        var edit = LayoutEditor.Insert(layout, "heading", BlockTargets.After(layout, "b1")!);

        Assert.True(edit.Ok, edit.Problem);
        Assert.Equal("b1," + edit.BlockId + ",b2,b5,b6", Ids(edit.Layout.Body));
    }

    [Fact]
    public void Step_down_and_up_move_a_body_block_one_place_through_LayoutEditor_Move()
    {
        var layout = Layout();

        var down = LayoutEditor.Move(layout, "b1", BlockTargets.Step(layout, "b1", 1)!);
        Assert.True(down.Ok, down.Problem);
        Assert.Equal("b2,b1,b5,b6", Ids(down.Layout.Body));

        var up = LayoutEditor.Move(layout, "b5", BlockTargets.Step(layout, "b5", -1)!);
        Assert.True(up.Ok, up.Problem);
        Assert.Equal("b1,b5,b2,b6", Ids(up.Layout.Body));
    }

    [Fact]
    public void Step_is_null_at_either_end_of_the_list_and_for_an_unknown_block()
    {
        var layout = Layout();

        Assert.Null(BlockTargets.Step(layout, "b1", -1));
        Assert.Null(BlockTargets.Step(layout, "b6", 1));
        Assert.Null(BlockTargets.Step(layout, "h1", 1));
        Assert.Null(BlockTargets.Step(layout, "zz", 1));
    }

    [Fact]
    public void Step_inside_a_column_moves_among_the_blocks_of_that_column()
    {
        var layout = Layout();

        var target = BlockTargets.Step(layout, "b3", 1);
        Assert.Equal(new BlockTarget("body", "b2", 0, 1), target);
        var edit = LayoutEditor.Move(layout, "b3", target!);
        Assert.True(edit.Ok, edit.Problem);
        Assert.Equal("b4,b3", Ids(edit.Layout.Body[1].Children![0]));
        Assert.Null(BlockTargets.Step(layout, "b4", 1));
        Assert.Null(BlockTargets.Step(layout, "b3", -1));
    }

    [Fact]
    public void Stepping_a_block_down_and_back_up_restores_the_order()
    {
        var layout = Layout();

        var down = LayoutEditor.Move(layout, "b2", BlockTargets.Step(layout, "b2", 1)!);
        var back = LayoutEditor.Move(down.Layout, "b2", BlockTargets.Step(down.Layout, "b2", -1)!);

        Assert.Equal("b1,b5,b2,b6", Ids(down.Layout.Body));
        Assert.Equal("b1,b2,b5,b6", Ids(back.Layout.Body));
        Assert.Equal("b3,b4", Ids(back.Layout.Body[1].Children![0]));
    }
}
