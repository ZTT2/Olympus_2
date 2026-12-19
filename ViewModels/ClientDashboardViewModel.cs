using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>A site in the Client Dashboard's site chip; a null id is every site the account sees.</summary>
public sealed record SiteFilterChoice(int? Id, string Name)
{
    public override string ToString() => Name;
}

/// <summary>Where a Client Dashboard row opens: a site and unit in the Client Report Viewer, on a unit tab (null: Details).</summary>
public sealed record ClientDashboardDestination(int SiteId, int? UnitId, int? UnitTab);

/// <summary>
/// The Client Dashboard (the client-dashboard decision; UI/UX wave 7, CDB-01..10): the start page of client accounts. A
/// "Waiting on you" list (follow-ups to answer, sent reports to acknowledge), then one tab set: Units (filter chips: overdue, due
/// soon, visit booked, open follow-up), Visits, Follow-ups, Reports, Requests and At a glance (the charts, read when the tab
/// opens). Everything is limited to the account's assigned sites (<see cref="ClientAccess.VisibleSiteIds"/>), read once per
/// load; the site chip filters in memory. A row opens the Client Report Viewer (Enter or a double-click). Staff (administrators
/// and physicists) see every site, or preview one client account's sites with the client's buttons disabled (CDB-10).
/// </summary>
public sealed partial class ClientDashboardViewModel : PageViewModel, IKeptPage, ITabShortcutPage
{
    /// <summary>The Test Results tab of the Client Report Viewer's unit tabs.</summary>
    public const int TestResultsTab = 1;

    /// <summary>The page's tabs, in order.</summary>
    public const int UnitsTab = 0, VisitsTab = 1, FollowUpsTab = 2, ReportsTab = 3, RequestsTab = 4, GlanceTab = 5;

    /// <summary>The filter chips' keys over Units (CDB-03).</summary>
    public const string OverdueChip = "Overdue", DueSoonChip = "DueSoon", VisitChip = "Visit", FollowUpChip = "FollowUp";

    public const string Lead = "Your units, visits and reports from your medical physicist";

    private readonly LazyTab<IReadOnlyList<DashboardChart>> _chartsTab;
    private readonly LazyTabs _tabs;

    public ClientDashboardViewModel()
    {
        Filters.AddToggle(OverdueChip, "Overdue", FilterChip.Bad);
        Filters.AddToggle(DueSoonChip, $"Due in {Models.Testing.TestSchedule.DueSoonDays} days", FilterChip.Warn);
        Filters.AddToggle(VisitChip, "Visit booked");
        Filters.AddToggle(FollowUpChip, "Open follow-up", FilterChip.Warn);
        Filters.Changed += (_, _) => ShowUnits();
        _chartsTab = new LazyTab<IReadOnlyList<DashboardChart>>(Loading, "the charts",
            () => ClientDashboard.LoadCharts(VisibleSites(), SelectedSite?.Id, DateTime.Today, PreviewAs?.User), Charts.Load);
        _tabs = new LazyTabs(null, null, null, null, null, _chartsTab);
        _ = new WeakThemeSubscription<ClientDashboardViewModel>(this, vm => vm.Charts.Redraw());
        Refresh();
    }

    /// <summary>Asks the shell to open a row's unit or site in the Client Report Viewer.</summary>
    public event Action<ClientDashboardDestination>? OpenRequested;

    /// <summary>True for client accounts (whose sites are limited); false for physicists and administrators.</summary>
    public static bool IsClient => GlobalConfig.currentUser is { CanUsePhysicistApplications: false };

    /// <summary>Staff: the Preview as chip shows (CDB-10).</summary>
    public bool IsStaff => !IsClient;

    /// <summary>Everything read for the account (all its sites); the site chip shows a part of it.</summary>
    private ClientDashboardData _all = ClientDashboardData.Empty;

    /// <summary>What the page shows now: <see cref="_all"/> for the picked site.</summary>
    private ClientDashboardData _data = ClientDashboardData.Empty;

    public FilterBarState Filters { get; } = new();

    public ChartCarousel Charts { get; } = new();

    /// <summary>At a glance: skeleton until the charts are read.</summary>
    public LazyTab<IReadOnlyList<DashboardChart>> ChartsTab => _chartsTab;

    [ObservableProperty] private int _selectedTabIndex;

    public bool SelectTab(int index)
    {
        if (index < 0 || index > GlanceTab) return false;
        SelectedTabIndex = index;
        return true;
    }

    /// <summary>Selects a site by ID if it exists in the current choices; null selects All sites.</summary>
    public void SelectSite(int? siteId)
    {
        var match = SiteChoices.FirstOrDefault(c => c.Id == siteId);
        if (match is not null) SelectedSite = match;
    }

    partial void OnSelectedTabIndexChanged(int value) => _ = _tabs.OpenAsync(value);

    // ------------------------------------------------------------------ scope: the site chip, Preview as

    public IReadOnlyList<SiteFilterChoice> SiteChoices { get; private set; } = Array.Empty<SiteFilterChoice>();

    [ObservableProperty] private SiteFilterChoice? _selectedSite;

    /// <summary>True while a load puts the chip back on its site: that is no pick.</summary>
    private bool _showing;

    partial void OnSelectedSiteChanged(SiteFilterChoice? oldValue, SiteFilterChoice? newValue)
    {
        if (_showing || newValue is null || oldValue?.Id == newValue.Id) return;
        ShowSite();
        _chartsTab.Invalidate();
        if (_tabs.OpenIndex == GlanceTab) _ = _tabs.OpenAsync(GlanceTab);
    }

    /// <summary>The site chip is a menu only when there is more than one site to pick from.</summary>
    public bool CanPickSite => SiteChoices.Count > 2;

    /// <summary>Limited to one account's sites: a client, or staff previewing one.</summary>
    private bool IsLimited => IsClient || PreviewAs?.User is not null;

    /// <summary>The scope beside the title when there is no menu: the one site's name, or why there is none.</summary>
    public string ScopeText => (_all.Sites.Count, IsLimited) switch
    {
        (0, true) => "No sites assigned",
        (1, _) => _all.Sites[0].Name ?? string.Empty,
        (_, false) => "All sites",
        _ => string.Empty
    };

    public bool ShowsScopeText => !CanPickSite && ScopeText.Length > 0;

    /// <summary>The one line under the header for an account with no sites, or null.</summary>
    public string? Notice => _all.ArchivedSites.Count > 0
        ? $"{string.Join(", ", _all.ArchivedSites)}: your medical physicist closed this site. You can still open its signed reports."
        : _all.Sites.Count == 0 && IsLimited
        ? "No sites have been assigned to this account yet. Please contact your medical physicist."
        : null;

    /// <summary>This week's on-call physicist line (B3.03), or null when the rota has none.</summary>
    public string? OnCallText { get; private set; }

    /// <summary>Several sites shown at once: each unit row names its site.</summary>
    public bool ShowsSiteNames => SelectedSite?.Id is null && _all.Sites.Count > 1;

    /// <summary>The sites of the account (or of the previewed account) this page reads.</summary>
    private IReadOnlySet<int>? VisibleSites() => ClientAccess.VisibleSiteIds(PreviewAs?.User ?? GlobalConfig.currentUser);

    // ------------------------------------------------------------------ units

    public IReadOnlyList<ClientUnitRow> UnitRows { get; private set; } = Array.Empty<ClientUnitRow>();
    public bool HasUnitRows => UnitRows.Count > 0;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RequestRetestCommand))]
    private ClientUnitRow? _selectedUnitRow;

    public int UnitCount => _data.Units.Count;

    public bool IsFiltered => Filters.HasActiveFilters;

    public string UnitsEmptyTitle => IsFiltered ? "No units match the filters" : "No units yet";

    public string UnitsEmptyHint => IsFiltered
        ? "Clear the filters to see every unit."
        : Notice ?? "Your medical physicist adds your units in Olympus.";

    private static bool Keep(ClientUnitRow row, FilterQuery q) =>
        q.Matches(row.Title, row.Detail, row.SiteName, row.StateText)
        && (!q.IsOn(OverdueChip) || row.IsOverdue)
        && (!q.IsOn(DueSoonChip) || row.IsDueSoon)
        && (!q.IsOn(VisitChip) || row.HasPlannedVisit)
        && (!q.IsOn(FollowUpChip) || row.OpenFollowUps > 0);

    /// <summary>Filters the units in memory (a client has a handful): by site, then the schedule's order (overdue first).</summary>
    private void ShowUnits()
    {
        var q = Filters.Query;
        var selected = SelectedUnitRow?.Unit.id;
        UnitRows = _data.Units.Where(r => Keep(r, q))
            .OrderBy(r => r.SiteName, StringComparer.CurrentCultureIgnoreCase)   // stable: the schedule's order within a site
            .ToList();
        SelectedUnitRow = UnitRows.FirstOrDefault(r => r.Unit.id == selected);
        foreach (var name in new[] { nameof(UnitRows), nameof(HasUnitRows), nameof(IsFiltered), nameof(UnitsEmptyTitle), nameof(UnitsEmptyHint) })
            OnPropertyChanged(name);
    }

    [RelayCommand]
    private void ClearFilter() => Filters.ClearAll();

    // ------------------------------------------------------------------ visits, follow-ups, reports

    public IReadOnlyList<PlannedVisit> Visits => _data.Visits;
    public bool HasVisits => Visits.Count > 0;
    public string VisitsHint => $"Planned visits in the next {ClientDashboard.VisitDays} days";

    public IReadOnlyList<ClientFollowUp> FollowUps => _data.FollowUps;
    public bool HasFollowUps => FollowUps.Count > 0;

    public IReadOnlyList<ClientReport> Reports { get; private set; } = Array.Empty<ClientReport>();
    public bool HasReports => Reports.Count > 0;
    public string ReportsHint => $"Signed reports of the last {ClientDashboard.ReportMonths} months";

    [ObservableProperty] private PlannedVisit? _selectedVisit;
    [ObservableProperty] private ClientFollowUp? _selectedFollowUp;
    [ObservableProperty] private ClientReport? _selectedReport;

    /// <summary>Opens a unit's Details in the Client Report Viewer (the selected one when no row is given: Enter).</summary>
    [RelayCommand]
    private void OpenUnit(ClientUnitRow? row)
    {
        if ((row ?? SelectedUnitRow)?.Unit is { id: { } unitId, SiteID: { } siteId }) OpenRequested?.Invoke(new(siteId, unitId, null));
    }

    /// <summary>Opens the site of a visit, or its one unit, in the Client Report Viewer.</summary>
    [RelayCommand]
    private void OpenVisit(PlannedVisit? visit)
    {
        if ((visit ?? SelectedVisit) is not { } v) return;
        OpenRequested?.Invoke(new(v.SiteId, v.Units.Count == 1 ? v.Units[0].id : null, null));
    }

    /// <summary>Opens the unit of a follow-up on its Test Results tab.</summary>
    [RelayCommand]
    private void OpenFollowUp(ClientFollowUp? followUp)
    {
        if ((followUp ?? SelectedFollowUp)?.Unit is { id: { } unitId, SiteID: { } siteId })
            OpenRequested?.Invoke(new(siteId, unitId, TestResultsTab));
    }

    /// <summary>Opens the unit of a report on its Test Results tab.</summary>
    [RelayCommand]
    private void OpenReport(ClientReport? report)
    {
        if ((report ?? SelectedReport)?.Unit is { id: { } unitId, SiteID: { } siteId })
            OpenRequested?.Invoke(new(siteId, unitId, TestResultsTab));
    }

    // ------------------------------------------------------------------ loading

    /// <summary>Reads everything again for every site of the account (Reload F5, coming back to the page, Preview as).</summary>
    [RelayCommand]
    private void Refresh()
    {
        var preview = PreviewAs?.User;
        var staff = IsStaff;
        _ = Loading.Run("the client dashboard", () =>
        {
            var account = preview ?? GlobalConfig.currentUser;
            var visible = ClientAccess.VisibleSiteIds(account);
            return (Data: ClientDashboard.Load(visible, null, DateTime.Today, account), Previews: staff ? ReadPreviewChoices() : null,
                QcToday: ReadQcToday(account, DateTime.Today));
        }, read =>
        {
            if (read.Previews is { } previews) SetPreviewChoices(previews);
            _qcToday = read.QcToday;
            Show(read.Data);
        });
        _chartsTab.Invalidate();
        if (_tabs.OpenIndex == GlanceTab) _ = _tabs.OpenAsync(GlanceTab);
    }

    /// <inheritdoc />
    public void RefreshOnReturn() => Refresh();

    private void Show(ClientDashboardData data)
    {
        _all = data;
        OnCallText = OnCallRota.SummaryFor(OnCallRota.ForWeek(DateTime.Today));
        OnPropertyChanged(nameof(OnCallText));
        var all = new SiteFilterChoice(null, IsLimited ? "All my sites" : "All sites");
        var choices = data.Sites.Select(s => new SiteFilterChoice(s.SiteID, s.Name ?? string.Empty)).Prepend(all).ToList();
        if (!SiteChoices.Select(c => (c.Id, c.Name)).SequenceEqual(choices.Select(c => (c.Id, c.Name))))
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

        ShowSite();
    }

    /// <summary>Shows the picked site's part of what was read (CDB-06: nothing is read again).</summary>
    private void ShowSite()
    {
        _data = ClientHeldWrites.Apply(_all.ForSite(SelectedSite?.Id), DateTime.Today);   // held Acknowledge / Withdraw show as done (CDB-09)
        Filters.Chip(OverdueChip)!.Count = _data.Units.Count(r => r.IsOverdue);
        Filters.Chip(DueSoonChip)!.Count = _data.Units.Count(r => r.IsDueSoon);
        Filters.Chip(VisitChip)!.Count = _data.Units.Count(r => r.HasPlannedVisit);
        Filters.Chip(FollowUpChip)!.Count = _data.Units.Count(r => r.OpenFollowUps > 0);
        ShowUnits();
        ShowReports();
        foreach (var name in new[]
                 {
                     nameof(ScopeText), nameof(ShowsScopeText), nameof(Notice), nameof(ShowsSiteNames), nameof(UnitCount), nameof(Visits),
                     nameof(HasVisits), nameof(FollowUps), nameof(HasFollowUps)
                 })
            OnPropertyChanged(name);
        ShowRequests(_data);
        ShowWaiting();
        RequestVisitCommand.NotifyCanExecuteChanged();
    }
}
