using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Controls.Models.TreeDataGrid;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// The Units tab of the Client Report Viewer: the filter bar over the units (CRV-04, search debounced by the bar, CRV-05), the
/// Next due column, the client unit tabs read when opened (CRV-06, CRV-09) and the Overview's plain-language summary (CRV-10).
/// </summary>
public sealed partial class ClientReportViewerViewModel
{
    // ------------------------------------------------------------- filter bar (CRV-04, CRV-05)

    public const string ModalityChip = "Modality";
    public const string OverdueChip = "Overdue";
    public const string DueSoonChip = "DueSoon";
    public const string FollowUpChip = "FollowUp";
    public const string RetiredChip = "ShowRetired";

    /// <summary>Search (Ctrl+F, applied 200 ms after typing stops) and the chips over the units list.</summary>
    public FilterBarState Filters { get; } = new();

    private bool _syncingFilters;

    private void SetUpUnitFilters()
    {
        Filters.AddToggle(OverdueChip, "Overdue", FilterChip.Bad);
        Filters.AddToggle(DueSoonChip, "Due soon", FilterChip.Warn);
        Filters.AddToggle(FollowUpChip, "Open follow-up", FilterChip.Warn);
        Filters.AddToggle(RetiredChip, "Retired");
        Filters.Changed += (_, _) => ApplyFilters();
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ShowRetired)) SyncRetiredChip();
            else if (e.PropertyName == nameof(SelectedUnitTabIndex)) OnUnitTabOpened();
        };
    }

    /// <summary>The Modality chip offers the modalities of the units this account sees (rebuilt after each load).</summary>
    private void UpdateModalityChoices()
    {
        var modalities = Modalities.All.Where(m => UnitList.Any(u => Modalities.Normalize(u.Modality) == m)).ToList();
        var old = Filters.Chip(ModalityChip);
        if (old is not null && old.Options.SequenceEqual(modalities)) return;
        var value = old?.Value;
        if (old is not null) Filters.Remove(old);
        if (modalities.Count < 2) return;
        var chip = new FilterChip(ModalityChip, "Modality", modalities);
        Filters.Add(chip);
        Filters.Chips.Move(Filters.Chips.IndexOf(chip), 0);
        if (value is not null && modalities.Contains(value)) chip.Value = value;
    }

    private void ApplyFilters()
    {
        if (_syncingFilters) return;
        _syncingFilters = true;
        try
        {
            var retired = Filters.IsOn(RetiredChip);
            if (ShowRetired != retired) ShowRetired = retired;
            UnitFilterString = Filters.SearchText ?? string.Empty;   // re-filters the units
        }
        finally
        {
            _syncingFilters = false;
        }
    }

    /// <summary>Show retired set elsewhere (a saved view, a revealed retired unit) turns the Retired chip on or off.</summary>
    private void SyncRetiredChip()
    {
        if (_syncingFilters || Filters.Chip(RetiredChip) is not { } chip || chip.IsActive == ShowRetired) return;
        _syncingFilters = true;
        try { chip.IsActive = ShowRetired; }
        finally { _syncingFilters = false; }
    }

    protected override bool HasPageUnitFilter =>
        Filters.Chips.Any(c => c.IsActive && c.Key != RetiredChip);

    protected override bool UnitPassesPageFilter(Units unit)
    {
        if (Filters.ValueOf(ModalityChip) is { } modality && Modalities.Normalize(unit.Modality) != modality) return false;
        var due = DueOf(unit);
        if (Filters.IsOn(OverdueChip) && due?.IsOverdue != true) return false;
        if (Filters.IsOn(DueSoonChip) && due?.IsDueSoon != true) return false;
        if (Filters.IsOn(FollowUpChip) && OpenFollowUpsOf(unit) == 0) return false;
        return true;
    }

    /// <summary>Clears the search and every chip (the "No units match" state's Clear Filters).</summary>
    [RelayCommand]
    private void ClearUnitFilters() => Filters.ClearAll();

    /// <summary>The units list's Next due column, after Status.</summary>
    protected override void AddUnitColumns(HierarchicalTreeDataGridSource<GroupRow<Units>> source) =>
        source.WithItemText<Units, string>("Next due", u => DueOf(u)?.NextDueDisplay ?? string.Empty);

    // ------------------------------------------------------------- the site's client states (one read per site)

    private ClientDashboardData _siteData = ClientDashboardData.Empty;
    private ClientDashboardData _siteDataRead = ClientDashboardData.Empty;   // as read, before held writes
    private int _siteDataVersion;

    /// <summary>
    /// Reads what the Client Dashboard knows about the open site (units' work states, open follow-ups the site was told about,
    /// signed reports, requests), for the Open follow-up chip, the Overview summary, the Requests tab and the request sheet.
    /// </summary>
    private void LoadSiteData(int? siteId)
    {
        var version = ++_siteDataVersion;
        if (siteId is not { } id)
        {
            ShowSiteData(ClientDashboardData.Empty);
            return;
        }

        var visible = VisibleSiteIds();
        _ = Loading.Run("the site's follow-ups and requests", () => ClientDashboard.Load(visible, id, DateTime.Today), data =>
        {
            if (version == _siteDataVersion) ShowSiteData(data);
        });
    }

    private void ShowSiteData(ClientDashboardData data)
    {
        _siteDataRead = data;
        _siteData = ClientHeldWrites.Apply(data, DateTime.Today);   // a held Acknowledge shows as done (CDB-09)
        var units = UnitList.Where(u => u.id is not null).ToDictionary(u => u.id!.Value);
        Requests.ReplaceAll((_siteData.Requests ?? []).Select(r => new SiteRequestRow(r,
            r.UnitId is { } unitId && units.TryGetValue(unitId, out var unit) ? Units.MakeModelLabel(unit) : "Whole site")));
        OnPropertyChanged(nameof(RequestCount));
        OnPropertyChanged(nameof(HasNoRequests));
        if (Filters.Chip(FollowUpChip) is { } chip) chip.Count = data.FollowUps.Count == 0 ? null : data.FollowUps.Select(f => f.Unit.id).Distinct().Count();
        if (Filters.IsOn(FollowUpChip)) ReapplyUnitFilter();
        UpdateSummary();
        RaiseSiteReports();
    }

    private int OpenFollowUpsOf(Units unit) => _siteData.FollowUps.Count(f => f.Unit.id == unit.id);

    // ------------------------------------------------------------- Requests tab (CRV-03)

    public BulkObservableCollection<SiteRequestRow> Requests { get; } = new();

    /// <summary>The Requests tab's count: the requests still open.</summary>
    public int RequestCount => Requests.Count(r => r.Request.IsOpen);

    public bool HasNoRequests => FacilitySelected && Requests.Count == 0;

    // ------------------------------------------------------------- unit tabs (CRV-09)

    public const int OverviewTab = 0;
    public const int TestReportsTab = 1;
    public const int DocumentsTab = 2;
    public const int ImagesTab = 3;
    public const int TrendsTab = 4;
    public const int ProtocolsTab = 5;

    protected override int ProtocolsTabIndex => ProtocolsTab;
    protected override int DesignsTabIndex => DocumentsTab;
    protected override int ReportsTabIndex => DocumentsTab;
    protected override int ServiceLogTabIndex => -1;
    protected override int ComponentsTabIndex => -1;
    protected override int TasksTabIndex => -1;
    protected override int ImagesTabIndex => ImagesTab;
    protected override bool LoadsUnitTabsWhenOpened => true;
    protected override bool IsTestingTab(int unitTab) => unitTab is TestReportsTab or TrendsTab;

    protected override int TestingTabFor(int unitTab) => unitTab switch
    {
        TestReportsTab => UnitTestingViewModel.TestingTab,
        TrendsTab => TrendsTabIndex == 0 ? UnitTestingViewModel.PerformanceTab : UnitTestingViewModel.ComparisonTab,
        _ => 0
    };

    /// <summary>The Trends tab's view: Performance (0) or Same model (1).</summary>
    [ObservableProperty] private int _trendsTabIndex;

    partial void OnTrendsTabIndexChanged(int value)
    {
        if (SelectedUnitTabIndex == TrendsTab) Testing.ActiveTab = TestingTabFor(TrendsTab);
    }

    private bool _testsShownForUnit;

    /// <summary>The Test reports tab's count; null (no number) until the tab has read them.</summary>
    public int? TestReportCount => _testsShownForUnit && Testing.HasUnit ? Testing.SessionCount : null;

    protected override void OnUnitSelected(Units? unit)
    {
        _testsShownForUnit = SelectedUnitTabIndex is TestReportsTab or TrendsTab;
        OnPropertyChanged(nameof(TestReportCount));
        OnPropertyChanged(nameof(RequestRetestText));
        OnPropertyChanged(nameof(CanRequestRetest));
        UpdateSummary();
        RaiseSiteReports();
    }

    private void OnUnitTabOpened()
    {
        if (SelectedUnitTabIndex is TestReportsTab or TrendsTab && !_testsShownForUnit)
        {
            _testsShownForUnit = true;
            OnPropertyChanged(nameof(TestReportCount));
        }
    }

    // ------------------------------------------------------------- Overview summary (CRV-10)

    /// <summary>What the selected unit's status means, one sentence per line, each with its one action.</summary>
    public BulkObservableCollection<UnitSummaryLine> Summary { get; } = new();

    public bool HasSummary => Summary.Count > 0;

    private void UpdateSummary()
    {
        Summary.ReplaceAll(SelectedUnitItem is { } unit ? SummaryFor(unit) : []);
        OnPropertyChanged(nameof(HasSummary));
    }

    private IEnumerable<UnitSummaryLine> SummaryFor(Units unit)
    {
        var row = _siteData.Units.FirstOrDefault(r => r.Unit.id == unit.id);
        var due = row?.Due ?? DueOf(unit);
        if (due is not null) yield return due.State == DueState.Paused ? PausedLine(due, row?.Down) : DueLine(due, row?.HasPlannedVisit == true);
        foreach (var line in SiteReportLines(unit)) yield return line;

        var followUps = _siteData.FollowUps.Where(f => f.Unit.id == unit.id).ToList();
        if (followUps.Count > 0)
            yield return new UnitSummaryLine("Warn", "Answer",
                (followUps.Count == 1 ? $"One follow-up is open: {followUps[0].TestName}." : $"{followUps.Count} follow-ups are open.")
                + " Answer it on the Client Dashboard, or ask for a retest once it is fixed.",
                IsClient ? "Request a retest" : null, RequestRetestCommand, null);

        foreach (var report in _siteData.Reports.Where(r => r.Unit.id == unit.id && r.CanAcknowledge))
            yield return new UnitSummaryLine("Warn", "Confirm",
                $"The report of the test on {report.TestDate:d} is not acknowledged yet. Acknowledge it to tell your physicist it reached you.",
                IsClient ? "Acknowledge" : null, AcknowledgeReportCommand, report.SessionId, "View report", ViewTestReportsCommand);
    }

    private UnitSummaryLine DueLine(DueItem due, bool visitPlanned)
    {
        var last = due.LastTested is { } tested ? $"Last tested on {tested:d}. " : string.Empty;
        return due.State switch
        {
            DueState.NeverTested => visitPlanned
                ? new UnitSummaryLine("Bad", "Overdue", "This unit has not been tested yet. A visit is planned; nothing to do.", null, null, null)
                : new UnitSummaryLine("Bad", "Overdue", "This unit has not been tested yet. Ask your physicist for a visit.",
                    IsClient ? "Request a visit" : null, RequestVisitCommand, null),
            DueState.Overdue => visitPlanned
                ? new UnitSummaryLine("Bad", "Overdue", $"{last}The test is {due.StateText.ToLowerInvariant()}. A visit is planned; nothing to do.", null, null, null)
                : new UnitSummaryLine("Bad", "Overdue", $"{last}The test is {due.StateText.ToLowerInvariant()}. Ask your physicist for a visit.",
                    IsClient ? "Request a visit" : null, RequestVisitCommand, null),
            DueState.DueSoon => new UnitSummaryLine("Warn", "Due soon",
                $"{last}Next test due by {due.NextDueDisplay}." + (visitPlanned ? " A visit is planned; nothing to do." : string.Empty), null, null, null),
            DueState.UpToDate => new UnitSummaryLine("Ok", "Up to date", $"{last}Next test due by {due.NextDueDisplay}. Nothing to do.", null, null, null),
            _ => new UnitSummaryLine("Neutral", due.StateText, $"{last}This unit has no test schedule.", null, null, null)
        };
    }

    /// <summary>The summary's Acknowledge: the client records today as the date the report reached the site (D305).</summary>
    [RelayCommand]
    private void AcknowledgeReport(int? sessionId)
    {
        if (!IsClient || sessionId is not { } id) return;
        var today = DateTime.Today;
        // Held 10 s with Undo (CDB-09, ClientHeldWrites): the summary line goes at once, the write is saved when the time is up.
        ClientHeldWrites.Hold(ClientHeldWrites.Acknowledgements, id, "The acknowledgement", "Acknowledged the report",
            commit: () =>
            {
                Try("Testing", () => ReportDeliveries.AcknowledgeAsClient(id, today), failure: "Could not acknowledge the report.");
                LoadSiteData(_doseReportsSiteId);
                if (_testsShownForUnit) Testing.Refresh();
            },
            show: () =>
            {
                ShowSiteData(_siteDataRead);
                if (_testsShownForUnit) Testing.Refresh();
            });
    }

    /// <summary>The summary's View report: the Test reports tab, where each report row has View report.</summary>
    [RelayCommand]
    private void ViewTestReports() => SelectedUnitTabIndex = TestReportsTab;
}

/// <summary>A visit or retest request on the Requests tab: what it is for, and its state as a pill.</summary>
public sealed record SiteRequestRow(ClientRequest Request, string Subject)
{
    public string Title => Request.Title;
    public string Detail => $"{Subject} · asked {Request.CreatedDate:d} · {Request.PreferredText}";
    public string StatusText => Request.StatusText;
    public string Tone => Request.IsOpen ? "Warn" : Request.Status is Olympus.Sync.Contracts.ClientWrites.Scheduled or Olympus.Sync.Contracts.SiteReportWrites.Accepted ? "Ok" : "Neutral";
}

/// <summary>One sentence of the Overview's "What this means": a tone and label, the sentence, and up to two actions.</summary>
public sealed record UnitSummaryLine(string Tone, string Label, string Text, string? ActionText, System.Windows.Input.ICommand? Action,
    object? Parameter, string? SecondText = null, System.Windows.Input.ICommand? SecondAction = null)
{
    public bool HasAction => ActionText is not null && Action is not null;
    public bool HasSecondAction => SecondText is not null && SecondAction is not null;
}
