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
    private (WorkspaceTabKind Tab, string? Row)? _pending;

    public SiteWorkspaceViewModel()
    {
        PageName = ApplicationPageNames.SiteWorkspace;
        Dialog = new DialogManager();
        Dialog.Register<SiteEditorView, SiteEditorViewModel>();
        Dialog.Register<UnitEditorView, UnitEditorViewModel>();
        Dialog.Register<SiteContactsView, SiteContactsViewModel>();
        Dialog.Register<DocumentViewerView, DocumentViewerViewModel>();
        Toast = new ToastManager();
        Reload();
    }

    public DialogManager Dialog { get; }
    public ToastManager Toast { get; }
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
    [ObservableProperty] private bool _needsAttentionOnly;
    [ObservableProperty] private string _treeSummary = string.Empty;

    public bool IsFiltering => !string.IsNullOrWhiteSpace(FilterText) || NeedsAttentionOnly;

    /// <summary>No site at all yet (not the same as a filter hiding them).</summary>
    public bool HasNoSites => _tree is { Sites.Count: 0 };

    /// <summary>The filter hides every site and unit.</summary>
    public bool NoNodesMatch => _tree is { Sites.Count: > 0 } && Nodes.Count == 0;

    partial void OnFilterTextChanged(string value) => RebuildTree();

    partial void OnNeedsAttentionOnlyChanged(bool value) => RebuildTree();

    [RelayCommand]
    private void ClearFilter()
    {
        FilterText = string.Empty;
        NeedsAttentionOnly = false;
    }

    [RelayCommand]
    public void Reload()
    {
        _ = Loading.Run("the sites and units", () => SiteWorkspaceData.ReadTree(DateTime.Today), tree =>
        {
            _tree = tree;
            TreeSummary = $"{tree.Sites.Count.Plural("site")} · {tree.Due.Count.Plural("unit")}";
            var keep = SelectedNode?.Key ?? LastRecord;
            if (keep is { } k) _expanded.Add(k.Site);
            else if (tree.Sites.FirstOrDefault()?.SiteID is { } first) { keep = (first, null); _expanded.Add(first); }
            RebuildTree(keep);
            OnPropertyChanged(nameof(HasNoSites));
        });
    }

    /// <summary>Opens a site, or a unit of it (the navigator, search, the Equipment Manager's link).</summary>
    public void Show(int siteId, int? unitId = null)
    {
        _expanded.Add(siteId);
        if (Nodes.All(n => n.Key != (siteId, unitId)) && IsFiltering)
        {
            FilterText = string.Empty;
            NeedsAttentionOnly = false;
        }

        RebuildTree((siteId, unitId));
        // Before the tree has loaded (or a site it doesn't know yet) the record is remembered and opened when it arrives.
        if (SelectedNode?.Key != (siteId, unitId)) Remember((siteId, unitId));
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
        keep ??= SelectedNode?.Key;
        var words = FilterText.Trim();
        bool Match(string? text) => words.Length == 0 || text.ContainsText(words);
        var nodes = new List<WorkspaceNode>();
        foreach (var site in tree.Sites)
        {
            var siteId = site.SiteID!.Value;
            var all = tree.Due.Where(d => d.Unit.SiteID == siteId).ToList();
            var shown = all.Where(d => (Match(Units.MakeModelLabel(d.Unit)) || Match(d.Unit.Room) || Match(d.Unit.SerialNumber) || Match(site.Name))
                                       && (!NeedsAttentionOnly || NeedsAttention(d))).ToList();
            if (shown.Count == 0 && (NeedsAttentionOnly || !Match(site.Name))) continue;

            var expanded = IsFiltering || _expanded.Contains(siteId);
            var overdue = all.Count(d => d.IsOverdue);
            var open = all.Sum(d => OpenFollowUps(d));
            var badges = new List<WorkspaceBadge>();
            if (overdue > 0) badges.Add(WorkspaceBadge.Of(StatusBadgeCell.Fail, $"{overdue} overdue"));
            if (open > 0) badges.Add(WorkspaceBadge.Of(StatusBadgeCell.Warning, $"{open} open"));
            nodes.Add(new WorkspaceNode(siteId, null, site.Name ?? "Site", all.Count.Plural("unit"), badges, expanded,
                () => ToggleSite(siteId)));
            if (!expanded) continue;
            foreach (var due in shown.OrderBy(d => Units.MakeModelLabel(d.Unit), StringComparer.CurrentCultureIgnoreCase))
            {
                var unitBadges = new List<WorkspaceBadge>();
                if (due.IsOverdue) unitBadges.Add(WorkspaceBadge.Of(StatusBadgeCell.Fail, due.State == DueState.NeverTested ? "Never tested" : "Overdue"));
                else if (due.IsDueSoon) unitBadges.Add(WorkspaceBadge.Of(StatusBadgeCell.Warning, "Due soon"));
                if (OpenFollowUps(due) is > 0 and var n) unitBadges.Add(WorkspaceBadge.Of(StatusBadgeCell.Warning, n.ToString(System.Globalization.CultureInfo.CurrentCulture)));
                nodes.Add(new WorkspaceNode(siteId, due.Unit.id, Units.MakeModelLabel(due.Unit), UnitLine(due.Unit), unitBadges));
            }
        }

        _rebuildingTree = true;
        try
        {
            Nodes.ReplaceAll(nodes);
            // A record hidden by the filter or a collapsed site keeps no tree selection, but its record stays on screen.
            SelectedNode = keep is { } k ? nodes.FirstOrDefault(n => n.Key == k) : null;
        }
        finally
        {
            _rebuildingTree = false;
        }

        OnPropertyChanged(nameof(NoNodesMatch));
        OnPropertyChanged(nameof(IsFiltering));
        if (SelectedNode is { } selected && (_record is null || (_record.Site.SiteID, _record.Unit?.id) != selected.Key)) LoadRecord(selected.Key);
    }

    private int OpenFollowUps(DueItem due) =>
        due.Unit.id is { } id && _tree is { } t && t.OpenFollowUpsByUnit.TryGetValue(id, out var n) ? n : 0;

    private bool NeedsAttention(DueItem due) => due.NeedsAttention || OpenFollowUps(due) > 0;

    private void ToggleSite(int siteId)
    {
        if (!_expanded.Remove(siteId)) _expanded.Add(siteId);
        RebuildTree();
    }

    partial void OnSelectedNodeChanged(WorkspaceNode? value)
    {
        if (_rebuildingTree || value is null) return;
        if (value.IsSite) _expanded.Add(value.SiteId);
        LoadRecord(value.Key);
    }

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
    [ObservableProperty] private IReadOnlyList<WorkspaceAction> _moreActions = Array.Empty<WorkspaceAction>();

    private void LoadRecord((int Site, int? Unit) key)
    {
        Remember(key);
        _ = RecordLoading.Run("the site's records", () => SiteWorkspaceData.ReadRecord(key.Site, key.Unit, DateTime.Today), record =>
        {
            // A newer selection wins over a slow read.
            if (SelectedNode is { } now && now.Key != key) return;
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
            Tabs.ReplaceAll(Array.Empty<WorkspaceTab>());
            SelectedTab = null;
            return;
        }

        IsUnitRecord = record.Unit is not null;
        RecordKind = IsUnitRecord ? "Unit" : "Site";
        CrumbSiteName = record.Site.Name ?? "Site";
        if (record.Unit is { } unit)
        {
            RecordTitle = Units.MakeModelLabel(unit);
            RecordHint = string.Join(" · ", new[] { UnitLine(unit), string.IsNullOrWhiteSpace(unit.SerialNumber) ? null : $"S/N {unit.SerialNumber}" }
                .Where(s => !string.IsNullOrWhiteSpace(s)));
        }
        else
        {
            RecordTitle = record.Site.Name ?? "Site";
            RecordHint = AddressOf(record.Site);
        }

        HeaderBadges = BuildHeaderBadges(record);
        BuildActions(record);

        var tabs = BuildTabs(record);
        _switchingRecord = true;
        try
        {
            Tabs.ReplaceAll(tabs);
            var wanted = _pending?.Tab ?? (sameRecord ? previousTab : null) ?? WorkspaceTabKind.Overview;
            SelectedTab = tabs.FirstOrDefault(t => t.Kind == wanted) ?? tabs[0];
        }
        finally
        {
            _switchingRecord = false;
        }

        ShowTab(_pending?.Row ?? keepRow);
        _pending = null;
    }

    internal static string AddressOf(Sites site) => string.Join(", ", new[]
    {
        site.AddressLine1, site.AddressLine2, site.City,
        string.Join(" ", new[] { site.State, site.ZIP }.Where(s => !string.IsNullOrWhiteSpace(s)))
    }.Where(s => !string.IsNullOrWhiteSpace(s)));

    private IReadOnlyList<WorkspaceBadge> BuildHeaderBadges(WorkspaceRecordData record)
    {
        var badges = new List<WorkspaceBadge>();
        var open = record.OpenFollowUps.Count();
        var openText = open.Plural("open follow-up");
        if (record.Unit is not null)
        {
            var due = record.Units[0];
            badges.Add(DueBadge(due, () => GoTo(WorkspaceTabKind.Tests)));
            if (open > 0) badges.Add(WorkspaceBadge.Of(StatusBadgeCell.Warning, openText, () => GoTo(WorkspaceTabKind.FollowUps)));
            if (record.ReferenceModel is not null)
                badges.Add(WorkspaceBadge.Of(StatusBadgeCell.Accent, "Reference model linked", () => GoTo(WorkspaceTabKind.ReferenceModel)));
            return badges;
        }

        var overdue = record.Units.Where(d => d.IsOverdue).ToList();
        var soon = record.Units.Where(d => d.IsDueSoon).ToList();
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
        DueState.NotScheduled => WorkspaceBadge.Of(StatusBadgeCell.Neutral, due.StateText, go),
        _ => WorkspaceBadge.Of(StatusBadgeCell.Neutral, "Due " + (due.NextDue?.ToIsoDay() ?? "—"), go)
    };

    private void BuildActions(WorkspaceRecordData record)
    {
        var site = record.Site;
        if (record.Unit is { } unit)
        {
            PrimaryAction = WorkspaceAction.Of("Start Test", () => OpenInEquipmentManager(unit, DashboardDestination.TestResultsTab), primary: true);
            MoreActions = new[]
            {
                WorkspaceAction.Of("Edit Unit…", () => OpenUnitEditor(site, unit)),
                WorkspaceAction.Of("Open in Equipment Manager", () => OpenInEquipmentManager(unit, null))
            };
            return;
        }

        PrimaryAction = WorkspaceAction.Of("Add Unit…", () => OpenUnitEditor(site, null), primary: true);
        MoreActions = new[]
        {
            WorkspaceAction.Of("Edit Site…", () => OpenSiteEditor(site)),
            WorkspaceAction.Of("Contacts…", () => OpenContacts(site)),
            WorkspaceAction.Of("Open in Equipment Manager", () => OpenElsewhere?.Invoke(new DashboardDestination(ApplicationPageNames.EquipmentManager, site.SiteID)))
        };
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
        _pending = (tab, row);
        Show(siteId, unitId);
    }

    private void OpenInEquipmentManager(Units unit, int? tab) =>
        OpenElsewhere?.Invoke(new DashboardDestination(ApplicationPageNames.EquipmentManager, unit.SiteID, unit.id, tab));

    private void OpenUnitEditor(Sites site, Units? unit)
    {
        var editor = new UnitEditorViewModel(Dialog, site, unit);
        Dialog.CreateDialog(editor)
            .Dismissible()
            .WithSuccessCallback(_ =>
            {
                ReloadRecord();
                NotifyUser("Unit Manager", unit is null ? "Unit added" : "Unit saved");
            })
            .Show();
    }

    private void OpenSiteEditor(Sites site)
    {
        var editor = new SiteEditorViewModel(Dialog, site);
        Dialog.CreateDialog(editor)
            .Dismissible()
            .WithSuccessCallback(_ =>
            {
                ReloadRecord();
                NotifyUser("Site Manager", "Site edited successfully");
            })
            .Show();
    }

    private void OpenContacts(Sites site)
    {
        var contacts = new SiteContactsViewModel(Dialog, site, readOnly: false);
        Dialog.CreateDialog(contacts)
            .WithSuccessCallback(_ => ReloadRecord())
            .Dismissible()
            .Show();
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

    internal static string UnitKey(Units unit) => "u" + unit.id;
}
