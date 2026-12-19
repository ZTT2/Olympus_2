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

    private static SuitePage Labelled(string id, string table, string[] labels, params string[] items)
    {
        var page = Page(id, table, labels.Length, items);
        page.Tables[0].Rows.Labels = labels.ToList();
        return page;
    }

    private static readonly string[] TgLabels = ["Artifacts, Non-uniformities", "Grayscale Continuity", "0% - 5% Contrast", "95% - 100% Contrast", "Gray Steps", "Alphanumerics", "Line-pairs (center)", "Line-pairs (corners)"];

    private static List<int> Rows(Dictionary<string, string?> keys) =>
        keys.Keys.Select(k => { PageKeys.TryParse(k, out var p); return p.Row!.Value; }).Order().ToList();

    [Fact]
    public void A_pass_of_the_QC_pattern_fills_only_the_rows_its_question_covers_for_the_chosen_monitor()
    {
        var page = Labelled("image", "pattern", TgLabels, "Pass", "Fail", "N/A");
        var one = DisplayPatterns.Fill([page], DisplayPattern.Tg18Qc, PatternAnswer.Pass, 1);
        Assert.Equal([2, 3, 4, 5, 6, 7, 8], Rows(one));   // not "Artifacts, Non-uniformities"
        Assert.All(one.Values, v => Assert.Equal("Pass", v));
        var two = DisplayPatterns.Fill([page], DisplayPattern.Tg270Sqc, PatternAnswer.Pass, 2);
        Assert.Equal([2, 3, 4], Rows(two));               // the ramp and the 5% and 95% squares
        Assert.All(two.Keys, k => Assert.Contains(".m2#", k));
    }

    [Fact]
    public void A_fail_or_not_sure_fills_nothing_because_only_the_person_knows_which_row_failed()
    {
        var pages = new[] { Labelled("image", "pattern", TgLabels, "Pass", "Fail", "N/A"), Page("u", "un80", 1, "Pass", "Fail", "N/A") };
        foreach (var pattern in DisplayPatterns.All.Select(p => p.Pattern))
        {
            Assert.Empty(DisplayPatterns.Fill(pages, pattern, PatternAnswer.Fail, 1));
            Assert.Empty(DisplayPatterns.Fill(pages, pattern, PatternAnswer.NotSure, 1));
        }
    }

    [Fact]
    public void The_Yes_and_No_variant_skips_the_centring_and_the_three_QC_patches_the_drawing_does_not_show()
    {
        string[] labels = ["Test pattern centered appropriately?", "0%-5% contrast boxes visible?", "95%-100% contrast boxes visible?", "Alphanumerics sharp and legible?",
            "3 \"Quality Control\" patches visible (TG18)?", "Line-pair images distinct (center)?", "Line-pair images distinct (corners)?", "Grayscale ramps smooth?"];
        var keys = DisplayPatterns.Fill([Labelled("quality", "pattern", labels, "Yes", "No", "N/A")], DisplayPattern.Tg18Qc, PatternAnswer.Pass, 1);
        Assert.Equal([2, 3, 4, 6, 7, 8], Rows(keys));
        Assert.All(keys.Values, v => Assert.Equal("Yes", v));
    }

    [Fact]
    public void UN80_fills_its_own_table_and_the_artifacts_row_and_the_other_patterns_fill_nothing()
    {
        var pages = new[] { Labelled("image", "pattern", TgLabels, "Pass", "Fail", "N/A"), Labelled("image2", "un80", ["TG18-UN80 pattern assessment"], "Pass", "Fail", "N/A") };
        var keys = DisplayPatterns.Fill(pages, DisplayPattern.Tg18Un80, PatternAnswer.Pass, 1);
        Assert.Equal(2, keys.Count);
        Assert.Contains(PageKeys.TableCell("image2", "un80", "m1", 1), keys.Keys);
        Assert.Contains(PageKeys.TableCell("image", "pattern", "m1", 1), keys.Keys);
        Assert.Empty(DisplayPatterns.Fill(pages, DisplayPattern.Tg18Ct, PatternAnswer.Pass, 1));
        Assert.Empty(DisplayPatterns.Fill(pages, DisplayPattern.Tg18Un10, PatternAnswer.Pass, 1));
        Assert.Empty(DisplayPatterns.Fill([Labelled("x", "other", ["a"], "Pass", "Fail")], DisplayPattern.Tg18Qc, PatternAnswer.Pass, 1));
        Assert.True(DisplayPatterns.CanFill(pages));
        Assert.False(DisplayPatterns.CanFill([Page("x", "other", 3, "Pass", "Fail")]));
    }

    [Fact]
    public void The_practice_monitors_suite_gets_the_right_rows()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !Directory.Exists(Path.Combine(dir, "PracticeSuites"))) dir = Path.GetDirectoryName(dir);
        Assert.NotNull(dir);
        var json = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(dir!, "PracticeSuites", "monitors", "mammography-monitor.olympus-suite.json")))!;
        var pages = System.Text.Json.JsonSerializer.Deserialize<List<SuitePage>>(json["definition"]!["pages"]!.ToJsonString(), new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        var qc = DisplayPatterns.Fill(pages, DisplayPattern.Tg18Qc, PatternAnswer.Pass, 1);
        Assert.NotEmpty(qc);
        // Every filled row of the suite's pattern tables is one the QC question covers, and none is the artifacts row or a "Quality Control patches" row.
        foreach (var key in qc.Keys)
        {
            PageKeys.TryParse(key, out var k);
            var table = pages.Single(p => p.Id == k.Page).Tables.Single(t => t.Id == k.Table);
            var label = table.Rows.Labels![k.Row!.Value - 1];
            Assert.DoesNotContain("Artifacts", label);
            Assert.DoesNotContain("Quality Control", label);
        }

        var un80 = DisplayPatterns.Fill(pages, DisplayPattern.Tg18Un80, PatternAnswer.Pass, 2);
        Assert.Contains(un80.Keys, k => k.Contains(".un80.m2#1"));
        Assert.True(DisplayPatterns.CanFill(pages));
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
        Assert.Empty(calls);
        Assert.Empty(calls);
        Assert.Contains("Nothing is filled", vm.Message);   // a Fail is never written
        vm.AnswerCommand.Execute("Pass");
        Assert.Contains("Pass: filled 8 cells", vm.Message);
        vm.AnswerCommand.Execute("NotSure");
        Assert.Single(calls);   // nothing written for Not sure
        Assert.Equal((DisplayPattern.Tg18Qc, PatternAnswer.Pass, 2), calls[0]);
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

    [AvaloniaFact]
    public void A_typed_answer_is_not_empty_but_a_blank_cell_and_the_N_A_default_are()
    {
        var page = Labelled("image", "pattern", TgLabels, "Pass", "Fail", "N/A");
        var typed = PageKeys.TableCell("image", "pattern", "m1", 3);
        var vm = new InputPageViewModel(page, new Dictionary<string, string?> { [typed] = "Fail", [PageKeys.TableCell("image", "pattern", "m2", 3)] = "N/A" });
        Assert.False(TestSessionEditorViewModel.IsEmpty(vm, typed));
        Assert.True(TestSessionEditorViewModel.IsEmpty(vm, PageKeys.TableCell("image", "pattern", "m1", 4)));
        Assert.True(TestSessionEditorViewModel.IsEmpty(vm, PageKeys.TableCell("image", "pattern", "m2", 3)));
    }
}
