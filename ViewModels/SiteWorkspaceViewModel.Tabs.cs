using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Models.Testing;

namespace Olympus_2.ViewModels;

/// <summary>The tabs of the Site Workspace record: the list tabs, their rows and the pushed details pane (the detail-pane rule).</summary>
public sealed partial class SiteWorkspaceViewModel : ITabShortcutPage
{
    private bool _switchingRecord;
    private Func<string, WorkspaceDetail?> _detailFor = static _ => null;

    private static readonly HashSet<WorkspaceTabKind> SitePrimaryTabs =
    [
        WorkspaceTabKind.Overview, WorkspaceTabKind.Units, WorkspaceTabKind.Visits,
        WorkspaceTabKind.Tests, WorkspaceTabKind.FollowUps, WorkspaceTabKind.Documents
    ];

    private static readonly HashSet<WorkspaceTabKind> UnitPrimaryTabs =
    [
        WorkspaceTabKind.Overview, WorkspaceTabKind.Tests, WorkspaceTabKind.FollowUps,
        WorkspaceTabKind.Performance, WorkspaceTabKind.Images, WorkspaceTabKind.Reports
    ];

    public BulkObservableCollection<WorkspaceTab> Tabs { get; } = new();

    [ObservableProperty] private IReadOnlyList<WorkspaceTab> _visibleTabs = Array.Empty<WorkspaceTab>();
    [ObservableProperty] private IReadOnlyList<WorkspaceTab> _overflowTabs = Array.Empty<WorkspaceTab>();
    [ObservableProperty] private bool _hasOverflowTabs;
    [ObservableProperty] private string _overflowLabel = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOverview), nameof(IsList), nameof(IsReferenceModel), nameof(ShowsUnitModalityFilter), nameof(IsUnitsTab), nameof(ShowsUnitsViewSwitch), nameof(IsQc), nameof(QcContent), nameof(IsHostedUnitTab), nameof(IsFloorMaps), nameof(FloorMapsContent))]
    private WorkspaceTab? _selectedTab;

    // While a screen is hosted in the record area (SWS-03/04) no tab's content is shown.
    public bool IsOverview => !IsHostingEditor && SelectedTab?.Kind == WorkspaceTabKind.Overview;
    public bool IsReferenceModel => !IsHostingEditor && SelectedTab?.Kind == WorkspaceTabKind.ReferenceModel;
    public bool IsList => !IsHostingEditor && SelectedTab is { Kind: not (WorkspaceTabKind.Overview or WorkspaceTabKind.ReferenceModel or WorkspaceTabKind.Qc or WorkspaceTabKind.FloorMaps) } tab
                          && !SiteWorkspaceUnitTabs.IsHosted(tab.Kind);

    /// <summary>A unit tab hosted from the Equipment Manager's view models is on screen (SWS-02).</summary>
    public bool IsHostedUnitTab => !IsHostingEditor && SelectedTab is { } tab && SiteWorkspaceUnitTabs.IsHosted(tab.Kind);

    partial void OnSelectedTabChanged(WorkspaceTab? value)
    {
        UpdateTabStrip();
        if (_switchingRecord || value is null) return;
        ShowTab(null);
    }

    [RelayCommand]
    private void SelectTab(WorkspaceTab? tab)
    {
        if (tab is not null) SelectedTab = tab;
    }

    public bool SelectTab(int index)
    {
        if (IsHostingEditor || index < 0 || index >= VisibleTabs.Count) return false;
        SelectedTab = VisibleTabs[index];
        return true;
    }

    /// <summary>Splits <see cref="Tabs"/> into the 6 primary tabs (plus the active tab if it lives in overflow) and the More menu.</summary>
    private void UpdateTabStrip()
    {
        if (Tabs.Count == 0)
        {
            VisibleTabs = Array.Empty<WorkspaceTab>();
            OverflowTabs = Array.Empty<WorkspaceTab>();
            HasOverflowTabs = false;
            OverflowLabel = string.Empty;
            return;
        }

        var primary = IsUnitRecord ? UnitPrimaryTabs : SitePrimaryTabs;
        var active = SelectedTab;
        var visible = new List<WorkspaceTab>();
        var overflow = new List<WorkspaceTab>();
        foreach (var tab in Tabs)
        {
            if (primary.Contains(tab.Kind) || (active is not null && tab.Kind == active.Kind))
                visible.Add(tab);
            else
                overflow.Add(tab);
        }

        VisibleTabs = visible;
        OverflowTabs = overflow;
        HasOverflowTabs = overflow.Count > 0;
        OverflowLabel = HasOverflowTabs ? $"More ({overflow.Count})" : string.Empty;
    }

    /// <summary>Shows a tab of the current record and, optionally, selects one of its rows.</summary>
    internal void GoTo(WorkspaceTabKind kind, string? row = null)
    {
        if (TabFor(Tabs, kind) is not { } tab) return;
        _switchingRecord = true;
        try { SelectedTab = tab; }
        finally { _switchingRecord = false; }
        ShowTab(row);
    }

    /// <summary>
    /// The tab of <paramref name="kind"/>: a site's Documents also holds its units' attached reports, and a unit's attached
    /// reports are its Documents, so either kind finds that one tab (SWS-06).
    /// </summary>
    internal static WorkspaceTab? TabFor(IEnumerable<WorkspaceTab> tabs, WorkspaceTabKind kind)
    {
        var list = tabs as IReadOnlyList<WorkspaceTab> ?? tabs.ToList();
        return list.FirstOrDefault(t => t.Kind == kind) ?? kind switch
        {
            WorkspaceTabKind.Reports => list.FirstOrDefault(t => t.Kind == WorkspaceTabKind.Documents),
            WorkspaceTabKind.Documents => list.FirstOrDefault(t => t.Kind == WorkspaceTabKind.Reports),
            _ => null
        };
    }

    /// <summary>
    /// The record's tabs, one row in a fixed order (SWS-06, the hub standard). A site: Overview, Units, Visits, Tests, QC,
    /// Follow-ups, Shielding, Dosimetry, Documents (its documents and its units' attached reports), Contacts. A unit (SWS-02, every
    /// tab the Equipment Manager has): Overview, Tests, QC, Follow-ups, Performance, Images, Service Log, Components (when the
    /// modality has them), Documents (its attached reports), Tasks, Protocols (CT and MR), Reference Model.
    /// </summary>
    private IReadOnlyList<WorkspaceTab> BuildTabs(WorkspaceRecordData r)
    {
        var open = r.OpenFollowUps.Count();
        if (r.Unit is not null)
        {
            var tabs = new List<WorkspaceTab>
            {
                new(WorkspaceTabKind.Overview, "Overview"),
                new(WorkspaceTabKind.Tests, "Tests", r.Sessions.Count + r.Drafts.Count),
                new(WorkspaceTabKind.Qc, "QC"),
                new(WorkspaceTabKind.FollowUps, "Follow-ups", open, CountIsWarning: true),
                new(WorkspaceTabKind.Performance, "Performance"),
                new(WorkspaceTabKind.Comparisons, "Comparisons"),
                new(WorkspaceTabKind.Images, "Images"),
                new(WorkspaceTabKind.ServiceLog, "Service Log")
            };
            if (UnitTabs.Components.IsAvailable) tabs.Add(new(WorkspaceTabKind.Components, "Components"));
            tabs.Add(new(WorkspaceTabKind.Reports, "Documents", r.Reports.Count));
            tabs.Add(new(WorkspaceTabKind.Tasks, "Tasks"));
            if (UnitTabs.Protocols.IsAvailable) tabs.Add(new(WorkspaceTabKind.Protocols, "Protocols"));
            tabs.Add(new(WorkspaceTabKind.ReferenceModel, "Reference Model"));
            return tabs;
        }

        return new[]
        {
            new WorkspaceTab(WorkspaceTabKind.Overview, "Overview"),
            new WorkspaceTab(WorkspaceTabKind.Units, "Units", r.Units.Count),
            new WorkspaceTab(WorkspaceTabKind.FloorMaps, "Floor Maps"),
            new WorkspaceTab(WorkspaceTabKind.Visits, "Visits", Visits(r).Count),
            new WorkspaceTab(WorkspaceTabKind.Tests, "Tests", r.Sessions.Count + r.Drafts.Count),
            new WorkspaceTab(WorkspaceTabKind.Qc, "QC"),
            new WorkspaceTab(WorkspaceTabKind.FollowUps, "Follow-ups", open, CountIsWarning: true),
            new WorkspaceTab(WorkspaceTabKind.Shielding, "Shielding", r.Shielding.Count),
            new WorkspaceTab(WorkspaceTabKind.DoseReports, "Dosimetry", r.DoseReports.Count),
            new WorkspaceTab(WorkspaceTabKind.Documents, "Documents", r.Documents.Count + r.Reports.Count),
            new WorkspaceTab(WorkspaceTabKind.Contacts, "Contacts", r.Contacts.Count)
        };
    }

    // ------------------------------------------------------------------ the list of the selected tab

    [ObservableProperty] private string _listTitle = string.Empty;
    [ObservableProperty] private string _listSummary = string.Empty;
    [ObservableProperty] private string _listFoot = string.Empty;
    [ObservableProperty] private string _listEmptyTitle = string.Empty;
    [ObservableProperty] private string _listEmptyHint = string.Empty;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FirstColumnHeader), nameof(OtherColumns))]
    private IReadOnlyList<WorkspaceColumn> _columns = Array.Empty<WorkspaceColumn>();

    /// <summary>The header of the list's first (widest) column; the others have fixed widths.</summary>
    public string FirstColumnHeader => Columns.Count > 0 ? Columns[0].Header : string.Empty;
    public IReadOnlyList<WorkspaceColumn> OtherColumns => Columns.Skip(1).ToList();
    [ObservableProperty] private WorkspaceRow? _selectedRow;

    /// <summary>The list's own action in its panel header (Add Document… on the Documents tab); null on the other tabs.</summary>
    [ObservableProperty] private WorkspaceAction? _listAction;
    [ObservableProperty] private WorkspaceDetail? _detail;

    public BulkObservableCollection<WorkspaceRow> Rows { get; } = new();

    /// <summary>
    /// The width of the rows' button column (a test row's Open Test and View Report): fixed for the whole list, 0 when no row has
    /// buttons, so the header and every row line up without a shared size scope measuring each row (SWS-08).
    /// </summary>
    [ObservableProperty] private double _rowActionsWidth;

    internal const double RowActionsColumnWidth = 232;

    /// <summary>Whether the rows' buttons are in a menu, because the list is too narrow for them beside the row's name or date.</summary>
    [ObservableProperty] private bool _rowActionsInMenu;

    /// <summary>The least width a row's name or date keeps before the buttons move to a menu.</summary>
    private const double RowTitleMinWidth = 200;

    private double _buttonsWidth;

    /// <summary>The width of the list on the page, set by the view; 0 until it is laid out.</summary>
    internal double ListWidth
    {
        get;
        set
        {
            if (Math.Abs(field - value) < 1) return;
            field = value;
            FitRowActions();
        }
    }

    /// <summary>The button column, or one menu button a row when the buttons would leave too little for the row's name or date.</summary>
    private void FitRowActions()
    {
        var gap = Services.ListColumnFit.Number("SpaceMd", 12);
        var others = Columns.Skip(1).Sum(c => (c.Width ?? 0) + gap);
        RowActionsInMenu = ListWidth > 0 && _buttonsWidth > RowActionColumnWidth && ListWidth - others - _buttonsWidth - 4 * gap < RowTitleMinWidth;
        RowActionsWidth = RowActionsInMenu ? Services.ListColumnFit.Number("IconButtonSize", 36) : _buttonsWidth;
    }

    /// <summary>The button column when every row has one button at most (the Units list's Start Test): the row's text keeps the room.</summary>
    internal const double RowActionColumnWidth = 116;

    public bool HasNoRows => IsList && Rows.Count == 0;
    public bool HasDetail => Detail is not null;

    partial void OnDetailChanged(WorkspaceDetail? value)
    {
        OnPropertyChanged(nameof(HasDetail));
        OnPropertyChanged(nameof(ShowsDetail));
    }

    // A group heading line is not a record: it opens no details pane.
    partial void OnSelectedRowChanged(WorkspaceRow? value)
    {
        Detail = value is null || value.IsGroupHeader ? null : _detailFor(value.Key);
        MarkSelectedTile(value);
    }

    // ------------------------------------------------------------------ the Units tab's modality drop-down

    private bool _settingUnitModalities;

    /// <summary>"All modalities", then the modalities of the site's units (the groups of the Units tab).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsUnitModalityFilter))]
    private IReadOnlyList<string> _unitModalityOptions = new[] { AllModalities };

    /// <summary>The modality the Units tab shows; <see cref="AllModalities"/> for every group.</summary>
    [ObservableProperty] private string _unitModalityFilter = AllModalities;

    /// <summary>The drop-down shows on the Units tab of a site with units of more than one modality.</summary>
    public bool ShowsUnitModalityFilter => SelectedTab?.Kind == WorkspaceTabKind.Units && UnitModalityOptions.Count > 2;

    partial void OnUnitModalityFilterChanged(string value)
    {
        if (_settingUnitModalities) return;
        if (string.IsNullOrEmpty(value))
        {
            UnitModalityFilter = AllModalities;
            return;
        }

        RebuildUnitsTab();
    }

    // ------------------------------------------------------------------ the Units tab's folding modality groups

    /// <summary>The Units list's folded modality headings (open by default; kept while the page is open, for every site).</summary>
    private readonly HashSet<string> _foldedUnitGroups = new(StringComparer.CurrentCultureIgnoreCase);

    private void ToggleUnitGroup(string group)
    {
        if (!_foldedUnitGroups.Remove(group)) _foldedUnitGroups.Add(group);
        RebuildUnitsTab();
    }

    /// <summary>Collapse All (<paramref name="fold"/>) or Expand All of the groups shown.</summary>
    private void FoldAllUnitGroups(bool fold, IEnumerable<string> groups)
    {
        foreach (var group in groups.ToList())
            if (fold) _foldedUnitGroups.Add(group);
            else _foldedUnitGroups.Remove(group);
        RebuildUnitsTab();
    }

    /// <summary>A Units list row's own button: Continue Draft (primary) when an open draft exists, else Start Test.</summary>
    private IReadOnlyList<WorkspaceAction>? UnitRowActions(WorkspaceRecordData r, Units unit)
    {
        if (!CanStartTest || unit.IsRetired) return null;
        var draft = r.Drafts.FirstOrDefault(d => d.UnitId == unit.id);
        return draft is not null
            ? new[] { WorkspaceAction.Of("Continue Draft", () => ContinueDraftOn(unit, draft), primary: true) }
            : new[] { WorkspaceAction.Of("Start Test", () => StartTestOn(unit)) };
    }

    /// <summary>Another record opens on all modalities.</summary>
    private void ResetUnitModalityFilter()
    {
        _settingUnitModalities = true;
        try { UnitModalityFilter = AllModalities; }
        finally { _settingUnitModalities = false; }
    }

    /// <summary>Sets the drop-down's choices; a modality the site no longer has goes back to all modalities.</summary>
    private void SetUnitModalityOptions(IReadOnlyList<string> options)
    {
        if (options.SequenceEqual(UnitModalityOptions, StringComparer.CurrentCultureIgnoreCase)) return;
        var chosen = UnitModalityFilter;
        _settingUnitModalities = true;
        try
        {
            UnitModalityOptions = options;
            UnitModalityFilter = options.FirstOrDefault(o => string.Equals(o, chosen, StringComparison.CurrentCultureIgnoreCase)) ?? AllModalities;
        }
        finally
        {
            _settingUnitModalities = false;
        }
    }

    /// <summary>Closes the details pane (Escape, the pane's close button): the row is no longer selected.</summary>
    [RelayCommand]
    private void CloseDetail() => SelectedRow = null;

    /// <summary>Fills the selected tab from the record: the Overview cards, the reference model, or a list and its details.</summary>
    private void ShowTab(string? row)
    {
        var record = _record;
        var kind = SelectedTab?.Kind ?? WorkspaceTabKind.Overview;
        SelectedRow = null;
        if (record is null) return;
        UnitTabs.Show(kind, kind == WorkspaceTabKind.Images ? Services.SiteWorkspaceRequest.SeriesIdOf(row) : null);
        switch (kind)
        {
            case WorkspaceTabKind.Performance or WorkspaceTabKind.Comparisons or WorkspaceTabKind.Images or WorkspaceTabKind.ServiceLog or WorkspaceTabKind.Components
                or WorkspaceTabKind.Tasks or WorkspaceTabKind.Protocols:
                break;
            case WorkspaceTabKind.Overview:
                BuildOverview(record);
                break;
            case WorkspaceTabKind.ReferenceModel:
                BuildReferenceModel(record);
                break;
            case WorkspaceTabKind.Qc:
                ShowQc(record);
                break;
            case WorkspaceTabKind.FloorMaps:
                ShowFloorMaps(record);
                break;
            default:
                BuildList(record, kind);
                break;
        }

        if (kind != WorkspaceTabKind.Units || record.Unit is not null) ClearUnitTiles();
        NotifyRowsShown();
        if (row is not null) SelectedRow = Rows.FirstOrDefault(x => x.Key == row);
        OpenPendingSheet(row);
    }

    private void SetList(string title, string summary, IReadOnlyList<WorkspaceColumn> columns, IEnumerable<WorkspaceRow> rows,
        Func<string, WorkspaceDetail?> detailFor, string emptyTitle, string emptyHint, string foot, WorkspaceAction? listAction = null)
    {
        ListAction = listAction;
        ListTitle = title;
        ListSummary = summary;
        var list = rows.ToList();
        columns = FitColumns(columns, list);
        Columns = columns;
        _detailFor = detailFor;
        Rows.ReplaceAll(list.Select(r => WithPendingSync(r with { Cells = r.Cells.Select((c, i) => c with { Width = columns[i + 1].Width }).ToList() })));
        var buttons = Rows.Count == 0 ? 0 : Rows.Max(r => r.RowActions.Count);
        var fitted = Rows.Count == 0 ? 0 : Rows.Max(r => Services.ListColumnFit.Buttons(r.RowActions.Select(a => a.Label)));
        _buttonsWidth = Math.Max(fitted, buttons switch { 0 => 0, 1 => RowActionColumnWidth, _ => RowActionsColumnWidth });
        FitRowActions();
        ListEmptyTitle = emptyTitle;
        ListEmptyHint = emptyHint;
        ListFoot = foot;
    }

    /// <summary>
    ///     A fixed column grows to its widest cell (a pill whole, a name up to ListTextColumnMaxWidth, then trimmed with its
    ///     tooltip) and its heading; it never shrinks below its design width.
    /// </summary>
    private static IReadOnlyList<WorkspaceColumn> FitColumns(IReadOnlyList<WorkspaceColumn> columns, IReadOnlyList<WorkspaceRow> rows)
    {
        var cap = Services.ListColumnFit.Number("ListTextColumnMaxWidth", 320);
        return columns.Select((column, i) =>
        {
            if (i == 0 || column.Width is not { } width) return column;
            var cells = rows.Where(r => r.IsRecord && r.Cells.Count >= i).Select(r => r.Cells[i - 1]).ToList();
            var pill = cells.Where(c => c.IsBadge).Select(c => Services.ListColumnFit.Badge(c.Text)).DefaultIfEmpty(0).Max();
            var text = Math.Min(cap, cells.Where(c => c.IsText).Select(c => Services.ListColumnFit.Text(c.Text)).DefaultIfEmpty(0).Max());
            var heading = Services.ListColumnFit.Text(column.Header, "FontSizeSmall");
            var fitted = Math.Max(width, Math.Max(pill, Math.Max(text, heading)));
            return fitted > width ? column with { Width = fitted } : column;
        }).ToList();
    }

    private void BuildList(WorkspaceRecordData r, WorkspaceTabKind kind)
    {
        var isUnit = r.Unit is not null;
        var scope = isUnit ? "unit" : "site";
        switch (kind)
        {
            case WorkspaceTabKind.Units:
                // The units under a heading per modality (as in the sidebar tree), each group sorted by next due; the
                // modality drop-down shows one group. The Floor Plan view shows the same units as room tiles, in room order.
                var unitGroups = r.Units.GroupBy(d => GroupOf(d.Unit), StringComparer.CurrentCultureIgnoreCase)
                    .OrderBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase).ToList();
                SetUnitModalityOptions(unitGroups.Select(g => g.Key).Prepend(AllModalities).ToList());
                var shownGroups = unitGroups.Where(g => UnitModalityFilter == AllModalities
                                                        || string.Equals(g.Key, UnitModalityFilter, StringComparison.CurrentCultureIgnoreCase)).ToList();
                var shownCount = shownGroups.Sum(g => g.Count());
                var order = IsUnitsFloorPlan ? "by room" : "sorted by next due";
                var unitSummary = shownCount == r.Units.Count
                    ? $"{r.Units.Count.Plural("unit")} · {unitGroups.Count.Plural("modality", "modalities")} · {order}"
                    : $"{shownCount} of {r.Units.Count.Plural("unit")} · {order}";
                // Each modality heading folds its units (item: the unit list folds); Collapse All / Expand All in the list header.
                var foldable = shownGroups.Count > 1;
                var anyFolded = foldable && shownGroups.Any(g => _foldedUnitGroups.Contains(g.Key));
                SetList("Units", unitSummary,
                    UnitColumns(),
                    shownGroups.SelectMany(g =>
                    {
                        var groupOpen = !foldable || !_foldedUnitGroups.Contains(g.Key);
                        var header = WorkspaceRow.GroupHeader(g.Key, g.Count().Plural("unit"), groupOpen, foldable ? () => ToggleUnitGroup(g.Key) : null);
                        if (!groupOpen) return new[] { header };
                        return g.OrderBy(d => d.NextDue ?? DateTime.MinValue).ThenBy(d => Units.MakeModelLabel(d.Unit), StringComparer.CurrentCultureIgnoreCase)
                            .Select(d => new WorkspaceRow(UnitKey(d.Unit), Units.MakeModelLabel(d.Unit), UnitSubtitle(d.Unit), new[]
                            {
                                new WorkspaceCell(d.Unit.Room ?? "—"),
                                WorkspaceCell.Badge(DueBadge(d).Kind, DueBadge(d).Text),
                                OpenCount(r, d.Unit) is > 0 and var n ? WorkspaceCell.Badge(StatusBadgeCell.Warning, n.ToString(CultureInfo.CurrentCulture)) : new WorkspaceCell("—")
                            }.Concat(UnitIdeaCells(r, d.Unit)).ToArray(), UnitRowActions(r, d.Unit))).Prepend(header);
                    }),
                    key => UnitDetail(r, key), "No units yet", "Add a unit to this site.",
                    $"Select {(IsUnitsFloorPlan ? "a room" : "a unit")} to see a summary. Open its record for the full history.",
                    foldable && !IsUnitsFloorPlan
                        ? WorkspaceAction.Of(anyFolded ? "Expand All" : "Collapse All", () => FoldAllUnitGroups(!anyFolded, shownGroups.Select(g => g.Key)))
                        : null);
                SetUnitTiles(r, shownGroups);
                break;

            case WorkspaceTabKind.Tests:
                var testColumns = isUnit
                    ? new[] { new WorkspaceColumn("Test"), new WorkspaceColumn("Result", 150), new WorkspaceColumn("Physicist", 180) }
                    : new[] { new WorkspaceColumn("Unit"), new WorkspaceColumn("Date", 136), new WorkspaceColumn("Result", 150) };
                SetList(isUnit ? "Test history" : "Tests",
                    DraftsPrefix(r) + (isUnit ? TestCountText(r) : $"{TestCountText(r)} in the last {SiteWorkspaceData.SiteTestYears} years"),
                    testColumns,
                    DraftRows(r, isUnit).Concat(TestRows(r, isUnit)),
                    key => DraftDetail(r, key) ?? ImportedDetail(r, key) ?? SessionDetail(r, key), "No completed tests", "Start a test to see it here.",
                    isUnit ? "Each completed test of this unit." : "Older tests are in each unit's record.",
                    r.Unit is { IsRetired: false } && CanStartTest ? WorkspaceAction.Of("Start Test", StartTest) : null);
                break;

            case WorkspaceTabKind.FollowUps:
                var open = r.OpenFollowUps.OrderBy(i => i.OpenedDate).ToList();
                SetList("Follow-ups",
                    $"{open.Count} open · {open.Count(i => i.Severity != TestIssues.Minor)} major or critical" +
                    (open.Any(i => i.NotifiedDate is null) ? $" · {open.Count(i => i.NotifiedDate is null)} not told to the site" : ""),
                    new[] { new WorkspaceColumn("Failed test"), new WorkspaceColumn("Severity", 90), new WorkspaceColumn("Age", 100), new WorkspaceColumn("Site told", 120) },
                    open.Select(i => new WorkspaceRow(IssueKey(i), i.TestName,
                        isUnit ? $"Opened {i.OpenedDate.ToIsoDay()}" : UnitTitle(r, i.UnitId), new[]
                        {
                            WorkspaceCell.Badge(SeverityKind(i.Severity), i.Severity),
                            new WorkspaceCell(AgeDays(r, i.OpenedDate).Plural("day")),
                            i.NotifiedDate is { } told ? new WorkspaceCell(told.ToIsoDay()) : WorkspaceCell.Badge(StatusBadgeCell.Fail, "Not told")
                        })),
                    key => IssueDetail(r, key), "No open follow-ups",
                    "Failed results from completed tests appear here. Resolved follow-ups stay on the Follow-ups page.",
                    $"The Follow-ups page lists every site. This tab shows this {scope} only.");
                break;

            case WorkspaceTabKind.DoseReports:
                SetList("Dose reports", r.DoseReports.Count.Plural("dose report"),
                    new[] { new WorkspaceColumn("Result"), new WorkspaceColumn("Exam type", 150), new WorkspaceColumn("Exam date", 120) },
                    r.DoseReports.Select(d => new WorkspaceRow(DoseKey(d), DoseResult(d), $"{d.PatientName ?? "Patient"} · {d.PatientMrn}",
                        new[] { new WorkspaceCell(d.ExamType), new WorkspaceCell(d.ExamDate.ToIsoDay()) })),
                    key => DoseDetail(r, key), "No dose reports for this site", "Add one with New Dose Report, here or on the Dosimetry page.",
                    "Dose reports are filed by site. The Dosimetry page lists every site.",
                    CanEditDose ? WorkspaceAction.Of("New Dose Report…", () => OpenDoseEditor(null), primary: true) : null);
                break;

            case WorkspaceTabKind.Shielding:
                SetList("Shielding", $"{r.Shielding.Count.Plural("shielding design")} · {r.Shielding.Count(d => d.LatestSigned is not null)} verified",
                    new[] { new WorkspaceColumn("Shielding design"), new WorkspaceColumn("Status", 100), new WorkspaceColumn("Verification", 240) },
                    r.Shielding.Select(d => new WorkspaceRow(DesignKey(d), d.Design.Name ?? "Shielding design", $"{Units.MakeModelLabel(d.Unit)} · {d.Unit.Room ?? "no room"}", new[]
                    {
                        new WorkspaceCell(d.Design.Status ?? "—"),
                        VerificationCell(d)
                    })),
                    key => DesignDetail(r, key), "No shielding designs", "Shielding designs for this site's units appear here.",
                    "MRI and ultrasound units have no shielding design.");
                break;

            case WorkspaceTabKind.Reports:
                SetList("Attached reports", r.Reports.Count.Plural("attached report"),
                    new[] { new WorkspaceColumn("Report"), new WorkspaceColumn("Type", 150), new WorkspaceColumn("Date", 136) },
                    r.Reports.Select(x => new WorkspaceRow(ReportKey(x), x.Report.Title ?? "Report",
                        isUnit ? x.Report.FileType : $"{Units.MakeModelLabel(x.Unit)} · {x.Report.FileType}", new[]
                        {
                            new WorkspaceCell(x.Report.ReportType),
                            new WorkspaceCell((x.Report.ReportDate ?? x.Report.AddedDate)?.ToIsoDay() ?? "—")
                        })),
                    key => ReportDetail(r, key), "No attached reports",
                    isUnit ? "Attach survey, acceptance and service reports with Add Report." : "Reports attached to this site's units appear here.",
                    isUnit ? "The unit's attached reports." : "These are the units' attached reports. Documents of the whole site are on Documents.",
                    isUnit && r.Unit is { } reportUnit && ClientAccess.CanEdit(GlobalConfig.currentUser)
                        ? WorkspaceAction.Of("Add Report…", () => AddUnitReport(reportUnit), primary: true) : null);
                break;

            case WorkspaceTabKind.Documents:
                // One list of the site's files (SWS-06): its own documents, then its units' attached reports with their unit.
                SetList("Documents", $"{r.Documents.Count.Plural("site document")} · {r.Reports.Count.Plural("unit report")}",
                    new[]
                    {
                        new WorkspaceColumn("Document"), new WorkspaceColumn("Unit", 170), new WorkspaceColumn("Type", 150),
                        new WorkspaceColumn("Date", 120), new WorkspaceColumn("Expires", 150)
                    },
                    r.Documents.Select(d => new WorkspaceRow(DocumentKey(d), d.Title ?? "Document", $"{d.FileType}{(string.IsNullOrWhiteSpace(d.AddedBy) ? "" : " · added by " + d.AddedBy)}", new[]
                    {
                        new WorkspaceCell("Site"),
                        new WorkspaceCell(d.DocumentType),
                        new WorkspaceCell((d.DocumentDate ?? d.AddedDate)?.ToIsoDay() ?? "—"),
                        ExpiryCell(d, DateTime.Today)
                    })).Concat(r.Reports.Select(x => new WorkspaceRow(ReportKey(x), x.Report.Title ?? "Report", x.Report.FileType ?? string.Empty, new[]
                    {
                        new WorkspaceCell(Units.MakeModelLabel(x.Unit)),
                        new WorkspaceCell(x.Report.ReportType),
                        new WorkspaceCell((x.Report.ReportDate ?? x.Report.AddedDate)?.ToIsoDay() ?? "—"),
                        new WorkspaceCell("—")
                    }))),
                    key => DocumentDetail(r, key) ?? ReportDetail(r, key), "No documents",
                    "Add the site's certificates, summaries and letters. Reports attached to a unit appear here too.",
                    "The site's documents, then the reports attached to its units (attach those with Add Report on the unit's Documents tab).",
                    WorkspaceAction.Of("Add Document…", () => OpenDocumentEditor(r.Site, null), primary: true));
                break;

            case WorkspaceTabKind.Visits:
                BuildVisitsList(r);
                break;

            case WorkspaceTabKind.Contacts:
                SetList("Contacts", r.Contacts.Count.Plural("contact"),
                    new[] { new WorkspaceColumn("Name"), new WorkspaceColumn("Phone", 150), new WorkspaceColumn("Email", 300) },
                    r.Contacts.Select(c => new WorkspaceRow("c" + c.Id, c.Name, (c.Role ?? "") + (c.IsPrimary ? " · primary contact" : ""),
                        new[] { new WorkspaceCell(c.Phone ?? "—"), new WorkspaceCell(c.Email ?? "—") })),
                    key => ContactDetail(r, key), "No contacts", "Add the people to call about this site.",
                    "The primary contact is the one shown first.",
                    WorkspaceAction.Of("Add Contact…", () => OpenContact(r.Site, null), primary: true));
                break;
        }
    }

    // ------------------------------------------------------------------ row helpers

    // The row keys come from the hand-off request (Services/SiteWorkspaceNavigator.cs), so a hand-off always finds its row.
    internal static string SessionKey(WorkspaceSession s) => Services.SiteWorkspaceRequest.SessionKey(s.Session.Id);
    internal static string IssueKey(TestIssue i) => Services.SiteWorkspaceRequest.IssueKey(i.Id);
    internal static string DoseKey(DoseReport d) => Services.SiteWorkspaceRequest.DoseKey(d.Id);
    internal static string DesignKey(WorkspaceDesign d) => Services.SiteWorkspaceRequest.DesignKey(d.Design.DesignID);
    internal static string ReportKey(WorkspaceReport r) => Services.SiteWorkspaceRequest.ReportKey(r.Report.Id);
    internal static string DocumentKey(SiteDocument d) => Services.SiteWorkspaceRequest.DocumentKey(d.Id);

    /// <summary>
    /// A document's Expires cell: a Fail chip "Expired", a Warning chip "Expires in n days" within
    /// <see cref="SiteDocumentExpiry.ExpiresSoonDays"/> days, else the date as text ("—" for none).
    /// </summary>
    internal static WorkspaceCell ExpiryCell(SiteDocument d, DateTime today)
    {
        var text = SiteDocumentExpiry.Text(d.ExpiryDate, today);
        return d.ExpiryStateOn(today) switch
        {
            DocumentExpiryState.Expired => WorkspaceCell.Badge(StatusBadgeCell.Fail, text),
            DocumentExpiryState.ExpiresSoon => WorkspaceCell.Badge(StatusBadgeCell.Warning, text),
            _ => new WorkspaceCell(text)
        };
    }

    /// <summary>A unit row's second line: its serial number (the modality is the group heading above it).</summary>
    private static string UnitSubtitle(Units unit) =>
        string.IsNullOrWhiteSpace(unit.SerialNumber) ? string.Empty : $"S/N {unit.SerialNumber}";

    private static string SessionLine(WorkspaceSession s) =>
        string.Join(" · ", new[] { s.Session.ProtocolName, s.Session.TestType }.Where(x => !string.IsNullOrWhiteSpace(x)));

    private static WorkspaceCell ResultCell(WorkspaceSession s) => s.Count is not { } c
        ? new WorkspaceCell("No pass/fail results")
        : WorkspaceCell.Badge(c.Failed > 0 ? StatusBadgeCell.Fail : StatusBadgeCell.Pass, c.Text);

    private static WorkspaceCell VerificationCell(WorkspaceDesign d) => d.LatestSigned is { } v
        ? WorkspaceCell.Badge(StatusBadgeCell.Pass, "Verified " + v.Date.ToIsoDay())
        : WorkspaceCell.Badge(StatusBadgeCell.Warning, "No signed verification");

    internal static string SeverityKind(string severity) => severity switch
    {
        TestIssues.Critical => StatusBadgeCell.Fail,
        TestIssues.Major => StatusBadgeCell.Warning,
        _ => StatusBadgeCell.Neutral
    };

    private static int AgeDays(WorkspaceRecordData r, DateTime opened) => Math.Max(0, (int)(r.Today - opened.Date).TotalDays);

    private static int OpenCount(WorkspaceRecordData r, Units unit) => r.OpenFollowUps.Count(i => i.UnitId == unit.id);

    private static string UnitTitle(WorkspaceRecordData r, int unitId) =>
        r.UnitById(unitId) is { } u ? $"{Units.MakeModelLabel(u)}{(string.IsNullOrWhiteSpace(u.Room) ? "" : " · " + u.Room)}" : "Unit";

    /// <summary>A dose report's first result, e.g. "Entrance surface dose (mGy) 2.1".</summary>
    internal static string DoseResult(DoseReport d) =>
        d.Results.FirstOrDefault(x => x.Value is not null) is { Key: { } name, Value: { } value }
            ? $"{name} {DoseWorksheet.F(value)}"
            : $"{d.ExamType} dose report";
}
