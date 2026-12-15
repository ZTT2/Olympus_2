using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Controls.Models.TreeDataGrid;
using Avalonia.Layout;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// The Shielding page's cross-site lens (SHD-01, SHD-07, SHD-08, SHD-09): every design at every site in one list grouped by site,
/// filtered with the standard filter bar, with two more views on the view switch: every verification (Verifications) and, for the
/// site the Site chip picks, a tile per shielded room (Rooms). A design row opens in the editor (Enter) or in the Site Workspace's
/// Shielding tab; the page (<see cref="ShieldingViewModel"/>) reads the data, shows the selected design's summary and runs the editors.
/// </summary>
public sealed partial class ShieldingLensViewModel : ObservableObject, IDisposable
{
    public const string Lead = "Shielding designs and verifications at every site. Open a design to work on it, or open its room in the Site Workspace.";

    public const string DesignsMode = "Designs", VerificationsMode = "Verifications", RoomsMode = "Rooms";
    public const string SortSite = "Site", SortModified = "Modified", SortStatus = "Status";

    // Filter chip keys (saved views store them).
    public const string SiteKey = "Site", StatusKey = "Status", MethodKey = "Method", NotVerifiedKey = "NotVerified", NeedsReviewKey = "NeedsReview";

    private readonly ShieldingViewModel _page;
    private List<ShieldingLensRow> _all = [];
    private List<ShieldingVerificationLensRow> _allVerifications = [];
    private List<(Sites Site, Units Unit)> _shieldedUnits = [];

    public ShieldingLensViewModel(ShieldingViewModel page)
    {
        _page = page;
        Filters.SetViewModes(DesignsMode, VerificationsMode, RoomsMode);
        Filters.SetSortOptions(SortSite, SortModified, SortStatus);
        Filters.AddToggle(NotVerifiedKey, "Not verified", FilterChip.Warn);
        Filters.AddToggle(NeedsReviewKey, "Needs review", FilterChip.Warn);
        Filters.Changed += (_, _) => _ = ApplyFilters();
        Filters.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(FilterBarState.ViewMode)) return;
            OnPropertyChanged(nameof(IsDesignsView));
            OnPropertyChanged(nameof(IsVerificationsView));
            OnPropertyChanged(nameof(IsRoomsView));
            OnPropertyChanged(nameof(ShowRoomsHint));
            _ = ApplyFilters();
        };

        Source = EquipmentManagerViewModel.StretchedGrouped(Rows, "Room and unit", TrimmedGridColumns.Share(2), TrimmedGridColumns.TextMinWidth)
            .WithItemTrimmedText<ShieldingLensRow>("Design", r => r.DesignName, TrimmedGridColumns.Share(2))
            .WithItemText<ShieldingLensRow, string>("Method", r => r.MethodText)
            .WithItemText<ShieldingLensRow, string>("Rev", r => r.RevisionText)
            .WithItemTemplate<ShieldingLensRow>("Status", r => Pill(r.Status), r => r.Status.Text)
            .WithItemTemplate<ShieldingLensRow>("Latest verification", r => LatestCell(r), r => r.Latest.Text)
            .WithItemText<ShieldingLensRow, string>("Modified", r => r.ModifiedText);
        Source.RowSelection!.SelectionChanged += (_, _) => SelectedRow = Source.RowSelection?.SelectedItem?.Item;

        VerificationSource = EquipmentManagerViewModel.StretchedGrouped(VerificationRows, "Date", TrimmedGridColumns.Share(), TrimmedGridColumns.TextMinWidth)
            .WithItemTrimmedText<ShieldingVerificationLensRow>("Room and unit", r => r.RoomUnitText, TrimmedGridColumns.Share(2))
            .WithItemTrimmedText<ShieldingVerificationLensRow>("Design", r => r.DesignName, TrimmedGridColumns.Share(2))
            .WithItemText<ShieldingVerificationLensRow, string>("Method", r => r.MethodText)
            .WithItemText<ShieldingVerificationLensRow, string>("Surveyor", r => r.SurveyorText)
            .WithItemTemplate<ShieldingVerificationLensRow>("Result", r => Pill(r.Result), r => r.Result.Text)
            .WithItemText<ShieldingVerificationLensRow, string>("Signed", r => r.StatusText);
        VerificationSource.RowSelection!.SelectionChanged += (_, _) =>
            SelectedVerification = VerificationSource.RowSelection?.SelectedItem?.Item;
    }

    /// <summary>The filter bar: search, chips, view switch (Designs, Verifications, Rooms) and sort.</summary>
    public FilterBarState Filters { get; } = new() { SearchKey = "Search" };

    /// <summary>The designs grid's rows: site headings with their designs.</summary>
    public BulkObservableCollection<GroupRow<ShieldingLensRow>> Rows { get; } = new();

    public HierarchicalTreeDataGridSource<GroupRow<ShieldingLensRow>> Source { get; }

    /// <summary>The verifications grid's rows (SHD-08): site headings with their verifications, newest first.</summary>
    public BulkObservableCollection<GroupRow<ShieldingVerificationLensRow>> VerificationRows { get; } = new();

    public HierarchicalTreeDataGridSource<GroupRow<ShieldingVerificationLensRow>> VerificationSource { get; }

    /// <summary>The Rooms view's tiles (SHD-07): one per shielded room of the site the Site chip picks.</summary>
    public IReadOnlyList<ShieldingRoomTile> Rooms { get; private set; } = [];

    /// <summary>The Rooms view as the shared room floor plan draws it: one group per modality, cut into rows of <see cref="RoomColumns"/>.</summary>
    public BulkObservableCollection<FloorPlanGroup<ShieldingRoomTile>> RoomGroups { get; } = new();

    /// <summary>How many tiles fit a row (the floor plan control sets it).</summary>
    [ObservableProperty] private int _roomColumns = 4;

    partial void OnRoomColumnsChanged(int value) => ShowRoomGroups();

    public IReadOnlyList<ShieldingLensRow> AllRows => _all;

    /// <summary>The designs the filters keep, in display order.</summary>
    public IReadOnlyList<ShieldingLensRow> ShownRows => GroupedRows.Items(Rows).ToList();

    public IReadOnlyList<ShieldingVerificationLensRow> ShownVerifications => GroupedRows.Items(VerificationRows).ToList();

    public bool IsDesignsView => Filters.ViewMode == DesignsMode;
    public bool IsVerificationsView => Filters.ViewMode == VerificationsMode;
    public bool IsRoomsView => Filters.ViewMode == RoomsMode;

    /// <summary>Rooms needs one site: until the Site chip picks one the view says so.</summary>
    public bool ShowRoomsHint => IsRoomsView && Filters.ValueOf(SiteKey) is null;

    /// <summary>The first load has shown its rows (until then the grid shows a skeleton, never "no designs").</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowsSkeleton), nameof(HasNoDesigns), nameof(NoDesignsMatch))]
    private bool _isLoaded;

    public bool ShowsSkeleton => !IsLoaded;

    /// <summary>There are no designs at all (the empty state).</summary>
    public bool HasNoDesigns => IsLoaded && _all.Count == 0;

    /// <summary>Designs exist but the filters hide them all (the empty state: Clear all).</summary>
    public bool NoDesignsMatch => IsLoaded && _all.Count > 0 && Rows.Count == 0;

    /// <summary>The scope chip (S8): "All sites", or the site the Site chip picks.</summary>
    public string ScopeText => Filters.ValueOf(SiteKey) ?? GroupChip.Chosen ?? "All sites";

    /// <summary>The selected design row; null with none (or a site heading).</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasSelection))]
    [NotifyCanExecuteChangedFor(nameof(OpenCommand), nameof(OpenInSiteWorkspaceCommand), nameof(ShowInSiteViewCommand))]
    private ShieldingLensRow? _selectedRow;

    public bool HasSelection => SelectedRow is not null;

    /// <summary>The selected verification of the Verifications view.</summary>
    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(OpenVerificationCommand))]
    private ShieldingVerificationLensRow? _selectedVerification;

    /// <summary>The hand-off is offered only with a shell to open the Site Workspace in (never in tests without one).</summary>
    public static bool CanOpenSiteWorkspace => SiteWorkspaceNavigator.IsAvailable;

    partial void OnSelectedRowChanged(ShieldingLensRow? value) => _page.ShowLensSelection(value);

    partial void OnSelectedVerificationChanged(ShieldingVerificationLensRow? value)
    {
        if (value is not null) _page.ShowLensSelection(value.Design, value.Verification.Id);
    }

    private static Control Pill(ShieldingPill pill) => StatusBadgeCell.Create(pill.Text, pill.Tone, pill.Tip);

    /// <summary>The latest-verification pill, then a "Needs review" pill when the design is on the lead-equivalent review list (SHD-09).</summary>
    private static Control LatestCell(ShieldingLensRow row)
    {
        if (!row.NeedsReview) return Pill(row.Latest);
        return new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { Pill(row.Latest), StatusBadgeCell.Create("Needs review", StatusBadgeCell.Warn, "A saved lead equivalent needs a review") }
        };
    }

    // ------------------------------------------------------------------ loading

    /// <summary>Shows freshly read designs and verifications: builds the rows, the chips' choices and counts, then filters.</summary>
    public Task Show(IReadOnlyList<Sites> sites, IReadOnlyList<Units> units, IReadOnlyList<ShieldingDesign> designs,
        IReadOnlyList<ShieldingVerification> verifications, IReadOnlySet<int> needsReview)
    {
        var siteById = sites.Where(s => s.SiteID is not null).GroupBy(s => s.SiteID!.Value).ToDictionary(g => g.Key, g => g.First());
        var unitById = units.Where(u => u.id is not null).GroupBy(u => u.id!.Value).ToDictionary(g => g.Key, g => g.First());
        var byDesign = verifications.GroupBy(v => v.DesignId).ToDictionary(g => g.Key, g => (IReadOnlyList<ShieldingVerification>)g.ToList());
        var shown = PendingDeletes.Current.Visible(designs, "ShieldingDesigns", d => d.DesignID);
        _all = shown
            .Where(d => d.DesignID is not null && d.UnitID is { } u && unitById.TryGetValue(u, out var unit) && unit.SiteID is { } s && siteById.ContainsKey(s))
            .Select(d =>
            {
                var unit = unitById[d.UnitID!.Value];
                return new ShieldingLensRow(d, siteById[unit.SiteID!.Value], unit,
                    byDesign.TryGetValue(d.DesignID!.Value, out var list) ? list : [], needsReview.Contains(d.DesignID!.Value));
            })
            .ToList();
        var designById = _all.ToDictionary(r => r.DesignId);
        _allVerifications = verifications.Where(v => designById.ContainsKey(v.DesignId))
            .Select(v => new ShieldingVerificationLensRow(v, designById[v.DesignId])).ToList();
        _shieldedUnits = units.Where(u => !u.IsRetired && u.SiteID is { } s && siteById.ContainsKey(s) && ShieldingOptions.IsShielded(u.Modality))
            .Select(u => (siteById[u.SiteID!.Value], u)).ToList();

        UpdateChips();
        TagChip.Refresh();
        GroupChip.Refresh();
        OnPropertyChanged(nameof(AllRows));
        return ApplyFilters();
    }

    /// <summary>The Tag chip (Q70).</summary>
    private TagFilter TagChip => field ??= new TagFilter(Filters);

    /// <summary>The Site group chip.</summary>
    private SiteGroupFilter GroupChip => field ??= new SiteGroupFilter(Filters);

    /// <summary>Rebuilds the choice chips when their values changed, keeping what was picked; counts the toggles.</summary>
    private void UpdateChips()
    {
        var sites = _all.Select(r => r.SiteName).Concat(_shieldedUnits.Select(u => u.Site.Name?.Trim() ?? string.Empty))
            .Where(n => n.Length > 0).Distinct().Order(StringComparer.CurrentCultureIgnoreCase).ToList();
        var statuses = new[] { "Draft", "In Review", ShieldingManager.ApprovedStatus, ShieldingManager.ArchivedStatus }
            .Concat(_all.Select(r => r.Status.Text)).Distinct().ToList();
        var methods = ShieldingOptions.CalculationMethods.Select(ShieldingLens.MethodText).ToList();
        var wanted = new (string Key, string Label, IReadOnlyList<string> Options)[]
        {
            (SiteKey, "Site", sites), (StatusKey, "Status", statuses), (MethodKey, "Method", methods)
        };

        if (!wanted.All(w => Filters.Chip(w.Key) is { } chip && chip.Options.SequenceEqual(w.Options)))
        {
            var kept = Filters.CaptureInto(new ListViewState());
            var toggles = Filters.Chips.Where(c => !c.IsChoice || c.Key is TagFilter.Key or SiteGroupFilter.Key).ToList();
            foreach (var chip in Filters.Chips.ToList()) Filters.Remove(chip);
            foreach (var (key, label, options) in wanted)
                if (options.Count > 0) Filters.AddChoice(key, label, options);
            foreach (var toggle in toggles) Filters.Add(toggle);
            Filters.ApplyFrom(kept);
        }

        if (Filters.Chip(NotVerifiedKey) is { } notVerified) notVerified.Count = _all.Count(r => !r.IsVerified);
        if (Filters.Chip(NeedsReviewKey) is { } review) review.Count = _all.Count(r => r.NeedsReview);
    }

    // ------------------------------------------------------------------ filtering

    /// <summary>True when the design row passes the filters.</summary>
    public static bool Keep(ShieldingLensRow r, FilterQuery q)
    {
        if (!q.Matches(r.SiteName, r.RoomUnitText, r.DesignName, r.MethodText, r.Unit.SerialNumber)) return false;
        if (q.ValueOf(SiteKey) is { } site && !string.Equals(r.SiteName, site, StringComparison.CurrentCultureIgnoreCase)) return false;
        if (q.ValueOf(StatusKey) is { } status && r.Status.Text != status) return false;
        if (q.ValueOf(MethodKey) is { } method && r.MethodText != method) return false;
        if (q.IsOn(NotVerifiedKey) && r.IsVerified) return false;
        if (q.IsOn(NeedsReviewKey) && !r.NeedsReview) return false;
        return true;
    }

    /// <summary>The kept rows in the chosen order: Site (then room), Modified (newest first) or Status.</summary>
    public static IEnumerable<ShieldingLensRow> Sorted(IEnumerable<ShieldingLensRow> rows, string? sort) => sort switch
    {
        SortModified => rows.OrderByDescending(r => r.Modified ?? DateTime.MinValue),
        SortStatus => rows.OrderBy(r => r.Status.Text, StringComparer.CurrentCultureIgnoreCase).ThenBy(r => r.RoomUnitText, StringComparer.CurrentCultureIgnoreCase),
        _ => rows.OrderBy(r => r.RoomUnitText, StringComparer.CurrentCultureIgnoreCase).ThenByDescending(r => r.Modified ?? DateTime.MinValue)
    };

    /// <summary>Filters off the UI thread (FND-04), then shows the designs, the verifications and the rooms, keeping the selection.</summary>
    public async Task ApplyFilters()
    {
        if (await Filters.FilterAsync(_all, (r, q) => Keep(r, q) && TagChip.Keep(q, r.SiteId, r.UnitId) && GroupChip.Keep(q, r.SiteId)) is not { } kept) return;
        var keep = SelectedRow?.DesignId;
        var sorted = Sorted(kept, Filters.Sort).ToList();
        Rows.ReplaceAll(GroupedRows.Build(sorted, r => r.RoomUnitText, r => r.SiteName));
        Source.ExpandAll();
        if (keep is { } id) Select(id);

        var keptIds = sorted.Select(r => r.DesignId).ToHashSet();
        var keepVerification = SelectedVerification?.Verification.Id;
        VerificationRows.ReplaceAll(GroupedRows.Build(_allVerifications.Where(v => keptIds.Contains(v.Design.DesignId)), v => v.DateText, v => v.SiteName));
        VerificationSource.ExpandAll();
        if (keepVerification is { } vid) GroupedRows.Select(VerificationSource, VerificationRows, v => v.Verification.Id == vid);

        ShowRooms();

        Filters.ResultText = IsVerificationsView
            ? $"{ShownVerifications.Count} of {_allVerifications.Count.Plural("verification")}"
            : $"{sorted.Count} of {_all.Count.Plural("design")}";
        IsLoaded = true;
        OnPropertyChanged(nameof(HasNoDesigns));
        OnPropertyChanged(nameof(NoDesignsMatch));
        OnPropertyChanged(nameof(ScopeText));
        OnPropertyChanged(nameof(ShowRoomsHint));
    }

    /// <summary>The Rooms view: each shielded unit of the Site chip's site, with its newest design (any status) and that design's state.</summary>
    private void ShowRooms()
    {
        if (Filters.ValueOf(SiteKey) is not { } site)
        {
            Rooms = [];
        }
        else
        {
            var newest = _all.GroupBy(r => r.UnitId).ToDictionary(g => g.Key, g => g.OrderByDescending(r => r.Modified ?? DateTime.MinValue).First());
            Rooms = _shieldedUnits.Where(u => string.Equals(u.Site.Name?.Trim(), site, StringComparison.CurrentCultureIgnoreCase))
                .Select(u => new ShieldingRoomTile(u.Unit, newest.GetValueOrDefault(u.Unit.id ?? 0), OpenRoomCommand))
                .OrderBy(t => t.Room, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        OnPropertyChanged(nameof(Rooms));
        ShowRoomGroups();
    }

    private void ShowRoomGroups() =>
        RoomGroups.ReplaceAll(Rooms.GroupBy(t => Modalities.Normalize(t.Unit.Modality) ?? GroupedRows.NoValue)
            .OrderBy(g => Array.IndexOf(Modalities.All, g.Key) is var i && i < 0 ? int.MaxValue : i)
            .Select(g => FloorPlanGroup<ShieldingRoomTile>.Of(g.Key,
                $"{g.Count(t => t.Design is not null)} of {g.Count().Plural("room")} designed", g.ToList(), RoomColumns)));

    /// <summary>Selects the design with this id when it is shown; true when selected.</summary>
    public bool Select(int designId) => GroupedRows.Select(Source, Rows, r => r.DesignId == designId);

    // ------------------------------------------------------------------ row actions

    /// <summary>Enter or double-click: opens the design in the editor (SHD-02: Open Design is the row's action, not a second primary).</summary>
    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void Open()
    {
        if (SelectedRow is { } row) _page.OpenLensDesign(row);
    }

    /// <summary>The hand-off (S9): the design in the Site Workspace's Shielding tab, with a return chip to this page.</summary>
    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void OpenInSiteWorkspace()
    {
        if (SelectedRow is not { } row || !CanOpenSiteWorkspace) return;
        SiteWorkspaceNavigator.Open(SiteWorkspaceRequest.ShieldingDesign(row.SiteId, row.DesignId) with
        {
            ReturnLabel = $"Shielding · {ScopeText}"
        });
    }

    /// <summary>Shows the row's site with its units and designs (the page's site view), for work the lens does not offer.</summary>
    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void ShowInSiteView()
    {
        if (SelectedRow is { } row) _page.ShowInSiteView(row);
    }

    /// <summary>Opens the selected verification of the Verifications view.</summary>
    [RelayCommand(CanExecute = nameof(CanOpenVerification))]
    private void OpenVerification()
    {
        if (SelectedVerification is { } row) _page.OpenLensVerification(row);
    }

    private bool CanOpenVerification() => SelectedVerification is not null;

    /// <summary>A room tile's click: its design opens, or a room without one starts a new design (SHD-07).</summary>
    [RelayCommand]
    private void OpenRoom(ShieldingRoomTile? tile)
    {
        if (tile is null) return;
        if (tile.Design is { } design) _page.OpenLensDesign(design);
        else if (Rooms.Count > 0 && _shieldedUnits.FirstOrDefault(u => u.Unit.id == tile.Unit.id) is { Site: { } site })
            _page.NewDesignFor(site, tile.Unit);
    }

    /// <summary>
    /// New Design (Ctrl+N): the New Design dialog asks for the site and the room. The selected design's site and room are filled in;
    /// with no design selected, the Site chip's site (a site is never assumed when the chip is off).
    /// </summary>
    [RelayCommand]
    private void NewDesign()
    {
        if (!_page.IsLensOpen)
        {
            _page.NewDesignCommand.Execute(null);   // the site view: the selected unit's new design, or the dialog
            return;
        }

        if (SelectedRow is { } row) _page.ChooseRoomForNewDesign(row.Site, row.Unit);
        else _page.ChooseRoomForNewDesign(Filters.ValueOf(SiteKey));
    }

    /// <summary>The banner's Show them (SHD-09): turns the Needs review chip on.</summary>
    [RelayCommand]
    private void ShowNeedsReview()
    {
        Filters.ViewMode = DesignsMode;
        if (Filters.Chip(NeedsReviewKey) is { IsActive: false } chip) chip.IsActive = true;
    }

    [RelayCommand]
    private void ClearFilters() => Filters.ClearAll();

    public void Dispose() => Filters.Dispose();
}
