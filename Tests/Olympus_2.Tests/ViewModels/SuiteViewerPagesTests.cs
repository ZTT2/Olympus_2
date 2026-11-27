using Avalonia.Headless.XUnit;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;
using Xunit;

namespace Olympus_2.Tests.ViewModels;

public class SuiteViewerPagesTests
{
    [AvaloniaFact]
    public void View_suite_and_live_preview_use_read_only_demo_pages_and_boolean_words()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var suite = TestSessionEditorPagesTests.Suite();
        var viewer = new SuiteViewerTest(1, suite.Tests[0], suite.Constants, null, null, suite: suite);
        var page = Assert.Single(viewer.Pages);
        Assert.True(page.IsReadOnly);
        Assert.Equal("10", page.Cells[0].Text);
        Assert.Equal("No", page.Tables[0].Rows[0].Cells[1].Text);
        Assert.Equal(new[] { "A", "B" }, page.Tables[0].Rows[0].Cells[2].Items);
        page.Cells[0].Text = "99"; Assert.Equal("10", page.Cells[0].Text);
        var definition = new SuiteDefinition { Pages = suite.Pages.ToList(), Tests = suite.TestList.ToList() };
        var preview = new LivePreviewViewModel(suite.TestList[0], definition, "CT");
        var sample = Assert.Single(preview.Card!.Pages);
        Assert.True(sample.IsReadOnly);
        Assert.Equal("10", sample.Cells[0].Text);
        preview.Card.NotPerformed = true;
        preview.Card.NotPerformed = false;
        Assert.True(sample.IsReadOnly);
        Assert.Empty(new SuiteViewerTest(1, suite.Tests[0], suite.Constants, null, null).Pages);
    }

    private static SuiteViewerViewModel Dialog()
    {
        SuitePage Page(string id, string? test) => new() { Id = id, Name = id, Test = test, Cells = new() { new() { Id = "c" } } };
        var resolved = new ResolvedSuite
        {
            Pages = new[] { Page("pa", "a"), Page("sh", null), Page("pb", "b"), Page("orphan", null) },
            Tests = new[]
            {
                new ResolvedTest(new SuiteTest { Id = "a", Name = "A", Section = "S", Formula = "{data.sh.c}" }, ResolvedOrigin.Base),
                new ResolvedTest(new SuiteTest { Id = "b", Name = "B", Section = "S", Formula = "{data.sh.c} + 1" }, ResolvedOrigin.Base),
                new ResolvedTest(new SuiteTest { Id = "c", Name = "C", Section = "S", Formula = "1" }, ResolvedOrigin.Base)
            }
        };
        var assignment = new SuiteAssignment(new SuiteVersion { VersionNumber = 1 }, null, AssignmentSources.Retest, null, null, null, null, resolved);
        return new SuiteViewerViewModel(new DialogManager(), assignment, string.Empty);
    }

    [AvaloniaFact]
    public void Each_test_gets_its_own_pages_and_a_shared_page_is_one_view_model_under_every_test_that_reads_it()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var tests = Dialog().Sections.SelectMany(s => s.Tests).ToList();
        Assert.Equal(new[] { "pa", "sh" }, tests[0].Pages.Select(p => p.Definition.Id));
        Assert.Equal(new[] { "sh", "pb" }, tests[1].Pages.Select(p => p.Definition.Id));
        Assert.Empty(tests[2].Pages);
        Assert.All(tests.SelectMany(t => t.Pages), p => Assert.True(p.IsReadOnly));
        Assert.Same(tests[0].Pages[1], tests[1].Pages.Single(p => p.Definition.Id == "sh"));
        // pa, sh and pb are each built once for the dialog; the page nobody reads is not shown at all.
        Assert.Equal(3, tests.SelectMany(t => t.Pages).Distinct().Count());
    }
}
