using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Dashboard;
using Olympus_2.Models.Planning;
using Olympus_2.Models.Testing;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>A tile the account can hide (DSH.08 settings): its key, its label and whether it shows.</summary>
public sealed partial class TileChoice(string key, string label, bool shown, Action<TileChoice> changed) : ObservableObject
{
    public string Key { get; } = key;
    public string Label { get; } = label;

    [ObservableProperty] private bool _isShown = shown;

    partial void OnIsShownChanged(bool value) => changed(this);
}

/// <summary>
/// The Dashboard's watch cards (ideas wave): the up-to-date target on the headline (DSH.08), the Report turnaround tile and the reports
/// waiting to be signed (DSH.05), Unbilled visits (DSH.13), Waiting on sites (DSH.16), What changed since you last looked (DSH.03),
/// the Regulatory clock (DSH.14) and the team's capacity on the 12-week horizon (DSH.04). Every choice here is kept per account on
/// this computer (<c>dashboard.json</c>); nothing here writes to the database.
/// </summary>
public partial class DashboardViewModel
{
    /* ===== Up-to-date target (DSH.08) ===== */

    /// <summary>The target choices: Off, then percentages.</summary>
    public IReadOnlyList<string> TargetChoices { get; } = ["Off", "80%", "85%", "90%", "95%", "98%", "100%"];

    /// <summary>The chosen target as its words ("95%", "Off").</summary>
    public string UpToDateTargetText
    {
        get => _state.UpToDateTarget is { } t ? t.ToString(CultureInfo.InvariantCulture) + "%" : "Off";
        set
        {
            int? target = int.TryParse(value?.TrimEnd('%'), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : null;
            if (_state.UpToDateTarget == target) return;
            _state.UpToDateTarget = target;
            SaveLayout();
            OnPropertyChanged();
            OnTargetChanged();
        }
    }

    private void OnTargetChanged()
    {
        OnPropertyChanged(nameof(HasTarget));
        OnPropertyChanged(nameof(TargetMarker));
        OnPropertyChanged(nameof(TargetText));
        OnPropertyChanged(nameof(TargetTone));
    }

    public bool HasTarget => _state.UpToDateTarget is not null && Headline is { Scheduled: > 0 };

    /// <summary>The target as a count of units on the headline bar (its marker); NaN with no target.</summary>
    public double TargetMarker => _state.UpToDateTarget is { } t && Headline is { Scheduled: > 0 } h ? h.Scheduled * t / 100.0 : double.NaN;

    /// <summary>"Target 95% · 3 units short", "Target 95% · met".</summary>
    public string TargetText => UpToDateTarget.Text(_state.UpToDateTarget, Headline?.UpToDate ?? 0, Headline?.Scheduled ?? 0);

    public string TargetTone => UpToDateTarget.Short(_state.UpToDateTarget, Headline?.UpToDate ?? 0, Headline?.Scheduled ?? 0) > 0 ? "Warn" : "Ok";

    /* ===== The extra tiles (DSH.05, DSH.13, DSH.16) and hiding tiles ===== */

    [ObservableProperty] private TurnaroundSummary? _turnaround;
    [ObservableProperty] private UnbilledSummary? _unbilled;

    /// <summary>The tile row's columns: one per shown tile, at most four (the arrow keys' grid); more tiles take a second row.</summary>
    public int TileColumns => Math.Clamp(TileRow.Count, 1, 4);

    partial void OnTileRowChanged(IReadOnlyList<DashboardTile> value) => OnPropertyChanged(nameof(TileColumns));

    /// <summary>Every tile with a Show check box (Customise).</summary>
    public IReadOnlyList<TileChoice> TileChoices => AllTileKeys().Select(k => new TileChoice(k.Key, k.Label, !_state.HiddenTiles.Contains(k.Key), OnTileChoice)).ToList();

    private IEnumerable<(string Key, string Label)> AllTileKeys()
    {
        yield return ("Overdue", "Overdue units");
        yield return ("DueSoon", $"Due in {TestSchedule.DueSoonDays} days");
        yield return ("FollowUps", "Open follow-ups");
        yield return ("Calibration", "Calibration expired");
        yield return ("Turnaround", "Report turnaround");
        yield return ("WaitingOnSites", "Waiting on sites");
        if (CanExportBilling) yield return ("Unbilled", "Unbilled visits");
    }

    private void OnTileChoice(TileChoice choice)
    {
        if (choice.IsShown) _state.HiddenTiles.Remove(choice.Key);
        else if (!_state.HiddenTiles.Contains(choice.Key)) _state.HiddenTiles.Add(choice.Key);
        SaveLayout();
        ShowTiles();
    }

    /// <summary>The tiles after the first four: their counts from this refresh's reads; a skeleton until known.</summary>
    private IEnumerable<DashboardTile> MoreTiles()
    {
        var t = Turnaround;
        yield return new DashboardTile("Turnaround", "Report turnaround", t is null ? null : t.MedianDays ?? 0, t?.Word ?? "", t?.Tone ?? "Info",
            t?.Hint ?? "Days from test to signed report") { Suffix = " d", IsBlank = t is { MedianDays: null } };
        var w = SiteWaiting;
        yield return new DashboardTile("WaitingOnSites", "Waiting on sites", w?.Count, w is { Count: > 0 } ? "Waiting" : "None", w?.Tone ?? "Info",
            w?.Hint ?? "Follow-ups waiting on the client, a service engineer or parts");
        if (CanExportBilling)
        {
            var u = Unbilled;
            yield return new DashboardTile("Unbilled", "Unbilled visits", u?.Count, u is { Count: > 0 } ? "To bill" : "Billed", u is { Count: > 0 } ? "Warn" : "Ok",
                u?.Hint ?? "Completed visits not yet in a Billing Export");
        }
    }

    /// <summary>The tile row without the tiles the account hid.</summary>
    private IReadOnlyList<DashboardTile> WithoutHidden(IEnumerable<DashboardTile> tiles) =>
        tiles.Where(t => !_state.HiddenTiles.Contains(t.Key)).ToList();

    /* ===== Report turnaround (DSH.05) ===== */

    /// <summary>The target choices in days.</summary>
    public IReadOnlyList<int> TurnaroundTargetChoices => ReportTurnaround.TargetChoices;

    public int TurnaroundTargetDays
    {
        get => _state.TurnaroundTargetDays;
        set
        {
            if (_state.TurnaroundTargetDays == value || value <= 0) return;
            _state.TurnaroundTargetDays = value;
            SaveLayout();
            OnPropertyChanged();
            LoadTurnaround();
        }
    }

    public bool HasWaitingReports => Turnaround is { Waiting.Count: > 0 };

    /// <summary>"3 over the 7-day target" on the card's bar.</summary>
    public string WaitingReportsText => Turnaround is { } t ? $"{t.Waiting.Count.Plural("report")} · {t.WaitingOverTarget} over the {t.TargetDays}-day target" : string.Empty;

    partial void OnTurnaroundChanged(TurnaroundSummary? value)
    {
        OnPropertyChanged(nameof(HasWaitingReports));
        OnPropertyChanged(nameof(WaitingReportsText));
        ShowTiles();
        ShowNextActions();
    }

    private void LoadTurnaround()
    {
        var target = _state.TurnaroundTargetDays;
        var sites = GroupChoice.Sites;
        _ = Loading.RunHeavy("the report turnaround", () => ReportTurnaround.Read(target, DateTime.Today, sites), t => Turnaround = t);
    }

    /// <summary>The Report turnaround tile: the Report Turnaround per Month chart full width (shown again first when hidden).</summary>
    private void OpenTurnaroundChart()
    {
        if (ChartCards.FirstOrDefault(c => c.Title == DashboardCharts.TurnaroundPerMonth) is { } card) OpenDetail(card);
        else if (_state.HiddenCards.Contains(DashboardCharts.TurnaroundPerMonth)) ShowCard(DashboardCharts.TurnaroundPerMonth);
    }

    /// <summary>A report waiting to be signed: Sign… on the test, on its unit's Tests tab in the Site Workspace.</summary>
    [RelayCommand]
    private void OpenWaitingReport(WaitingReport? report)
    {
        if (report is null) return;
        if (report.SiteId is { } siteId && SiteWorkspaceNavigator.IsAvailable)
            SiteWorkspaceNavigator.Open(SiteWorkspaceRequest.SignTest(siteId, report.UnitId, report.SessionId) with { ReturnLabel = ReturnLabel });
        else OpenRequested?.Invoke(DashboardDestination.ExistingTest(report.SiteId, report.UnitId, report.SessionId));
    }

    /* ===== Unbilled visits (DSH.13) ===== */

    private void LoadUnbilled()
    {
        if (!CanExportBilling) return;
        _ = Loading.RunHeavy("the unbilled visits", () =>
        {
            var today = DateTime.Today;
            return UnbilledVisits.Build(UnbilledVisits.Read(today), BillingExportLog.Default.Ranges(), today);
        }, u =>
        {
            _allUnbilled = u;
            ShowUnbilled();
        });
    }

    /* ===== Waiting on sites (DSH.16) ===== */

    [ObservableProperty] private SiteWaitingSummary? _siteWaiting;

    private void ShowSiteWaiting()
    {
        if (_inputs is not { } inputs) return;
        var scoped = inputs.Data.Units.Where(Scope.Includes).Select(u => u.id).OfType<int>().ToHashSet();
        UnreportedFollowUpCount = inputs.Issues.Count(i => i.IsOpen && i.NotifiedDate is null && scoped.Contains(i.UnitId));
        SiteWaiting = WaitingOnSites.Build(inputs.Issues.Where(i => scoped.Contains(i.UnitId)), inputs.Today);
    }

    /* ===== What changed since you last looked (DSH.03) ===== */

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSinceItems))]
    private SinceFeed? _sinceFeed;

    public bool HasSinceItems => SinceFeed is { HasItems: true };

    private void LoadSinceFeed(OverviewInputs inputs)
    {
        var user = CurrentUser;
        var seen = _state.SeenUntil;
        var group = GroupChoice.Sites;
        _ = Loading.RunHeavy("what changed since you last looked", () =>
        {
            var now = DateTime.Now;
            var since = SinceLastLook.From(seen, now);
            var sites = inputs.Data.Sites.Where(s => s.SiteID is not null).GroupBy(s => s.SiteID!.Value).ToDictionary(g => g.Key, g => g.First().Name ?? string.Empty);
            var units = inputs.Data.Units.Where(u => u.id is not null).GroupBy(u => u.id!.Value).ToDictionary(g => g.Key, g =>
            {
                var u = g.First();
                var siteId = u.SiteID;
                return new SinceUnit(Units.MakeModelLabel(u), siteId, siteId is { } s ? sites.GetValueOrDefault(s) : null);
            });
            IReadOnlyList<ChangeFeedLine> taskChanges = Array.Empty<ChangeFeedLine>();
            if (user.UserId is { } me)
            {
                var records = CalendarTaskRepository.GetTasksAssignedTo(me, now).Where(t => IsIn(group, t.WorkSiteId))
                    .Select(t => new ChangeFeedRecord(CalendarTaskRepository.Entity, t.Id.ToString(CultureInfo.InvariantCulture), t.Name)).ToList();
                taskChanges = records.Count == 0 ? taskChanges
                    : ChangeFeed.Read(records, since.ToUniversalTime()).Where(l => !IsMe(l.UserName, user)).ToList();
            }
            return SinceLastLook.Build(since, now, inputs.Issues.Where(i => IsIn(group, units.GetValueOrDefault(i.UnitId)?.SiteId)), units,
                ClientRequests.Open().Where(r => IsIn(group, r.SiteId)), sites,
                group is null ? InstrumentManager.GetInstruments(includeRetired: false) : [], taskChanges);   // test equipment is of no site
        }, feed => SinceFeed = feed);
    }

    private static bool IsMe(string userName, User user) =>
        string.Equals(userName, user.DisplayName, StringComparison.OrdinalIgnoreCase) || string.Equals(userName, user.Username, StringComparison.OrdinalIgnoreCase);

    /// <summary>Mark All Seen: the feed starts from now; kept for the account on this computer.</summary>
    [RelayCommand]
    private void MarkAllSeen()
    {
        if (!CanMarkAllSeen) return;
        var now = DateTime.Now;
        _state.SeenUntil = now;
        SaveLayout();
        SinceFeed = SinceFeed.Empty(now);
    }

    /// <summary>A line of the feed: what it is about (a unit's follow-ups, a site's visits, test equipment, a task on Boards).</summary>
    [RelayCommand]
    private void OpenSinceItem(SinceItem? item)
    {
        if (item is null) return;
        switch (item.Kind)
        {
            case SinceKind.FailedResult or SinceKind.ClientAnswer when item is { SiteId: { } site, RecordId: { } issue } && SiteWorkspaceNavigator.IsAvailable:
                SiteWorkspaceNavigator.Open(SiteWorkspaceRequest.FollowUp(site, item.UnitId, issue) with { ReturnLabel = ReturnLabel });
                break;
            case SinceKind.ClientRequest when item.SiteId is { } site && SiteWorkspaceNavigator.IsAvailable:
                SiteWorkspaceNavigator.Open(SiteWorkspaceRequest.Site(site, WorkspaceTabKind.Visits) with { ReturnLabel = ReturnLabel });
                break;
            case SinceKind.Calibration:
                OpenRequested?.Invoke(new DashboardDestination(ApplicationPageNames.TestEquipment));
                break;
            case SinceKind.TaskReassigned or SinceKind.TasksApproved when BoardsNavigator.IsAvailable:
                BoardsNavigator.PlanWeek(null);
                break;
            default:
                if (item.SiteId is { } s && SiteWorkspaceNavigator.IsAvailable) SiteWorkspaceNavigator.Open(SiteWorkspaceRequest.Site(s) with { ReturnLabel = ReturnLabel });
                break;
        }
    }

    /* ===== Regulatory clock (DSH.14) ===== */

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRegulatoryDeadlines))]
    private IReadOnlyList<RegulatoryDeadline> _regulatoryDeadlines = [];

    public bool HasRegulatoryDeadlines => RegulatoryDeadlines.Count > 0;

    /// <summary>The card lists this many deadlines.</summary>
    public const int RegulatoryShown = 6;

    private void LoadRegulatoryClock(OverviewInputs inputs)
    {
        var scope = Scope;
        _ = Loading.RunHeavy("the regulatory clock", () =>
        {
            var sites = inputs.Data.Sites.Where(s => s.SiteID is not null).GroupBy(s => s.SiteID!.Value).ToDictionary(g => g.Key, g => g.First().Name ?? string.Empty);
            return RegulatoryClock.Read(inputs.Schedule.Where(d => scope.Includes(d.Unit)), sites, inputs.Today, scope.SiteIds);
        }, list =>
        {
            RegulatoryDeadlines = list.Take(RegulatoryShown).ToList();
            ShowNextActions();
        });
    }

    /// <summary>A deadline: the site document, else the unit, in the Site Workspace.</summary>
    [RelayCommand]
    private void OpenDeadline(RegulatoryDeadline? deadline)
    {
        if (deadline?.SiteId is not { } site || !SiteWorkspaceNavigator.IsAvailable) return;
        var request = deadline.DocumentId is { } doc ? SiteWorkspaceRequest.Document(site, doc)
            : deadline.UnitId is { } unit ? SiteWorkspaceRequest.UnitRow(site, unit)
            : SiteWorkspaceRequest.Site(site);
        SiteWorkspaceNavigator.Open(request with { ReturnLabel = ReturnLabel });
    }

    /* ===== Capacity on the horizon (DSH.04) ===== */

    private IReadOnlyList<WeekCapacity> _capacity = [];

    public bool ShowCapacity
    {
        get => _state.ShowCapacity;
        set
        {
            if (_state.ShowCapacity == value) return;
            _state.ShowCapacity = value;
            SaveLayout();
            OnPropertyChanged();
            if (value) LoadCapacity();
            else ApplyCapacity([]);
        }
    }

    public IReadOnlyList<double> CapacityHoursChoices => HorizonCapacity.HoursChoices;

    public double CapacityHoursPerDay
    {
        get => _state.CapacityHoursPerDay;
        set
        {
            if (Math.Abs(_state.CapacityHoursPerDay - value) < 0.001 || value <= 0) return;
            _state.CapacityHoursPerDay = value;
            SaveLayout();
            OnPropertyChanged();
            LoadCapacity();
        }
    }

    /// <summary>"2 weeks over capacity" under the horizon card; empty when every week fits or capacity is off.</summary>
    [ObservableProperty] private string _capacityText = string.Empty;

    private void LoadCapacity()
    {
        if (!ShowCapacity || Overview is not { } o || _inputs is not { } inputs || o.Horizon.Count == 0) return;
        var hours = _state.CapacityHoursPerDay;
        var weeks = o.Horizon;
        _ = Loading.RunHeavy("the team's capacity", () =>
        {
            var physicists = HorizonCapacity.Physicists(CalendarTaskRepository.GetUsers(), inputs.Schedule.Select(d => d.Unit.Owner));
            var away = HorizonCapacity.ReadAway(weeks[0].WeekStart, weeks[^1].WeekStart.AddDays(6));
            var days = PlanningDays.Read(weeks[0].WeekStart, weeks[^1].WeekStart.AddDays(6));
            return HorizonCapacity.Build(weeks, physicists, away.Concat(days.AsAway()), hours, days.Holidays.Keys.ToHashSet());
        }, ApplyCapacity);
    }

    private void ApplyCapacity(IReadOnlyList<WeekCapacity> capacity)
    {
        _capacity = capacity;
        var over = capacity.Count(c => c.IsOver);
        CapacityText = !ShowCapacity || capacity.Count == 0 ? string.Empty
            : over == 0 ? "Every week fits the team's capacity"
            : $"{over.Plural("week")} over capacity: more units due than the team can test";
        if (HorizonMarks.Count == capacity.Count && capacity.Count > 0)
            HorizonMarks = HorizonMarks.Zip(capacity, (m, c) => m with
            {
                Marker = c.CapacityUnits, OverText = c.IsOver ? $"+{c.OverBy}" : string.Empty,
                ValueText = m.ValueText.Split(" · capacity")[0] + " · capacity " + c.Text
            }).ToList();
        else if (capacity.Count == 0)
            HorizonMarks = HorizonMarks.Select(m => m with { Marker = double.NaN, OverText = string.Empty, ValueText = m.ValueText.Split(" · capacity")[0] }).ToList();
        ShowNextActions();
    }

    /// <summary>The reads of the watch and focus cards after the overview's read lands (each on its own, off the UI thread).</summary>
    private void LoadMoreCards(OverviewInputs inputs)
    {
        LoadTurnaround();
        LoadUnbilled();
        LoadSinceFeed(inputs);
        LoadRegulatoryClock(inputs);
        LoadVisitPlanning(inputs);
        LoadMyDay(inputs);
        LoadPlanningCards();
    }
}
