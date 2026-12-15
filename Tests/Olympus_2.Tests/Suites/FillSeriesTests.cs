using Olympus_2.Models.Lists;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.ViewModels;
namespace Olympus_2.Tests.Suites;

/// <summary>Fill down and fill series (QOL Q51): the series rule and the Data Entry table fill.</summary>
public class FillSeriesTests
{
    [Fact]
    public void One_value_copies()
        => Assert.Equal(["7", "7"], FillSeries.Continue(["7"], 2));

    [Fact]
    public void Numbers_with_a_constant_step_continue()
    {
        Assert.Equal(["4", "5"], FillSeries.Continue(["2", "3"], 2));
        Assert.Equal(["0.4", "0.5"], FillSeries.Continue(["0.2", "0.3"], 2));
        Assert.Equal(["30", "20"], FillSeries.Continue(["50", "40"], 2));
    }

    [Fact]
    public void Numbers_without_a_constant_step_copy_the_last()
        => Assert.Equal(["4", "4"], FillSeries.Continue(["1", "2", "4"], 2));

    [Fact]
    public void Text_copies_and_a_blank_ends_the_run()
    {
        Assert.Equal(["abc"], FillSeries.Continue(["abc"], 1));
        Assert.Equal(["5", "5"], FillSeries.Continue(["1", "2", null, "5"], 2));
        Assert.Empty(FillSeries.Continue([null, ""], 2));
    }

    private static SuitePage Page() => new()
    {
        Id = "p", Name = "P",
        Tables =
        {
            new PageTable
            {
                Id = "t", Rows = new PageRows { Mode = PageRows.Open, Start = 6, MaxRows = 6 },
                Columns =
                {
                    new PageColumn { Id = "v", Kind = PageColumn.Reading },
                    new PageColumn { Id = "d", Kind = PageColumn.Calculated, Formula = "{row.v} * 2" }
                }
            }
        }
    };

    [Fact]
    public void A_table_column_fills_down_as_a_series_in_one_undo_step()
    {
        var page = Page();
        var vm = new InputPageViewModel(page);
        var table = page.Tables[0];
        vm.Tables[0].PasteText("10\n20", 1, 1);
        Assert.Equal(3, vm.FillColumn(table, table.Columns[0], 2, 5));
        Assert.Equal(["10", "20", "30", "40", "50"], Enumerable.Range(1, 5).Select(r => vm.Tables[0].Stored(r, "v")));
        vm.Undo();
        Assert.Equal(["10", "20", null, null, null], Enumerable.Range(1, 5).Select(r => vm.Tables[0].Stored(r, "v")));
    }

    [Fact]
    public void A_calculated_column_and_a_read_only_page_are_never_written()
    {
        var page = Page();
        var table = page.Tables[0];
        var vm = new InputPageViewModel(page);
        vm.Tables[0].PasteText("10\n20", 1, 1);
        Assert.Equal(0, vm.FillColumn(table, table.Columns[1], 2, 4));
        var locked = new InputPageViewModel(page, vm.ToKeys(), isReadOnly: true);
        Assert.Equal(0, locked.FillColumn(table, table.Columns[0], 2, 4));
        Assert.Null(locked.Tables[0].Stored(3, "v"));
    }
}
