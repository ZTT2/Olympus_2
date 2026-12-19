using Avalonia.Headless.XUnit;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.FieldWork;

/// <summary>Monitor display patterns (B3.04): the drawing, the answer into the monitors suite cells, and the dialog.</summary>
public class DisplayPatternTests
{
    private static SuitePage Page(string id, string table, int rows, params string[] items) => new()
    {
        Id = id,
        Tables =
        [
            new PageTable
            {
                Id = table,
                Rows = new PageRows { Mode = PageRows.Fixed, Labels = Enumerable.Range(1, rows).Select(i => $"Row {i}").ToList() },
                Columns =
                [
                    new PageColumn { Id = "m1", Kind = PageColumn.Choice, Items = items.ToList() },
                    new PageColumn { Id = "m2", Kind = PageColumn.Choice, Items = items.ToList() }
                ]
            }
        ]
    };

    [Theory]
    [InlineData(DisplayPattern.Tg18Qc)]
    [InlineData(DisplayPattern.Tg270Sqc)]
    [InlineData(DisplayPattern.Tg18Un80)]
    [InlineData(DisplayPattern.Tg18Un10)]
    [InlineData(DisplayPattern.Tg18Ct)]
    [InlineData(DisplayPattern.Tg18Ln)]
    public void Every_pattern_stays_inside_the_screen_at_common_sizes(DisplayPattern pattern)
    {
        foreach (var (w, h) in new[] { (1920, 1080), (2048, 2560), (1366, 768), (4096, 2160) })
        {
            var drawing = DisplayPatterns.Layout(pattern, w, h);
            Assert.NotEmpty(drawing.Rects);
            Assert.All(drawing.Rects, r =>
            {
                Assert.True(r.X >= 0 && r.Y >= 0 && r.Width > 0 && r.Height > 0, $"{pattern} {w}x{h}: {r}");
                Assert.True(r.X + r.Width <= w && r.Y + r.Height <= h, $"{pattern} {w}x{h}: {r}");
            });
        }
    }

    [Fact]
    public void The_QC_pattern_has_sixteen_distinct_steps_the_5_and_95_percent_squares_and_the_words()
    {
        var drawing = DisplayPatterns.Layout(DisplayPattern.Tg18Qc, 2048, 2560);
        var steps = Enumerable.Range(0, DisplayPatterns.Steps).Select(i => DisplayPatterns.Step(i)).ToList();
        Assert.Equal(16, steps.Distinct().Count());
        Assert.Equal(0, steps[0]);
        Assert.Equal(255, steps[15]);
        foreach (var level in steps)
            Assert.Contains(drawing.Rects, r => r.Gray == level && r.Width == r.Height && r.Width > 30);   // a patch
        Assert.Contains(drawing.Rects, r => r.Gray == 13 && r.Width == r.Height);    // 5%
        Assert.Contains(drawing.Rects, r => r.Gray == 242 && r.Width == r.Height);   // 95%
        Assert.Contains(drawing.Texts, t => t.Text == "QUALITY CONTROL");
        Assert.Contains(drawing.Rects, r => r.Width == 1 && r.Height > 8);           // vertical line pairs
        Assert.Contains(drawing.Rects, r => r.Height == 1 && r.Width > 8);           // horizontal line pairs
    }

    [Fact]
    public void The_uniformity_patterns_are_one_grey_over_the_whole_screen()
    {
        var un80 = Assert.Single(DisplayPatterns.Layout(DisplayPattern.Tg18Un80, 1920, 1080).Rects);
        Assert.Equal(new PatternRect(0, 0, 1920, 1080, 204), un80);
        Assert.Equal(26, Assert.Single(DisplayPatterns.Layout(DisplayPattern.Tg18Un10, 1920, 1080).Rects).Gray);
        Assert.Equal(18, DisplayPatterns.Layout(DisplayPattern.Tg18Ln, 1800, 1000).Rects.Skip(1).Select(r => r.Gray).Distinct().Count());
    }

    [Fact]
    public void A_pass_fills_every_row_of_the_pattern_table_for_the_chosen_monitor()
    {
        var page = Page("image", "pattern", 8, "Pass", "Fail", "N/A");
        var one = DisplayPatterns.Fill([page], DisplayPattern.Tg18Qc, PatternAnswer.Pass, 1);
        Assert.Equal(8, one.Count);
        Assert.All(one.Values, v => Assert.Equal("Pass", v));
        Assert.Equal("Pass", one[PageKeys.TableCell("image", "pattern", "m1", 8)]);
        var two = DisplayPatterns.Fill([page], DisplayPattern.Tg270Sqc, PatternAnswer.Fail, 2);
        Assert.Equal("Fail", two[PageKeys.TableCell("image", "pattern", "m2", 1)]);
        Assert.DoesNotContain(two.Keys, k => k.Contains(".m1#"));
    }

    [Fact]
    public void Yes_and_No_suites_take_Yes_and_No()
    {
        var page = Page("quality", "pattern", 7, "Yes", "No", "N/A");
        Assert.All(DisplayPatterns.Fill([page], DisplayPattern.Tg18Qc, PatternAnswer.Fail, 1).Values, v => Assert.Equal("No", v));
    }

    [Fact]
    public void The_uniformity_pattern_fills_its_own_table_and_other_patterns_fill_nothing()
    {
        var pages = new[] { Page("image", "pattern", 8, "Pass", "Fail", "N/A"), Page("image2", "un80", 1, "Pass", "Fail", "N/A") };
        var keys = DisplayPatterns.Fill(pages, DisplayPattern.Tg18Un80, PatternAnswer.Pass, 1);
        Assert.Equal("Pass", Assert.Single(keys).Value);
        Assert.Contains("image2", Assert.Single(keys).Key);
        Assert.Empty(DisplayPatterns.Fill(pages, DisplayPattern.Tg18Ct, PatternAnswer.Pass, 1));
        Assert.Empty(DisplayPatterns.Fill(pages, DisplayPattern.Tg18Qc, PatternAnswer.NotSure, 1));
        Assert.Empty(DisplayPatterns.Fill([Page("x", "other", 3, "Pass", "Fail")], DisplayPattern.Tg18Qc, PatternAnswer.Pass, 1));
        Assert.True(DisplayPatterns.CanFill(pages));
        Assert.False(DisplayPatterns.CanFill([Page("x", "other", 3, "Pass", "Fail")]));
    }

    [AvaloniaFact]
    public void The_dialog_enables_the_answers_after_the_pattern_has_been_seen_and_reports_what_it_filled()
    {
        var calls = new List<(DisplayPattern, PatternAnswer, int)>();
        var vm = new DisplayPatternsViewModel(null, (p, a, m) => { calls.Add((p, a, m)); return 8; });
        Assert.False(vm.CanAnswer);
        vm.AnswerCommand.Execute("Pass");
        Assert.Empty(calls);   // not seen yet
        DisplayPattern? shown = null;
        vm.ShowRequested += (p, _) => shown = p;
        vm.ShowCommand.Execute(null);
        Assert.Equal(DisplayPattern.Tg18Qc, shown);
        vm.PatternClosed();
        vm.MonitorText = vm.MonitorChoices[1];
        vm.AnswerCommand.Execute("Fail");
        Assert.Equal((DisplayPattern.Tg18Qc, PatternAnswer.Fail, 2), Assert.Single(calls));
        Assert.Contains("filled 8 cells", vm.Message);
        vm.AnswerCommand.Execute("NotSure");
        Assert.Single(calls);   // nothing written for Not sure
        vm.Selected = DisplayPatterns.All.First(p => p.Table is null);
        Assert.False(vm.CanAnswer);   // a new pattern must be looked at first
    }

    [AvaloniaFact]
    public void From_Tools_there_is_no_test_to_fill()
    {
        var vm = new DisplayPatternsViewModel(null);
        vm.PatternClosed();
        vm.AnswerCommand.Execute("Pass");
        Assert.Contains("Nothing is filled", vm.Message);
        Assert.False(vm.PicksMonitor);
    }
}
