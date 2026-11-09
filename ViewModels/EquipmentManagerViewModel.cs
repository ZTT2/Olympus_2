using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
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
    [ObservableProperty] private string? _parentFacility;

    [ObservableProperty] private string? _selectedUnitCurrentTestStatus;
    [ObservableProperty] private string? _selectedUnitDepartment;
    [ObservableProperty] private string? _selectedUnitLastTestDate;

    /// <summary>When the selected unit is next due for testing, and how far away that is.</summary>
    [ObservableProperty] private string? _selectedUnitNextDue;

    [ObservableProperty] private string? _selectedUnitTestInterval;
    [ObservableProperty] private string? _selectedUnitLocalID;
    [ObservableProperty] private string? _selectedUnitMake;

    [ObservableProperty] private string? _selectedUnitModality;
    [ObservableProperty] private string? _selectedUnitModel;
    [ObservableProperty] private string? _selectedUnitModelNumber;
    [ObservableProperty] private string? _selectedUnitNotes;
    [ObservableProperty] private string? _selectedUnitRoomNumber;
    [ObservableProperty] private string? _selectedUnitSerialNumber;
    [ObservableProperty] private string? _selectedUnitOwner;

    [ObservableProperty]
    private string? _selectedUnitPhotopath;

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
    [ObservableProperty] private FlatTreeDataGridSource<Sites> _source = null!;

    [ObservableProperty] private FlatTreeDataGridSource<Units> _sourceUnit = null!;
    [ObservableProperty] private string? _testStatus;
    [ObservableProperty] private ToastManager _toast;
    [ObservableProperty] private int _totalUnitCount;
    [ObservableProperty] private int _ultrasoundCount;
    private string _unitFilterString = string.Empty;

    [ObservableProperty] private bool _unitSelected;
    [ObservableProperty] private int _xRayPortableCount;

    [ObservableProperty] private int _xRayRoomCount;

    public EquipmentManagerViewModel()
    {
        Dialog = new DialogManager();
        Dialog.Register<AddSiteView, AddSiteViewModel>();
        Dialog.Register<EditSiteView, EditSiteViewModel>();
        Dialog.Register<UnitEditorView, UnitEditorViewModel>();
        Dialog.Register<UnitReportEditorView, UnitReportEditorViewModel>();
        Dialog.Register<DocumentViewerView, DocumentViewerViewModel>();
        Dialog.Register<TestSessionEditorView, TestSessionEditorViewModel>();
        Dialog.Register<SiteSummaryView, SiteSummaryViewModel>();
        Dialog.Register<SignTestView, SignTestViewModel>();
        Dialog.Register<SiteContactsView, SiteContactsViewModel>();
        Dialog.Register<SiteVisitView, SiteVisitViewModel>();
        Toast = new ToastManager();
        Testing = new UnitTestingViewModel(Dialog, IsReadOnly, Notify);
        Testing.Changed += RefreshSelectedUnitStatus;
        Testing.Changed += ContinueVisit;
        Images = new UnitImagesViewModel(Dialog, IsReadOnly, Notify);
        Testing.Changed += Images.Refresh;   // series added or unlinked in the testing dialog
        ReportSource = new FlatTreeDataGridSource<UnitReport>(Reports)
            .WithTextColumn("Date", r => r.ReportDateDisplay, o => { o.CanUserResize = true; o.IsReadOnly = true; o.CanUserSortColumn = true; })
            .WithTextColumn("Report", r => r.Title, o => { o.CanUserResize = true; o.IsReadOnly = true; o.CanUserSortColumn = true; })
            .WithTextColumn("Type", r => r.ReportType, o => { o.CanUserResize = true; o.IsReadOnly = true; o.CanUserSortColumn = true; })
            .WithTextColumn("File", r => r.FileType, o => { o.CanUserResize = true; o.IsReadOnly = true; o.CanUserSortColumn = true; });
        ReportSource.RowSelection!.SelectionChanged += (_, _) => SelectedReport = ReportSource.RowSelection?.SelectedItem;
        DesignSource = new FlatTreeDataGridSource<ShieldingDesign>(Designs)
            .WithTextColumn("Design", d => d.Name, o => { o.CanUserResize = true; o.IsReadOnly = true; o.CanUserSortColumn = true; })
            .WithTextColumn("Revision", d => d.RevisionDisplay, o => { o.CanUserResize = true; o.IsReadOnly = true; o.CanUserSortColumn = true; })
            .WithTextColumn("Type", d => d.DesignType, o => { o.CanUserResize = true; o.IsReadOnly = true; o.CanUserSortColumn = true; })
            .WithTextColumn("Status", d => d.Status, o => { o.CanUserResize = true; o.IsReadOnly = true; o.CanUserSortColumn = true; })
            .WithTextColumn("Updated", d => d.ModifiedDisplay, o => { o.CanUserResize = true; o.IsReadOnly = true; o.CanUserSortColumn = true; });
        DesignSource.RowSelection!.SelectionChanged += (_, _) => SelectedDesign = DesignSource.RowSelection?.SelectedItem;
        LoadSource();
    }

    /// <summary>
    /// True on the Client Report Viewer: nothing can be added, changed or deleted. (The data classes
    /// also refuse changes from client accounts.)
    /// </summary>
    public virtual bool IsReadOnly => false;

    public bool CanEdit => !IsReadOnly;

    /// <summary>The sites this page may show; null for every site.</summary>
    protected virtual IReadOnlySet<int>? VisibleSiteIds() => null;

    private IReadOnlySet<int>? _visibleSiteIds;

    private bool IsVisible(int? siteId) => _visibleSiteIds is null || (siteId is { } id && _visibleSiteIds.Contains(id));

    /* Site Subinfo */
    public ObservableCollection<Sites> SiteList { get; set; } = new();

    public bool HasSites => SiteList.Count > 0;
    public bool HasNoSites => SiteList.Count == 0;

    /// <summary>The selected site has no units at all (the empty state over the units grid).</summary>
    public bool SiteHasNoUnits => Source?.RowSelection?.SelectedItem is { } site && UnitList.All(u => u.SiteID != site.SiteID);

    public string SiteFilterString
    {
        get => _siteFilterString;
        set
        {
            _siteFilterString = value ?? string.Empty;
            if (string.IsNullOrWhiteSpace(value))
            {
                Source.Filter(null);
                IsFiltering = false;
            }
            else
            {
                Source.Filter(x => SiteMatchesFilter(x, value));
                IsFiltering = true;
            }

            Source.RefreshFilter();
            OnPropertyChanged(nameof(NoSitesMatch));
            OnPropertyChanged();
        }
    }

    private static bool SiteMatchesFilter(Sites x, string filter) =>
        Matches(x.Name, filter) || Matches(x.Shortcode, filter) ||
        Matches(x.FacilityName, filter) || Matches(x.State, filter);

    private static bool UnitMatchesFilter(Units x, string filter) =>
        Matches(x.Modality, filter) || Matches(x.Make, filter) ||
        Matches(x.Model, filter) || Matches(x.SerialNumber, filter) ||
        Matches(x.LocalID, filter) || Matches(x.Room, filter);

    /// <summary>A site filter is active, sites exist, and none match it (the "no match" state; never with HasNoSites).</summary>
    public bool NoSitesMatch => IsFiltering && SiteList.Count > 0 &&
                                !SiteList.Any(s => SiteMatchesFilter(s, _siteFilterString));

    /// <summary>A unit filter is active, the selected site has units, and none match it.</summary>
    public bool NoUnitsMatch => IsUnitFiltering && SelectedSiteId is { } siteId &&
                                UnitList.Any(u => u.SiteID == siteId) &&
                                !UnitList.Any(u => u.SiteID == siteId && UnitMatchesFilter(u, _unitFilterString));

    /* Unit Subinfo */
    public ObservableCollection<Units> UnitList { get; set; } = new();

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

    private int? SelectedSiteId => Source?.RowSelection?.SelectedItem?.SiteID;

    private static bool Matches(string? field, string filter) =>
        field?.Contains(filter, StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>Shows only the selected site's units, optionally narrowed by the unit filter text.</summary>
    private void ApplyUnitFilter()
    {
        var siteId = SelectedSiteId;
        var filter = _unitFilterString;

        if (siteId is null)
        {
            SourceUnit.Filter(_ => false);
            IsUnitFiltering = false;
        }
        else if (string.IsNullOrWhiteSpace(filter))
        {
            SourceUnit.Filter(x => x.SiteID == siteId);
            IsUnitFiltering = false;
        }
        else
        {
            SourceUnit.Filter(x => x.SiteID == siteId && UnitMatchesFilter(x, filter));
            IsUnitFiltering = true;
        }

        SourceUnit.RefreshFilter();
        OnPropertyChanged(nameof(NoUnitsMatch));
    }

    [RelayCommand]
    private void ClearFilter()
    {
        SiteFilterString = "";
    }

    [RelayCommand]
    private void ClearSiteFilter()
    {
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
        AddSiteViewModel addSiteVm = new(Dialog);
        Dialog.CreateDialog(addSiteVm)
            .Dismissible()
            .WithSuccessCallback(vm =>
            {
                RefreshSites();
                Toast.CreateToast("Site Manager")
                    .WithContent("Site added successfully")
                    .DismissOnClick()
                    .Show();
            })
            .WithCancelCallback(() =>
                Toast.CreateToast("Site Manager")
                    .WithContent("Site addition canceled")
                    .DismissOnClick()
                    .Show())
            .Show();
    }

    [RelayCommand]
    private void EditSelectedSite()
    {
        if (IsReadOnly) return;
        var site = Source.RowSelection?.SelectedItem;
        if (site is null) return;

        EditSiteViewModel editSiteVm = new(site, Dialog);
        Dialog.CreateDialog(editSiteVm)
            .Dismissible()
            .WithSuccessCallback(vm =>
            {
                RefreshSites();
                Toast.CreateToast("Site Manager")
                    .WithContent("Site edited successfully")
                    .DismissOnClick()
                    .Show();
            })
            .WithCancelCallback(() =>
                Toast.CreateToast("Site Manager")
                    .WithContent("Site edit canceled")
                    .DismissOnClick()
                    .Show())
            .Show();
    }

    [RelayCommand]
    private void DeleteSelectedSite()
    {
        if (IsReadOnly) return;
        var site = Source.RowSelection?.SelectedItem;
        if (site is null) return;

        Dialog.CreateDialog("Delete the selected site?", "WARNING: This action cannot be undone")
            .WithPrimaryButton("Delete", () =>
                {
                    try
                    {
                        new EquipmentManager().DeleteSite(site.SiteID);
                    }
                    catch (InvalidOperationException e)
                    {
                        Toast.CreateToast("Site Manager")
                            .WithContent(e.Message)
                            .DismissOnClick()
                            .Show();
                        Dialog.Close(false);
                        return;
                    }

                    Toast.CreateToast("Site Manager")
                        .WithContent("Site deleted successfully")
                        .DismissOnClick()
                        .ShowSuccess();

                    SiteList.Remove(site);
                    Source.RowSelection?.Clear();
                    Dialog.Close(true);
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
        var manager = new EquipmentManager();
        try
        {
            _visibleSiteIds = VisibleSiteIds();
            SiteList = new ObservableCollection<Sites>(manager.GetSites().Where(s => IsVisible(s.SiteID)));
            UnitList = new ObservableCollection<Units>(manager.GetUnits().Where(u => IsVisible(u.SiteID)));
        }
        catch (Exception e)
        {
            Console.WriteLine($"[Olympus] Could not load equipment: {e.Message}");
            SiteList = new ObservableCollection<Sites>();
            UnitList = new ObservableCollection<Units>();
        }

        SiteList.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(HasSites));
            OnPropertyChanged(nameof(HasNoSites));
            OnPropertyChanged(nameof(NoSitesMatch));
        };

        Source = new FlatTreeDataGridSource<Sites>(SiteList)
            .WithTextColumn("State", s => s.State, o =>
            {
                o.CanUserResize = true;
                o.IsReadOnly = true;
                o.CanUserSortColumn = true;
            })
            .WithTextColumn("Facility", s => s.FacilityName, o =>
            {
                o.CanUserResize = true;
                o.IsReadOnly = true;
                o.CanUserSortColumn = true;
            })
            .WithTextColumn("Site", s => s.Name, o =>
            {
                o.CanUserResize = true;
                o.IsReadOnly = true;
                o.CanUserSortColumn = true;
            })
            .WithTextColumn("Shortcode", s => s.Shortcode, o =>
            {
                o.CanUserResize = true;
                o.IsReadOnly = true;
                o.CanUserSortColumn = true;
            });

        SourceUnit = new FlatTreeDataGridSource<Units>(UnitList)
            .WithTextColumn("Modality", u => u.Modality, o =>
            {
                o.CanUserResize = true;
                o.IsReadOnly = true;
                o.CanUserSortColumn = true;
            })
            .WithTextColumn("Make", u => u.Make, o =>
            {
                o.CanUserResize = true;
                o.IsReadOnly = true;
                o.CanUserSortColumn = true;
            })
            .WithTextColumn("Model", u => u.Model, o =>
            {
                o.CanUserResize = true;
                o.IsReadOnly = true;
                o.CanUserSortColumn = true;
            })
            .WithTextColumn("Serial Number", u => u.SerialNumber, o =>
            {
                o.CanUserResize = true;
                o.IsReadOnly = true;
                o.CanUserSortColumn = true;
            });

        Source.RowSelection?.Clear();
        SourceUnit.RowSelection?.Clear();
        _unitFilterString = string.Empty;
        OnPropertyChanged(nameof(UnitFilterString));
        if (!string.IsNullOrWhiteSpace(_siteFilterString))
            SiteFilterString = _siteFilterString;

        UpdateSelectedSite();
        UpdateSelectedUnit();

        Source.RowSelection!.SelectionChanged += (_, _) => UpdateSelectedSite();
        SourceUnit.RowSelection!.SelectionChanged += (_, _) => UpdateSelectedUnit();
        OnPropertyChanged(nameof(HasSites));
        OnPropertyChanged(nameof(HasNoSites));
        OnPropertyChanged(nameof(NoSitesMatch));
    }

    private void UpdateSelectedSite()
    {
        var site = Source.RowSelection?.SelectedItem;
        FacilitySelected = site != null;
        OnPropertyChanged(nameof(SiteHasNoUnits));
        Shortcode = site?.Shortcode;
        TestStatus = site?.CurrentTestStatus;
        SiteName = site?.Name ?? "No site selected";
        ParentFacility = site?.FacilityName;
        SiteOwner = site?.Owner;
        SiteAddress = site is null
            ? "Select a site from the list below to see its details."
            : string.Join(Environment.NewLine, new[]
            {
                site.AddressLine1,
                site.AddressLine2,
                $"{site.City}, {site.State} {site.ZIP}".Trim(' ', ',')
            }.Where(l => !string.IsNullOrWhiteSpace(l)));
        SitePhoto = ImageService.TryLoad(site?.PhotoPath);
        LoadContacts(site);

        SourceUnit.RowSelection?.Clear();
        ApplyUnitFilter();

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
        OnSiteSelected(site);
    }

    /// <summary>Called after the selected site changes (the Client Report Viewer loads the site's dosimetry reports).</summary>
    protected virtual void OnSiteSelected(Sites? site)
    {
    }

    // ------------------------------------------------------------- jumping to a site or unit

    /// <summary>
    /// Selects a site and, optionally, one of its units and a unit tab (search results use this). Filters are cleared
    /// so the rows are visible.
    /// </summary>
    public void Reveal(int? siteId, int? unitId = null, int? unitTab = null)
    {
        if (siteId is null) return;
        if (!string.IsNullOrEmpty(_siteFilterString)) SiteFilterString = string.Empty;
        for (var i = 0; i < Source.Rows.Count; i++)
        {
            if (Source.Rows[i].Model is not Sites { } s || s.SiteID != siteId) continue;
            Source.RowSelection!.SelectedIndex = new IndexPath(i);
            break;
        }

        if (unitId is null) return;
        if (!string.IsNullOrEmpty(_unitFilterString)) UnitFilterString = string.Empty;
        for (var i = 0; i < SourceUnit.Rows.Count; i++)
        {
            if (SourceUnit.Rows[i].Model is not Units { } u || u.id != unitId) continue;
            SourceUnit.RowSelection!.SelectedIndex = new IndexPath(i);
            break;
        }

        if (unitTab is { } tab) SelectedUnitTabIndex = tab;
    }
}
