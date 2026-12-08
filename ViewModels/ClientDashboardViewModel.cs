using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>What a Client Dashboard tile counts; a click on it filters Your units to the units it counts.</summary>
public enum ClientTileKind { Overdue, DueSoon, Visits, FollowUps }

/// <summary>One of the Client Dashboard's four tiles (looks like the Dashboard's attention tiles).</summary>
public sealed partial class ClientTile(ClientTileKind kind, string label) : ObservableObject
{
    public ClientTileKind Kind { get; } = kind;
    public string Label { get; } = label;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsUrgent), nameof(IsWarning), nameof(AccessibleName))]
    private int _count;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(AccessibleName))]
    private string _hint = string.Empty;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(AccessibleName))]
    private bool _isActive;

    /// <summary>Overdue units: the count in the error colour.</summary>
    public bool IsUrgent => Count > 0 && Kind == ClientTileKind.Overdue;

    /// <summary>Due soon and follow-ups: the count in the warning colour. A planned visit is good news, so it stays plain.</summary>
    public bool IsWarning => Count > 0 && Kind is ClientTileKind.DueSoon or ClientTileKind.FollowUps;

    public string AccessibleName =>
        $"{Label}: {Count}. {Hint}. " + (IsActive ? "Click to show every unit again." : "Click to show only these units.");
}

/// <summary>A site in the Client Dashboard's site picker; a null id is every site the account sees.</summary>
public sealed record SiteFilterChoice(int? Id, string Name)
{
    public override string ToString() => Name;
}

/// <summary>A site's units in Your units: "Main Hospital (4)" over its rows.</summary>
public sealed record ClientUnitGroup(string SiteName, IReadOnlyList<ClientUnitRow> Items)
{
    public string Header => $"{SiteName} ({Items.Count})";
}

/// <summary>Where a Client Dashboard row opens: a site and unit in the Client Report Viewer, on a unit tab (null: Details).</summary>
public sealed record ClientDashboardDestination(int SiteId, int? UnitId, int? UnitTab);

/// <summary>
/// The Client Dashboard (the client-dashboard decision): the start page of client accounts. Their units with what is overdue
/// and due, the planned visits, the follow-ups their sites were told about, the signed reports and a few charts, all limited
/// to their assigned sites (<see cref="ClientAccess.VisibleSiteIds"/>). Read-only: every row opens the Client Report Viewer.
/// Administrators and physicists see every site, to check what clients see.
/// </summary>
public sealed partial class ClientDashboardViewModel : PageViewModel
{
    /// <summary>The Test Results tab of the Client Report Viewer's unit tabs.</summary>
    public const int TestResultsTab = 1;

    public ClientDashboardViewModel()
    {
        Tiles = new[]
        {
            new ClientTile(ClientTileKind.Overdue, "Overdue"),
            new ClientTile(ClientTileKind.DueSoon, $"Due in the next {Models.Testing.TestSchedule.DueSoonDays} days"),
            new ClientTile(ClientTileKind.Visits, "Planned visits"),
            new ClientTile(ClientTileKind.FollowUps, "Open follow-ups")
        };
        _ = new WeakThemeSubscription<ClientDashboardViewModel>(this, vm => vm.Charts.Redraw());
        Refresh();
    }

    /// <summary>Asks the shell to open a row's unit or site in the Client Report Viewer.</summary>
    public event Action<ClientDashboardDestination>? OpenRequested;

    /// <summary>True for client accounts (whose sites are limited); false for physicists and administrators.</summary>
    public static bool IsClient => GlobalConfig.currentUser is { CanUsePhysicistApplications: false };

    private ClientDashboardData _data = ClientDashboardData.Empty;

    public IReadOnlyList<ClientTile> Tiles { get; }

    public ChartCarousel Charts { get; } = new();

    public IReadOnlyList<SiteFilterChoice> SiteChoices { get; private set; } = Array.Empty<SiteFilterChoice>();

    [ObservableProperty] private SiteFilterChoice? _selectedSite;

    /// <summary>True while a load puts the picker back on its site: that is no pick, so nothing is read again.</summary>
    private bool _showing;

    partial void OnSelectedSiteChanged(SiteFilterChoice? oldValue, SiteFilterChoice? newValue)
    {
        if (!_showing && newValue is not null && oldValue?.Id != newValue.Id) Refresh();
    }

    /// <summary>The site picker shows only when there is more than one site to pick from.</summary>
    public bool CanPickSite => SiteChoices.Count > 2;

    /// <summary>What this page shows (the Client Report Viewer's wording).</summary>
    public string ScopeText => (IsClient, _data.Sites.Count) switch
    {
        (true, 0) => "No sites have been assigned to your account yet. Please contact your medical physicist.",
        (true, 1) => "Showing the site assigned to your account.",
        (true, var n) => $"Showing the {n} sites assigned to your account.",
        _ => "You're seeing every site. Client accounts see only the sites assigned to them on the Admin page."
    };

    [ObservableProperty] private string _lastUpdated = string.Empty;

    // ------------------------------------------------------------------ your units

    public IReadOnlyList<ClientUnitGroup> UnitGroups { get; private set; } = Array.Empty<ClientUnitGroup>();
    public bool HasUnitRows => UnitGroups.Count > 0;

    /// <summary>The tile the unit list is filtered to, or null.</summary>
    public ClientTile? ActiveTile => Tiles.FirstOrDefault(t => t.IsActive);
    public bool IsFiltered => ActiveTile is not null;

    /// <summary>"Your units", or the filtered tile's name.</summary>
    public string UnitsTitle => ActiveTile is { } tile ? $"Your units: {tile.Label.ToLower(CultureInfo.CurrentCulture)}" : "Your units";

    public string UnitsHint => $"{_data.Units.Count.Plural("unit")} · overdue first";

    public string UnitsEmptyTitle => IsFiltered ? "No units in this group" : "No units yet";

    public string UnitsEmptyHint => IsFiltered
        ? "Clear the filter to see every unit."
        : _data.Sites.Count == 0 ? ScopeText : "Your medical physicist adds your units in Olympus.";

    [RelayCommand]
    private void ToggleTile(ClientTile? tile)
    {
        if (tile is null) return;
        var on = !tile.IsActive;
        foreach (var t in Tiles) t.IsActive = on && ReferenceEquals(t, tile);
        ShowUnits();
    }

    [RelayCommand]
    private void ClearFilter()
    {
        foreach (var t in Tiles) t.IsActive = false;
        ShowUnits();
    }

    private static bool Matches(ClientUnitRow row, ClientTileKind? kind) => kind switch
    {
        ClientTileKind.Overdue => row.IsOverdue,
        ClientTileKind.DueSoon => row.IsDueSoon,
        ClientTileKind.Visits => row.HasPlannedVisit,
        ClientTileKind.FollowUps => row.OpenFollowUps > 0,
        _ => true
    };

    private void ShowUnits()
    {
        var kind = ActiveTile?.Kind;
        UnitGroups = _data.Units.Where(r => Matches(r, kind))
            .GroupBy(r => r.Due.SiteName ?? string.Empty)
            .OrderBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase)
            .Select(g => new ClientUnitGroup(g.Key, g.ToList()))   // the schedule's order: overdue first
            .ToList();
        foreach (var name in new[]
                 {
                     nameof(UnitGroups), nameof(HasUnitRows), nameof(ActiveTile), nameof(IsFiltered), nameof(UnitsTitle), nameof(UnitsHint),
                     nameof(UnitsEmptyTitle), nameof(UnitsEmptyHint)
                 })
            OnPropertyChanged(name);
    }

    // ------------------------------------------------------------------ visits, follow-ups, reports

    public IReadOnlyList<PlannedVisit> Visits => _data.Visits;
    public bool HasVisits => Visits.Count > 0;
    public string VisitsHint => $"Next {ClientDashboard.VisitDays} days";

    public IReadOnlyList<ClientFollowUp> FollowUps => _data.FollowUps;
    public bool HasFollowUps => FollowUps.Count > 0;

    public IReadOnlyList<ClientReport> Reports => _data.Reports;
    public bool HasReports => Reports.Count > 0;
    public string ReportsHint => $"Signed, last {ClientDashboard.ReportMonths} months";

    /// <summary>Opens a unit's Details in the Client Report Viewer.</summary>
    [RelayCommand]
    private void OpenUnit(ClientUnitRow? row)
    {
        if (row?.Unit is { id: { } unitId, SiteID: { } siteId }) OpenRequested?.Invoke(new(siteId, unitId, null));
    }

    /// <summary>Opens the site of a visit, or its one unit, in the Client Report Viewer.</summary>
    [RelayCommand]
    private void OpenVisit(PlannedVisit? visit)
    {
        if (visit is null) return;
        OpenRequested?.Invoke(new(visit.SiteId, visit.Units.Count == 1 ? visit.Units[0].id : null, null));
    }

    /// <summary>Opens the unit of a follow-up on its Test Results tab.</summary>
    [RelayCommand]
    private void OpenFollowUp(ClientFollowUp? followUp)
    {
        if (followUp?.Unit is { id: { } unitId, SiteID: { } siteId }) OpenRequested?.Invoke(new(siteId, unitId, TestResultsTab));
    }

    /// <summary>Opens the unit of a report on its Test Results tab.</summary>
    [RelayCommand]
    private void OpenReport(ClientReport? report)
    {
        if (report?.Unit is { id: { } unitId, SiteID: { } siteId }) OpenRequested?.Invoke(new(siteId, unitId, TestResultsTab));
    }

    // ------------------------------------------------------------------ loading

    /// <summary>Reads everything again (Reload, and a change of site).</summary>
    [RelayCommand]
    private void Refresh()
    {
        var user = GlobalConfig.currentUser;
        var siteId = SelectedSite?.Id;
        _ = Loading.Run("the client dashboard", () => ClientDashboard.Load(ClientAccess.VisibleSiteIds(user), siteId, DateTime.Today), Show);
    }

    private void Show(ClientDashboardData data)
    {
        _data = data;
        var all = new SiteFilterChoice(null, IsClient ? "All my sites" : "All sites");
        var choices = data.Sites.Select(s => new SiteFilterChoice(s.SiteID, s.Name ?? string.Empty)).Prepend(all).ToList();
        if (!SiteChoices.Select(c => c.Id).SequenceEqual(choices.Select(c => c.Id)))
        {
            SiteChoices = choices;
            OnPropertyChanged(nameof(SiteChoices));
            OnPropertyChanged(nameof(CanPickSite));
        }
        _showing = true;
        try
        {
            SelectedSite = SiteChoices.FirstOrDefault(c => c.Id == SelectedSite?.Id) ?? SiteChoices[0];
        }
        finally
        {
            _showing = false;
        }

        Tile(ClientTileKind.Overdue).Count = data.Units.Count(r => r.IsOverdue);
        Tile(ClientTileKind.Overdue).Hint = "Overdue or never tested";
        Tile(ClientTileKind.DueSoon).Count = data.Units.Count(r => r.IsDueSoon);
        Tile(ClientTileKind.DueSoon).Hint = "Units whose test is due soon";
        Tile(ClientTileKind.Visits).Count = data.Visits.Count;
        Tile(ClientTileKind.Visits).Hint = data.Visits.FirstOrDefault() is { } next
            ? $"Next: {next.Day.ToString("ddd d MMM", CultureInfo.CurrentCulture)} · {next.SiteName}"
            : $"None in the next {ClientDashboard.VisitDays} days";
        Tile(ClientTileKind.FollowUps).Count = data.FollowUps.Count;
        Tile(ClientTileKind.FollowUps).Hint = data.FollowUps.Count(f => f.Severity == Models.Testing.TestIssues.Critical) is var critical and > 0
            ? $"{critical} critical"
            : "Faults found in testing";

        Charts.Load(data.Charts);
        LastUpdated = "Last updated " + DateTime.Now.ToString("g", CultureInfo.CurrentCulture);
        ShowUnits();
        foreach (var name in new[]
                 {
                     nameof(ScopeText), nameof(Visits), nameof(HasVisits), nameof(FollowUps), nameof(HasFollowUps), nameof(Reports),
                     nameof(HasReports)
                 })
            OnPropertyChanged(name);
        ShowRequests(data);
    }

    private ClientTile Tile(ClientTileKind kind) => Tiles.First(t => t.Kind == kind);
}
