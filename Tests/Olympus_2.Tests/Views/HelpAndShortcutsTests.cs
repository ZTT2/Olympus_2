using System.Text.RegularExpressions;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models.Cbt;
using Olympus_2.Models.Help;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.Tests.Views;

/// <summary>F1's user guide map and viewer, and the keyboard shortcuts catalogue behind Ctrl+/.</summary>
public sealed class HelpAndShortcutsTests
{
    private static string GuideFolder => Path.Combine(RepoRoot.Find(), "docs", "user-guide");

    /// <summary>The pages the sidebar opens (each item's Route) and the pages of the account menu.</summary>
    private static IEnumerable<ApplicationPageNames> MenuPages()
    {
        var shell = File.ReadAllText(Path.Combine(RepoRoot.Find(), "Views", "HomeView.axaml"));
        var routes = Regex.Matches(shell, "Route=\"([A-Za-z]+)\"").Select(m => Enum.Parse<ApplicationPageNames>(m.Groups[1].Value));
        return routes.Concat([ApplicationPageNames.Settings, ApplicationPageNames.Admin]).Distinct();
    }

    private static void AssertExists(UserGuideLink link, string what)
    {
        var path = Path.Combine(GuideFolder, link.File);
        Assert.True(File.Exists(path), $"{what}: {link.File} is not in docs/user-guide");
        var markdown = UserGuide.Load(link.File);
        Assert.True(markdown is not null, $"{what}: {link.File} is not embedded in the app");
        if (link.Anchor is null) return;
        var blocks = CbtMarkdown.Parse(UserGuide.ForViewer(markdown!));
        Assert.True(UserGuide.IndexOfAnchor(blocks, link.Anchor) >= 0, $"{what}: {link.File} has no heading #{link.Anchor}");
    }

    [Fact]
    public void Every_sidebar_and_account_menu_page_has_a_guide_that_exists()
    {
        var pages = MenuPages().ToList();
        Assert.Contains(ApplicationPageNames.EquipmentManager, pages);
        foreach (var page in pages)
        {
            Assert.True(UserGuide.Pages.ContainsKey(page), $"{page} has no entry in UserGuide.Pages");
            AssertExists(UserGuide.Pages[page], page.ToString());
        }
    }

    [Fact]
    public void Every_dialog_section_and_the_index_exist()
    {
        foreach (var (dialog, link) in UserGuide.Dialogs) AssertExists(link, dialog);
        AssertExists(new UserGuideLink(UserGuide.IndexFile), "index");
        // Every guide file ships with the app.
        foreach (var file in Directory.GetFiles(GuideFolder, "*.md"))
            Assert.NotNull(UserGuide.Load(Path.GetFileName(file)));
    }

    [Fact]
    public void F1_takes_the_innermost_dialog_with_a_section_else_the_page_else_the_index()
    {
        Assert.Equal(new UserGuideLink("dashboard.md"), UserGuide.For(ApplicationPageNames.Dashboard));
        Assert.Equal(new UserGuideLink("equipment-manager.md", "start-a-test"),
            UserGuide.For(ApplicationPageNames.Dashboard, ["TextBox", nameof(TestSessionEditorViewModel), nameof(SiteSurveyViewModel), nameof(HomeViewModel)]));
        Assert.Equal(new UserGuideLink("shielding.md"), UserGuide.For(ApplicationPageNames.Shielding, ["SomeOtherDialogViewModel"]));
        Assert.Equal(UserGuide.IndexFile, UserGuide.For(null).File);
    }

    [Fact]
    public void Headings_get_github_anchors_and_tables_become_bullets()
    {
        Assert.Equal("survey-a-site-one-screen-for-the-whole-visit", UserGuide.Slug("Survey a site (one screen for the whole visit)"));
        Assert.Equal("try-draft-on-unit", UserGuide.Slug("Try Draft On Unit…"));
        var text = UserGuide.ForViewer("# Guide\n\nSee [Boards](boards.md) and [ACR](https://www.acr.org).\n\n| Key | What it does |\n|---|---|\n| Ctrl+N | Add |\n| F2 | Edit \\| rename |\n\n---\n#### Deep\n```\na = 1\n```");
        var blocks = CbtMarkdown.Parse(text);
        Assert.Equal("See Boards and ACR.", string.Concat(blocks[1].Spans.Select(s => s.Text)));
        Assert.Contains(blocks[1].Spans, s => s.Url == "https://www.acr.org");
        var bullets = blocks.Where(b => b.Kind == CbtTextBlockKind.Bullet).ToList();
        Assert.Equal(2, bullets.Count);
        Assert.True(bullets[0].Spans[0].Bold);
        Assert.Equal("Ctrl+N: Add", string.Concat(bullets[0].Spans.Select(s => s.Text)));
        Assert.Equal("F2: Edit | rename", string.Concat(bullets[1].Spans.Select(s => s.Text)));
        Assert.Contains(blocks, b => b.Kind == CbtTextBlockKind.Heading3 && b.Spans[0].Text == "Deep");
        Assert.Contains(blocks, b => b.Spans.Any(s => s.Code && s.Text == "a = 1"));
        Assert.DoesNotContain(blocks, b => b.Spans.Any(s => s.Text.Contains("---")));
    }

    [AvaloniaFact]
    public void The_guide_viewer_opens_on_the_section_and_scrolls_to_it()
    {
        var guide = new UserGuideViewModel(new DialogManager(), new UserGuideLink("equipment-manager.md", "start-a-test"));
        Assert.Equal("User guide: Equipment Manager", guide.Title);
        Assert.Equal("Section: Start a test", guide.Lead);
        Assert.True(guide.AnchorIndex > 0);
        var view = new UserGuideView { DataContext = guide };
        var window = TestWindows.Show(view, 1600, 900);
        try
        {
            for (var i = 0; i < 4; i++) Dispatcher.UIThread.RunJobs();
            view.ScrollToSection();
            var scroll = view.GetVisualDescendants().OfType<ScrollViewer>().First(s => s.Name == "GuideScroll");
            Assert.True(scroll.Offset.Y > 0);
            var text = view.GetVisualDescendants().OfType<CbtTextView>().Single();
            Assert.Equal(guide.Blocks.Count, text.Children.Count);
        }
        finally
        {
            window.Close();
        }

        var missing = new UserGuideViewModel(new DialogManager(), new UserGuideLink("no-such-guide.md"));
        Assert.Equal(UserGuideViewModel.MissingText, string.Concat(missing.Blocks.Single().Spans.Select(s => s.Text)));
    }

    [AvaloniaFact]
    public void F1_and_ctrl_slash_open_one_dialog_each_over_the_shell()
    {
        GlobalConfig.currentUser = null;
        var home = new HomeViewModel(new PageFactory(name => new PageViewModel { PageName = name }));
        var first = home.ShowUserGuide([nameof(TestSessionEditorViewModel)]);
        Assert.NotNull(first);
        Assert.Equal("start-a-test", first!.Link.Anchor);
        Assert.Null(home.ShowUserGuide(null)); // one at a time
        first.Dismissed();
        Assert.NotNull(home.ShowUserGuide(null));

        var shortcuts = home.ShowKeyboardShortcuts();
        Assert.NotNull(shortcuts);
        Assert.Null(home.ShowKeyboardShortcuts());
        Assert.Equal(KeyboardShortcuts.Everywhere, shortcuts!.Groups[0].Area);
    }

    [AvaloniaFact]
    public void The_view_models_around_the_focus_are_found_innermost_first()
    {
        var inner = new TextBox { DataContext = "text" };
        var outer = new Border { DataContext = new KeyboardShortcutsViewModel(new DialogManager()), Child = new StackPanel { Children = { inner } } };
        var window = TestWindows.Show(outer, 400, 300);
        try
        {
            var names = HomeView.DialogsAround(inner);
            Assert.Equal("String", names[0]);
            Assert.Contains(nameof(KeyboardShortcutsViewModel), names);
            Assert.Empty(HomeView.DialogsAround(null));
        }
        finally
        {
            window.Close();
        }
    }

    [Fact]
    public void Key_texts_parse_to_gestures_with_cmd_read_as_ctrl()
    {
        Assert.Equal(new KeyGesture(Key.OemQuestion, KeyModifiers.Control), KeyboardShortcuts.Parse("Ctrl+/"));
        Assert.Equal(new KeyGesture(Key.Escape), KeyboardShortcuts.Parse("Esc"));
        Assert.Equal(new KeyGesture(Key.D1, KeyModifiers.Control), KeyboardShortcuts.Parse("Cmd+1"));
        Assert.Equal(new KeyGesture(Key.PageUp), KeyboardShortcuts.Parse("Page Up"));
        Assert.Null(KeyboardShortcuts.Parse("Double-click"));
        Assert.Null(KeyboardShortcuts.Parse("1 to 6"));
        Assert.True(KeyboardShortcuts.Contains(new KeyGesture(Key.Enter, KeyModifiers.Meta)));
    }

    /// <summary>Every key gesture a view declares in markup (KeyBinding Gesture, HotKey, InputGesture) is in the catalogue.</summary>
    [Fact]
    public void Every_gesture_declared_in_markup_is_in_the_catalogue()
    {
        var root = RepoRoot.Find();
        var gesture = new Regex("\\b(?:Gesture|HotKey|InputGesture)=\"([^\"{]+)\"");
        var found = new List<string>();
        foreach (var folder in new[] { "Views", "Controls", "Styles", "Olympus.Look" })
        foreach (var file in Directory.GetFiles(Path.Combine(root, folder), "*.axaml", SearchOption.AllDirectories))
        foreach (Match m in gesture.Matches(File.ReadAllText(file)))
        {
            var parsed = KeyGesture.Parse(m.Groups[1].Value);
            found.Add(m.Groups[1].Value);
            Assert.True(KeyboardShortcuts.Contains(parsed), $"{Path.GetFileName(file)}: {m.Groups[1].Value} is not in KeyboardShortcuts");
        }
        Assert.Contains("Ctrl+N", found);
        Assert.Contains("F1", found);
    }

    [Fact]
    public void The_catalogue_lists_the_shell_and_testing_keys_and_every_viewer_tool()
    {
        Assert.All(KeyboardShortcuts.All, s => Assert.NotEmpty(s.Keys));
        bool Has(string area, string keys) => KeyboardShortcuts.All.Any(s => s.Area == area && s.Keys.Contains(keys));
        Assert.True(Has(KeyboardShortcuts.Everywhere, "F1"));
        Assert.True(Has(KeyboardShortcuts.Everywhere, "Ctrl+/"));
        Assert.True(Has(KeyboardShortcuts.Everywhere, "Ctrl+K"));
        Assert.True(Has(KeyboardShortcuts.TestingDialog, "F11"));
        Assert.True(Has(KeyboardShortcuts.InputPages, "Ctrl+V"));
        foreach (var tool in ViewerShortcuts.ToolKeys.Values)
            Assert.True(Has(KeyboardShortcuts.Viewer, ViewerShortcuts.Text(tool)), $"{tool} is not listed");
        var groups = KeyboardShortcuts.Groups();
        Assert.Equal(groups.Count, groups.Select(g => g.Area).Distinct().Count());
        Assert.Equal("EVERYWHERE", groups[0].Label);
    }
}
