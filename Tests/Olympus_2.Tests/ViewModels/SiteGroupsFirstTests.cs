using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using Xunit;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.ViewModels;

/// <summary>Show site groups first: the Site Workspace's lists of sites open with the groups, and a group opens its groups and its sites.</summary>
public sealed class SiteGroupsFirstTests : IDisposable
{
    private readonly GroupSeed _s = new();
    private readonly int _hill;
    private readonly int _district;

    public SiteGroupsFirstTests()
    {
        // Lakeside Health (North Clinic) > East Region (East Clinic, overdue) > Mountain District (Hill Clinic), West Region (West Clinic); Loose Clinic in none.
        (_hill, _) = _s.Site("Hill Clinic", 900);
        _district = HealthSystems.Save(null, "Mountain District", null, [_hill], _s.EastRegion);
        HealthSystems.Save(null, "Empty Network", null, []);
    }

    public void Dispose() => _s.Dispose();

    private static SiteWorkspaceViewModel Page(bool on = true)
    {
        SiteWorkspaceViewStore.SaveSiteGroupsFirst(on);
        return new SiteWorkspaceViewModel { IsSitePickerOpen = false };
    }

    private static string[] Lines(SiteWorkspaceViewModel page) => page.Nodes.Where(n => n.IsSiteGroup || n.IsSite).Select(n => $"{n.Title}: {n.Subtitle}").ToArray();

    private static string[] Badges(SiteWorkspaceViewModel page, string title) => page.Nodes.Single(n => n.Title == title).Badges.Select(b => b.Text).ToArray();

    private static string[] Path(SiteWorkspaceViewModel page) => page.TreePath.Select(c => c.Name).ToArray();

    private static void Open(SiteWorkspaceViewModel page, string group) => page.Nodes.Single(n => n.IsSiteGroup && n.Title == group).OpenCommand!.Execute(null);

    [Fact]
    public void A_level_holds_its_groups_and_its_own_sites_and_counts_every_site_below_once()
    {
        var tree = HealthSystemTree.Read();
        int[] all = [_s.North, _s.East, _s.West, _s.Loose, _hill];

        var top = SiteGroupLevel.At(tree, null, all);
        Assert.True(top.IsTop);
        Assert.Equal([("Lakeside Health", 4), ("Ungrouped sites", 1)], top.Groups.Select(g => (g.Name, g.Sites.Count)));   // the group without a site is left out
        Assert.Empty(top.Sites);

        var health = SiteGroupLevel.At(tree, GroupSeed.KeyOf(_s.Health), all);
        Assert.Equal([("East Region", 2), ("West Region", 1)], health.Groups.Select(g => (g.Name, g.Sites.Count)));
        Assert.Equal([_s.North], health.Sites);
        Assert.Null(health.ParentKey);

        var district = SiteGroupLevel.At(tree, GroupSeed.KeyOf(_district), all);
        Assert.Equal(["All site groups", "Lakeside Health", "East Region", "Mountain District"], district.Path.Select(p => p.Name));
        Assert.Equal(GroupSeed.KeyOf(_s.EastRegion), district.ParentKey);

        // A filter that hides the group's sites: the nearest group above that has one. A group that is gone: the top.
        Assert.Equal(GroupSeed.KeyOf(_s.Health), SiteGroupLevel.At(tree, GroupSeed.KeyOf(_district), [_s.North]).Key);
        Assert.True(SiteGroupLevel.At(tree, "gone", all).IsTop);
        Assert.True(SiteGroupLevel.At(tree, SiteGroupLevel.UngroupedKey, [_s.North]).IsTop);
        // No site is lost: the levels together hold each one once.
        var listed = tree.Nodes.Select(n => n.Key).Append(SiteGroupLevel.UngroupedKey).SelectMany(k => SiteGroupLevel.At(tree, k, all) is var l && l.Key == k ? l.Sites : new HashSet<int>());
        Assert.Equal(all.Order(), listed.Order());
    }

    [AvaloniaFact]
    public void The_list_is_as_before_until_the_option_is_on_and_the_option_is_kept_for_the_account()
    {
        var page = new SiteWorkspaceViewModel();
        Assert.True(page.HasSiteGroups);
        Assert.False(page.ShowSiteGroupsFirst);
        Assert.Equal(["East Clinic", "Hill Clinic", "Loose Clinic", "North Clinic", "West Clinic"], page.Nodes.Where(n => n.IsSite).Select(n => n.Title));
        Assert.False(page.HasTreePath);
        Assert.Empty(page.GroupCards);
        Assert.Equal(5, page.SiteCards.Count);
        Assert.Equal(5, page.RailSites.Count);

        page.ShowSiteGroupsFirst = true;
        Assert.Equal(["Lakeside Health: 4 sites", "Ungrouped sites: 1 site"], Lines(page));
        Assert.True(new SiteWorkspaceViewModel().ShowSiteGroupsFirst);

        // The same choice in Settings.
        var settings = new SettingsViewModel();
        Assert.True(settings is { HasSiteGroups: true, SiteGroupsFirst: true });
        settings.SiteGroupsFirst = false;
        Assert.False(new SiteWorkspaceViewModel().ShowSiteGroupsFirst);

        // Another account has its own choice.
        page.ShowSiteGroupsFirst = false;
        page.ShowSiteGroupsFirst = true;
        GlobalConfig.currentUser = new User { UserId = 990, Username = "other", AccessLevel = AccessLevels.Administrator };
        Assert.False(new SiteWorkspaceViewModel().ShowSiteGroupsFirst);
    }

    [AvaloniaFact]
    public void A_group_opens_its_groups_then_its_sites_with_the_marks_added_up_and_the_path_goes_back()
    {
        var page = Page();
        Assert.Equal(["2 overdue"], Badges(page, "Lakeside Health"));
        Assert.Equal(["All site groups"], Path(page));

        Open(page, "Lakeside Health");
        Assert.Equal(["East Region: 2 sites", "West Region: 1 site", "North Clinic: 1 unit"], Lines(page));
        Assert.Equal(["2 overdue"], Badges(page, "East Region"));
        Open(page, "East Region");
        Open(page, "Mountain District");
        Assert.Equal(["Hill Clinic: 1 unit"], Lines(page));
        Assert.Equal(["All site groups", "Lakeside Health", "East Region", "Mountain District"], Path(page));
        Assert.False(page.TreePath[^1].IsLink);

        // Sites work as before: units below, the record on the right.
        var hill = page.Nodes.Single(n => n.IsSite);
        hill.ToggleCommand!.Execute(null);
        Assert.Contains(page.Nodes, n => n.IsGroup);
        page.SelectedNode = page.Nodes.Single(n => n.IsSite);
        Assert.Equal("Hill Clinic", page.RecordTitle);

        page.GoUpOneGroupCommand.Execute(null);
        Assert.Equal("East Region", page.TreePath[^1].Name);
        Assert.Equal("Mountain District", page.SelectedNode?.Title);   // the line it came from
        Assert.Equal("Hill Clinic", page.RecordTitle);                 // the record stays
        page.TreePath[0].Open!.Execute(null);
        Assert.False(page.CanGoUpOneGroup);

        Open(page, "Ungrouped sites");
        Assert.Equal(["Loose Clinic: 1 unit"], Lines(page));

        // Kept while the app runs; the last record still shows.
        var again = new SiteWorkspaceViewModel();
        Assert.Equal(["All site groups", "Ungrouped sites"], Path(again));
        Assert.Equal("Hill Clinic", again.RecordTitle);
    }

    [AvaloniaFact]
    public void The_filter_text_finds_sites_units_and_groups_of_every_level_and_clearing_it_goes_back()
    {
        var page = Page();
        Open(page, "Lakeside Health");
        page.FilterText = "hill";
        Assert.Equal(["Hill Clinic: Lakeside Health › East Region › Mountain District"], Lines(page));
        Assert.Contains(page.Nodes, n => n.IsUnit);
        Assert.False(page.HasTreePath);
        page.FilterText = "SN Loose";
        Assert.Equal(["Loose Clinic: Ungrouped sites"], Lines(page));
        page.FilterText = "region";
        Assert.Equal(["East Region: Lakeside Health · 2 sites", "West Region: Lakeside Health · 1 site"], Lines(page));

        page.FilterText = string.Empty;
        Assert.Equal(["All site groups", "Lakeside Health"], Path(page));

        page.FilterText = "mountain";
        Open(page, "Mountain District");
        Assert.Equal(string.Empty, page.FilterText);
        Assert.Equal(["Hill Clinic: 1 unit"], Lines(page));
        page.FilterText = "nothing like it";
        Assert.True(page.NoNodesMatch);
    }

    [AvaloniaFact]
    public void The_other_filters_take_sites_out_of_the_groups_and_the_level_comes_back_after_them()
    {
        Db.Execute("UPDATE Units SET Modality = 'MRI' WHERE ID = $u", ("$u", _s.WestUnit));
        Db.Execute("UPDATE Units SET ServiceStatus = $r WHERE SiteID = $s", ("$r", UnitServiceStatus.Retired), ("$s", _hill));
        var page = Page();
        Assert.Equal(["1 overdue"], Badges(page, "Lakeside Health"));   // a retired unit is not counted, its site is
        page.ShowRetired = true;
        page.ShowRetired = false;
        page.ModalityFilter = page.ModalityOptions.Single(m => m.Contains("MRI"));
        Assert.Equal(["Lakeside Health: 1 site"], Lines(page));
        Open(page, "Lakeside Health");
        Assert.Equal(["West Region: 1 site"], Lines(page));
        page.ClearFilterCommand.Execute(null);
        Open(page, "East Region");

        // Nothing here is out of East Region but below it all is hidden: the list stands on the nearest group that has a site.
        page.GroupChoice.Key = GroupSeed.KeyOf(_s.WestRegion);
        Assert.Equal(["All site groups", "Lakeside Health"], Path(page));
        Assert.Equal(["West Region: 1 site"], Lines(page));
        page.ClearFilterCommand.Execute(null);
        Assert.Equal("East Region", page.TreePath[^1].Name);

        page.TreePath[0].Open!.Execute(null);
        page.StatusFilter = SiteWorkspaceViewModel.StatusOverdue;
        Assert.Equal(["Lakeside Health: 1 site"], Lines(page));
    }

    [AvaloniaFact]
    public void A_site_opened_from_elsewhere_shows_its_group_with_the_site_selected()
    {
        var page = Page();
        page.Show(_hill);
        Assert.Equal("Mountain District", page.TreePath[^1].Name);
        Assert.Equal((_hill, (int?)null), page.SelectedNode?.Key);
        page.Show(_s.Loose, _s.LooseUnit);
        Assert.Equal("Ungrouped sites", page.TreePath[^1].Name);
        Assert.Equal((_s.Loose, (int?)_s.LooseUnit), page.SelectedNode?.Key);

        // A filter that hides the site is cleared, as before; one that does not stays.
        page.GroupChoice.Key = GroupSeed.KeyOf(_s.Health);
        page.Show(_s.North);
        Assert.True(page.GroupChoice.IsActive);
        page.Show(_s.Loose);
        Assert.False(page.GroupChoice.IsActive);
        Assert.Equal((_s.Loose, (int?)null), page.SelectedNode?.Key);
    }

    [AvaloniaFact]
    public void The_rail_and_the_site_cards_stand_on_the_same_level()
    {
        var page = Page();
        Assert.Equal(["Lakeside Health, 4 sites", "Ungrouped sites, 1 site"], page.RailSites.Select(r => r.Name));
        Assert.True(page.RailSites[0] is { IsSiteGroup: true, IsBad: true, Initials: "LH" });
        Assert.False(page.CanRailGoUp);
        page.RailSites[0].Open.Execute(null);
        Assert.Equal(["East Region, 2 sites", "West Region, 1 site", "North Clinic"], page.RailSites.Select(r => r.Name));
        Assert.Equal("Go up to All site groups", page.RailUpText);

        page.ShowAllSites();
        Assert.Equal(["East Region", "West Region"], page.GroupCards.Select(c => c.Name));
        Assert.Equal(["North Clinic"], page.SiteCards.Select(c => c.Name));
        Assert.Equal(("2 sites · 2 units", "2 overdue"), (page.GroupCards[0].CountText, page.GroupCards[0].ChipText));
        page.GroupCards[1].Open.Execute(null);
        Assert.Equal(["West Clinic"], page.SiteCards.Select(c => c.Name));
        page.SiteFilterString = "clinic";
        Assert.Equal(5, page.SiteCards.Count);
        Assert.Equal("Lakeside Health › West Region", page.SiteCards.Single(c => c.Name == "West Clinic").GroupPath);
        page.SiteFilterString = "east reg";
        Assert.Equal(["East Region"], page.GroupCards.Select(c => c.Name));
        page.SiteFilterString = string.Empty;
        Assert.Equal("West Region", page.CardPath[^1].Name);

        page.IsSitePickerOpen = false;
        page.RailGoUpCommand.Execute(null);
        Assert.Equal("Lakeside Health", page.TreePath[^1].Name);
        page.RailSites.Single(r => r.SiteId == _s.North).Open.Execute(null);
        Assert.Equal("North Clinic", page.RecordTitle);
    }

    [AvaloniaFact]
    public void Without_a_group_and_for_an_account_that_is_not_staff_there_is_no_option_and_no_group()
    {
        // D364: a client or trainee reads no group at all, so the list is the plain one, over the sites it may see.
        var admin = GlobalConfig.currentUser!;
        SiteWorkspaceViewStore.SaveSiteGroupsFirst(true);
        foreach (var group in new[] { AccessLevels.Client, AccessLevels.Trainee })
        {
            GlobalConfig.currentUser = new User { UserId = admin.UserId, Username = "x", AccessLevel = group };
            var other = new SiteWorkspaceViewModel();
            Assert.False(other.HasSiteGroups);
            Assert.DoesNotContain(other.Nodes, n => n.IsSiteGroup);
            Assert.Empty(other.GroupCards);
            Assert.Empty(other.TreePath);
            Assert.False(new SettingsViewModel().HasSiteGroups);
        }

        GlobalConfig.currentUser = admin;
        foreach (var group in HealthSystems.All()) HealthSystems.Delete(group.Id);
        var page = new SiteWorkspaceViewModel();
        Assert.False(page.HasSiteGroups);
        Assert.Equal(5, page.Nodes.Count(n => n.IsSite));
    }

    [AvaloniaFact]
    public void The_open_follow_ups_of_every_site_below_are_added_up_on_the_line_the_card_and_the_rail()
    {
        foreach (var unit in new[] { _s.NorthUnit, _s.WestUnit, _s.WestUnit })
        {
            Db.Execute("INSERT INTO TestSessions (UnitID, UnitType, ProtocolName, ProtocolVersion, TestDate, TestType, Physicist, Status, CreatedDate, ModifiedDate) VALUES ($u, 'CT', 'P', 1, '2026-12-01', 'Annual', 'T', 'Completed', '2026-12-01', '2026-12-01')", ("$u", unit));
            Db.Execute("INSERT INTO TestIssues (SessionID, TestID, TestName, Severity, OpenedDate) SELECT MAX(ID), 'noise', 'Noise', 'Major', '2026-12-01' FROM TestSessions");
        }

        var page = Page();
        Assert.Equal(["2 overdue", "3 open"], Badges(page, "Lakeside Health"));
        Open(page, "Lakeside Health");
        Assert.Equal(["2 open"], Badges(page, "West Region"));
        Assert.True(page.RailSites.Single(r => r.Name.StartsWith("West Region")) is { IsBad: false, IsWarn: true });
        page.ShowAllSites();
        Assert.Equal("1 site · 1 unit · 2 open follow-ups", page.GroupCards.Single(c => c.Name == "West Region").CountText);
    }

    [AvaloniaFact]
    public void A_practice_of_144_sites_and_580_units_asks_the_database_for_nothing_when_a_level_opens()
    {
        // 139 more sites in 24 groups of three levels (some loose), and 580 units in all.
        Db.Execute("WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 139) INSERT INTO Sites (FacilityName, SiteName, Shortcode, AddressLine1, City, State, ZIP) SELECT 'Big ' || i, 'Big ' || i, 'B' || i, '1 Example Street', 'Albany', 'NY', '12201' FROM n");
        var sites = EquipmentManager.GetSites().Where(s => s.Name!.StartsWith("Big ")).Select(s => s.SiteID!.Value).ToList();
        Assert.Equal(139, sites.Count);
        Db.Execute("WITH RECURSIVE n(i) AS (SELECT 0 UNION ALL SELECT i + 1 FROM n WHERE i < 574) INSERT INTO Units (SiteID, Modality, Make, Model, SerialNumber) SELECT $first + i % 139, 'CT', 'GE', 'M', 'BIG' || i FROM n", ("$first", sites.Min()));
        var left = new Queue<int>(sites);
        List<int> Take(int count) => Enumerable.Range(0, count).Select(_ => left.Dequeue()).ToList();
        for (var a = 0; a < 2; a++)
        {
            var network = HealthSystems.Save(null, $"Network {a}", null, Take(5));
            for (var b = 0; b < 2; b++)
            {
                var region = HealthSystems.Save(null, $"Region {a}{b}", null, Take(5), network);
                for (var c = 0; c < 4; c++) HealthSystems.Save(null, $"District {a}{b}{c}", null, Take(5), region);
            }
        }

        double Median(Func<SiteWorkspaceViewModel> open)
        {
            open();
            return Enumerable.Range(0, 7).Select(_ => { var watch = System.Diagnostics.Stopwatch.StartNew(); open(); return watch.Elapsed.TotalMilliseconds; }).Order().ElementAt(3);
        }

        var plain = Median(() => Page(false));
        var byGroup = Median(() => Page());
        var page = Page();
        Assert.Equal(144, page.Nodes.Where(n => n.IsSiteGroup).Sum(n => int.Parse(n.Subtitle.Split(' ')[0], CultureInfo.InvariantCulture)));

        // Without the tables any read would fail: a level comes from what the page read when it opened.
        foreach (var table in new[] { "HealthSystems", "Units", "Sites" }) Db.Execute($"ALTER TABLE {table} RENAME TO Gone{table}");
        var level = System.Diagnostics.Stopwatch.StartNew();
        Open(page, "Network 0");
        Open(page, "Region 00");
        Open(page, "District 000");
        var clicks = level.Elapsed.TotalMilliseconds / 3;
        Assert.Equal(5, page.Nodes.Count(n => n.IsSite));
        page.FilterText = "district 1";
        Assert.Equal(8, page.Nodes.Count(n => n.IsSiteGroup));
        TestContext.Current.TestOutputHelper?.WriteLine($"open: list {plain:0} ms, groups first {byGroup:0} ms; one level {clicks:0.0} ms");
        Assert.True(byGroup < plain * 2 + 100, $"groups first {byGroup:0} ms, the plain list {plain:0} ms");
        Assert.True(clicks < 500, $"one level {clicks:0} ms");
    }

    // ---- in a window

    private static void Settle(Window window)
    {
        for (var i = 0; i < 3; i++)
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
        }
    }

    private static T Named<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().First(c => c.IsEffectivelyVisible && AutomationProperties.GetName(c) == name);

    private static void Click(Window window, Control control)
    {
        var at = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Settle(window);
    }

    private static void Press(Window window, PhysicalKey key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        window.KeyPressQwerty(key, modifiers);
        window.KeyReleaseQwerty(key, modifiers);
        Settle(window);
    }

    [AvaloniaFact]
    public void In_the_window_the_mouse_and_the_keys_go_into_a_group_and_back()
    {
        SiteWorkspaceViewStore.SaveSiteGroupsFirst(true);
        var home = new HomeViewModel(new PageFactory(name => name == ApplicationPageNames.SiteWorkspace ? new SiteWorkspaceViewModel() : new PageViewModel { PageName = name }));
        home.GoToSettingsCommand.Execute(null);
        home.OpenSiteWorkspace(_s.Loose, null);
        var page = Assert.IsType<SiteWorkspaceViewModel>(home.CurrentView);
        var window = new Window { Width = 1500, Height = 900, Content = new HomeView { DataContext = home } };
        window.Show();
        try
        {
            Settle(window);
            var list = Named<ListBox>(window, "Sites and units");
            Click(window, Named<Button>(window, "Go up to All site groups"));
            Click(window, Named<Button>(list, "Open Lakeside Health, 4 sites, 2 overdue"));
            Assert.Equal("Lakeside Health", page.TreePath[^1].Name);
            Assert.True(list.IsKeyboardFocusWithin);   // the keys go on in the list

            Click(window, (Control)list.ContainerFromIndex(2)!);
            Assert.Equal("North Clinic", page.RecordTitle);

            // The keyboard: up to the first group, Enter goes in, Backspace and Alt+Left come back.
            Press(window, PhysicalKey.ArrowUp);
            Press(window, PhysicalKey.ArrowUp);
            Assert.Equal("East Region", page.SelectedNode?.Title);
            Assert.Equal("North Clinic", page.RecordTitle);
            Press(window, PhysicalKey.Enter);
            Assert.Equal("East Region", page.TreePath[^1].Name);
            Press(window, PhysicalKey.ArrowDown);
            Press(window, PhysicalKey.Backspace);
            Assert.Equal("Lakeside Health", page.TreePath[^1].Name);
            Assert.Equal("East Region", page.SelectedNode?.Title);
            Press(window, PhysicalKey.ArrowLeft, RawInputModifiers.Alt);
            Assert.False(page.HasTreePath && page.TreePath.Count > 1);
            Assert.Same(page, home.CurrentView);

            // At the top Alt+Left is the shell's Back again. In the filter box Backspace only deletes.
            Open(page, "Lakeside Health");
            Settle(window);
            var box = window.GetVisualDescendants().OfType<TextBox>().First(b => b.Name == "TreeFilter");
            box.Focus();
            Press(window, PhysicalKey.Backspace);
            Assert.Equal("Lakeside Health", page.TreePath[^1].Name);
            page.TreePath[0].Open!.Execute(null);
            Settle(window);
            list.ContainerFromIndex(0)!.Focus();
            Assert.Equal("East Clinic", page.RecordTitle);
            Press(window, PhysicalKey.ArrowLeft, RawInputModifiers.Alt);
            Assert.Equal("North Clinic", Assert.IsType<SiteWorkspaceViewModel>(home.CurrentView).RecordTitle);   // the record before East Clinic
            Assert.Equal("Lakeside Health", page.TreePath[^1].Name);                                            // and the list at its group
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void In_the_window_a_new_level_starts_at_its_first_line()
    {
        var page = Page();
        var window = new Window { Width = 1500, Height = 900, Content = new SiteWorkspaceView { DataContext = page } };
        window.Show();
        try
        {
            Settle(window);
            foreach (var site in new[] { _s.Loose, _hill, _s.Loose })
            {
                page.Show(site);
                Settle(window);
                page.TreePath[0].Open!.Execute(null);
                Settle(window);
                var list = Named<ListBox>(window, "Sites and units");
                Assert.Equal(0, list.Scroll!.Offset.Y);
                Assert.True(list.ContainerFromIndex(0)!.TranslatePoint(default, list)!.Value.Y >= 0);
            }
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void In_the_window_a_group_card_opens_its_level_and_the_box_turns_the_option_off()
    {
        var page = Page();
        page.IsSitePickerOpen = true;
        var window = new Window { Width = 1500, Height = 900, Content = new SiteWorkspaceView { DataContext = page } };
        window.Show();
        try
        {
            Settle(window);
            var picker = window.GetVisualDescendants().OfType<SitePicker>().Single();
            Assert.Equal(3, picker.GetVisualDescendants().OfType<Button>().Count(b => b.Classes.Contains("SiteCard")));   // two groups and Add Site
            Click(window, Named<Button>(picker, "Open Lakeside Health, 4 sites · 4 units, 2 overdue"));
            Assert.NotNull(Named<Button>(picker, "North Clinic"));
            Press(window, PhysicalKey.Backspace);
            Assert.True(page.CardPath.Count == 1);

            var option = picker.GetVisualDescendants().OfType<CheckBox>().Single(b => b.Name == "GroupsFirstBox");
            Assert.True(option is { IsEffectivelyVisible: true, IsChecked: true });
            Click(window, option);
            Assert.False(page.ShowSiteGroupsFirst);
            Assert.Equal(5, page.SiteCards.Count);
            Assert.NotNull(Named<Button>(picker, "Hill Clinic"));
        }
        finally
        {
            window.Close();
        }
    }
}
