using System;
using System.Globalization;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using ShadUI;
using Xunit;

namespace Olympus_2.Tests.ViewModels;

/// <summary>Lakeside Health (North) with two regions, East (East Clinic, overdue) and West (West Clinic), and Loose Clinic in no group.</summary>
internal sealed class GroupSeed : IDisposable
{
    public GroupSeed()
    {
        Db = TestDatabase.Create(includeSuites: true);
        Db.SkipAdminPasswordChange();
        CalendarTaskRepository.EnsureTables();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        (North, NorthUnit) = Site("North Clinic", 10);
        (East, EastUnit) = Site("East Clinic", 900);
        (West, WestUnit) = Site("West Clinic", 10);
        (Loose, LooseUnit) = Site("Loose Clinic", 10);
        Health = HealthSystems.Save(null, "Lakeside Health", null, [North], null, "Health system");
        EastRegion = HealthSystems.Save(null, "East Region", null, [East], Health, "Region");
        WestRegion = HealthSystems.Save(null, "West Region", null, [West], Health, "Region");
    }

    public TestDatabase Db { get; }
    public int North { get; }
    public int East { get; }
    public int West { get; }
    public int Loose { get; }
    public int NorthUnit { get; }
    public int EastUnit { get; }
    public int WestUnit { get; }
    public int LooseUnit { get; }
    public int Health { get; }
    public int EastRegion { get; }
    public int WestRegion { get; }

    public static string KeyOf(int group) => HealthSystemTree.Read().Find(group)!.Key;

    public (int Site, int Unit) Site(string name, int testedDaysAgo)
    {
        var (site, unit) = Db.AddSiteAndUnit(name, "SN " + name);
        Data.Db.Execute("UPDATE Units SET LastTested = $d WHERE ID = $id", ("$d", DateTime.Today.AddDays(-testedDaysAgo).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)), ("$id", unit.id));
        return (site.SiteID!.Value, unit.id!.Value);
    }

    public void Dispose()
    {
        GlobalConfig.currentUser = null;
        Db.Dispose();
    }
}

/// <summary>The Site Groups page, its dialogs, and the shared filter blocks.</summary>
public sealed class SiteGroupPageTests : IDisposable
{
    private readonly GroupSeed _s = new();

    public void Dispose() => _s.Dispose();

    /// <summary>The register's rows once the filters now are applied (they work off the UI thread).</summary>
    private static async Task<IReadOnlyList<EquipmentRegisterRow>> Shown(EquipmentRegisterViewModel register)
    {
        await register.ApplyFilters();
        return register.ShownRows.ToList();
    }

    private static HealthSystemItem Item(HealthSystemsViewModel page, string name) => page.Systems.Single(s => s.Name == name);

    [AvaloniaFact]
    public void The_page_shows_the_tree_and_goes_down_and_up_with_one_click()
    {
        var page = new HealthSystemsViewModel();

        Assert.Equal([("Lakeside Health", 1), ("East Region", 2), ("West Region", 2)], page.Systems.Select(s => (s.Name, s.Level)));
        Assert.Equal("Lakeside Health", page.SystemName);
        Assert.Equal("66 % up to date", page.OverallText);
        Assert.StartsWith("3 sites · 3 units · 2 of 3 up to date · 1 overdue", page.OverallDetail, StringComparison.Ordinal);
        Assert.Equal(["East Region", "West Region"], page.Groups.Select(g => g.Name));   // lowest first
        Assert.Equal(["North Clinic"], page.Sites.Select(g => g.Name));
        Assert.Equal("1 site is in no group", page.LooseSitesText);
        Assert.False(page.HasAbove);

        page.OpenLineCommand.Execute(page.Groups[0]);
        Assert.Equal("East Region", page.SystemName);
        Assert.Equal("0 % up to date", page.OverallText);
        Assert.Equal(["Lakeside Health"], page.Above.Select(a => a.Name));
        Assert.Equal(["East Clinic"], page.Sites.Select(a => a.Name));

        page.GoToCommand.Execute(page.Above[0]);
        Assert.Equal("Lakeside Health", page.SystemName);
    }

    [AvaloniaFact]
    public void The_editor_adds_a_group_inside_another_and_moves_a_group_with_all_in_it()
    {
        var add = new HealthSystemEditorViewModel(new DialogManager(), null, _s.EastRegion) { Name = "District 1" };
        Assert.Equal("East Region", add.Place!.Label);
        Assert.Equal("Region", add.Kind);
        add.Sites.All.Single(x => x.SiteId == _s.Loose).IsTicked = true;
        add.SaveCommand.Execute(null);
        Assert.Null(add.ValidationMessage);

        // Only the places that can hold it are offered: not itself and nothing in it.
        var move = new HealthSystemEditorViewModel(new DialogManager(), HealthSystems.Get(_s.EastRegion));
        Assert.Equal(["No group: at the top", "Lakeside Health", "West Region"], move.Places.Select(p => p.Label));
        move.Place = move.Places.Single(p => p.Id == _s.WestRegion);
        move.SaveCommand.Execute(null);

        var tree = HealthSystemTree.Read();
        Assert.Equal("Lakeside Health › West Region › East Region › District 1", tree.GroupOf(_s.Loose)!.Path);
        Assert.Equal("Lakeside Health › West Region › East Region", tree.GroupOf(_s.East)!.Path);
        Assert.Equal("Region", HealthSystems.Get(_s.EastRegion)!.Kind);
    }

    [AvaloniaFact]
    public void Several_searched_sites_go_into_a_group_in_one_step()
    {
        var more = Enumerable.Range(1, 5).Select(i => _s.Site($"Harbor {i}", 10).Site).ToList();
        var page = new HealthSystemsViewModel();
        page.Selected = Item(page, "West Region");
        Assert.Equal("6 sites are in no group", page.LooseSitesText);

        var assign = new AssignSitesViewModel(new DialogManager(), _s.WestRegion);
        Assert.True(assign.Sites.OnlyLoose);
        Assert.Equal(6, assign.Sites.Shown.Count);
        Assert.Equal("In no group", assign.Sites.Shown[0].Detail.Split(" · ")[^1]);
        assign.Sites.Search = "harb";
        Assert.Equal("Tick all 5 shown", assign.Sites.TickShownText);
        assign.Sites.TickShownCommand.Execute(null);
        assign.Sites.Search = "loose";   // the ticks stay while the search changes
        Assert.Equal("Assign 5 Sites", assign.PrimaryText);

        assign.Sites.OnlyLoose = false;
        assign.Sites.Search = "east region";
        Assert.Equal("Now in Lakeside Health › East Region", Assert.Single(assign.Sites.Shown).Detail.Split(" · ")[^1]);

        assign.AssignCommand.Execute(null);
        Assert.Null(assign.ValidationMessage);
        Assert.Equal("5 sites moved to West Region", assign.Result);
        Assert.Equal(more.Append(_s.West).Order(), HealthSystemTree.Read().OwnSites(_s.WestRegion).Order());
        Assert.Equal([_s.East], HealthSystemTree.Read().OwnSites(_s.EastRegion));
    }

    [AvaloniaFact]
    public void Assign_asks_for_a_group_and_for_a_site()
    {
        var assign = new AssignSitesViewModel(new DialogManager());
        assign.AssignCommand.Execute(null);
        Assert.Equal("Choose a group.", assign.ValidationMessage);
        assign.Place = assign.Places[0];
        assign.AssignCommand.Execute(null);
        Assert.Equal("Tick the sites to assign.", assign.ValidationMessage);
    }

    [AvaloniaFact]
    public void The_delete_question_says_where_the_sites_and_groups_go()
    {
        Assert.Equal("No site is deleted. Its 1 site moves up to Lakeside Health.", HealthSystemsViewModel.DeleteText(HealthSystems.Deletion(_s.EastRegion)!));
        Assert.Equal("No site is deleted. Its 1 site and 2 groups stay, in no group.", HealthSystemsViewModel.DeleteText(HealthSystems.Deletion(_s.Health)!));
        Assert.Equal("The group is empty. Only the group is deleted.", HealthSystemsViewModel.DeleteText(new HealthSystemDeletion("X", null, 0, 0)));
    }

    [AvaloniaFact]
    public async Task The_register_assigns_the_sites_of_the_selected_units_and_filters_by_group()
    {
        var page = new EquipmentManagerViewModel();
        var register = page.Register!;
        Assert.Equal(4, (await Shown(register)).Count);

        register.Filters.Chip(SiteGroupFilter.Key)!.Value = GroupSeed.KeyOf(_s.Health);
        Assert.Equal(new[] { _s.North, _s.East, _s.West }.Order(), (await Shown(register)).Select(r => r.SiteId).Order());
        Assert.Equal("Site group: Lakeside Health", register.Filters.Chip(SiteGroupFilter.Key)!.Text);
        Assert.Equal("Lakeside Health", register.ScopeText);

        // A site added to a group below it later is in the filter with no other step.
        HealthSystems.Assign([_s.Loose], _s.EastRegion);
        page.LoadSourceCommand.Execute(null);
        Assert.Equal(4, (await Shown(register)).Count);
        register.Filters.Chip(SiteGroupFilter.Key)!.Value = GroupSeed.KeyOf(_s.EastRegion);
        Assert.Equal(new[] { _s.East, _s.Loose }.Order(), (await Shown(register)).Select(r => r.SiteId).Order());
        Assert.Equal("Lakeside Health › East Region", (await Shown(register))[0].HealthSystem);

        register.SelectAllShownCommand.Execute(null);
        var (window, host) = DialogProbe.Show(page.Dialog, page.Toast);
        register.AssignToGroupCommand.Execute(null);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var assign = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(host).OfType<Olympus_2.Views.AssignSitesView>().Select(v => (AssignSitesViewModel)v.DataContext!).Single();
        Assert.Equal(new[] { _s.East, _s.Loose }.Order(), assign.Sites.Ticked.Order());
        assign.Place = assign.Places.Single(p => p.Id == _s.WestRegion);
        assign.AssignCommand.Execute(null);
        Assert.Equal(new[] { _s.East, _s.Loose, _s.West }.Order(), HealthSystemTree.Read().OwnSites(_s.WestRegion).Order());
        Assert.Empty((await Shown(register)));   // East Region is empty now
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_saved_view_with_a_group_opens_with_its_filter_and_stays_after_a_rename_and_a_move()
    {
        var first = new EquipmentManagerViewModel();
        first.Register!.Filters.Chip(SiteGroupFilter.Key)!.Value = GroupSeed.KeyOf(_s.EastRegion);
        var state = first.CaptureListView();

        HealthSystems.Save(_s.EastRegion, "Coast", null, null, null, "Region");
        var second = new EquipmentManagerViewModel();
        second.ApplyListView(state);
        Assert.Equal([_s.East], (await Shown(second.Register!)).Select(r => r.SiteId));
        Assert.Equal("Site group: Coast", second.Register!.Filters.Chip(SiteGroupFilter.Key)!.Text);

        // The chip comes only with the rows: a view that is put back before waits for it, and is kept until then.
        var bar = new FilterBarState();
        bar.ApplyFrom(state);
        Assert.Equal(state.Text(SiteGroupFilter.Key), bar.CaptureInto(new ListViewState()).Text(SiteGroupFilter.Key));
        var filter = new SiteGroupFilter(bar);
        filter.Refresh();
        Assert.Equal("Coast", filter.Chosen);
        Assert.True(filter.Keep(bar.Query, _s.East));
        Assert.False(filter.Keep(bar.Query, _s.West));
        Assert.False(filter.Keep(bar.Query, null));
        bar.ClearAll();
        Assert.True(filter.Keep(bar.Query, _s.West));
    }

    [AvaloniaFact]
    public async Task The_view_of_an_earlier_version_with_a_health_system_keeps_its_filter()
    {
        var page = new EquipmentManagerViewModel();
        page.ApplyListView(new ListViewState().With("HealthSystem", "East Region"));
        Assert.Equal([_s.East], (await Shown(page.Register!)).Select(r => r.SiteId));
    }

    [AvaloniaFact]
    public void The_chip_menu_shows_the_levels_and_names_each_group_plainly()
    {
        var page = new EquipmentManagerViewModel();
        var chip = page.Register!.Filters.Chip(SiteGroupFilter.Key)!;
        var items = ((System.Collections.IEnumerable)FilterBar.MenuFor(chip).ItemsSource!).Cast<Avalonia.Controls.MenuItem>().ToList();
        Assert.Equal(["Any", "Lakeside Health", "East Region", "West Region"], items.Select(i => Avalonia.Automation.AutomationProperties.GetName(i)));
        Assert.Equal(0, (items[1].Header as Avalonia.Controls.TextBlock)?.Margin.Left ?? 0);
        Assert.True(((Avalonia.Controls.TextBlock)items[2].Header!).Margin.Left > 0);
    }

    [AvaloniaFact]
    public void The_site_picker_and_the_tree_of_the_Site_Workspace_show_one_group()
    {
        var page = new SiteWorkspaceViewModel();
        Assert.Equal(4, page.SiteCards.Count);
        page.GroupChoice.Selected = page.GroupChoice.Options.Single(o => o.Label == "Lakeside Health");
        Assert.Equal(["East Clinic", "North Clinic", "West Clinic"], page.SiteCards.Select(c => c.Name));
        Assert.Equal(new[] { _s.North, _s.East, _s.West }.Order(), page.Nodes.Select(n => n.Key.Site).Distinct().Order());
        Assert.True(page.IsFiltering);

        var other = new SiteWorkspaceViewModel();
        other.ApplyListView(page.CaptureListView());
        Assert.Equal(3, other.SiteCards.Count);

        page.Show(_s.Loose);   // a site outside the group: the filter goes, the site shows
        Assert.False(page.GroupChoice.IsActive);
        Assert.Equal(_s.Loose, page.SelectedNode?.Key.Site);
        page.Show(_s.East);
        Assert.Contains(page.HeaderBadges, b => b.Text == "Part of Lakeside Health › East Region");
    }

    [AvaloniaFact]
    public void Search_finds_a_group_and_opens_it_for_staff_only()
    {
        var hit = Assert.Single(GlobalSearch.Find("east region"), h => h.Kind == SearchHit.SiteGroup);
        Assert.Equal((_s.EastRegion, "Region · Lakeside Health · 1 site"), (hit.Id, hit.Subtitle));

        GlobalConfig.currentUser = new User { Username = "c", AccessLevel = AccessLevels.Client };
        Assert.DoesNotContain(GlobalSearch.Find("region"), h => h.Kind == SearchHit.SiteGroup);
        Assert.Empty(HealthSystemTree.Read().Nodes);
        var choice = new SiteGroupChoice();
        choice.Use(HealthSystemTree.Read());
        Assert.False(choice.HasOptions);
    }

    [AvaloniaFact]
    public void The_editor_writes_only_what_the_user_changed()
    {
        var editor = new HealthSystemEditorViewModel(new DialogManager(), HealthSystems.Get(_s.EastRegion));
        // A sync run brings a move, a note and another site while the dialog is open.
        HealthSystems.Move(_s.EastRegion, _s.WestRegion);
        HealthSystems.Assign([_s.Loose], _s.EastRegion);
        HealthSystems.Assign([_s.East], _s.WestRegion);

        editor.Name = "Eastern Region";
        editor.SaveCommand.Execute(null);

        Assert.Null(editor.ValidationMessage);
        var tree = HealthSystemTree.Read();
        Assert.Equal("Lakeside Health › West Region › Eastern Region", tree.Find(_s.EastRegion)!.Path);
        Assert.Equal([_s.Loose], tree.OwnSites(_s.EastRegion));
        Assert.Contains(_s.East, tree.OwnSites(_s.WestRegion));

        // What the user does change counts.
        var second = new HealthSystemEditorViewModel(new DialogManager(), HealthSystems.Get(_s.EastRegion));
        second.Place = second.Places.Single(p => p.Id == _s.Health);
        foreach (var site in second.Sites.All) site.IsTicked = site.SiteId == _s.North;
        second.SaveCommand.Execute(null);
        tree = HealthSystemTree.Read();
        Assert.Equal("Lakeside Health › Eastern Region", tree.Find(_s.EastRegion)!.Path);
        Assert.Equal([_s.North], tree.OwnSites(_s.EastRegion));
    }

    [AvaloniaFact]
    public void The_tree_header_says_how_much_of_the_list_a_filter_shows()
    {
        var page = new SiteWorkspaceViewModel();
        Assert.Equal("4 sites · 4 units", page.TreeSummary);
        page.GroupChoice.Key = GroupSeed.KeyOf(_s.EastRegion);
        Assert.Equal("1 of 4 sites · 1 of 4 units", page.TreeSummary);
        page.GroupChoice.Clear();
        page.StatusFilter = SiteWorkspaceViewModel.StatusOverdue;
        Assert.Equal("1 of 4 sites · 1 of 4 units", page.TreeSummary);
        page.ClearFilterCommand.Execute(null);
        Assert.Equal("4 sites · 4 units", page.TreeSummary);
    }

    [AvaloniaFact]
    public void The_roll_up_line_names_the_open_follow_ups()
    {
        Db.Execute("""
            INSERT INTO TestSessions (UnitID, UnitType, TestDate, Status, OverallResult) VALUES ($u, 'CT', '2026-11-20', 'Complete', 'Fail');
            INSERT INTO TestIssues (SessionID, TestID, TestName, Severity, OpenedDate) VALUES (last_insert_rowid(), 'noise', 'Noise', 'Major', '2026-11-20')
            """, ("$u", _s.EastUnit));
        var page = new HealthSystemsViewModel();
        page.Selected = page.Systems.Single(s => s.Name == "Lakeside Health");
        Assert.Contains("1 open follow-up", page.OverallDetail);
        Assert.Contains("1 open follow-up", page.Groups.Single(c => c.Name == "East Region").Detail);
    }
}
