using System.Text.RegularExpressions;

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
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Olympus_2.sln"))) dir = dir.Parent;
        Assert.True(dir is not null, "Olympus_2.sln was not found above the test output folder");
        return File.ReadAllText(Path.Combine(dir!.FullName, "Views", "Designer", "InputPagesScreen.axaml"));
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
