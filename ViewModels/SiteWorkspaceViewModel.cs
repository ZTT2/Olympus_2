using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// The Site Workspace page (the Site Workspace decision): everything Olympus already stores about one site, or one unit of it, in one place. The
/// "Sites and units" tree picks the record; the record header shows its state and actions; tabs show its parts, each list
/// with a pushed details pane (the detail-pane rule). Read-mostly: every action opens an existing dialog (Add Unit, Edit Unit, Edit Site,
/// contacts, the document viewer) or another page (<see cref="OpenElsewhere"/>), so access checks and audit stay there.
/// </summary>
public sealed partial class SiteWorkspaceViewModel : PageViewModel
{
    /// <summary>The record the sidebar opens on: the last one this sign-in looked at (kept with the User object, CODEBASE §14.3).</summary>
    private static readonly ConditionalWeakTable<User, StrongBox<(int Site, int? Unit)>> LastRecords = new();

    private WorkspaceTreeData? _tree;
    private WorkspaceRecordData? _record;
    private readonly HashSet<int> _expanded = new();
    private bool _rebuildingTree;

    /// <summary>A tab and row to show once the record they belong to has loaded (a header chip, an Overview item, a link).</summary>
    private ((int Site, int? Unit) Key, WorkspaceTabKind Tab, string? Row)? _pending;

    public SiteWorkspaceViewModel()
    {
        PageName = ApplicationPageNames.SiteWorkspace;
        Dialog = new DialogManager();
        Dialog.Register<SiteEditorView, SiteEditorViewModel>();
        Dialog.Register<UnitEditorView, UnitEditorViewModel>();
        Dialog.Register<RetireUnitView, RetireUnitViewModel>();
        Dialog.Register<SiteContactsView, SiteContactsViewModel>();
        Dialog.Register<DocumentViewerView, DocumentViewerViewModel>();
        Dialog.Register<InteractiveReportView, InteractiveReportViewModel>();
        Dialog.Register<SiteDocumentEditorView, SiteDocumentEditorViewModel>();
        Dialog.Register<SpecSheetView, SpecSheetViewModel>();
        Dialog.Register<SiteAnnualExportView, SiteAnnualExportViewModel>();
        Dialog.Register<SiteSummaryView, SiteSummaryViewModel>();
        Dialog.Register<UnitTimelineView, UnitTimelineViewModel>();
        Dialog.Register<TimeMachineView, TimeMachineViewModel>();
        Toast = new ToastManager();
        _pendingSync = new PendingSyncWatcher(ShowPendingSync, PendingTables);
        Sheet.PropertyChanged += OnSheetChanged;
        UnitTabs = new SiteWorkspaceUnitTabs(Dialog, (title, message, success) => NotifyUser(title, message, success));
        UnitTabs.ServiceLog.EditorHost = HostServiceCall;
        UnitTabs.ServiceLog.Changed += ReloadRecord;   // an open service call changes the unit's work state
        UnitTabs.Tasks.Changed += ReloadRecord;
        UnitTabs.Testing.EditorHost = HostTestEditor;   // tests run in the record area (SWS-03)
        UnitTabs.Testing.Changed += ReloadRecord;
        Reload();
    }

    public DialogManager Dialog { get; }
    public ToastManager Toast { get; }

    /// <summary>A unit's Equipment Manager tabs, hosted (SWS-02), and the testing screen's view model (SWS-03).</summary>
    public SiteWorkspaceUnitTabs UnitTabs { get; }
    protected override ToastManager? Toasts => Toast;

    /// <summary>The selected record's reads (the tree's are <see cref="ViewModelBase.Loading"/>).</summary>
    public LoadState RecordLoading { get; } = new();

    /// <summary>
    /// Asks the shell to open another page at a site or unit (Equipment Manager on a unit tab, Follow-ups, Dosimetry, Shielding,
    /// Resources). Set by <c>HomeViewModel</c>; the page holds no reference to the shell (D52).
    /// </summary>
    public Action<DashboardDestination>? OpenElsewhere { get; set; }

    // ------------------------------------------------------------------ tree

    public BulkObservableCollection<WorkspaceNode> Nodes { get; } = new();

    [ObservableProperty] private WorkspaceNode? _selectedNode;
    [ObservableProperty] private string _filterText = string.Empty;
    [ObservableProperty] private string _treeSummary = string.Empty;

    /// <summary>The tree's modality drop-down: every modality, or one (the unit-type groups show only that one).</summary>
    [ObservableProperty] private string _modalityFilter = AllModalities;

    /// <summary>The tree's status drop-down (<see cref="StatusOptions"/>).</summary>
    [ObservableProperty] private string _statusFilter = AllStatuses;

    /// <summary>Retired units are left out of the tree unless this is ticked (out-of-service units always show, with a chip).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSecondaryFilters), nameof(ShowTreeFiltersPanel))]
    private bool _showRetired;

    /// <summary>Whether the secondary tree filter row (modality, status, tags, retired) is expanded.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowTreeFiltersPanel))]
    private bool _showTreeFilters;

    public bool HasSecondaryFilters => ModalityFilter != AllModalities || StatusFilter != AllStatuses || ShowRetired || IsTagFiltered || GroupChoice.IsActive;
    public bool ShowTreeFiltersPanel => ShowTreeFilters || HasSecondaryFilters;

    public const string AllModalities = "All modalities";
    public const string AllStatuses = "All units";
    public const string StatusNeedsAttention = "Needs attention";
    public const string StatusOverdue = "Overdue";
    public const string StatusNeverTested = "Never tested";
    public const string StatusDueSoon = "Due within 30 days";
    public const string StatusOpenFollowUps = "Open follow-ups";
    public const string StatusOutOfService = "Out of service";

    public static IReadOnlyList<string> StatusOptions { get; } = new[]
    {
        AllStatuses, StatusNeedsAttention, StatusOverdue, StatusNeverTested, StatusDueSoon, StatusOpenFollowUps, StatusOutOfService, StatusArchived
    };

    /// <summary>"All modalities" and the modalities the sites' units have.</summary>
    [ObservableProperty] private IReadOnlyList<string> _modalityOptions = new[] { AllModalities };

    public bool IsFiltering => !string.IsNullOrWhiteSpace(FilterText) || ModalityFilter != AllModalities || StatusFilter != AllStatuses || IsTagFiltered || GroupChoice.IsActive;

    /// <summary>No site at all yet (not the same as a filter hiding them).</summary>
    public bool HasNoSites => _tree is { Sites.Count: 0 };

    /// <summary>The filter hides every site and unit.</summary>
    public bool NoNodesMatch => _tree is { Sites.Count: > 0 } && Nodes.Count == 0;

    partial void OnFilterTextChanged(string value) => FilterLater();

    partial void OnModalityFilterChanged(string value)
    {
        // The drop-down clears its selection while its list is replaced: that is "every modality", not a filter.
        if (string.IsNullOrEmpty(value)) { ModalityFilter = AllModalities; return; }
        OnPropertyChanged(nameof(HasSecondaryFilters));
        OnPropertyChanged(nameof(ShowTreeFiltersPanel));
        RebuildTree();
    }

    partial void OnStatusFilterChanged(string value)
    {
        if (string.IsNullOrEmpty(value)) { StatusFilter = AllStatuses; return; }
        OnPropertyChanged(nameof(HasSecondaryFilters));
        OnPropertyChanged(nameof(ShowTreeFiltersPanel));
        if (ShowsArchived != _treeIsArchived) Reload();   // the archived sites are read in place of those in use
        else RebuildTree();
    }

    partial void OnShowRetiredChanged(bool value) => RebuildTree();

    [RelayCommand]
    private void ClearFilter()
    {
        FilterText = string.Empty;
        ModalityFilter = AllModalities;
        StatusFilter = AllStatuses;
        TagChoice = AllTags;
        GroupChoice.Clear();
        OnPropertyChanged(nameof(HasSecondaryFilters));
        OnPropertyChanged(nameof(ShowTreeFiltersPanel));
    }

    /// <summary>Reload (F5): the tree and the record on screen are read again.</summary>
    [RelayCommand]
    private void ReloadAll() => ReloadRecord();

    /// <summary>Reads the tree again (the record on screen stays; <see cref="ReloadRecord"/> reads both).</summary>
    public void Reload()
    {
        var archived = ShowsArchived;
        _ = Loading.Run("the sites and units", () => (Tree: SiteWorkspaceData.ReadTree(DateTime.Today, archived), Archived: archived), read =>
        {
            var tree = read.Tree;
            _tree = tree;
            _treeIsArchived = read.Archived;
            UseTags(tree.Tags);
            GroupChoice.Use(tree.Groups);
            var modalities = tree.Due.Select(d => GroupOf(d.Unit)).Distinct(StringComparer.CurrentCultureIgnoreCase)
                .OrderBy(m => m, StringComparer.CurrentCultureIgnoreCase).Prepend(AllModalities).ToList();
            if (!modalities.SequenceEqual(ModalityOptions))
            {
                var chosen = ModalityFilter;
                ModalityOptions = modalities;
                ModalityFilter = modalities.Contains(chosen) ? chosen : AllModalities;
            }

            OnPropertyChanged(nameof(HasSiteGroups));
            UseWantedGroup();
            RebuildSitePicker();
            var keep = SelectedRecordKey ?? RecordKey ?? LastRecord;
            if (keep is { } k)
            {
                _expanded.Add(k.Site);
                if (k.Unit is { } unitId && tree.Due.FirstOrDefault(d => d.Unit.id == unitId) is { } keptDue)
                    _openGroups.Add(GroupKey(k.Site, GroupOf(keptDue.Unit)));   // the unit on screen stays in view
            }
            else if (!archived && !GroupsFirst && tree.Sites.FirstOrDefault()?.SiteID is { } first) { keep = (first, null); _expanded.Add(first); }
            RebuildTree(keep);
            // The last record shows also while the list stands on another group's level.
            if (GroupsFirst && _record is null && SelectedNode is null && keep is { } last && tree.Sites.Any(s => s.SiteID == last.Site)) LoadRecord(last, reuseTree: true);
            OnPropertyChanged(nameof(HasNoSites));
        });
    }

    /// <summary>Opens a site, or a unit of it (the navigator, search, the Equipment Manager's link).</summary>
    public void Show(int siteId, int? unitId = null)
    {
        _expanded.Add(siteId);
        GoToGroupOf(siteId);
        IsSitePickerOpen = false;
        // The unit's group opens, and a retired unit brings the retired units back into the tree, so it can be selected.
        if (unitId is { } u && _tree?.Due.FirstOrDefault(d => d.Unit.id == u) is { } shownDue)
        {
            _openGroups.Add(GroupKey(siteId, GroupOf(shownDue.Unit)));
            if (UnitServiceStatus.IsRetired(shownDue.Unit.ServiceStatus)) ShowRetired = true;
        }

        if (GroupsFirst) RebuildTree();   // the lines of the site's level, before asking whether a filter hides it
        if (Nodes.All(n => !n.IsRecord || n.Key != (siteId, unitId)) && IsFiltering) ClearFilter();

        RebuildTree((siteId, unitId));
        if (SelectedNode?.Key == (siteId, unitId)) return;
        // Before the tree has loaded, or for a site or unit added since it was read: remember it and read the tree, which
        // selects it when it arrives.
        Remember((siteId, unitId));
        if (_tree is not null) Reload();
    }

    /// <summary>Opens a site or unit on one of its tabs, with a row selected (a Dashboard row's Open: a site document).</summary>
    public void Show(int siteId, int? unitId, WorkspaceTabKind tab, string? row = null)
    {
        _pending = ((siteId, unitId), tab, row);
        if (RecordKey == (siteId, unitId) && SelectedNode?.Key == (siteId, unitId))
        {
            // Already on screen: switch the tab in place.
            _pending = null;
            GoTo(tab, row);
            return;
        }
        Show(siteId, unitId);
    }

    private static (int Site, int? Unit)? LastRecord =>
        GlobalConfig.currentUser is { } user && LastRecords.TryGetValue(user, out var box) ? box.Value : null;

    private static void Remember((int Site, int? Unit) key)
    {
        if (GlobalConfig.currentUser is { } user) LastRecords.AddOrUpdate(user, new StrongBox<(int, int?)>(key));
    }

    /// <summary>Builds the tree lines from the loaded data, the filter and the expanded sites, and selects <paramref name="keep"/>.</summary>
    private void RebuildTree((int Site, int? Unit)? keep = null)
    {
        if (_tree is not { } tree) return;
        keep ??= SelectedRecordKey ?? RecordKey;
        var words = FilterText.Trim();
        bool Match(string? text) => words.Length == 0 || text.ContainsText(words);
        var hasUnitFilter = ModalityFilter != AllModalities || (StatusFilter != AllStatuses && !ShowsArchived);
        var expandAll = words.Length > 0 || hasUnitFilter || IsTagFiltered;
        var passing = new Dictionary<int, List<DueItem>>();   // each site that the filters other than the text keep, with its units
        var kept = new List<(Sites Site, List<DueItem> All, List<DueItem> Shown)>();
        foreach (var site in tree.Sites)
        {
            var siteId = site.SiteID!.Value;
            if (!GroupChoice.Keep(siteId)) continue;
            var all = tree.UnitsOf(siteId).Where(d => ShowRetired || !UnitServiceStatus.IsRetired(d.Unit.ServiceStatus)).ToList();
            var passed = all.Where(d => PassesUnitFilters(d) && PassesTag(siteId, d.Unit.id)).ToList();
            var siteItself = !hasUnitFilter && PassesTag(siteId, null);
            if (passed.Count == 0 && !siteItself) continue;
            passing[siteId] = all;
            var shown = passed.Where(d => Match(site.Name) || Match(Units.MakeModelLabel(d.Unit)) || Match(d.Unit.Room) || Match(d.Unit.SerialNumber)
                                          || Match(d.Unit.LocalID) || Match(d.Unit.Location) || Match(GroupOf(d.Unit))).ToList();
            if (shown.Count > 0 || (siteItself && Match(site.Name))) kept.Add((site, all, shown));
        }

        var (shownSites, shownUnits) = (kept.Count, kept.Sum(k => k.Shown.Count));
        var nodes = new List<WorkspaceNode>();
        var listed = AddSiteGroupLines(nodes, words, passing.Keys, kept.Select(k => k.Site.SiteID!.Value).ToList(), id => passing[id]);
        foreach (var (site, all, shown) in kept)
        {
            var siteId = site.SiteID!.Value;
            if (listed?.Contains(siteId) == false) continue;
            var expanded = expandAll || _expanded.Contains(siteId);
            var badges = AttentionBadges(all, includeDueSoon: false);
            nodes.Add(new WorkspaceNode(siteId, null, site.Name ?? "Site", SiteLine(siteId, all.Count, words.Length > 0), badges, expanded,
                expandAll ? null : () => ToggleSite(siteId))
            {
                SubtitleWrapping = GroupsFirst && words.Length > 0 ? Avalonia.Media.TextWrapping.Wrap : Avalonia.Media.TextWrapping.NoWrap
            });
            if (!expanded) continue;

            // The units under their unit type (modality), each group with its own expander and count.
            foreach (var group in shown.GroupBy(d => GroupOf(d.Unit), StringComparer.CurrentCultureIgnoreCase)
                         .OrderBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase))
            {
                var groupKey = GroupKey(siteId, group.Key);
                var groupOpen = expandAll || _openGroups.Contains(groupKey);
                var groupAll = all.Where(d => string.Equals(GroupOf(d.Unit), group.Key, StringComparison.CurrentCultureIgnoreCase)).ToList();
                nodes.Add(new WorkspaceNode(siteId, null, group.Key, groupAll.Count.Plural("unit"), AttentionBadges(groupAll, includeDueSoon: false),
                    groupOpen, expandAll ? null : () => ToggleGroup(groupKey), group: group.Key, count: groupAll.Count));
                if (!groupOpen) continue;
                foreach (var due in group.OrderBy(d => Units.MakeModelLabel(d.Unit), StringComparer.CurrentCultureIgnoreCase)
                             .ThenBy(d => d.Unit.Room, StringComparer.CurrentCultureIgnoreCase))
                    nodes.Add(new WorkspaceNode(siteId, due.Unit.id, Units.MakeModelLabel(due.Unit), TreeUnitLine(due.Unit), UnitBadges(due)));
            }
        }

        TreeSummary = expandAll || GroupChoice.IsActive ? $"{shownSites} of {tree.Sites.Count.Plural("site")} · {shownUnits} of {tree.Due.Count.Plural("unit")}"
            : $"{tree.Sites.Count.Plural("site")} · {tree.Due.Count.Plural("unit")}";
        _rebuildingTree = true;
        try
        {
            Nodes.ReplaceAll(nodes);
            // A record hidden by the filter or a collapsed site keeps no tree selection, but its record stays on screen.
            SelectedNode = _leftGroup is { } left && nodes.FirstOrDefault(n => n.SiteGroupKey == left) is { } cameFrom ? cameFrom
                : keep is { } k ? nodes.FirstOrDefault(n => n.IsRecord && n.Key == k) : null;
        }
        finally
        {
            _rebuildingTree = false;
        }

        OnPropertyChanged(nameof(NoNodesMatch));
        OnPropertyChanged(nameof(IsFiltering));
        RebuildRail();
        if (SelectedNode is { IsRecord: true } selected && (_record is null || (_record.Site.SiteID, _record.Unit?.id) != selected.Key)) LoadRecord(selected.Key, reuseTree: true);
    }

    private int OpenFollowUps(DueItem due) =>
        due.Unit.id is { } id && _tree is { } t && t.OpenFollowUpsByUnit.TryGetValue(id, out var n) ? n : 0;

    /// <summary>An in-service unit that is overdue, never tested or due soon, or any unit with an open follow-up.</summary>
    private bool NeedsAttention(DueItem due) => (due.NeedsAttention && due.Unit.IsInService) || OpenFollowUps(due) > 0;

    /// <summary>Whether a unit passes the modality and status drop-downs (the filter text is matched separately).</summary>
    private bool PassesUnitFilters(DueItem due)
    {
        if (ModalityFilter != AllModalities && !string.Equals(GroupOf(due.Unit), ModalityFilter, StringComparison.CurrentCultureIgnoreCase))
            return false;
        var inService = due.Unit.IsInService;
        return StatusFilter switch
        {
            StatusNeedsAttention => NeedsAttention(due),
            StatusOverdue => inService && due.State == DueState.Overdue,
            StatusNeverTested => inService && due.State == DueState.NeverTested,
            StatusDueSoon => inService && due.IsDueSoon,
            StatusOpenFollowUps => OpenFollowUps(due) > 0,
            StatusOutOfService => !inService,
            _ => true
        };
    }

    /// <summary>The unit-type group a unit is listed under in the tree: its modality ("Other" when it has none).</summary>
    internal static string GroupOf(Units unit) =>
        Modalities.Normalize(unit.Modality) ?? (string.IsNullOrWhiteSpace(unit.Modality) ? "Other" : unit.Modality.Trim());

    /// <summary>
    /// A unit's second line in the tree: where it is and what tells it apart from a unit of the same make and model
    /// (room, local ID, else serial number). The modality is the group above it.
    /// </summary>
    internal static string TreeUnitLine(Units unit)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(unit.Room)) parts.Add(unit.Room.Trim());
        if (!string.IsNullOrWhiteSpace(unit.LocalID)) parts.Add("ID " + unit.LocalID.Trim());
        if (parts.Count < 2 && !string.IsNullOrWhiteSpace(unit.SerialNumber)) parts.Add("SN " + unit.SerialNumber.Trim());
        if (parts.Count == 0 && !string.IsNullOrWhiteSpace(unit.Location)) parts.Add(unit.Location.Trim());
        return parts.Count > 0 ? string.Join(" · ", parts) : "No room or serial number";
    }

    /// <summary>A unit's chips: out of service or retired, else its due state; then its open follow-ups.</summary>
    private List<WorkspaceBadge> UnitBadges(DueItem due)
    {
        var badges = new List<WorkspaceBadge>();
        if (!due.Unit.IsInService) badges.Add(WorkspaceBadge.Of(StatusBadgeCell.Neutral, UnitServiceStatus.Normalize(due.Unit.ServiceStatus)));
        else if (due.IsOverdue) badges.Add(WorkspaceBadge.Of(StatusBadgeCell.Fail, due.State == DueState.NeverTested ? "Never tested" : "Overdue"));
        else if (due.IsDueSoon) badges.Add(WorkspaceBadge.Of(StatusBadgeCell.Warning, "Due soon"));
        if (OpenFollowUps(due) is > 0 and var n) badges.Add(WorkspaceBadge.Of(StatusBadgeCell.Warning, n.Plural("open follow-up")));
        return badges;
    }

    /// <summary>A site's or group's chips: how many in-service units are overdue (or never tested) and how many follow-ups are open.</summary>
    private List<WorkspaceBadge> AttentionBadges(IReadOnlyCollection<DueItem> units, bool includeDueSoon)
    {
        var overdue = units.Count(d => d.Unit.IsInService && d.IsOverdue);
        var soon = includeDueSoon ? units.Count(d => d.Unit.IsInService && d.IsDueSoon) : 0;
        var open = units.Sum(OpenFollowUps);
        var badges = new List<WorkspaceBadge>();
        if (overdue > 0) badges.Add(WorkspaceBadge.Of(StatusBadgeCell.Fail, $"{overdue.ToString(System.Globalization.CultureInfo.CurrentCulture)} overdue"));
        if (soon > 0) badges.Add(WorkspaceBadge.Of(StatusBadgeCell.Warning, $"{soon.ToString(System.Globalization.CultureInfo.CurrentCulture)} due soon"));
        if (open > 0) badges.Add(WorkspaceBadge.Of(StatusBadgeCell.Warning, $"{open.ToString(System.Globalization.CultureInfo.CurrentCulture)} open"));
        return badges;
    }

    /// <summary>
    /// The unit-type groups that are open, by site and modality. The tree starts folded (only the open record's site, and the
    /// group of the unit on screen): the user drills down instead of scrolling past every unit.
    /// </summary>
    private readonly HashSet<string> _openGroups = new(StringComparer.CurrentCultureIgnoreCase);

    private static string GroupKey(int siteId, string group) => $"{siteId.ToString(System.Globalization.CultureInfo.InvariantCulture)}|{group}";

    private void ToggleSite(int siteId)
    {
        if (!_expanded.Remove(siteId)) _expanded.Add(siteId);
        RebuildTree();
    }

    private void ToggleGroup(string key)
    {
        if (!_openGroups.Remove(key)) _openGroups.Add(key);
        RebuildTree();
    }

    partial void OnSelectedNodeChanged(WorkspaceNode? value)
    {
        // A group line is not a record: choosing it with the keyboard leaves the record on screen as it is.
        if (_rebuildingTree || value is not { IsRecord: true }) return;
        LoadRecordLater(value.Key);
    }

    /// <summary>The selected tree line's record key; null for none or for a modality group line (which shares its site's key).</summary>
    private (int Site, int? Unit)? SelectedRecordKey => SelectedNode is { IsRecord: true } n ? n.Key : null;

    /// <summary>The key of the record on screen, or null.</summary>
    private (int Site, int? Unit)? RecordKey => _record is { } r ? (r.Site.SiteID!.Value, r.Unit?.id) : null;

    internal static string UnitLine(Units unit) => string.Join(" · ", new[]
    {
        Modalities.Normalize(unit.Modality) ?? unit.Modality,
        string.IsNullOrWhiteSpace(unit.Room) ? null : unit.Room
    }.Where(s => !string.IsNullOrWhiteSpace(s)));

    // ------------------------------------------------------------------ record

    [ObservableProperty] private bool _hasRecord;
    [ObservableProperty] private bool _isUnitRecord;
    [ObservableProperty] private string _recordKind = string.Empty;
    [ObservableProperty] private string _recordTitle = string.Empty;
    [ObservableProperty] private string _recordHint = string.Empty;
    [ObservableProperty] private string _crumbSiteName = string.Empty;
    [ObservableProperty] private IReadOnlyList<WorkspaceBadge> _headerBadges = Array.Empty<WorkspaceBadge>();
    [ObservableProperty] private WorkspaceAction? _primaryAction;

    /// <summary>The Outline button beside the primary one: Start Survey on a site's record (the survey of its visit); null on a unit's.</summary>
    [ObservableProperty] private WorkspaceAction? _secondaryAction;
    [ObservableProperty] private IReadOnlyList<WorkspaceAction> _moreActions = Array.Empty<WorkspaceAction>();

    /// <summary>Actions shown as buttons of their own before the secondary (Edit Site… / Edit Unit…), not in the ⋯ menu.</summary>
    [ObservableProperty] private IReadOnlyList<WorkspaceAction> _headerActions = Array.Empty<WorkspaceAction>();

    /// <summary>
    /// Reads a record. <paramref name="reuseTree"/>: the tree's read of the sites and units serves it too (moving through the
    /// tree, P4); a reload after a save reads them again.
    /// </summary>
    private void LoadRecord((int Site, int? Unit) key, bool reuseTree = false)
    {
        Remember(key);
        var shared = reuseTree ? _tree?.Data : null;
        _ = RecordLoading.Run("the site's records", () => (Record: SiteWorkspaceData.ReadRecord(key.Site, key.Unit, DateTime.Today, shared), Pending: _pendingSync.Load()), read =>
        {
            var record = read.Record;
            // A newer selection wins over a slow read.
            if (SelectedNode is { IsSiteGroup: false } now && now.Key != key) return;
            // A tab and row asked for another record (one that was replaced by a newer choice) are dropped.
            if (_pending is { } p && p.Key != key) _pending = null;
            _pendingSync.Use(read.Pending);
            ShowRecord(record);
        });
    }

    /// <summary>Reads the selected record again (after a dialog saved something).</summary>
    private void ReloadRecord()
    {
        if (_record is { } r) LoadRecord((r.Site.SiteID!.Value, r.Unit?.id));
        Reload();
    }

    private void ShowRecord(WorkspaceRecordData? record)
    {
        var previousTab = SelectedTab?.Kind;
        var sameRecord = record is not null && _record is not null && (record.Site.SiteID, record.Unit?.id) == (_record.Site.SiteID, _record.Unit?.id);
        var keepRow = sameRecord ? SelectedRow?.Key : null;
        _record = record;
        HasRecord = record is not null;
        if (record is null)
        {
            // The site or unit no longer exists: nothing of it stays, and the tree comes back.
            SelectedRow = null;
            Rows.ReplaceAll(Array.Empty<WorkspaceRow>());
            Tabs.ReplaceAll(Array.Empty<WorkspaceTab>());
            SelectedTab = null;
            UpdateTabStrip();
            _pending = null;
            return;
        }

        IsUnitRecord = record.Unit is not null;
        RecordKind = IsUnitRecord ? "Unit" : "Site";
        CrumbSiteName = record.Site.Name ?? "Site";
        if (record.Unit is { } unit)
        {
            RecordTitle = Units.MakeModelLabel(unit);
            RecordHint = string.Join(" · ", new[] { UnitLine(unit), string.IsNullOrWhiteSpace(unit.SerialNumber) ? null : $"S/N {unit.SerialNumber}",
                    EquipmentManager.LineageText(unit, record.AllSiteUnits) }
                .Where(s => !string.IsNullOrWhiteSpace(s)));
        }
        else
        {
            RecordTitle = record.Site.Name ?? "Site";
            RecordHint = AddressOf(record.Site);
        }

        // Another record: a sheet with nothing unsaved closes (an unsaved one stays, so nothing typed is lost).
        if (!sameRecord && !SheetIsDirty) CloseSheets();
        HeaderBadges = BuildHeaderBadges(record).Concat(DownBadges(record)).Concat(DocumentBadges(record, () => GoTo(WorkspaceTabKind.Documents))).Concat(OfflinePackBadges(record)).ToList();
        OnPropertyChanged(nameof(Draft));
        OnPropertyChanged(nameof(DraftStripText));
        OnPropertyChanged(nameof(ArchivedText));
        _ = PartNotice.LoadAsync(record.Unit);   // Q13
        BuildActions(record);
        PinnedNoteRows = BuildPinnedNoteRows(record);
        SiteReportRows = BuildSiteReportRows(record);
        Lifecycle = BuildLifecycle(record);
        if (!sameRecord) RebuildRail();

        UnitTabs.SetUnit(record.Unit, record.Unit is null ? null : record.Site);
        var tabs = BuildTabs(record);
        if (!sameRecord) ResetUnitModalityFilter();
        _switchingRecord = true;
        try
        {
            Tabs.ReplaceAll(tabs);
            var wanted = _pending?.Tab ?? (sameRecord ? previousTab : null) ?? WorkspaceTabKind.Overview;
            SelectedTab = TabFor(tabs, wanted) ?? tabs[0];
        }
        finally
        {
            _switchingRecord = false;
        }
        UpdateTabStrip();

        ShowTab(_pending?.Row ?? keepRow);
        _pending = null;
        RunPendingStart(dropOther: true);
    }

    internal static string AddressOf(Sites site) => string.Join(", ", new[]
    {
        site.AddressLine1, site.AddressLine2, site.City,
        string.Join(" ", new[] { site.State, site.ZIP }.Where(s => !string.IsNullOrWhiteSpace(s)))
    }.Where(s => !string.IsNullOrWhiteSpace(s)));

    private IReadOnlyList<WorkspaceBadge> BuildHeaderBadges(WorkspaceRecordData record) => record.Site.IsArchived
        ? [WorkspaceBadge.Of(StatusBadgeCell.Neutral, "Archived"), .. TagBadges(record)]
        : [.. BuildStateBadges(record), .. SystemBadge(record), .. TagBadges(record)];

    private List<WorkspaceBadge> BuildStateBadges(WorkspaceRecordData record)
    {
        var badges = new List<WorkspaceBadge>();
        var open = record.OpenFollowUps.Count();
        var openText = open.Plural("open follow-up");
        if (record.Unit is not null)
        {
            var due = record.Units[0];
            // A unit out of service or retired shows that instead of a due state (it is not counted as overdue).
            if (!record.Unit.IsInService) badges.Add(WorkspaceBadge.Of(StatusBadgeCell.Neutral, UnitServiceStatus.Normalize(record.Unit.ServiceStatus)));
            else badges.Add(DueBadge(due, () => GoTo(WorkspaceTabKind.Tests)));
            if (open > 0) badges.Add(WorkspaceBadge.Of(StatusBadgeCell.Warning, openText, () => GoTo(WorkspaceTabKind.FollowUps)));
            if (record.ReferenceModel is not null)
                badges.Add(WorkspaceBadge.Of(StatusBadgeCell.Accent, "Reference model linked", () => GoTo(WorkspaceTabKind.ReferenceModel)));
            return badges;
        }

        var overdue = record.Units.Where(d => d.IsOverdue && d.Unit.IsInService).ToList();
        var soon = record.Units.Where(d => d.IsDueSoon && d.Unit.IsInService).ToList();
        if (overdue.Count > 0)
            badges.Add(WorkspaceBadge.Of(StatusBadgeCell.Fail, $"{overdue.Count} overdue", () => GoTo(WorkspaceTabKind.Units, UnitKey(overdue[0].Unit))));
        if (soon.Count > 0)
            badges.Add(WorkspaceBadge.Of(StatusBadgeCell.Warning, $"{soon.Count} due in 30 days", () => GoTo(WorkspaceTabKind.Units, UnitKey(soon[0].Unit))));
        if (open > 0) badges.Add(WorkspaceBadge.Of(StatusBadgeCell.Warning, openText, () => GoTo(WorkspaceTabKind.FollowUps)));
        if (badges.Count == 0 && record.Units.Count > 0)
            badges.Add(WorkspaceBadge.Of(StatusBadgeCell.Pass, "All tests current", () => GoTo(WorkspaceTabKind.Units)));
        return badges;
    }

    /// <summary>The due state of a unit as a chip: overdue (red), due soon (amber), otherwise the due date.</summary>
    internal static WorkspaceBadge DueBadge(DueItem due, Action? go = null) => due.State switch
    {
        DueState.Overdue or DueState.NeverTested => WorkspaceBadge.Of(StatusBadgeCell.Fail, due.StateText, go),
        DueState.DueSoon => WorkspaceBadge.Of(StatusBadgeCell.Warning, due.StateText, go),
        DueState.NotScheduled or DueState.Paused => WorkspaceBadge.Of(StatusBadgeCell.Neutral, due.StateText, go),
        _ => WorkspaceBadge.Of(StatusBadgeCell.Neutral, "Due " + (due.NextDue?.ToIsoDay() ?? "—"), go)
    };

    private void BuildActions(WorkspaceRecordData record)
    {
        var site = record.Site;
        if (site.IsArchived)
        {
            BuildArchivedActions(record);
            return;
        }

        if (record.Unit is { } unit)
        {
            // A retired unit is not tested (its history stays): its main action puts it back in service.
            PrimaryAction = unit.IsRetired
                ? WorkspaceAction.Of("Return to Service", () => UnitLifecycleFlow.ReturnToService(Dialog, unit, Try, ReloadRecord), primary: true)
                : WorkspaceAction.Of("Start Test", StartTest, primary: true);
            PrimaryTip = unit.IsRetired ? "Put this unit back in service" : KeyMap.Tip("Start a new test of this unit", KeyMap.StartTest);
            SecondaryAction = null;
            // Edit Unit is used most: a button of its own, not a line of the ⋯ menu.
            HeaderActions = new[] { WorkspaceAction.Of("Edit Unit…", () => OpenUnitEditor(site, unit)) };
            var actions = new List<WorkspaceAction>
            {
                WorkspaceAction.Of("Duplicate Unit",() => UnitLifecycleFlow.Duplicate(Dialog, site, unit, NotifyUser, ReloadRecord))
            };
            if (!unit.IsRetired)
                actions.Add(WorkspaceAction.Of("Retire Unit…", () => UnitLifecycleFlow.Retire(Dialog, site, unit, record.AllSiteUnits, NotifyUser, ReloadRecord)));
            actions.AddRange(UnitTools(record, unit));
            actions.AddRange(PastResultActions(unit));
            actions.AddRange(UnitIdeaActions(record, unit));
            if (TimeMachineAction(record) is { } asOf) actions.Add(asOf);
            MoreActions = actions;
            return;
        }

        // A site's one primary is Start Visit (Ctrl+Shift+V, the hub standard); Add Unit is its secondary.
        PrimaryAction = WorkspaceAction.Of("Start Visit", StartVisit, primary: true);
        PrimaryTip = KeyMap.Tip("Test the site's due units one after another on one screen, then sign them all", KeyMap.StartVisit);
        SecondaryAction = WorkspaceAction.Of("Add Unit…", () => OpenUnitEditor(site, null));
        HeaderActions = new[] { WorkspaceAction.Of("Edit Site…", () => OpenSiteEditor(site)) };
        var siteActions = new List<WorkspaceAction>
        {
            WorkspaceAction.Of("Add Contact…", () => OpenContact(site, null)),
            WorkspaceAction.Of("Annual Summary…", () => SiteAnnualExportViewModel.Show(Dialog, site, SiteAnnualExportKind.Summary, (t, m) => NotifyUser(t, m))),
            WorkspaceAction.Of("Schedule Site Summary…", () => ScheduleSiteSummary(site))
        };
        if (ClientAccess.CanEdit(GlobalConfig.currentUser))
            siteActions.Add(WorkspaceAction.Of("Regulatory Pack…", () => SiteAnnualExportViewModel.Show(Dialog, site, SiteAnnualExportKind.Pack, (t, m) => NotifyUser(t, m))));
        if (TimeMachineAction(record) is { } siteAsOf) siteActions.Add(siteAsOf);   // with the summaries, not after Delete
        siteActions.AddRange(SiteIdeaActions(record));
        siteActions.AddRange(SiteMoneyActions(record));
        siteActions.AddRange(SiteTools(record));
        MoreActions = siteActions;
    }

    /// <summary>The crumb above a unit's title: back to its site.</summary>
    [RelayCommand]
    private void OpenSite()
    {
        if (_record?.Site.SiteID is { } id) Show(id);
    }

    /// <summary>Selects a unit's own record (Open Unit Record, a unit line on another card).</summary>
    internal void OpenUnit(Units unit, WorkspaceTabKind tab = WorkspaceTabKind.Overview, string? row = null)
    {
        if (unit.SiteID is not { } siteId || unit.id is not { } unitId) return;
        _pending = ((siteId, unitId), tab, row);
        Show(siteId, unitId);
    }

    private void OpenDocument(UnitReport report)
    {
        if (report.ResolvedFile is not { } file)
        {
            NotifyUser("Open Report", "The report's file is missing.", success: false);
            return;
        }

        UnitReportsViewModel.ShowDocument(Dialog, report.Title ?? "Report", file);
    }

    // ------------------------------------------------------------------ site documents (the site documents decision)

    private void OpenSiteDocument(SiteDocument document)
    {
        if (document.ResolvedFile is not { } file)
        {
            NotifyUser("Open Document", "The document's file is missing.", success: false);
            return;
        }

        UnitReportsViewModel.ShowDocument(Dialog, document.Title ?? "Document", file);
    }

    private void ConfirmDeleteDocument(SiteDocument document)
    {
        if (document.Id is not { } id) return;
        Dialog.CreateDialog("Delete this document?", $"\"{document.Title}\" and its file are removed from Olympus. You can undo for 10 seconds.")
            .WithPrimaryButton("Delete", () =>
                {
                    Dialog.Close(false);
                    SelectedRow = null;
                    DeleteWithUndo("Documents", "SiteDocuments", id, $"document \"{document.Title}\"",
                        () => SiteDocumentManager.Delete(document), ReloadRecord, "Could not delete the document.");
                },
                DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () => Dialog.Close(false))
            .Dismissible()
            .Show();
    }

    internal static string UnitKey(Units unit) => SiteWorkspaceRequest.UnitKey(unit.id);
}
