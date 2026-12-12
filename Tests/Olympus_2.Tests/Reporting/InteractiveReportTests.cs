using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing;
using Olympus_2.Services.Reporting;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;
using Xunit;

namespace Olympus_2.Tests.Reporting;

/// <summary>RPT.19 Interactive report: the parts made from the template and the report context, the filter and the dialog.</summary>
public class InteractiveReportTests
{
    private static ReportBlock Block(string type, string? props = null, string id = "b1", params string[] tags)
    {
        var block = ReportTestContext.Block(type, props, id);
        block.Tags.AddRange(tags);
        return block;
    }

    private static ReportLayout Layout(params ReportBlock[] blocks) => new() { Body = blocks.ToList() };

    private static InteractiveReport Build(ReportLayout layout, bool clientCopy = true, ReportContext? context = null) =>
        InteractiveReport.Build(layout, context ?? ReportTestContext.Sample(), new RenderOptions(ClientCopy: clientCopy));

    [Fact]
    public void Parts_follow_the_template_order_and_page_only_blocks_are_neither_shown_nor_counted()
    {
        var report = Build(Layout(
            Block("heading", "{\"text\":\"Results of the unit\"}", "h"),
            Block("spacer", null, "s"),
            Block("summaryTable", null, "t"),
            Block("text", "{\"text\":\"Closing words\"}", "x"),
            Block("keyImages", "{\"hideWhenEmpty\":false}", "k")));

        Assert.Equal(new[] { "h", "t", "x" }, report.Sections.Select(s => s.Id));
        Assert.Equal("Results of the unit", report.Sections[0].Title);
        Assert.Equal(InteractiveSectionKind.Tests, report.Sections[1].Kind);
        Assert.Equal(1, report.PdfOnlyCount);   // the key images; the spacer is page layout
    }

    [Fact]
    public void Internal_blocks_are_left_out_of_the_client_copy_as_in_the_pdf()
    {
        var layout = Layout(Block("text", "{\"text\":\"Staff only\"}", "i", "internal"), Block("text", "{\"text\":\"For the site\"}", "c"));

        Assert.Equal(new[] { "c" }, Build(layout, clientCopy: true).Sections.Select(s => s.Id));
        Assert.Equal(new[] { "i", "c" }, Build(layout, clientCopy: false).Sections.Select(s => s.Id));
    }

    [Fact]
    public void Readings_are_grouped_by_suite_section_with_their_inputs()
    {
        var section = Assert.Single(Build(Layout(Block("readings"))).Sections);

        Assert.Equal(new[] { "Tube", "Beam" }, section.Groups.Select(g => g.Name));
        var kvp = section.Tests.First(t => t.TestId == "kvp");
        Assert.True(kvp.IsPass);
        Assert.Contains(kvp.Readings, r => r.Label == "measured" && r.Value == "80.5");
        Assert.True(kvp.HasDetails);
    }

    [Fact]
    public void Tests_that_need_attention_list_the_failed_test_only()
    {
        var section = Assert.Single(Build(Layout(Block("failedTests"))).Sections);

        var test = Assert.Single(section.Tests);
        Assert.Equal("output", test.TestId);
        Assert.True(test.IsFailed);
        Assert.Equal("Bad", test.StatusTone);
        Assert.Null(Assert.Single(section.Groups).Name);
    }

    [Fact]
    public void A_chart_part_carries_the_points_of_its_history()
    {
        var context = ReportTestContext.Sample() with
        {
            History = new Dictionary<string, IReadOnlyList<ReportHistoryPoint>>
            {
                ["c"] = new[] { new ReportHistoryPoint(new DateTime(2025, 3, 1), 6.1, "Fail"), new ReportHistoryPoint(new DateTime(2026, 3, 2), 7.2, "Fail") }
            }
        };

        var section = Assert.Single(Build(Layout(Block("chart", null, "c")), context: context).Sections);

        Assert.Equal(InteractiveSectionKind.Chart, section.Kind);
        Assert.Equal(2, section.ChartPoints.Count);
    }

    [Fact]
    public void Failed_tests_only_keeps_failed_tests_and_hides_parts_left_empty()
    {
        var report = Build(Layout(Block("readings", null, "r"), Block("summaryTable", "{\"filter\":\"section\",\"section\":\"Beam\"}", "s")));
        var viewer = new InteractiveReportViewModel(new DialogManager(), report);

        Assert.Equal("3 tests · 2 passed · 1 failed", viewer.CountsText);
        viewer.FailedOnly = true;

        var readings = viewer.Sections[0];
        Assert.Equal(new[] { "output" }, readings.VisibleGroups.SelectMany(g => g.Tests).Select(t => t.TestId));
        Assert.Equal("1", readings.CountText);
        Assert.False(viewer.Sections[1].IsShown);   // the Beam section has no failed test
        Assert.False(viewer.ShowNoFailedTests);

        viewer.FailedOnly = false;
        Assert.True(viewer.Sections[1].IsShown);
        Assert.Equal(3, readings.VisibleGroups.Sum(g => g.Tests.Count));
    }

    [Fact]
    public void Collapse_all_and_expand_all_close_and_open_every_part()
    {
        var viewer = new InteractiveReportViewModel(new DialogManager(), Build(Layout(Block("readings", null, "r"), Block("notes", null, "n"),
            Block("text", "{\"text\":\"Words\"}", "t"))));

        viewer.CollapseAllCommand.Execute(null);
        Assert.All(viewer.Sections, s => Assert.False(s.IsExpanded));
        viewer.ExpandAllCommand.Execute(null);
        Assert.All(viewer.Sections, s => Assert.True(s.IsExpanded));
        Assert.Null(viewer.PdfOnlyNotice);
        Assert.False(viewer.CanOpenPdf);
    }

    [Fact]
    public void A_client_opens_only_a_signed_report_and_staff_any_complete_test()
    {
        var complete = new TestSession { Status = TestSession.Complete };
        var signed = new TestSession { Status = TestSession.Complete, SignedDate = new DateTime(2026, 3, 3) };
        var draft = new TestSession { Status = "Draft" };

        Assert.False(UnitTestingViewModel.CanOpenInteractiveReport(complete, isClient: true));
        Assert.True(UnitTestingViewModel.CanOpenInteractiveReport(signed, isClient: true));
        Assert.True(UnitTestingViewModel.CanOpenInteractiveReport(complete, isClient: false));
        Assert.False(UnitTestingViewModel.CanOpenInteractiveReport(draft, isClient: false));
        Assert.False(UnitTestingViewModel.CanOpenInteractiveReport(null, isClient: false));
    }

    [AvaloniaFact]
    public void The_dialog_view_shows_every_kind_of_part()
    {
        var context = ReportTestContext.Sample() with
        {
            History = new Dictionary<string, IReadOnlyList<ReportHistoryPoint>> { ["c"] = new[] { new ReportHistoryPoint(new DateTime(2026, 3, 2), 7.2, "Fail") } },
            FollowUps = new[] { new ReportFollowUp("Output out of range", "High", true, "output") }
        };
        var report = Build(Layout(Block("heading", "{\"text\":\"Results\"}", "h"), Block("findings", "{\"allPass\":\"All good\",\"someFail\":\"One test failed\"}", "f"),
            Block("readings", null, "r"), Block("followUps", null, "u"), Block("chart", null, "c")), context: context);
        var viewer = new InteractiveReportViewModel(new DialogManager(), report, openPdf: () => System.Threading.Tasks.Task.CompletedTask);
        var window = new Avalonia.Controls.Window { Width = 1280, Height = 900, Content = new InteractiveReportView { DataContext = viewer } };

        window.Show();
        viewer.Sections.Last().ToggleChartCommand.Execute(null);
        viewer.FailedOnly = true;
        window.Close();

        Assert.Equal(5, viewer.Sections.Count);
        Assert.Equal("One test failed", viewer.Sections[1].Text);
        Assert.True(viewer.Sections.Last().IsChartOpen);
        Assert.Contains("Open", report.Sections[2].Tests.First(t => t.TestId == "output").FollowUp);
    }
}
