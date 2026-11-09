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

    // ------------------------------------------------------------- points of contact

    /// <summary>The selected site's contacts, primary first.</summary>
    public ObservableCollection<SiteContact> Contacts { get; } = new();

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasContact), nameof(HasNoContact))]
    private SiteContact? _primaryContact;

    public bool HasContact => PrimaryContact is not null;
    public bool HasNoContact => FacilitySelected && PrimaryContact is null;

    [ObservableProperty] private string? _otherContactsText;

    private void LoadContacts(Sites? site)
    {
        Contacts.Clear();
        try
        {
            if (site?.SiteID is { } id)
                foreach (var c in SiteContacts.ForSite(id)) Contacts.Add(c);
        }
        catch (Exception e)
        {
            Console.WriteLine($"[Olympus] Could not load the site's contacts: {e.Message}");
        }

        PrimaryContact = Contacts.FirstOrDefault(c => c.IsPrimary) ?? Contacts.FirstOrDefault();
        OtherContactsText = Contacts.Count > 1 ? $"+{Contacts.Count - 1} more" : null;
        OnPropertyChanged(nameof(HasNoContact));
    }

    /// <summary>Shows the site's contacts (editable on the Equipment Manager, read-only for clients).</summary>
    [RelayCommand]
    private void ManageContacts()
    {
        if (Source.RowSelection?.SelectedItem is not { } site) return;
        var contacts = new SiteContactsViewModel(Dialog, site, IsReadOnly);
        Dialog.CreateDialog(contacts)
            .WithSuccessCallback(_ => LoadContacts(site))
            .Dismissible()
            .Show();
    }

    // ------------------------------------------------------------- exports

    /// <summary>The selected site's units as a spreadsheet (CSV opens in Excel).</summary>
    [RelayCommand]
    private async Task ExportUnitsCsv(Control? anchor)
    {
        if (Source.RowSelection?.SelectedItem is not { } site) return;
        var units = UnitList.Where(u => u.SiteID == site.SiteID).ToList();
        await ExportCsv(anchor, "Export units", $"{GlobalConfig.SafeFileName(site.Name, "Site")}_units.csv",
            () => CsvWriter.UnitList(units));
    }

    /// <summary>Every completed result for the selected site's units (or the selected unit), one row per result.</summary>
    [RelayCommand]
    private async Task ExportResultsCsv(Control? anchor)
    {
        if (Source.RowSelection?.SelectedItem is not { } site) return;
        var unit = SelectedUnitItem;
        var ids = unit?.id is { } one ? new List<int> { one } : UnitList.Where(u => u.SiteID == site.SiteID && u.id is not null).Select(u => u.id!.Value).ToList();
        var name = unit is null ? GlobalConfig.SafeFileName(site.Name, "Site") : GlobalConfig.SafeFileName(ExportService.UnitLabel(unit), "Unit");
        await ExportCsv(anchor, "Export test results", $"{name}_results.csv", () => CsvWriter.Results(ids));
    }

    private async Task ExportCsv(Control? anchor, string title, string fileName, Func<string> build)
    {
        try
        {
            // A byte-order mark lets Excel read accented names and units (µGy, °) correctly.
            var saved = await ExportService.SaveAsync(anchor, title, fileName, ExportService.CsvFile,
                () => Task.Run(() => System.Text.Encoding.UTF8.GetPreamble().Concat(System.Text.Encoding.UTF8.GetBytes(build())).ToArray()));
            if (saved is not null) Notify("Export", $"Saved {saved}");
        }
        catch (Exception e)
        {
            Notify("Export", $"Could not export: {e.Message}", false);
        }
    }

    // ------------------------------------------------------------- site visits

    /// <summary>The site whose visit plan comes back after each test (null when no visit is under way).</summary>
    private int? _visitSiteId;

    /// <summary>Opens today's visit plan for the selected site.</summary>
    [RelayCommand]
    private void PlanSiteVisit()
    {
        if (IsReadOnly || Source.RowSelection?.SelectedItem is not { } site) return;
        _visitSiteId = site.SiteID;
        ShowVisit(site);
    }

    private void ShowVisit(Sites site)
    {
        var visit = new SiteVisitViewModel(Dialog, site, unit =>
        {
            Reveal(unit.SiteID, unit.id, 1);
            if (Testing.NewTestCommand.CanExecute(null)) Testing.NewTestCommand.Execute(null);
        });
        Dialog.CreateDialog(visit).WithCancelCallback(() => { }).Dismissible().Show();
    }

    /// <summary>After a test during a visit, the plan comes back with what is left (or ends when nothing is).</summary>
    private void ContinueVisit()
    {
        if (_visitSiteId is not { } siteId || SiteList.FirstOrDefault(s => s.SiteID == siteId) is not { } site) return;
        if (SiteVisit.Plan(siteId, DateTime.Today).Count == 0)
        {
            _visitSiteId = null;
            Notify("Site visit", $"Every unit due at {site.Name} has been tested. Export the visit report from Plan Visit.");
            return;
        }

        Avalonia.Threading.Dispatcher.UIThread.Post(() => ShowVisit(site), Avalonia.Threading.DispatcherPriority.Background);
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

    // ------------------------------------------------------------- testing

    /// <summary>The selected unit's Testing, Performance and Reference Comparisons tabs.</summary>
    public UnitTestingViewModel Testing { get; }

    /// <summary>The selected unit's Images tab (saved image series).</summary>
    public UnitImagesViewModel Images { get; }

    /// <summary>The selected unit tab (Details, Testing, Performance, Reference Comparisons, Reports).</summary>
    [ObservableProperty] private int _selectedUnitTabIndex;

    partial void OnSelectedUnitTabIndexChanged(int value) => Testing.ActiveTab = value;

    /// <summary>After a test is saved: shows the unit's new last-tested date and status without reloading the list.</summary>
    private void RefreshSelectedUnitStatus()
    {
        if (SelectedUnitItem is not { id: { } id } unit) return;
        try
        {
            if (new EquipmentManager().GetUnit(id) is not { } fresh) return;
            unit.LastTested = fresh.LastTested;
            unit.CurrentStatus = fresh.CurrentStatus;
            SelectedUnitLastTestDate = unit.LastTested?.ToString("d", CultureInfo.CurrentCulture) ?? "Never";
            SelectedUnitCurrentTestStatus = unit.CurrentStatus;
            UpdateSelectedUnitDue(unit);
        }
        catch (Exception e)
        {
            Console.WriteLine($"[Olympus] Could not refresh the unit: {e.Message}");
        }
    }

    private void UpdateSelectedUnitDue(Units? unit)
    {
        if (unit is null)
        {
            SelectedUnitNextDue = null;
            SelectedUnitTestInterval = null;
            return;
        }

        try
        {
            var due = Olympus_2.Models.Testing.TestSchedule.Evaluate(unit, Olympus_2.Models.Testing.TestSchedule.GetIntervals(), DateTime.Today);
            SelectedUnitTestInterval = due.IntervalText;
            SelectedUnitNextDue = due.State switch
            {
                Olympus_2.Models.Testing.DueState.NotScheduled => "Not scheduled",
                Olympus_2.Models.Testing.DueState.NeverTested => "Now (never tested)",
                _ => $"{due.NextDueDisplay} · {due.StateText}"
            };
        }
        catch (Exception e)
        {
            Console.WriteLine($"[Olympus] Could not work out the unit's due date: {e.Message}");
            SelectedUnitNextDue = null;
            SelectedUnitTestInterval = null;
        }
    }

    /// <summary>Opens the summary of every unit of a modality at the selected site.</summary>
    [RelayCommand]
    private void ShowSiteSummary()
    {
        if (Source.RowSelection?.SelectedItem is not { } site) return;
        var units = UnitList.Where(u => u.SiteID == site.SiteID).ToList();
        var summary = new SiteSummaryViewModel(Dialog, site, units, SelectedUnitItem?.Modality);
        Dialog.CreateDialog(summary).Dismissible().Show();
    }

    private void UpdateSelectedUnit()
    {
        var unit = SourceUnit.RowSelection?.SelectedItem;
        UnitSelected = unit != null;
        SelectedUnitModality = unit?.Modality;
        SelectedUnitModel = unit?.Model;
        SelectedUnitMake = unit?.Make;
        SelectedUnitSerialNumber = unit?.SerialNumber;
        SelectedUnitModelNumber = unit?.ModelNumber;
        SelectedUnitLocalID = unit?.LocalID;
        SelectedUnitDepartment = unit?.Department;
        SelectedUnitLastTestDate = unit?.LastTested?.ToString("d", CultureInfo.CurrentCulture) ?? "Never";
        SelectedUnitCurrentTestStatus = unit?.CurrentStatus;
        UpdateSelectedUnitDue(unit);
        SelectedUnitNotes = unit?.Notes;
        SelectedUnitRoomNumber = unit?.Room;
        SelectedUnitOwner = unit?.Owner;
        SelectedUnitPhotopath = unit?.PhotoPath;
        UnitPhoto = ImageService.TryLoad(unit?.PhotoPath);
        LoadReportsAndDesigns(unit);
        Testing.Load(unit is not null && IsVisible(unit.SiteID) ? unit : null, Source.RowSelection?.SelectedItem);
        Images.Load(unit is not null && IsVisible(unit.SiteID) ? unit : null, Source.RowSelection?.SelectedItem);
    }

    // ------------------------------------------------------------- reports and shielding designs

    /// <summary>Report files attached to the selected unit (surveys, acceptance tests …).</summary>
    public ObservableCollection<UnitReport> Reports { get; } = new();
    public FlatTreeDataGridSource<UnitReport> ReportSource { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedReport), nameof(CanDeleteReport))]
    private UnitReport? _selectedReport;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowNoReports))] private int _reportCount;

    public bool HasSelectedReport => SelectedReport is not null;
    public bool CanDeleteReport => HasSelectedReport && CanEdit;
    public bool ShowNoReports => UnitSelected && ReportCount == 0;

    /// <summary>The selected unit's shielding designs.</summary>
    public ObservableCollection<ShieldingDesign> Designs { get; } = new();
    public FlatTreeDataGridSource<ShieldingDesign> DesignSource { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedDesign), nameof(SelectedDesignSummary))]
    private ShieldingDesign? _selectedDesign;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowNoDesigns))] private int _designCount;

    public bool HasSelectedDesign => SelectedDesign is not null;
    public bool ShowNoDesigns => UnitSelected && DesignCount == 0;

    public string SelectedDesignSummary => SelectedDesign is not { } d
        ? string.Empty
        : string.Join(" · ", new[]
        {
            d.DesignType, d.Status, d.Designer is { Length: > 0 } who ? $"Designed by {who}" : null,
            d.PatientsPerWeek is { } n ? $"{n.ToString("0.#", CultureInfo.CurrentCulture)} patients/week" : null
        }.Where(x => !string.IsNullOrWhiteSpace(x)));

    partial void OnUnitSelectedChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowNoReports));
        OnPropertyChanged(nameof(ShowNoDesigns));
    }

    private void LoadReportsAndDesigns(Units? unit)
    {
        Reports.Clear();
        Designs.Clear();
        if (unit?.id is { } unitId && IsVisible(unit.SiteID))
        {
            try
            {
                foreach (var r in new UnitReportManager().GetReports(unitId)) Reports.Add(r);
            }
            catch (Exception e)
            {
                Console.WriteLine($"[Olympus] Could not load reports: {e.Message}");
            }

            try
            {
                foreach (var d in new ShieldingManager().GetDesignsForUnit(unitId)) Designs.Add(d);
            }
            catch (Exception e)
            {
                Console.WriteLine($"[Olympus] Could not load shielding designs: {e.Message}");
            }
        }

        ReportCount = Reports.Count;
        DesignCount = Designs.Count;
        SelectedReport = null;
        SelectedDesign = null;
    }

    private Units? SelectedUnitItem => SourceUnit?.RowSelection?.SelectedItem;

    /// <summary>Opens the selected report's file in the document viewer.</summary>
    [RelayCommand]
    private void ViewReport()
    {
        if (SelectedReport is not { } report) return;
        if (report.ResolvedFile is not { } file)
        {
            Notify("Reports", "The report file could not be found.", success: false);
            return;
        }

        ShowDocument(report.Title ?? "Report", file);
    }

    [RelayCommand]
    private void AddReport()
    {
        if (IsReadOnly || SelectedUnitItem is not { id: not null } unit) return;
        var editor = new UnitReportEditorViewModel(Dialog, unit);
        Dialog.CreateDialog(editor)
            .Dismissible()
            .WithSuccessCallback(_ =>
            {
                LoadReportsAndDesigns(unit);
                Notify("Reports", "Report added");
            })
            .Show();
    }

    [RelayCommand]
    private void DeleteReport()
    {
        if (IsReadOnly || SelectedReport is not { } report || SelectedUnitItem is not { } unit) return;
        Dialog.CreateDialog($"Delete \"{report.Title}\"?", "The report and its file in Olympus will be permanently removed.")
            .WithPrimaryButton("Delete", () =>
                {
                    try
                    {
                        new UnitReportManager().DeleteReport(report);
                        Notify("Reports", "Report deleted");
                    }
                    catch (Exception e)
                    {
                        Notify("Reports", $"Could not delete the report: {e.Message}", success: false);
                    }

                    Dialog.Close(true);
                    LoadReportsAndDesigns(unit);
                },
                DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () => Dialog.Close(false))
            .Dismissible()
            .Show();
    }

    /// <summary>Creates the selected shielding design's PDF report and shows it in the document viewer.</summary>
    [RelayCommand]
    private async Task ViewDesignReport()
    {
        if (SelectedDesign?.DesignID is not { } designId || SelectedUnitItem is not { } unit ||
            Source.RowSelection?.SelectedItem is not { } site || !IsVisible(site.SiteID))
            return;

        try
        {
            var design = new ShieldingManager().GetDesign(designId)
                         ?? throw new InvalidOperationException("The design no longer exists.");
            var data = ShieldingReportService.CreateData(site, unit, design);
            var file = Path.Combine(Path.GetTempPath(), "Olympus", "Reports",
                ExportService.DefaultFileName(site, unit, "Shielding Design", design.Revision, ".pdf"));
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            var pdf = await Task.Run(() => ShieldingReportService.GeneratePdf(data));
            await File.WriteAllBytesAsync(file, pdf);
            ShowDocument($"{design.Name} ({design.RevisionDisplay})", file);
        }
        catch (Exception e)
        {
            Notify("Shielding designs", $"Could not create the design report: {e.Message}", success: false);
        }
    }

    private void ShowDocument(string title, string file)
    {
        var viewer = new DocumentViewerViewModel(Dialog, title, file);
        Dialog.CreateDialog(viewer).Dismissible().Show();
        _ = viewer.LoadAsync();
    }

    private void Notify(string title, string message, bool success = true)
    {
        var toast = Toast.CreateToast(title).WithContent(message).DismissOnClick();
        if (success) toast.ShowSuccess();
        else toast.Show();
    }

    [RelayCommand]
    private void AddNewUnit()
    {
        if (IsReadOnly || Source.RowSelection?.SelectedItem is not { } site) return;
        OpenUnitEditor(site, null);
    }

    [RelayCommand]
    private void EditSelectedUnit()
    {
        if (IsReadOnly || Source.RowSelection?.SelectedItem is not { } site ||
            SourceUnit.RowSelection?.SelectedItem is not { } unit) return;
        OpenUnitEditor(site, unit);
    }

    private void OpenUnitEditor(Sites site, Units? unit)
    {
        var editor = new UnitEditorViewModel(Dialog, site, unit);
        Dialog.CreateDialog(editor)
            .Dismissible()
            .WithSuccessCallback(_ =>
            {
                RefreshUnits();
                Notify("Unit Manager", unit is null ? "Unit added" : "Unit saved");
            })
            .Show();
    }

    [RelayCommand]
    private void DeleteSelectedUnit()
    {
        if (IsReadOnly) return;
        var unit = SourceUnit.RowSelection?.SelectedItem;
        if (unit is null) return;

        Dialog.CreateDialog("Delete the selected unit?", "WARNING: This action cannot be undone")
            .WithPrimaryButton("Delete", () =>
                {
                    // Previously this called DeleteSite(unit.id), which deleted the *site*
                    // whose ID happened to match the unit's ID.
                    try
                    {
                        new EquipmentManager().DeleteUnit(unit.id);
                    }
                    catch (InvalidOperationException e)
                    {
                        // A unit with signed tests or signed shielding verifications can't be deleted.
                        Toast.CreateToast("Unit Manager")
                            .WithContent(e.Message)
                            .DismissOnClick()
                            .Show();
                        Dialog.Close(false);
                        return;
                    }

                    Toast.CreateToast("Unit Manager")
                        .WithContent("Unit deleted successfully")
                        .DismissOnClick()
                        .ShowSuccess();

                    Dialog.Close(true);
                    RefreshUnits();
                },
                DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () =>
                Dialog.Close(false))
            .Dismissible()
            .Show();
    }

    /// <summary>Re-reads sites into the existing collection (the grid updates in place).</summary>
    private void RefreshSites()
    {
        try
        {
            var sites = new EquipmentManager().GetSites();
            SiteList.Clear();
            foreach (var site in sites.Where(s => IsVisible(s.SiteID)))
                SiteList.Add(site);
        }
        catch (Exception e)
        {
            Console.WriteLine($"[Olympus] Could not reload sites: {e.Message}");
        }

        UpdateSelectedSite();
    }

    /// <summary>Re-reads units in place so the selected site stays selected, then refreshes counts.</summary>
    private void RefreshUnits()
    {
        try
        {
            var units = new EquipmentManager().GetUnits();
            UnitList.Clear();
            foreach (var unit in units.Where(u => IsVisible(u.SiteID)))
                UnitList.Add(unit);
        }
        catch (Exception e)
        {
            Console.WriteLine($"[Olympus] Could not reload units: {e.Message}");
        }

        UpdateSelectedSite();
    }
}
