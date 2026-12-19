using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Controls.Models.TreeDataGrid;
using Avalonia.Controls.Templates;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Sites, their units and the selected unit's details. The Equipment Manager page edits everything;
/// <see cref="ClientReportViewerViewModel"/> reuses this read-only, limited to a client's sites.
/// </summary>
public partial class EquipmentManagerViewModel : PageViewModel
{
    [ObservableProperty] private int _cTCount;

    [ObservableProperty] private DialogManager _dialog;
    [ObservableProperty] private bool _facilitySelected;
    [ObservableProperty] private int _fluoroCArmCount;
    [ObservableProperty] private int _fluoroCathLabCount;
    [ObservableProperty] private int _fluoroMiniCArmCount;
    [ObservableProperty] private int _fluoroRoomCount;
    [ObservableProperty] private bool _isFiltering;
    [ObservableProperty] private bool _isUnitFiltering;
    [ObservableProperty] private int _mRICount;
    [ObservableProperty] private int _mammoMonitorCount;
    [ObservableProperty] private int _mammoRoomCount;
    [ObservableProperty] private int _mammoStereotacticCount;
    [ObservableProperty] private int _nMGammaCameraCount;
    [ObservableProperty] private int _nMPETCount;
    [ObservableProperty] private int _xRayCabinetCount;
    [ObservableProperty] private int _dentalIntraoralCount;
    [ObservableProperty] private int _dentalPanoramicCount;
    [ObservableProperty] private int _dentalCBCTCount;
    [ObservableProperty] private int _dEXACount;
    [ObservableProperty] private string? _parentFacility;

    [ObservableProperty]

    [NotifyPropertyChangedFor(nameof(UnitImageExists))]
    private Bitmap? _unitPhoto;

    [ObservableProperty] private string? _shortcode;
    [ObservableProperty] private string? _siteAddress;
    [ObservableProperty] private string? _siteOwner;
    private string _siteFilterString = string.Empty;
    [ObservableProperty] private string? _siteName = "No site selected";

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(SiteImageExists))]
    private Bitmap? _sitePhoto;

    // Source and SourceUnit are built by LoadSource() in the constructor.
    // Grouped lists: sites by state then facility, units by modality (glossary: grouped list).
    [ObservableProperty] private HierarchicalTreeDataGridSource<GroupRow<Sites>> _source = null!;

    [ObservableProperty] private HierarchicalTreeDataGridSource<GroupRow<Units>> _sourceUnit = null!;
    [ObservableProperty] private string? _testStatus;
    [ObservableProperty] private ToastManager _toast;
    [ObservableProperty] private int _totalUnitCount;
    [ObservableProperty] private int _ultrasoundCount;
    private string _unitFilterString = string.Empty;

    [ObservableProperty] private bool _unitSelected;

    /// <summary>
    /// True while the page shows the site picker (the sites list taking the page); false once a site is opened, when
    /// the page shows the site band, the units and the unit workspace. Going back to the picker keeps the selection.
    /// </summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsSiteOpen))]
    private bool _isSitePickerOpen = true;

    /// <summary>A site is open: the site band, units list and unit workspace are shown instead of the picker.</summary>
    public bool IsSiteOpen => !IsSitePickerOpen;
    [ObservableProperty] private int _xRayPortableCount;

    [ObservableProperty] private int _xRayRoomCount;

    public EquipmentManagerViewModel()
    {
        Dialog = new DialogManager();
        Dialog.Register<SiteEditorView, SiteEditorViewModel>();
        Dialog.Register<UnitEditorView, UnitEditorViewModel>();
        Dialog.Register<RetireUnitView, RetireUnitViewModel>();
        Dialog.Register<SpecSheetView, SpecSheetViewModel>();
        Dialog.Register<UnitReportEditorView, UnitReportEditorViewModel>();
        Dialog.Register<ServiceCallEditorView, ServiceCallEditorViewModel>();
        Dialog.Register<UnitComponentEditorView, UnitComponentEditorViewModel>();
        Dialog.Register<DocumentViewerView, DocumentViewerViewModel>();
        Dialog.Register<InteractiveReportView, InteractiveReportViewModel>();
        Dialog.Register<TestSessionEditorView, TestSessionEditorViewModel>();
        Dialog.Register<SiteSummaryView, SiteSummaryViewModel>();
        Dialog.Register<SignTestView, SignTestViewModel>();
        Dialog.Register<SignCheckView, SignCheckViewModel>();
        Dialog.Register<ReportEmailView, ReportEmailViewModel>();
        Dialog.Register<SiteContactsView, SiteContactsViewModel>();
        Dialog.Register<ImportSitesAndUnitsView, ImportSitesAndUnitsViewModel>();
        Dialog.Register<ClinicalProtocolEditorView, ClinicalProtocolEditorViewModel>();
        Dialog.Register<CopyProtocolsView, CopyProtocolsViewModel>();
        Dialog.Register<SiteAnnualExportView, SiteAnnualExportViewModel>();
        UnitTabDialogs.Register(Dialog);   // the rest the unit tabs open (Annual Protocol Review had none)
        Toast = new ToastManager();
        // A supervised trainee tests (D306): the rest of the page is read-only for it, its Testing tab is not.
        Testing = new UnitTestingViewModel(Dialog, IsReadOnly && !(IsTraineePage && ClientAccess.CanTest(GlobalConfig.currentUser)), NotifyUser);
        Testing.Changed += RefreshSelectedUnitStatus;
        Images = new UnitImagesViewModel(Dialog, IsReadOnly, NotifyUser);
        Testing.Changed += Images.Refresh;   // series added or unlinked in the testing dialog
        ReportsTab = new UnitReportsViewModel(Dialog, IsReadOnly, NotifyUser);
        ServiceLogTab = new UnitServiceLogViewModel(Dialog, IsReadOnly, NotifyUser);
        Components = new UnitComponentsViewModel(Dialog, IsReadOnly, NotifyUser);
        TasksTab = new Boards.UnitTasksViewModel(Dialog, IsReadOnly, NotifyUser);
        Protocols = new UnitProtocolsViewModel(Dialog, IsReadOnly, NotifyUser);
        DesignsTab = new UnitDesignsViewModel(Dialog, IsReadOnly, NotifyUser, () => VisibleSelectedSite);

        _pendingSync = new PendingSyncWatcher(ShowPendingSync, ["Sites", "Units"]);

        // Until the first load has worked the page is empty; a read-only page shows no site before then.
        ShowLoaded(IsReadOnly ? new HashSet<int>() : null, Array.Empty<Sites>(), Array.Empty<Units>());
        LoadSource();
    }

    protected override ToastManager? Toasts => Toast;

    /// <summary>
    /// True on the Client Report Viewer: nothing can be added, changed or deleted. (The data classes
    /// also refuse changes from client accounts.) Also for a trainee (D306), which may only test units on the Testing tab.
    /// </summary>
    public virtual bool IsReadOnly => IsTraineePage;

    /// <summary>The Equipment Manager opened by a trainee account (a supervised trainee's testing, D306).</summary>
    private bool IsTraineePage => GetType() == typeof(EquipmentManagerViewModel) && GlobalConfig.currentUser is { IsTrainee: true };

    public bool CanEdit => !IsReadOnly;

    /// <summary>The sites this page may show; null for every site.</summary>
    protected virtual IReadOnlySet<int>? VisibleSiteIds() => null;

    private IReadOnlySet<int>? _visibleSiteIds;   // null: every site

    private bool IsVisible(int? siteId) => _visibleSiteIds is null || (siteId is { } id && _visibleSiteIds.Contains(id));

    /* Site Subinfo */
    public BulkObservableCollection<Sites> SiteList { get; set; } = new();

    /// <summary>The rows of the sites grid: the sites shown (after the site filter) grouped by state, then facility.</summary>
    public BulkObservableCollection<GroupRow<Sites>> SiteGroups { get; private set; } = new();

    /// <summary>The rows of the units grid: the selected site's units shown (after the unit filter) grouped by modality.</summary>
    public BulkObservableCollection<GroupRow<Units>> UnitGroups { get; private set; } = new();

    // True while the grids' rows are rebuilt: the selection events that causes are handled once, afterwards.
    private bool _rebuilding;

    public bool HasSites => SiteList.Count > 0;
    public bool HasNoSites => SiteList.Count == 0;

    /// <summary>The selected site has no units at all (the empty state over the units grid).</summary>
    public bool SiteHasNoUnits => SelectedSite is { } site && UnitList.All(u => u.SiteID != site.SiteID);

    public string SiteFilterString
    {
        get => _siteFilterString;
        set
        {
            _siteFilterString = value ?? string.Empty;
            IsFiltering = HasSiteFilter;
            RebuildSiteGroups();
            OnPropertyChanged(nameof(NoSitesMatch));
            OnPropertyChanged();
        }
    }

    private static bool SiteMatchesFilter(Sites x, string filter) =>
        x.Name.ContainsText(filter) || x.Shortcode.ContainsText(filter) ||
        x.FacilityName.ContainsText(filter) || x.State.ContainsText(filter);

    private static bool UnitMatchesFilter(Units x, string filter) =>
        x.Modality.ContainsText(filter) || Modalities.Normalize(x.Modality).ContainsText(filter) || x.Make.ContainsText(filter) ||
        x.Model.ContainsText(filter) || x.SerialNumber.ContainsText(filter) ||
        x.LocalID.ContainsText(filter) || x.Room.ContainsText(filter);

    /// <summary>A site filter or state is set, sites exist, and none match (the "no match" state; never with HasNoSites).</summary>
    public bool NoSitesMatch => IsFiltering && SiteList.Count > 0 && !SiteList.Any(SiteIsShown);

    /// <summary>
    /// A unit filter is active, the selected site has units, and none match it. Worked out once per filter change (CRV-05), not on
    /// every read.
    /// </summary>
    public bool NoUnitsMatch { get; private set; }

    /// <summary>A page's own unit filter (the Client Report Viewer's chips): a unit it shows. Every unit by default.</summary>
    protected virtual bool UnitPassesPageFilter(Units unit) => true;

    /// <summary>The page's own unit filter is set (it counts as filtering, for the no-match state).</summary>
    protected virtual bool HasPageUnitFilter => false;

    /// <summary>Shows the units again after the page's own unit filter changed.</summary>
    protected void ReapplyUnitFilter() => ApplyUnitFilter();

    /* Unit Subinfo */
    public BulkObservableCollection<Units> UnitList { get; set; } = new();

    public string UnitFilterString
    {
        get => _unitFilterString;
        set
        {
            _unitFilterString = value ?? string.Empty;
            ApplyUnitFilter();
            OnPropertyChanged();
        }
    }

    public bool SiteImageExists => SitePhoto != null;
    public bool UnitImageExists => UnitPhoto != null;

    private Sites? SelectedSite => Source?.RowSelection?.SelectedItem?.Item;

    private int? SelectedSiteId => SelectedSite?.SiteID;

    private static string UnitLabel(Units u) => $"{u.Make} {u.Model}".Trim();

    /// <summary>
    /// Rebuilds the site picker's cards and the site selection model (the grouped rows behind them) from
    /// <see cref="SiteList"/>, the filter text and the state, keeping the selected site if it is still shown.
    /// </summary>
    private void RebuildSiteGroups()
    {
        var keep = SelectedSiteId;
        var shown = Picker.Rebuild(SiteList, SiteMatchesText);
        _rebuilding = true;
        try
        {
            SiteGroups.ReplaceAll(GroupedRows.Build(shown, s => s.Name, s => s.State, s => s.FacilityName));
            Source.ExpandAll();
            if (keep is not null) GroupedRows.Select(Source, SiteGroups, s => s.SiteID == keep);
        }
        finally
        {
            _rebuilding = false;
        }

        if (keep is not null && SelectedSiteId != keep) UpdateSelectedSite();
    }

    /// <summary>Selects the site with this id (clearing the selection when it is not shown); true when it was selected.</summary>
    public bool SelectSite(int? siteId) => GroupedRows.Select(Source, SiteGroups, s => siteId is not null && s.SiteID == siteId);

    /// <summary>Selects the unit with this id among the units shown; true when it was selected.</summary>
    public bool SelectUnit(int? unitId) => GroupedRows.Select(SourceUnit, UnitGroups, u => unitId is not null && u.id == unitId);

    /// <summary>Shows only the selected site's units (retired ones only with Show retired units), optionally narrowed by the unit filter text.</summary>
    private void ApplyUnitFilter()
    {
        var siteId = SelectedSiteId;
        var filter = _unitFilterString;

        var hasText = !string.IsNullOrWhiteSpace(filter);
        IsUnitFiltering = siteId is not null && (hasText || HasPageUnitFilter);
        bool Matches(Units x) => (!hasText || UnitMatchesFilter(x, filter)) && UnitPassesPageFilter(x);
        var shown = siteId is null
            ? new List<Units>()
            : UnitList.Where(x => x.SiteID == siteId && (ShowRetired || !x.IsRetired) && Matches(x)).ToList();
        NoUnitsMatch = IsUnitFiltering && UnitList.Any(u => u.SiteID == siteId) && !UnitList.Any(u => u.SiteID == siteId && Matches(u));

        var keep = SelectedUnitItem?.id;
        _rebuilding = true;
        try
        {
            UnitGroups.ReplaceAll(GroupedRows.Build(shown, UnitLabel, u => Modalities.Normalize(u.Modality), order: Modalities.All));
            SourceUnit.ExpandAll();
            if (keep is not null) GroupedRows.Select(SourceUnit, UnitGroups, u => u.id == keep);
        }
        finally
        {
            _rebuilding = false;
        }

        OnPropertyChanged(nameof(NoUnitsMatch));
        OnPropertyChanged(nameof(SiteHasRetiredUnits));
        if (keep is not null && SelectedUnitItem?.id != keep) UpdateSelectedUnit();
    }

    /// <summary>Opens the selected site (leaves the picker for the site band, units and unit workspace).</summary>
    [RelayCommand]
    private void OpenSelectedSite()
    {
        if (SelectedSite is null) return;
        IsSitePickerOpen = false;
    }

    /// <summary>Goes back to the site picker; the selected site and unit stay selected.</summary>
    [RelayCommand]
    private void ShowSitePicker() => IsSitePickerOpen = true;

    /// <summary>
    /// The site switcher of the site band: the selected site; choosing another site opens it (filters are cleared so
    /// it can be shown).
    /// </summary>
    public Sites? SwitcherSite
    {
        get => SelectedSite;
        set
        {
            if (value is null || value.SiteID == SelectedSiteId) return;
            Reveal(value.SiteID);
        }
    }

    [RelayCommand]
    private void ClearFilter() => ClearSiteFilter();

    /// <summary>Clears the site picker's filter text and state.</summary>
    [RelayCommand]
    private void ClearSiteFilter()
    {
        SelectedSiteState = null;
        SiteFilterString = "";
    }

    [RelayCommand]
    private void ClearUnitFilter()
    {
        UnitFilterString = "";
    }

    [RelayCommand]
    private void AddNewSite()
    {
        if (IsReadOnly) return;
        SiteEditorViewModel editor = new(Dialog, null);
        Dialog.CreateDialog(editor)
            .Dismissible()
            .WithSuccessCallback(vm =>
            {
                RefreshSites();
                NotifyUser("Site Manager", "Site added successfully");
            })
            .Show();
    }

    [RelayCommand]
    private void EditSelectedSite()
    {
        if (IsReadOnly) return;
        var site = SelectedSite;
        if (site is null) return;

        SiteEditorViewModel editor = new(Dialog, site);
        Dialog.CreateDialog(editor)
            .Dismissible()
            .WithSuccessCallback(vm =>
            {
                RefreshSites();
                NotifyUser("Site Manager", "Site edited successfully");
            })
            .Show();
    }

    [RelayCommand]
    private void DeleteSelectedSite()
    {
        if (IsReadOnly) return;
        var site = SelectedSite;
        if (site is null) return;

        Dialog.CreateDialog("Delete the selected site?", "The site is deleted with its contacts. You can undo for 10 seconds.")
            .WithPrimaryButton("Delete", () =>
                {
                    Dialog.Close(true);
                    // A site with units, dose reports or documents can't be deleted: said now, not after the Undo time.
                    string? refusal = null;
                    if (site.SiteID is not { } id || !Try("Site Manager", () => refusal = EquipmentManager.SiteDeleteRefusal(id), failure: "Could not delete the site."))
                        return;
                    if (refusal is not null)
                    {
                        NotifyUser("Site Manager", refusal, success: false);
                        return;
                    }

                    DeleteWithUndo("Site Manager", "Sites", id, $"site {site.Name}",
                        () => EquipmentManager.DeleteSite(id), RefreshSites, "Could not delete the site.");
                },
                DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () =>
                Dialog.Close(false))
            .Dismissible()
            .Show();
    }

    [RelayCommand]
    public void LoadSource()
    {
        // A failed reload keeps the sites and units already shown (apply is not called) and shows the banner.
        _ = Loading.Run("the sites and units", () =>
        {
            var visible = VisibleSiteIds();
            bool Show(int? siteId) => visible is null || (siteId is { } id && visible.Contains(id));
            var archived = SiteArchive.ForClient(visible);   // a client can still open the reports of its archived sites (Q75)
            return (Visible: visible,
                Sites: EquipmentManager.GetSites().Where(s => Show(s.SiteID)).Concat(archived.Sites).ToList(),
                Units: EquipmentManager.GetUnits().Where(u => Show(u.SiteID)).Concat(archived.Units).ToList(),
                Pending: _pendingSync.Load());
        }, loaded =>
        {
            _pendingSync.Use(loaded.Pending);
            // A record whose delete waits for its Undo time stays hidden (Services/PendingDeletes).
            ShowLoaded(loaded.Visible, PendingDeletes.Current.Visible(loaded.Sites, "Sites", s => s.SiteID).ToList(),
                PendingDeletes.Current.Visible(loaded.Units, "Units", u => u.id).ToList());
            ShowRegister();
            LoadDueIntervals();
            LoadRegisterExtras();
        });
    }

    private Dictionary<int, int>? _unitCounts;

    /// <summary>The site's number of units in <see cref="UnitList"/>, counted once per change of the list (the site grid's Units column).</summary>
    private int UnitCount(int? siteId)
    {
        _unitCounts ??= UnitList.Where(u => u.SiteID is not null).GroupBy(u => u.SiteID!.Value).ToDictionary(g => g.Key, g => g.Count());
        return siteId is { } id ? _unitCounts.GetValueOrDefault(id) : 0;
    }

    /// <summary>Shows freshly read sites and units: new grids over new lists, nothing selected, filters re-applied.</summary>
    private void ShowLoaded(IReadOnlySet<int>? visible, IReadOnlyList<Sites> sites, IReadOnlyList<Units> units)
    {
        _visibleSiteIds = visible;
        SiteList = new BulkObservableCollection<Sites>();
        SiteList.ReplaceAll(sites);
        OnPropertyChanged(nameof(SiteList));   // the site switcher lists them
        UnitList = new BulkObservableCollection<Units>();
        UnitList.ReplaceAll(units);
        _unitCounts = null;
        UnitList.CollectionChanged += (_, _) => _unitCounts = null;
        SiteGroups = new BulkObservableCollection<GroupRow<Sites>>();
        UnitGroups = new BulkObservableCollection<GroupRow<Units>>();

        SiteList.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(HasSites));
            OnPropertyChanged(nameof(HasNoSites));
            OnPropertyChanged(nameof(NoSitesMatch));
        };

        // The name columns take the width left over, so the site picker fills the page and the units' serial and
        // room sit at the right edge of their pane.
        Source = StretchedGrouped(SiteGroups, "State / facility / site", TrimmedGridColumns.Share(2))
            .WithItemText<Sites, string>("Shortcode", s => s.Shortcode)
            .WithItemTrimmedText<Sites>("Address", SiteAddressLine, TrimmedGridColumns.Share(2))
            .WithItemText<Sites, string>("Units", s => UnitCount(s.SiteID).ToString(CultureInfo.CurrentCulture));

        // The units list as in the approved sample: Unit, Serial, Room, Status, grouped by modality.
        SourceUnit = StretchedGrouped(UnitGroups, "Unit", TrimmedGridColumns.Share())
            .WithItemText<Units, string>("Serial", u => u.SerialNumber)
            .WithItemText<Units, string>("Room", u => u.Room)
            .WithItemTemplate<Units>("Status", UnitStatusCell, UnitStatusText);
        AddUnitColumns(SourceUnit);

        Source.RowSelection?.Clear();
        SourceUnit.RowSelection?.Clear();
        _unitFilterString = string.Empty;
        OnPropertyChanged(nameof(UnitFilterString));
        IsFiltering = HasSiteFilter;
        RebuildSiteGroups();

        UpdateSelectedSite();
        UpdateSelectedUnit();

        Source.RowSelection!.SelectionChanged += (_, _) => { if (!_rebuilding) UpdateSelectedSite(); };
        SourceUnit.RowSelection!.SelectionChanged += (_, _) => { if (!_rebuilding) UpdateSelectedUnit(); };
        OnPropertyChanged(nameof(HasSites));
        OnPropertyChanged(nameof(HasNoSites));
        OnPropertyChanged(nameof(NoSitesMatch));
        OnLoaded();
    }

    /// <summary>The site's street and city on one line, for the site picker.</summary>
    private static string SiteAddressLine(Sites s) =>
        string.Join(", ", new[] { s.AddressLine1, s.City }.Where(l => !string.IsNullOrWhiteSpace(l)));

    /// <summary>
    /// A grouped grid like <see cref="GridColumns.Grouped{T}"/>, but its first column (group headers, then each item's
    /// own text) takes <paramref name="width"/> instead of sizing to its content.
    /// </summary>
    internal static HierarchicalTreeDataGridSource<GroupRow<T>> StretchedGrouped<T>(IEnumerable<GroupRow<T>> rows, string header,
        GridLength width, double minWidth = 0, bool wrapItems = false) where T : class
    {
        var first = new TemplateColumn<GroupRow<T>>(header,
            new FuncDataTemplate<GroupRow<T>>((row, _) => Olympus_2.Controls.GroupHeaderCell.Create(row?.Label, row?.IsHeader == true, wrapItems)), null!, width,
            new TemplateColumnOptions<GroupRow<T>>
            {
                CanUserResizeColumn = true,
                CanUserSortColumn = true,
                MinWidth = new GridLength(Math.Max(minWidth, 30)),
                CompareAscending = (left, right) => string.Compare(left?.Label, right?.Label, StringComparison.CurrentCultureIgnoreCase),
                CompareDescending = (left, right) => string.Compare(right?.Label, left?.Label, StringComparison.CurrentCultureIgnoreCase)
            });
        return new HierarchicalTreeDataGridSource<GroupRow<T>>(rows)
        {
            Columns = { new HierarchicalExpanderColumn<GroupRow<T>>(first, row => row.Children) }
        };
    }

    /// <summary>A page's own columns after Status in the units list (the Client Report Viewer's Next due).</summary>
    protected virtual void AddUnitColumns(HierarchicalTreeDataGridSource<GroupRow<Units>> source) { }

    /// <summary>Called whenever freshly read sites have been shown (first load, reload, Retry).</summary>
    protected virtual void OnLoaded() { }

    private void UpdateSelectedSite()
    {
        var site = SelectedSite;
        FacilitySelected = site != null;
        OnPropertyChanged(nameof(SiteHasNoUnits));
        OnPropertyChanged(nameof(SwitcherSite));
        if (site is null) IsSitePickerOpen = true;   // nothing to show in the site band: back to the picker
        Shortcode = site?.Shortcode;
        TestStatus = site?.CurrentTestStatus;
        SiteName = site?.Name ?? "No site selected";
        ParentFacility = site?.FacilityName;
        SiteOwner = site?.Owner;
        BandAddress = site is null ? null : FullAddress(site);
        SiteAddress = site is null
            ? "Select a site from the list below to see its details."
            : string.Join(Environment.NewLine, new[]
            {
                site.AddressLine1,
                site.AddressLine2,
                $"{site.City}, {site.State} {site.ZIP}".Trim(' ', ',')
            }.Where(l => !string.IsNullOrWhiteSpace(l)));
        _ = ShowSitePhotoAsync(site?.PhotoPath);
        LoadContacts(site);

        // The selected unit stays selected when it is still among the site's units (a saved unit or site, A17-21); a unit of
        // another site is not, and the regroup deselects it. A re-read unit is a new object: its workspace is shown again.
        var before = SelectedUnitItem;
        ApplyUnitFilter();
        if (SelectedUnitItem is { } kept && !ReferenceEquals(kept, before)) UpdateSelectedUnit();

        var units = site is null
            ? Array.Empty<Units>()
            : UnitList.Where(u => u.SiteID == site.SiteID).ToArray();

        int Count(string modality) => units.Count(u => Modalities.Is(u.Modality, modality));

        TotalUnitCount = units.Length;
        XRayRoomCount = Count(Modalities.XRayRoom);
        XRayPortableCount = Count(Modalities.XRayPortable);
        FluoroRoomCount = Count(Modalities.FluoroRoom);
        FluoroCArmCount = Count(Modalities.FluoroCArm);
        FluoroMiniCArmCount = Count(Modalities.FluoroMiniCArm);
        FluoroCathLabCount = Count(Modalities.FluoroCathLab);
        CTCount = Count(Modalities.CT);
        MRICount = Count(Modalities.MRI);
        UltrasoundCount = Count(Modalities.Ultrasound);
        MammoRoomCount = Count(Modalities.MammoRoom);
        MammoStereotacticCount = Count(Modalities.MammoStereotactic);
        MammoMonitorCount = Count(Modalities.MammoMonitor);
        NMGammaCameraCount = Count(Modalities.NMGammaCamera);
        NMPETCount = Count(Modalities.NMPET);
        XRayCabinetCount = Count(Modalities.XRayCabinet);
        DentalIntraoralCount = Count(Modalities.DentalIntraoral);
        DentalPanoramicCount = Count(Modalities.DentalPanoramic);
        DentalCBCTCount = Count(Modalities.DentalCBCT);
        DEXACount = Count(Modalities.DEXA);
        OnSiteSelected(site);
    }

    private int _sitePhotoVersion;
    private CancellationTokenSource? _sitePhotoCancel;

    /// <summary>Shows the site's photo (none when it is missing or does not decode); a later selection's photo wins.</summary>
    private async Task ShowSitePhotoAsync(string? path)
    {
        var version = ++_sitePhotoVersion;
        _sitePhotoCancel?.Cancel();   // the earlier selection's decode is no longer wanted
        var cancel = _sitePhotoCancel = new CancellationTokenSource();
        var photo = await PhotoLoader.LoadAsync(path, PhotoWidth, cancel.Token);
        if (version == _sitePhotoVersion) SitePhoto = photo;
    }

    /// <summary>Called after the selected site changes (the Client Report Viewer loads the site's dose reports).</summary>
    protected virtual void OnSiteSelected(Sites? site)
    {
    }

    // ------------------------------------------------------------- jumping to a site or unit

    /// <summary>
    /// Selects a site and, optionally, one of its units and a unit tab (search results use this). Filters are cleared
    /// so the rows are visible, and the site is opened (the picker closes) when it could be selected.
    /// </summary>
    public void Reveal(int? siteId, int? unitId = null, int? unitTab = null)
    {
        if (siteId is null) return;
        if (SelectedSiteState is not null) SelectedSiteState = null;
        if (!string.IsNullOrEmpty(_siteFilterString)) SiteFilterString = string.Empty;
        SelectSite(siteId);
        // The Equipment Manager shows a unit's tests only (EQM-04): a site alone stays on the register.
        if (SelectedSiteId == siteId && !(UsesRegister && unitId is null)) IsSitePickerOpen = false;

        if (unitId is null) return;
        if (!string.IsNullOrEmpty(_unitFilterString)) UnitFilterString = string.Empty;
        if (!ShowRetired && UnitList.Any(u => u.id == unitId && u.IsRetired)) ShowRetired = true;   // a retired unit is shown to be selected
        SelectUnit(unitId);

        if (UsesRegister) SelectedUnitTabIndex = UnitTestingViewModel.TestingTab;   // the unit testing view shows Test Results
        else if (unitTab is { } tab) SelectedUnitTabIndex = tab;
    }
}
