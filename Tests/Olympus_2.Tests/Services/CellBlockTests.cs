using Olympus_2.Models.Lists;
namespace Olympus_2.Tests.Services;

/// <summary>The shared block selection (QOL Q4, Q51): rectangle, cells that count, figures.</summary>
public class CellBlockTests
{
    private static readonly string?[][] Cells =
    [
        ["a", "1", "10"],
        ["b", "2", "x"],
        ["c", "3", "30"],
    ];

    private static string? Cell(int r, int c) => Cells[r][c];

    [Fact]
    public void The_block_is_the_rectangle_between_two_cells_either_way_round()
    {
        var block = CellBlock.Between((2, 2), (0, 1));
        Assert.Equal(new CellBlock(0, 1, 2, 2), block);
        Assert.Equal(6, block.CellCount);
        Assert.True(block.Contains(1, 2));
        Assert.False(block.Contains(1, 0));
        Assert.False(CellBlock.Between((1, 1), (1, 1)).IsBlock);
    }

    [Fact]
    public void The_figures_use_the_numbers_only()
    {
        var stats = CellBlock.Between((0, 1), (2, 2)).Statistics(Cell)!;
        Assert.Equal(5, stats.Count);
        Assert.Equal(1, stats.Min);
        Assert.Equal(30, stats.Max);
        Assert.Equal(29, stats.Range);
        Assert.Equal(9.2, stats.Mean, 6);
    }

    [Fact]
    public void Fewer_than_two_numbers_give_no_figures()
    {
        Assert.Null(CellBlock.Between((0, 0), (2, 0)).Statistics(Cell));
        Assert.Null(CellBlock.Between((1, 1), (1, 2)).Statistics(Cell));
    }

    [Fact]
    public void The_rows_are_what_copy_puts_on_the_clipboard()
    {
        var rows = CellBlock.Between((1, 0), (2, 1)).Rows(Cell);
        Assert.Equal(["b", "2"], rows[0]);
        Assert.Equal(["c", "3"], rows[1]);
    }
}
