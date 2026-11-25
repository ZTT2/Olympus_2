using System.Text.RegularExpressions;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Views;

/// <summary>
///     The Input Pages screen of the Test Suites designer: the page editor grows with every row, column and table
///     added, so it must scroll inside the screen; and the pages list must keep its rows to its own width, so a
///     long page name is trimmed instead of pushing the "Owned" chip out of sight.
/// </summary>
public class InputPagesScreenLayoutTests
{
    private static string Source()
    {
        return File.ReadAllText(Path.Combine(RepoRoot.Find(), "Views", "Designer", "InputPagesScreen.axaml"));
    }

    [Fact]
    public void The_page_editor_scrolls_inside_the_screen()
    {
        Assert.Matches(new Regex(@"<ScrollViewer\b[^>]*>\s*<views:PageEditorView\b", RegexOptions.Singleline), Source());
    }

    [Fact]
    public void The_pages_list_keeps_its_rows_to_its_own_width()
    {
        var list = Regex.Match(Source(), @"<ListBox\b[^>]*x:Name=""PageList""[^>]*>", RegexOptions.Singleline);
        Assert.True(list.Success, "the PageList ListBox was not found");
        Assert.Contains(@"ScrollViewer.HorizontalScrollBarVisibility=""Disabled""", list.Value);
    }
}
