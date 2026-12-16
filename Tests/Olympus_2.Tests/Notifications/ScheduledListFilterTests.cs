using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Lists;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.ViewModels;
using Olympus_2.ViewModels;
using Xunit;

namespace Olympus_2.Tests.Notifications;

/// <summary>
/// A scheduled export of a filtered list never holds more than the list showed (Q80): a filter that the export has no column for, or that
/// the list can't name, refuses the schedule, and a schedule that is saved already stops with a problem its owner sees.
/// </summary>
public sealed class ScheduledListFilterTests : IDisposable
{
    private const string CannotKeep = "This list has a filter that a scheduled export cannot keep";
    private readonly GroupSeed _s = new();
    private readonly string _folder = Directory.CreateTempSubdirectory("olympus-list-filter").FullName;

    public void Dispose()
    {
        _s.Dispose();
        Directory.Delete(_folder, true);
    }

    private static string? Draft(ListSnapshot list, out ExportSchedule? draft) => ExportSchedules.DraftFromList(list, GlobalConfig.currentUser, out draft);

    private static ListSnapshot Units(params string[] filters) => new("Units", ["Site", "Unit"], []) { Filters = filters, NamesFilters = true };

    [AvaloniaTheory]
    [InlineData("Site group: East Region")]
    [InlineData("Tag: Mobile")]
    [InlineData("Overdue")]
    public void A_filter_the_export_has_no_column_for_is_refused_and_stops_a_saved_schedule(string filter)
    {
        Assert.StartsWith(CannotKeep, Draft(Units("Modality: CT", filter), out var draft));
        Assert.Null(draft);

        var store = new ExportScheduleStore(() => Path.Combine(_folder, ExportScheduleStore.FileName));
        var user = GlobalConfig.currentUser!.UserId!.Value;
        store.Save(user, new ExportScheduleState { Schedules = [new ExportSchedule { Source = ExportSource.Units, ColumnFilters = [filter], Recipients = ["pat@example.test"], Frequency = ExportFrequency.Daily }] });
        var notices = new List<string>();
        void Raised(string title, string message) => notices.Add(message);
        var service = ScheduledSends.HasService;
        UserNotices.Raised += Raised;
        ScheduledSends.HasService = () => true;
        try
        {
            Assert.Equal(0, ExportSchedules.RunDue(user, new DateTime(2026, 12, 9, 12, 0, 0), store));
        }
        finally
        {
            ScheduledSends.HasService = service;
            UserNotices.Raised -= Raised;
        }

        Assert.Contains(filter, Assert.Single(store.Load(user).Schedules).LastProblem);
        Assert.Contains(CannotKeep, Assert.Single(notices));
    }

    [AvaloniaFact]
    public void A_list_that_cannot_name_its_filters_is_refused_and_so_is_a_schedule_made_before_they_were_kept()
    {
        Assert.Contains("cannot tell which filters", Draft(new ListSnapshot("Units", ["Site", "Unit"], []), out _));
        var old = new ExportSchedule { Source = ExportSource.Units, ListName = "Units", Recipients = ["pat@example.test"] };
        Assert.Contains("save it again", Assert.Throws<ArgumentException>(() => ExportSchedules.MakeFile(old, DateTime.Now)).Message);
        old.NamesFilters = true;
        Assert.NotEmpty(ExportSchedules.MakeFile(old, DateTime.Now).Data);

        // The menu of Follow-ups made one with every site, whatever the list showed: it stops until its owner opens and saves it.
        var menu = new ExportSchedule { Source = ExportSource.OpenFollowUps, ListName = "Open follow-ups", Recipients = ["pat@example.test"] };
        Assert.Contains("save it again", Assert.Throws<ArgumentException>(() => ExportSchedules.MakeFile(menu, DateTime.Now)).Message);
        var store = new ExportScheduleStore(() => Path.Combine(_folder, ExportScheduleStore.FileName));
        var user = GlobalConfig.currentUser!.UserId!.Value;
        var dialog = new ScheduleExportViewModel(new ShadUI.DialogManager(), menu, false, store: store, userId: () => user, practiceAddresses: () => ["pat@example.test"]);
        Assert.Contains("without filters", dialog.WhatIsSent);
        dialog.SaveCommand.Execute(null);
        Assert.NotEmpty(ExportSchedules.MakeFile(Assert.Single(store.Load(user).Schedules), DateTime.Now).Data);
    }

    [AvaloniaFact]
    public void A_grid_says_whether_it_can_name_its_filters()
    {
        var bar = new FilterBarState();
        bar.AddToggle("Overdue", "Overdue").IsActive = true;
        ListSnapshot Of(object? context)
        {
            var grid = new TreeDataGrid { Source = new FlatTreeDataGridSource<string>(["a"]).WithReadOnlyText("Site", s => s) };
            ListTools.SetIsEnabled(grid, true);
            ListTools.SetTitle(grid, "Units");
            var window = new Window { Content = grid, DataContext = context };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var list = ListTools.Snapshot(grid, selectedOnly: false, out _)!;
            window.Close();
            return list;
        }

        Assert.False(Of(null).NamesFilters);
        var named = Of(new { Filters = bar });
        Assert.True(named.NamesFilters);
        Assert.Equal(["Overdue"], named.Filters);
    }

    /// <summary>Every filter of every list that can be scheduled: it is kept as a column of the export, or the list is refused.</summary>
    [AvaloniaFact]
    public void No_filter_of_a_list_that_can_be_scheduled_is_dropped()
    {
        HealthSystems.Assign([_s.East], _s.EastRegion);
        var followUps = new FollowUpsViewModel();
        var manager = new EquipmentManagerViewModel();
        var equipment = new TestEquipmentViewModel();
        Dispatcher.UIThread.RunJobs();
        (string Title, FilterBarState Filters, Func<ListSnapshot?> List)[] lists =
        [
            ("Units", manager.Register!.Filters, () => new ListSnapshot("Units", [], []) { Filters = manager.Register!.Filters.Describe(), NamesFilters = true }),
            ("Test equipment", equipment.Filters, () => new ListSnapshot("Test equipment", [], []) { Filters = equipment.Filters.Describe(), NamesFilters = true }),
            ("Follow-ups", followUps.Filters, () => followUps.SnapshotList([]))
        ];
        foreach (var (title, filters, list) in lists)
        {
            filters.ClearAll();
            Assert.Null(Draft(list()!, out _));
            foreach (var chip in filters.Chips.ToList())
            {
                filters.ClearAll();
                if (chip.IsChoice) chip.Choose(chip.Options[0]);
                else chip.IsActive = true;
                AssertKept(title, chip.Text, list()!);
            }

            filters.ClearAll();
            filters.SearchText = "North";
            filters.CommitSearch();
            Assert.Null(Draft(list()!, out var searched));
            Assert.Equal("North", searched!.Search);
        }

        // The site box of Follow-ups is not in its filter bar.
        followUps.Filters.ClearAll();
        followUps.SelectedSite = new FollowUpSiteOption(_s.East, "East Clinic");
        Assert.Null(Draft(followUps.SnapshotList([])!, out var ofSite));
        Assert.Equal(["Site: East Clinic"], ofSite!.ColumnFilters);
    }

    private static void AssertKept(string title, string filter, ListSnapshot list)
    {
        Assert.Contains(filter, list.Filters);
        var problem = Draft(list, out var draft);
        var column = filter.Split(": ")[0];
        if (filter.Contains(": ") && ExportSchedules.ColumnsOf(ExportSchedules.SourceForTitle(title)!.Value).Contains(column)) Assert.Contains(filter, draft!.ColumnFilters);
        else Assert.StartsWith(CannotKeep, problem);
    }

    [AvaloniaFact]
    public void The_lists_that_can_be_scheduled_are_the_ones_checked_here()
    {
        var root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "Olympus_2.sln"))) root = Path.GetDirectoryName(root)!;
        var titles = new[] { "Views", "ViewModels", "Models" }.SelectMany(f => Directory.EnumerateFiles(Path.Combine(root, f), "*.*", SearchOption.AllDirectories))
            .Where(f => f.EndsWith(".axaml") || f.EndsWith(".cs"))
            .SelectMany(f => Regex.Matches(File.ReadAllText(f), "ListTools\\.Title=\"([^\"]+)\"|ListSnapshot\\.Of\\(\"([^\"]+)\"|new ListSource<\\w+>\\(\"([^\"]+)\"")
                .Select(m => $"{Path.GetFileNameWithoutExtension(f).Split('.')[0]}: {m.Groups[1].Value}{m.Groups[2].Value}{m.Groups[3].Value}"))
            .Where(t => ExportSchedules.SourceForTitle(t[(t.IndexOf(": ", StringComparison.Ordinal) + 2)..]) is not null).Distinct().Order(StringComparer.Ordinal);
        // ClientUnitsTab: client accounts schedule nothing. ShieldingView: it has no filter bar, so it can't name its filters and is refused.
        Assert.Equal(["ClientUnitsTab: Units", "EquipmentRegisterView: Units", "FollowUpViewModels: Follow-ups", "ShieldingView: Units", "TestEquipmentView: Test equipment"], titles);
    }

    [AvaloniaFact]
    public void The_columns_named_for_an_export_are_the_ones_it_has()
    {
        foreach (var source in Enum.GetValues<ExportSource>().Where(s => !ExportSchedules.IsReport(s)))
            Assert.Equal(ExportSchedules.Build(source, DateTime.Now).Headers, ExportSchedules.ColumnsOf(source));
    }
}
