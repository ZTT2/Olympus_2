using Avalonia.Headless.XUnit;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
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
}
