using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>An issue with the unit and site it concerns, for the Follow-ups list, timeline and side sheet.</summary>
public sealed partial class IssueRow
{
    public IssueRow(TestIssue issue, Units? unit, string? siteName, int artifactCount = 0, ServiceCall? serviceCall = null)
    {
        Issue = issue;
        Unit = unit;
        SiteName = siteName;
        ArtifactCount = artifactCount;
        ServiceCall = serviceCall;
    }

    /// <summary>The same unit, site, artifact count and service call with the issue as it is stored now (a patched row, FUP-08).</summary>
    public IssueRow With(TestIssue issue, bool notSynced) =>
        new(issue, Unit, SiteName, ArtifactCount, ServiceCall) { NotSynced = notSynced, Repeat = Repeat, PassedOn = issue.IsOpen ? PassedOn : null, IsRetestBooked = IsRetestBooked, CoverText = CoverText };

    /// <summary>The service call that fixes this follow-up (the corrective action loop), or null.</summary>
    public ServiceCall? ServiceCall { get; }

    /// <summary>The By site view's heading over this row ("North Clinic · 3"): set on the first row of each site, else null.</summary>
    public string? GroupHeading { get; set; }

    public bool HasGroupHeading => GroupHeading is not null;

    /// <summary>"Cover for Dana Reyes" when the unit is a covered colleague's (Q16), else null.</summary>
    public string? CoverText { get; init; }
    public bool IsCover => CoverText is not null;

    /// <summary>The follow-up changed on this computer and is not on the sync service yet (the Not synced badge).</summary>
    public bool NotSynced { get; init; }

    /// <summary>The sheet's Service call line: "Siemens · opened 2026-12-01 · closed 2026-12-03", or "None".</summary>
    public string ServiceCallText => ServiceCall is not { } call ? "None"
        : $"{call.Vendor} · opened {call.OpenedDisplay}" + (call.IsOpen ? " · open" : $" · closed {call.ClosedDisplay}");

    /// <summary>The site's answer from its client account (D305): "Service booked on 2026-12-10 · by Jo Bloggs · note", or "None".</summary>
    public string SiteResponseText => Issue.Response?.Summary ?? "None";

    /// <summary>Artifact records (image series) linked to this follow-up.</summary>
    public int ArtifactCount { get; }

    public TestIssue Issue { get; }
    public Units? Unit { get; }
    public string? SiteName { get; }
    public int? SiteId => Unit?.SiteID;
    public string UnitText => Unit is null ? "(deleted unit)" : $"{ExportService.UnitLabel(Unit)} · {Unit.Modality}";
    public string SiteText => SiteName ?? "(no site)";
    public string Opened => Issue.OpenedDate.ToLocalTime().ToIsoDay();
    public string Notified => Issue.NotifiedDate?.ToIsoDay() ?? "—";
    public bool IsCritical => Issue.Severity == TestIssues.Critical;
    public bool IsMajor => Issue.Severity == TestIssues.Major;
    public bool IsMinor => !IsCritical && !IsMajor;

    /// <summary>The severity pill's tone (S5): Critical bad, Major warn, Minor neutral.</summary>
    public string SeverityTone => IsCritical ? StatusBadgeCell.Bad : IsMajor ? StatusBadgeCell.Warn : StatusBadgeCell.Neutral;

    public string Status => !Issue.IsOpen ? "Resolved"
        : Issue.Track.IsWaiting ? WaitingReasons.Label(Issue.Track.WaitingOn!)
        : Issue.RetestSessionId is null ? "Open" : "Open · retested";

    /// <summary>The status pill's tone: open info, resolved ok.</summary>
    public string StatusTone => Issue.IsOpen ? StatusBadgeCell.Info : StatusBadgeCell.Ok;

    /// <summary>Calendar days from the local day it opened to the local day it was resolved (or today).</summary>
    public int DaysOpen => ((Issue.ResolvedDate?.ToLocalTime() ?? DateTime.Now).Date - Issue.OpenedDate.ToLocalTime().Date).Days;

    /// <summary>The site filter's key: the site id (two sites may share a name), 0 for no site.</summary>
    public int SiteKey => SiteId ?? 0;

    /// <summary>Open and the site has not been told yet: listed first, with a "Not told" pill (a word, not a dot).</summary>
    public bool IsSiteNotTold => Issue.IsOpen && Issue.NotifiedDate is null;

    /// <summary>Open for more than 30 days (the "open over 30 days" insight).</summary>
    public bool IsOld => Issue.IsOpen && DaysOpen > 30;

    /// <summary>Why the follow-up is escalated (site not told after 7 days, or Critical open over 30 days); null when it is not.</summary>
    public FollowUpEscalation? Escalation => IsParked ? null : FollowUpEscalation.Of(Issue, DaysOpen);

    public bool IsEscalated => Escalation is not null;

    /// <summary>The row's escalation pill: "Not told 9 days" or "Open 41 days".</summary>
    public string EscalationText => Escalation?.Text ?? string.Empty;

    public string EscalationTip => Escalation?.Reason ?? string.Empty;

    public string ResolvedText => Issue.ResolvedDate?.ToLocalTime().ToIsoDay() ?? string.Empty;

    /// <summary>The row's age: "12 d" while open, "Closed 2026-11-20" once resolved.</summary>
    public string AgeText => Issue.IsOpen ? $"{DaysOpen} d" : $"Closed {ResolvedText}";

    /// <summary>The Site told column: the day told, or nothing (the "Not told" pill shows instead).</summary>
    public string ToldText => Issue.NotifiedDate?.ToIsoDay() ?? (Issue.IsOpen ? string.Empty : "—");

    public bool HasResponsible => !string.IsNullOrWhiteSpace(Issue.Responsible);
    public string ResponsibleText => HasResponsible ? Issue.Responsible!.Trim() : "Not assigned";
    public string ImagesText => ArtifactCount switch { 0 => "None", 1 => "1 artifact record", _ => $"{ArtifactCount} artifact records" };

    /// <summary>The Unit · Site column.</summary>
    public string PlaceText => $"{UnitText} · {SiteText}";

    /// <summary>The failed test session (0 for a shielding verification's follow-up).</summary>
    public bool HasSession => Issue.SessionId > 0;
}

/// <summary>
/// Follow-ups (physicist applications, wave 3 cross-site lens): every failed result from a completed test, until it is fixed,
/// at every site. Page header (scope chip = site), the standard filter bar (status and severity chips, List · Timeline, Sort),
/// a one-line insights strip whose pills are filters, the list (or the timeline), and the selected follow-up in a side sheet
/// with one Save. Rows open in the Site Workspace's Follow-ups tab (Enter, Ctrl+Enter, row action). Several selected rows get
/// the bulk-action bar (Mark Site Told, Assign, Set Severity) with one write and Undo.
/// </summary>
public partial class FollowUpsViewModel : PageViewModel, IKeptPage
{
    [ObservableProperty] private ToastManager _toast;

    protected override ToastManager? Toasts => Toast;

    public const string Lead = "Every open failure across your sites, until it is fixed";
    public const string ListMode = "List", TimelineMode = "Timeline";
    public const string NotToldChip = "NotTold", EscalatedChip = "Escalated", OldChip = "Old", SeverityChip = "Severity", ResolvedChip = "Resolved";
    public const string OverdueChip = "Overdue", WaitingChip = "Waiting", ImpactChip = "Impact";
    public const string SortNotToldFirst = "Not told first", SortAge = "Age", SortSeverity = "Severity", SortSite = "Site", SortTest = "Failed test";

    public FollowUpsViewModel()
    {
        Toast = new ToastManager();
        Filters.AddToggle(NotToldChip, "Not told", FilterChip.Warn);
        Filters.AddToggle(EscalatedChip, "Escalated", FilterChip.Bad);
        Filters.AddToggle(OverdueChip, "Overdue", FilterChip.Bad);
        Filters.AddToggle(OldChip, "Over 30 days");
        Filters.AddToggle(WaitingChip, "Waiting");
        Filters.AddToggle(ImpactChip, "Use restricted", FilterChip.Warn);
        Filters.AddChoice(SeverityChip, "Severity", new[] { TestIssues.Critical, TestIssues.Major, TestIssues.Minor });
        Filters.AddToggle(ResolvedChip, "Resolved");
        Filters.SetViewModes(ListMode, SiteGroupsMode, BoardMode, TimelineMode, FrequencyMode);
        Filters.SetSortOptions(SortNotToldFirst, SortAge, SortSeverity, SortSite, SortTest);
        Filters.Changed += (_, _) => OnFiltersChanged();
        Filters.PropertyChanged += OnFiltersPropertyChanged;
        Filters.ClearSelectionRequested += (_, _) => ClearSelection();
        // The empty state waits for a read that worked (never "No open follow-ups" under a load error).
        Loading.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(LoadState.HasError)) OnPropertyChanged(nameof(ShowsEmpty));
        };
        ShowInsights = s_showInsights;
        Refresh();
    }

    /// <summary>The standard filter bar (FND-04): search, chips, List · Timeline, Sort; the bulk-action bar while 2+ rows are selected.</summary>
    public FilterBarState Filters { get; } = new();

    /// <summary>The filter bar's search, applied at once (page windows and saved views set it; typing waits 200 ms).</summary>
    public string FilterText
    {
        get => Filters.SearchText;
        set
        {
            Filters.SearchText = value ?? string.Empty;
            Filters.CommitSearch();
        }
    }

    /// <summary>Every loaded follow-up (open, and resolved ones once the Resolved chip or the timeline asked for them).</summary>
    private List<IssueRow> _all = new();

    /// <summary>Resolved follow-ups are in <see cref="_all"/> (read only when they are shown, FUP-08).</summary>
    private bool _loadedResolved;

    /// <summary>The rows of the list: the follow-ups that match the scope and the filters, sorted.</summary>
    public BulkObservableCollection<IssueRow> Items { get; } = new();

    /// <summary>The first read has finished (skeleton rows until then; never show 0 before the number is known).</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowsSkeleton), nameof(ShowsEmpty))]
    private bool _isLoaded;

    public bool ShowsSkeleton => !IsLoaded;

    /// <summary>No open follow-ups at all (nothing to fix).</summary>
    public bool HasNoItems => !_all.Any(r => r.Issue.IsOpen) && !ShowsResolved;

    /// <summary>Links each row to the follow-up it is grouped under and counts each root's linked ones (FUP.04).</summary>
    private void LinkRootCauses()
    {
        var byId = _all.ToDictionary(r => r.Issue.Id);
        foreach (var row in _all)
        {
            row.RootCause = row.Issue.Track.RootCauseId is { } root && byId.TryGetValue(root, out var parent) ? parent : null;
            row.LinkedCount = 0;
        }

        foreach (var row in _all)
            if (row.RootCause is { } parent && row.Issue.IsOpen)
                parent.LinkedCount++;
    }

    /// <summary>A filter or the site scope hides every follow-up.</summary>
    public bool NoMatches => Items.Count == 0 && (Filters.HasActiveFilters || SelectedSite?.SiteId is not null) && !HasNoItems && !IsResolvedOnly;

    // Only the Resolved chip is on: an empty list then means nothing is resolved, not that a filter hides everything.
    private bool IsResolvedOnly => ShowsResolved && string.IsNullOrWhiteSpace(Filters.SearchText) && SelectedSite?.SiteId is null
                                   && Filters.Chips.Count(c => c.IsActive) == 1;

    public bool IsResolvedEmpty => ShowsResolved && Items.Count == 0 && IsResolvedOnly;

    /// <summary>One empty state for the three cases, each with one next action (S7).</summary>
    public bool ShowsEmpty => IsLoaded && !Loading.HasError && Items.Count == 0;

    public string EmptyTitle => NoMatches ? "No follow-ups match the filters" : IsResolvedEmpty ? "Nothing resolved yet" : "No open follow-ups";

    public string EmptyHint => NoMatches ? "Clear the filters or choose All sites to see every follow-up."
        : IsResolvedEmpty ? "Resolved follow-ups are listed here with the day they closed."
        : "Failed results from completed tests and shielding verifications appear here until they are fixed.";

    public string EmptyActionText => NoMatches ? "Clear all" : IsResolvedEmpty ? "Show Open" : "Show Resolved";

    [RelayCommand]
    private void EmptyAction()
    {
        if (NoMatches)
        {
            ClearFilter();
            return;
        }

        if (Filters.Chip(ResolvedChip) is { } resolved) resolved.IsActive = !resolved.IsActive;
    }

    /// <summary>Clears the filters (search and chips) and the site scope.</summary>
    [RelayCommand]
    private void ClearFilter()
    {
        _applying = true;
        try
        {
            SelectedSite = SiteOptions.FirstOrDefault();
        }
        finally
        {
            _applying = false;
        }

        Filters.ClearAll();
        Filters.CommitSearch();
        OnFiltersChanged();
    }

    public IReadOnlyList<string> Severities => TestIssues.Severities;
    public bool CanEdit => HomeViewModel.CanOpenPhysicistApplications;

    /// <summary>The Resolved chip is on: the list shows resolved follow-ups instead of open ones.</summary>
    public bool ShowsResolved => Filters.IsOn(ResolvedChip);

    // ------------------------------------------------------------------ View switch (List · Timeline in the filter bar)

    /// <summary>The list (List or By site view).</summary>
    public bool IsInbox => Filters.ViewMode is not (TimelineMode or BoardMode or FrequencyMode);

    public bool IsTimeline => Filters.ViewMode == TimelineMode;

    private void OnFiltersPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(FilterBarState.ViewMode)) return;
        OnPropertyChanged(nameof(IsInbox));
        OnPropertyChanged(nameof(IsTimeline));
        OnPropertyChanged(nameof(IsBySite));
        OnPropertyChanged(nameof(IsBoard));
        OnPropertyChanged(nameof(IsFrequency));
        if (IsFrequency) LoadFrequencies();
        if (IsBoard || (NeedsResolved && !_loadedResolved)) Reload(keepEdits: true);   // the board reads which units have a retest booked
        else ApplyFilter();   // List and By site order the same rows differently; it rebuilds the timeline and the board too
    }

    /// <summary>Resolved follow-ups are needed: the Resolved chip, the timeline with Show Resolved, or the board's Resolved lane.</summary>
    private bool NeedsResolved => ShowsResolved || (IsTimeline && ShowResolved) || IsBoard;

    // ------------------------------------------------------------------ Scope chip (S8): All sites or one site

    /// <summary>All sites, then each site with a follow-up, by name.</summary>
    public BulkObservableCollection<FollowUpSiteOption> SiteOptions { get; } = new() { FollowUpSiteOption.All };

    [ObservableProperty] private FollowUpSiteOption? _selectedSite = FollowUpSiteOption.All;

    partial void OnSelectedSiteChanged(FollowUpSiteOption? value)
    {
        if (!_applying) ApplyFilter();
    }

    public string ScopeText => SelectedSite is { SiteId: not null } site ? site.Label : GroupChip.Chosen ?? FollowUpSiteOption.All.Label;

    private void RebuildSiteOptions()
    {
        var sites = _all.GroupBy(r => r.SiteKey).Select(g => new FollowUpSiteOption(g.Key, g.First().SiteText))
            .OrderBy(s => s.Label, StringComparer.CurrentCultureIgnoreCase).ThenBy(s => s.SiteId).ToList();
        var keep = SelectedSite?.SiteId;
        if (SiteOptions.Skip(1).SequenceEqual(sites)) return;
        _applying = true;
        try
        {
            SiteOptions.ReplaceAll(sites.Prepend(FollowUpSiteOption.All));
            // A site with no follow-ups any more falls back to All sites.
            SelectedSite = SiteOptions.FirstOrDefault(s => s.SiteId == keep) ?? FollowUpSiteOption.All;
        }
        finally
        {
            _applying = false;
        }
    }

    // True while the page sets the scope itself (no filter pass for each step).
    private bool _applying;

    // ------------------------------------------------------------------ Reading

    [RelayCommand]
    public void Refresh() => Reload(keepEdits: false);

    /// <summary>The shell shows the kept page again (FND-06): read again, keeping the filters, scope, selection and unsaved edits.</summary>
    public void RefreshOnReturn() => Reload(keepEdits: true);

    /// <summary>
    /// Reads every follow-up (resolved ones only when they are shown). With <paramref name="keepEdits"/> what was typed into the
    /// selected follow-up's sheet and not saved yet stays.
    /// </summary>
    private void Reload(bool keepEdits)
    {
        var withResolved = NeedsResolved;
        var withBoard = IsBoard;
        var user = GlobalConfig.currentUser;
        _ = Loading.Run("the follow-ups", () =>
        {
            var cover = Models.Planning.WorkCoverStore.For(user, DateTime.Today);
            var data = SitesAndUnits.Read();
            var units = data.Units.Where(u => u.id is not null).ToDictionary(u => u.id!.Value);
            var sites = data.Sites.Where(s => s.SiteID is not null).ToDictionary(s => s.SiteID!.Value, s => s.Name);
            var issues = TestIssues.Get(includeResolved: withResolved);
            return (Issues: issues, Units: units, Sites: sites, Artifacts: ArtifactCounts(issues.Select(i => i.UnitId)),
                Calls: LinkedServiceCalls(issues), Pending: PendingSync.Load(), Repeats: TestIssues.RepeatFailures(), Passed: TestIssues.PassedSince(),
                Booked: withBoard ? BookedUnits(issues, units) : new HashSet<int>(), Cover: cover);
        }, data =>
        {
            ShowCoverChip(!data.Cover.IsEmpty);
            PendingSync.Use(data.Pending);
            var keep = Selected?.Issue.Id;   // read here, not captured: Retry runs this again later
            var edits = Edits;
            var loaded = new List<IssueRow>();
            foreach (var issue in data.Issues)
            {
                data.Units.TryGetValue(issue.UnitId, out var unit);
                var site = unit?.SiteID is { } sid && data.Sites.TryGetValue(sid, out var n) ? n : null;
                var call = issue.ServiceCallId is { } callId ? data.Calls.GetValueOrDefault(callId) : null;
                loaded.Add(new IssueRow(issue, unit, site, data.Artifacts.GetValueOrDefault(issue.Id), call)
                {
                    NotSynced = PendingSync.IsPending("TestIssues", issue.Id), Repeat = data.Repeats.GetValueOrDefault(issue.Id),
                    PassedOn = data.Passed.TryGetValue(issue.Id, out var passed) ? passed : null, IsRetestBooked = data.Booked.Contains(issue.UnitId),
                    CoverText = data.Cover.MarkFor(unit?.Owner)
                });
            }

            _all = loaded;
            TagChip.Refresh();
            GroupChip.Refresh();
            _loadedResolved = withResolved;
            IsLoaded = true;
            AfterRowsChanged(keep);
            if (keepEdits && keep is not null && Selected?.Issue.Id == keep) Edits = edits;
        });
    }

    /// <summary>The rows changed (read or patched): summary, names, scope, chip counts, insights, then the list.</summary>
    private void AfterRowsChanged(int? keep)
    {
        var open = _all.Where(i => i.Issue.IsOpen).ToList();
        Summary = $"{open.Count} open · {open.Count(i => i.IsCritical)} critical · "
                  + $"{open.Count(i => i.IsSiteNotTold)} not yet reported to the site";
        KnownResponsibles.ReplaceAll(_all.Where(r => r.HasResponsible).GroupBy(r => r.ResponsibleText, StringComparer.CurrentCultureIgnoreCase)
            .OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase).Select(g => g.First().ResponsibleText).Take(8));
        OnPropertyChanged(nameof(HasKnownResponsibles));
        LinkRootCauses();
        CountSharedFindings();
        RebuildSiteOptions();
        ApplyFilter(keep, keepSelectedWhenHidden: true);
    }

    [ObservableProperty] private string _summary = string.Empty;

    /// <summary>How many follow-ups are open (the hub's return chip: "Back to Follow-ups · 7 open").</summary>
    public int OpenCount => _all.Count(r => r.Issue.IsOpen);

    // ------------------------------------------------------------------ Filtering and sorting

    private void OnFiltersChanged()
    {
        if (IsFrequency) ApplyFrequencyFilter();
        if (NeedsResolved && !_loadedResolved)
        {
            Reload(keepEdits: true);
            return;
        }

        ApplyFilter();
    }

    /// <summary>The filters changed: the selected follow-up stays selected while it is shown, and its unsaved edits stay (A18-03).</summary>
    private void ApplyFilter()
    {
        var keep = Selected?.Issue.Id;
        var edits = Edits;
        ApplyFilter(keep, keepSelectedWhenHidden: false);
        if (keep is not null && Selected?.Issue.Id == keep) Edits = edits;
    }

    /// <summary>The Tag chip (Q70).</summary>
    private TagFilter TagChip => field ??= new TagFilter(Filters);

    /// <summary>The Site group chip.</summary>
    private SiteGroupFilter GroupChip => field ??= new SiteGroupFilter(Filters);

    /// <summary>The row passes the scope, the search and the chips other than Resolved (the timeline dims the others).</summary>
    private bool MatchesFilters(IssueRow row, FilterQuery query)
    {
        if (SelectedSite?.SiteId is { } site && row.SiteKey != site) return false;
        if (!TagChip.Keep(query, row.SiteId, row.Issue.UnitId) || !GroupChip.Keep(query, row.SiteId)) return false;
        if (query.IsOn(NotToldChip) && !row.IsSiteNotTold) return false;
        if (query.IsOn(EscalatedChip) && !row.IsEscalated) return false;
        if (query.IsOn(OldChip) && !row.IsOld) return false;
        if (query.IsOn(OverdueChip) && !row.IsOverdue) return false;
        if (query.IsOn(WaitingChip) && !row.IsWaiting) return false;
        if (query.IsOn(ImpactChip) && !row.HasImpact) return false;
        if (query.IsOn(CoverChip) && !row.IsCover) return false;
        if (query.ValueOf(SeverityChip) is { } severity && !(row.Issue.Severity == severity || (severity == TestIssues.Minor && row.IsMinor))) return false;
        return query.Matches(row.SiteName, row.UnitText, row.Issue.TestName, row.Issue.Responsible, row.Issue.Severity);
    }

    /// <summary>
    /// Shows the follow-ups that match the scope and filters (open, or resolved with the Resolved chip), sorted, and rebuilds the
    /// chip counts, insights and timeline. The follow-up <paramref name="keep"/> stays selected while it is still shown (or,
    /// after a read, while it still exists).
    /// </summary>
    private void ApplyFilter(int? keep, bool keepSelectedWhenHidden)
    {
        var query = Filters.Query;
        var resolved = ShowsResolved;
        var rows = _all.Where(r => r.Issue.IsOpen != resolved && MatchesFilters(r, query));
        _replacingItems = true;
        try
        {
            Items.ReplaceAll(Grouped(Sorted(rows, resolved)));
        }
        finally
        {
            _replacingItems = false;
        }

        var open = _all.Where(r => r.Issue.IsOpen).ToList();
        if (Filters.Chip(NotToldChip) is { } notTold) notTold.Count = open.Count(r => r.IsSiteNotTold);
        if (Filters.Chip(EscalatedChip) is { } escalated) escalated.Count = open.Count(r => r.IsEscalated);
        if (Filters.Chip(OldChip) is { } old) old.Count = open.Count(r => r.IsOld);
        if (Filters.Chip(OverdueChip) is { } overdue) overdue.Count = open.Count(r => r.IsOverdue);
        if (Filters.Chip(WaitingChip) is { } waiting) waiting.Count = open.Count(r => r.IsWaiting);
        if (Filters.Chip(ImpactChip) is { } impact) impact.Count = open.Count(r => r.HasImpact);
        if (Filters.Chip(CoverChip) is { } cover) cover.Count = open.Count(r => r.IsCover);
        Filters.ResultText = IsLoaded ? $"{Items.Count} {(Items.Count == 1 ? "follow-up" : "follow-ups")}" : null;
        RebuildInsights();
        RebuildTimeline();
        RebuildBoard(query);

        // The list was replaced, so it lost a multiple selection: the bulk bar goes too.
        if (SelectedRows.Count > 1)
        {
            SelectedRows = Array.Empty<IssueRow>();
            Filters.SelectedCount = 0;
        }

        var shown = keep is null ? null
            : Items.FirstOrDefault(i => i.Issue.Id == keep)
              ?? (keepSelectedWhenHidden || IsTimeline ? _all.FirstOrDefault(i => i.Issue.Id == keep) : null);
        // A new row object (after a read) or a hidden one: select it again so the sheet shows the stored values.
        if (!ReferenceEquals(shown, Selected)) Selected = shown;
        else InboxSelected = shown is not null && Items.Contains(shown) ? shown : null;

        OnPropertyChanged(nameof(HasNoItems));
        OnPropertyChanged(nameof(NoMatches));
        OnPropertyChanged(nameof(IsResolvedEmpty));
        OnPropertyChanged(nameof(ShowsEmpty));
        OnPropertyChanged(nameof(EmptyTitle));
        OnPropertyChanged(nameof(EmptyHint));
        OnPropertyChanged(nameof(EmptyActionText));
        OnPropertyChanged(nameof(ShowsResolved));
        OnPropertyChanged(nameof(ScopeText));
        OnPropertyChanged(nameof(OpenCount));
    }

    /// <summary>The list's order: the chosen sort (default: site not told first, then escalated, then oldest).</summary>
    private IEnumerable<IssueRow> Sorted(IEnumerable<IssueRow> rows, bool resolved)
    {
        var byName = StringComparer.CurrentCultureIgnoreCase;
        return Filters.Sort switch
        {
            SortAge => rows.OrderByDescending(r => r.DaysOpen).ThenBy(r => r.Issue.Id),
            SortSeverity => rows.OrderBy(r => r.IsCritical ? 0 : r.IsMajor ? 1 : 2).ThenByDescending(r => r.DaysOpen).ThenBy(r => r.Issue.Id),
            SortSite => rows.OrderBy(r => r.SiteText, byName).ThenBy(r => r.UnitText, byName).ThenBy(r => r.Issue.Id),
            SortTest => rows.OrderBy(r => r.Issue.TestName, byName).ThenBy(r => r.Issue.Id),
            _ when resolved => rows.OrderByDescending(r => r.Issue.ResolvedDate).ThenBy(r => r.Issue.Id),
            _ => rows.OrderBy(r => r.IsSiteNotTold ? 0 : 1).ThenBy(r => r.IsEscalated ? 0 : 1).ThenBy(r => r.IsOverdue ? 0 : 1)
                .ThenByDescending(r => r.DaysOpen).ThenBy(r => r.Issue.Id),
        };
    }

    /// <summary>A column heading: sorts the list by that column (the same as the Sort box).</summary>
    [RelayCommand]
    private void SortBy(string? option)
    {
        if (option is not null && Filters.SortOptions.Contains(option)) Filters.Sort = option;
    }
}

/// <summary>A choice of the Follow-ups scope chip: All sites (no id) or one site.</summary>
public sealed record FollowUpSiteOption(int? SiteId, string Label)
{
    public static FollowUpSiteOption All { get; } = new(null, "All sites");

    public override string ToString() => Label;
}

/// <summary>One line of the sheet's history: when, what, and the kind (it picks the dot's colour).</summary>
public sealed record FollowUpHistoryEntry(string When, string What, string Kind)
{
    public const string Opened = "Opened";
    public const string Told = "Told";
    public const string Assigned = "Assigned";
    public const string Retested = "Retested";
    public const string ResolvedKind = "Resolved";
    public const string Service = "Service";

    public bool HasWhen => When.Length > 0;
    public bool IsOpened => Kind == Opened;
    public bool IsTold => Kind == Told;
    public bool IsAssigned => Kind == Assigned;
    public bool IsRetested => Kind == Retested;
    public bool IsResolved => Kind == ResolvedKind;
    public bool IsService => Kind == Service;
}
