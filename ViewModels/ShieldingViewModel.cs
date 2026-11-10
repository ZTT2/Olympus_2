using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Controls.Models.TreeDataGrid;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;
using Olympus_2.Services;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Shielding page: pick a site, then a unit, then create / view / edit / delete the
/// shielding designs stored for that unit.
/// </summary>
public partial class ShieldingViewModel : PageViewModel
{
    [ObservableProperty] private DialogManager _dialog;
    [ObservableProperty] private ToastManager _toast;

    // Built by BuildSources() in the constructor.
    [ObservableProperty] private HierarchicalTreeDataGridSource<GroupRow<Sites>> _source = null!;
    [ObservableProperty] private HierarchicalTreeDataGridSource<GroupRow<Units>> _sourceUnit = null!;
    [ObservableProperty] private HierarchicalTreeDataGridSource<ShieldingDocumentRow> _sourceDesign = null!;

    // Selection state
    [ObservableProperty] private bool _facilitySelected;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowEmptyDesigns))]
    private bool _unitSelected;
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ViewDesignReportCommand))]
    private bool _designSelected;
    [ObservableProperty] private bool _isFiltering;

    // Selected site / unit summary
    [ObservableProperty] private string? _siteName = "No site selected";
    [ObservableProperty] private string? _siteAddress = "Select a site, then a unit, to work with its shielding designs.";
    [ObservableProperty] private string? _selectedUnitTitle;
    [ObservableProperty] private string? _selectedUnitModality;
    [ObservableProperty] private string? _selectedUnitRoom;
    [ObservableProperty] private string? _selectedUnitDepartment;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(SiteImageExists))]
    private Bitmap? _sitePhoto;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(UnitImageExists))]
    private Bitmap? _unitPhoto;

    /// <summary>The site / unit photo exists and loaded; otherwise the placeholder icon is shown.</summary>
    public bool SiteImageExists => SitePhoto is not null;
    public bool UnitImageExists => UnitPhoto is not null;

    [ObservableProperty] private int _siteUnitCount;
    [ObservableProperty] private int _siteDesignCount;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowEmptyDesigns))]
    private int _unitDesignCount;

    // Selected design preview
    [ObservableProperty] private string? _designName;
    [ObservableProperty] private string? _designRevision;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(DesignIsApproved))]
    private string? _designStatus;

    /// <summary>The design status is "Approved" (Accent badge); any other status shows the Neutral badge.</summary>
    public bool DesignIsApproved => IsApprovedStatus(DesignStatus);

    /// <summary>The "Approved" rule shared by the details pane and the designs grid.</summary>
    public static bool IsApprovedStatus(string? status) => string.Equals(status, "Approved", StringComparison.OrdinalIgnoreCase);

    /// <summary>Badge class of a design status: Accent when approved, otherwise Neutral.</summary>
    public static string DesignStatusBadgeClass(string? status) =>
        IsApprovedStatus(status) ? StatusBadgeCell.Accent : StatusBadgeCell.Neutral;
    [ObservableProperty] private string? _designType;
    [ObservableProperty] private string? _designDesigner;
    [ObservableProperty] private string? _designWorkloadDistribution;
    [ObservableProperty] private string? _designWorkload;
    [ObservableProperty] private string? _designModified;
    [ObservableProperty] private string? _designNotes;
    [ObservableProperty] private IReadOnlyList<ShieldingBarrier> _designBarriers = Array.Empty<ShieldingBarrier>();

    /// <summary>The design-goals panel, following the selected design's calculation method (NCRP 147 when none).</summary>
    [ObservableProperty] private DesignGoalSummary _designGoals = DesignGoalSummary.For(null);

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasDesignFloorplan))]
    private Avalonia.Media.Imaging.Bitmap? _designFloorplan;

    public bool HasDesignFloorplan => DesignFloorplan is not null;

    /// <summary>Show only units whose rooms need shielding: x-ray, fluoroscopy, CT, mammography, gamma camera and PET.</summary>
    [ObservableProperty] private bool _shieldedModalitiesOnly = true;

    private string _siteFilterString = string.Empty;
    private Dictionary<int, int> _designCounts = new();

    // What the lists below were last loaded for, so a failed load never leaves another parent's rows on screen.
    private int? _designsUnitId;
    private int? _detailDesignId;
    private int? _verificationsDesignId;

    protected override ToastManager? Toasts => Toast;

    public ShieldingViewModel()
    {
        _ = new WeakThemeSubscription<ShieldingViewModel>(this, page =>
        {
            foreach (var row in page.VerificationList) row.RefreshThemeBrushes();
        });
        Dialog = new DialogManager();
        Dialog.Register<ShieldingDesignEditorView, ShieldingDesignEditorViewModel>();
        Dialog.Register<ShieldingVerificationEditorView, ShieldingVerificationEditorViewModel>();
        Dialog.Register<ShieldingVerificationStartView, ShieldingVerificationStartViewModel>();
        Dialog.Register<DocumentViewerView, DocumentViewerViewModel>();
        Toast = new ToastManager();
        BuildSources();
        LoadSource();
    }

    public BulkObservableCollection<Sites> SiteList { get; } = new();
    public BulkObservableCollection<Units> UnitList { get; } = new();

    /// <summary>The sites grid's rows: State, then Facility, then the site (grouped list).</summary>
    public BulkObservableCollection<GroupRow<Sites>> SiteGroups { get; } = new();

    /// <summary>The units grid's rows: by modality, then the unit (grouped list).</summary>
    public BulkObservableCollection<GroupRow<Units>> UnitGroups { get; } = new();
    public BulkObservableCollection<ShieldingDesign> DesignList { get; } = new();

    /// <summary>The rows of the designs grid: each design of <see cref="DesignList"/>, its verifications under it.</summary>
    public BulkObservableCollection<ShieldingDocumentRow> DesignRows { get; } = new();

    /// <summary>True while the rows under a design are replaced, so the selection moving is not taken for the user choosing.</summary>
    private bool _syncingDesignRows;

    /// <summary>The selected design's shielding verifications, newest first.</summary>
    public BulkObservableCollection<VerificationListRow> VerificationList { get; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(VerificationSelected), nameof(CanDeleteVerification))]
    [NotifyCanExecuteChangedFor(nameof(OpenVerificationCommand), nameof(DeleteVerificationCommand), nameof(GenerateVerificationReportCommand))]
    [NotifyCanExecuteChangedFor(nameof(ViewVerificationReportCommand))]
    private VerificationListRow? _selectedVerification;

    public bool VerificationSelected => SelectedVerification is not null;
    public bool CanDeleteVerification => SelectedVerification is { Verification.IsSigned: false };
    public bool HasVerifications => VerificationList.Count > 0;

    /// <summary>The "no verifications yet" hint shows only when there are barriers to verify.</summary>
    public bool ShowNoVerificationsHint => HasDesignBarriers && !HasVerifications;

    public bool HasDesignBarriers => DesignBarriers.Count > 0;

    /// <summary>A unit is selected but has no designs yet: show the "create" empty state.</summary>
    public bool ShowEmptyDesigns => UnitSelected && UnitDesignCount == 0;

    /// <summary>The site filter matches no site: show the empty state over the sites list.</summary>
    [ObservableProperty] private bool _noSitesMatch;

    /// <summary>There are no sites at all (and no filter is hiding any): show the "no sites yet" empty state.</summary>
    public bool HasNoSites => SiteList.Count == 0 && !NoSitesMatch;

    partial void OnNoSitesMatchChanged(bool value) => OnPropertyChanged(nameof(HasNoSites));

    /// <summary>Clears the site filter text.</summary>
    [RelayCommand]
    private void ClearSiteFilter() => SiteFilterString = string.Empty;

    /// <summary>A site is selected but no unit passes the unit filter: show the empty state over the units list.</summary>
    [ObservableProperty] private bool _showEmptyUnits;

    /// <summary>Text of the units empty state; mentions the Shielded modalities filter when it is on.</summary>
    [ObservableProperty] private string _emptyUnitsText = "No units at this site";

    public string SiteFilterString
    {
        get => _siteFilterString;
        set
        {
            _siteFilterString = value ?? string.Empty;
            IsFiltering = !string.IsNullOrWhiteSpace(value);

            RebuildSites();
            NoSitesMatch = IsFiltering && !SiteList.Any(x => SiteMatchesFilter(x, value!));
            OnPropertyChanged();
        }
    }

    private Sites? SelectedSite => Source?.RowSelection?.SelectedItem?.Item;
    private Units? SelectedUnit => SourceUnit?.RowSelection?.SelectedItem?.Item;

    private static bool SiteMatchesFilter(Sites x, string filter) =>
        Matches(x.Name, filter) || Matches(x.Shortcode, filter) || Matches(x.FacilityName, filter) || Matches(x.State, filter);

    /// <summary>Rebuilds the sites grid from <see cref="SiteList"/> and the site filter, keeping the selected site when it is still listed.</summary>
    private void RebuildSites()
    {
        if (Source is null) return;
        var keep = SelectedSite?.SiteID;
        var filter = _siteFilterString;
        var sites = string.IsNullOrWhiteSpace(filter) ? SiteList.ToList() : SiteList.Where(x => SiteMatchesFilter(x, filter)).ToList();
        SiteGroups.ReplaceAll(GroupedRows.Build(sites, s => s.Name, s => s.State, s => s.FacilityName));
        Source.ExpandAll();
        if (keep is not null) GroupedRows.Select(Source, SiteGroups, s => s.SiteID == keep);
    }
    private ShieldingDesign? SelectedDesign => SourceDesign?.RowSelection?.SelectedItem?.Design;

    partial void OnDesignBarriersChanged(IReadOnlyList<ShieldingBarrier> value)
    {
        OnPropertyChanged(nameof(HasDesignBarriers));
        OnPropertyChanged(nameof(ShowNoVerificationsHint));
    }

    partial void OnShieldedModalitiesOnlyChanged(bool value)
    {
        if (SourceUnit is null) return;
        SourceUnit.RowSelection?.Clear();
        ApplyUnitFilter();
    }

    private static bool Matches(string? field, string filter) =>
        field?.Contains(filter, StringComparison.OrdinalIgnoreCase) == true;

    // ------------------------------------------------------------- loading

    /// <summary>Reloads the sites, units and design counts. A failed reload keeps the rows and shows the banner.</summary>
    [RelayCommand]
    public void LoadSource()
    {
        _ = Loading.Run("the shielding data",
            () => (Sites: EquipmentManager.GetSites(), Units: EquipmentManager.GetUnits(),
                   Counts: ShieldingManager.GetDesignCountsByUnit()),
            data =>
            {
                var keepUnit = SelectedUnit?.id;
                SiteList.ReplaceAll(data.Sites);
                UnitList.ReplaceAll(data.Units);
                _designCounts = data.Counts;

                OnPropertyChanged(nameof(HasNoSites));

                if (!string.IsNullOrWhiteSpace(_siteFilterString))
                    SiteFilterString = _siteFilterString;
                else
                    RebuildSites();

                // A reload keeps the selected site and unit when they are still listed.
                UpdateSelectedSite(keepUnit);
            });
    }

    /// <summary>Builds the three grids once; <see cref="LoadSource"/> only replaces the rows behind them.</summary>
    private void BuildSources()
    {
        Source = GridColumns.Grouped(SiteGroups, "State / facility / site")
            .WithItemText<Sites, string>("Shortcode", s => s.Shortcode);

        SourceUnit = GridColumns.Grouped(UnitGroups, "Modality / unit")
            .WithItemTemplate<Units>("Model", unit => ModelCell(unit), unit => unit.Model)
            .WithItemText<Units, string>("Room", u => u.Room);

        // Each shielding design with its shielding verifications under it.
        var documentColumn = new TemplateColumn<ShieldingDocumentRow>("Design / verification",
            new FuncDataTemplate<ShieldingDocumentRow>((row, _) => GroupHeaderCell.Create(row?.Label, isHeader: false)), null!, null,
            new TemplateColumnOptions<ShieldingDocumentRow>
            {
                CanUserResizeColumn = true,
                CanUserSortColumn = true,
                CompareAscending = (left, right) => string.Compare(left?.Label, right?.Label, StringComparison.CurrentCultureIgnoreCase),
                CompareDescending = (left, right) => string.Compare(right?.Label, left?.Label, StringComparison.CurrentCultureIgnoreCase)
            });
        var designs = new HierarchicalTreeDataGridSource<ShieldingDocumentRow>(DesignRows)
        {
            Columns = { new HierarchicalExpanderColumn<ShieldingDocumentRow>(documentColumn, row => row.Children) }
        }
            .WithReadOnlyText("Revision", d => d.Revision);
        designs.Columns.Add(new TemplateColumn<ShieldingDocumentRow>("Status",
            new FuncDataTemplate<ShieldingDocumentRow>((row, _) => StatusBadgeCell.Create(row?.Status, row?.StatusBadgeClass)), null!, null,
            new TemplateColumnOptions<ShieldingDocumentRow>
            {
                CanUserResizeColumn = true,
                CanUserSortColumn = true,
                CompareAscending = (left, right) => string.Compare(left?.Status, right?.Status, StringComparison.CurrentCultureIgnoreCase),
                CompareDescending = (left, right) => string.Compare(right?.Status, left?.Status, StringComparison.CurrentCultureIgnoreCase)
            }));
        SourceDesign = designs
            .WithReadOnlyText("Result", d => d.Result)
            .WithReadOnlyText("Modified / surveyed", d => d.DateText);

        UpdateSelectedSite();

        Source.RowSelection!.SelectionChanged += (_, _) => UpdateSelectedSite();
        SourceUnit.RowSelection!.SelectionChanged += (_, _) => UpdateSelectedUnit();
        SourceDesign.RowSelection!.SelectionChanged += (_, _) =>
        {
            if (!_syncingDesignRows) UpdateSelectedDesign();
        };
    }

    private void ApplyUnitFilter()
    {
        var siteId = SelectedSite?.SiteID;
        var shown = siteId is null
            ? new List<Units>()
            : UnitList.Where(u => u.SiteID == siteId && (!ShieldedModalitiesOnly || ShieldingOptions.IsShielded(u.Modality))).ToList();
        UnitGroups.ReplaceAll(GroupedRows.Build(shown, u => u.Make, u => Modalities.Normalize(u.Modality), order: Modalities.All));
        SourceUnit.ExpandAll();

        var visible = siteId is null ? 0
            : UnitList.Count(u => u.SiteID == siteId && (!ShieldedModalitiesOnly || ShieldingOptions.IsShielded(u.Modality)));
        ShowEmptyUnits = siteId is not null && visible == 0;
        EmptyUnitsText = ShieldedModalitiesOnly
            ? "No shielded units at this site. Untick Shielded modalities to see all."
            : "No units at this site";
    }

    private void UpdateSelectedSite(int? keepUnitId = null)
    {
        var site = SelectedSite;
        FacilitySelected = site != null;
        SitePhoto = ImageService.TryLoad(site?.PhotoPath);
        SiteName = site?.Name ?? "No site selected";
        SiteAddress = site is null
            ? "Select a site, then a unit, to work with its shielding designs."
            : string.Join(", ", new[] { site.AddressLine1, site.City, site.State }
                .Where(l => !string.IsNullOrWhiteSpace(l)));

        var units = site is null ? Array.Empty<Units>() : UnitList.Where(u => u.SiteID == site.SiteID).ToArray();
        SiteUnitCount = units.Count(u => ShieldingOptions.IsShielded(u.Modality));
        SiteDesignCount = units.Sum(u => u.id is { } id && _designCounts.TryGetValue(id, out var c) ? c : 0);

        SourceUnit.RowSelection?.Clear();
        ApplyUnitFilter();
        if (keepUnitId is not null) GroupedRows.Select(SourceUnit, UnitGroups, u => u.id == keepUnitId);
        UpdateSelectedUnit();
    }

    private void UpdateSelectedUnit()
    {
        var unit = SelectedUnit;
        UnitSelected = unit != null;
        UnitPhoto = ImageService.TryLoad(unit?.PhotoPath);
        SelectedUnitTitle = unit is null ? null : $"{unit.Make} {unit.Model}".Trim();
        SelectedUnitModality = unit?.Modality;
        SelectedUnitRoom = unit?.Room;
        SelectedUnitDepartment = unit?.Department;
        RefreshDesigns();
    }

    /// <summary>Reloads the selected unit's designs in place, each with its verifications under it.</summary>
    private void RefreshDesigns()
    {
        var unitId = SelectedUnit?.id;
        if (unitId != _designsUnitId)
        {
            // Another unit (or none): its designs must not stay on screen, nor what hangs off them.
            _designsUnitId = unitId;
            SourceDesign.RowSelection?.Clear();
            DesignList.Clear();
            DesignRows.Clear();
            UnitDesignCount = 0;
            UpdateSelectedDesign();
        }

        if (unitId is null)
        {
            Loading.Forget("the shielding designs");
            return;
        }

        _ = Loading.Run("the shielding designs", () =>
        {
            var designs = ShieldingManager.GetDesignsForUnit(unitId);
            return (Designs: designs, Verifications: ShieldingVerificationManager.GetForDesigns(designs.Select(d => d.DesignID)));
        }, loaded =>
        {
            SourceDesign.RowSelection?.Clear();
            DesignList.ReplaceAll(loaded.Designs);
            DesignRows.ReplaceAll(loaded.Designs.Select(d => new ShieldingDocumentRow(d,
                d.DesignID is { } id && loaded.Verifications.TryGetValue(id, out var verifications) ? verifications : null)));
            SourceDesign.ExpandAll();
            UnitDesignCount = DesignList.Count;
            UpdateSelectedDesign();
        });
    }

    private void UpdateSelectedDesign()
    {
        DesignSelected = SelectedDesign != null;
        LoadDesignDetail();
        // A verification row selected in the grid is also the one selected in the details pane.
        RefreshVerifications(SelectedDesign?.DesignID, SourceDesign?.RowSelection?.SelectedItem?.Verification?.Id);
    }

    /// <summary>
    /// Puts <paramref name="verifications"/> under their design in the grid (after a load, a save, a signature or
    /// a delete) and keeps the grid's selection on the same design or verification.
    /// </summary>
    private void ShowVerificationRows(int designId, IReadOnlyList<ShieldingVerification> verifications)
    {
        var index = DesignRows.ToList().FindIndex(r => r.Design.DesignID == designId);
        if (index < 0) return;
        var row = DesignRows[index];
        if (row.Children.Select(c => c.Key).SequenceEqual(verifications.Select(ShieldingDocumentRow.KeyOf))) return;

        var selected = SourceDesign.RowSelection?.SelectedItem;
        var inThisDesign = selected is not null && ReferenceEquals(selected.Design, row.Design);
        var keep = inThisDesign ? selected!.Verification?.Id : null;
        _syncingDesignRows = true;
        try
        {
            row.ReplaceChildren(verifications);
            SourceDesign.Expand(new IndexPath(index));
            if (!inThisDesign) return;
            var child = keep is null ? -1 : row.Children.ToList().FindIndex(c => c.Verification?.Id == keep);
            SourceDesign.RowSelection!.SelectedIndex = child < 0 ? new IndexPath(index) : new IndexPath(new[] { index, child });
        }
        finally
        {
            _syncingDesignRows = false;
        }
    }

    /// <summary>Loads the selected design's full record for the details pane.</summary>
    private void LoadDesignDetail()
    {
        var designId = SelectedDesign?.DesignID;
        if (designId != _detailDesignId)
        {
            _detailDesignId = designId;
            ShowDesign(null);
        }

        if (designId is null)
        {
            Loading.Forget("the shielding design");
            return;
        }

        _ = Loading.Run("the shielding design", () => ShieldingManager.GetDesign(designId), ShowDesign);
    }

    private void ShowDesign(ShieldingDesign? design)
    {
        DesignName = design?.Name;
        DesignRevision = design?.RevisionDisplay;
        DesignStatus = design?.Status;
        DesignType = design?.DesignType;
        DesignDesigner = design?.Designer;
        DesignWorkloadDistribution = design?.WorkloadDistribution;
        DesignWorkload = design?.TotalWorkload is { } w
            ? w.ToString("0.##", CultureInfo.CurrentCulture) + " mA·min/wk"
            : null;
        DesignModified = design?.ModifiedDisplay;
        DesignNotes = design?.Notes;
        DesignFloorplan = Olympus_2.Services.ImageService.TryLoad(design?.FloorplanImagePath);
        DesignBarriers = design?.Barriers ?? (IReadOnlyList<ShieldingBarrier>)Array.Empty<ShieldingBarrier>();
        DesignGoals = DesignGoalSummary.For(design?.CalculationMethod);
    }

    internal void RefreshVerifications(int? designId, int? select = null)
    {
        if (designId != _verificationsDesignId)
        {
            // Another design (or none): its verifications must not stay on screen.
            _verificationsDesignId = designId;
            VerificationList.Clear();
            SelectedVerification = null;
            NotifyVerificationsChanged();
        }

        if (designId is not { } id)
        {
            Loading.Forget("the shielding verifications");
            return;
        }

        // Retry runs apply later. `select` is what this call asked for; the user's own choice since then wins.
        var chosenAtCall = SelectedVerification?.Verification.Id;
        _ = Loading.Run("the shielding verifications", () => ShieldingVerificationManager.GetForDesign(id), verifications =>
        {
            var current = SelectedVerification?.Verification.Id;
            var keep = current != chosenAtCall ? current : select ?? current;
            var list = verifications.ToList();
            VerificationList.ReplaceAll(list.Select(v => new VerificationListRow(v)));
            ShowVerificationRows(id, list);
            SelectedVerification = VerificationList.FirstOrDefault(r => r.Verification.Id == keep);
            NotifyVerificationsChanged();
        });
    }

    private void NotifyVerificationsChanged()
    {
        OnPropertyChanged(nameof(HasVerifications));
        OnPropertyChanged(nameof(ShowNoVerificationsHint));
    }

    private void RefreshCountsAndDesigns()
    {
        _ = Loading.Run("the shielding design counts", () => ShieldingManager.GetDesignCountsByUnit(), counts =>
        {
            _designCounts = counts;
            var site = SelectedSite;
            SiteDesignCount = site is null
                ? 0
                : UnitList.Where(u => u.SiteID == site.SiteID)
                    .Sum(u => u.id is { } id && _designCounts.TryGetValue(id, out var c) ? c : 0);
        });
        RefreshDesigns();
    }

    // ------------------------------------------------------------- commands

    [RelayCommand]
    private void NewDesign()
    {
        if (SelectedSite is not { } site || SelectedUnit is not { } unit) return;
        OpenEditor(ShieldingEditorMode.Create, site, unit, null, "Shielding design created");
    }

    [RelayCommand]
    private void ViewDesign()
    {
        if (SelectedSite is not { } site || SelectedUnit is not { } unit || LoadSelectedDesign() is not { } design)
            return;
        OpenEditor(ShieldingEditorMode.View, site, unit, design, "Shielding design saved");
    }

    [RelayCommand]
    private void EditDesign()
    {
        if (SelectedSite is not { } site || SelectedUnit is not { } unit || LoadSelectedDesign() is not { } design)
            return;
        OpenEditor(ShieldingEditorMode.Edit, site, unit, design, "Shielding design saved");
    }

    [RelayCommand]
    private void DeleteDesign()
    {
        if (SelectedDesign is not { } design) return;

        Dialog.CreateDialog($"Delete \"{design.Name}\"?",
                "The design and all of its barriers will be permanently removed. This action cannot be undone.")
            .WithPrimaryButton("Delete", () =>
                {
                    Try("Shielding", () => ShieldingManager.DeleteDesign(design.DesignID),
                        "Shielding design deleted", "Could not delete the design.");

                    Dialog.Close(true);
                    RefreshCountsAndDesigns();
                },
                DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () => Dialog.Close(false))
            .Dismissible()
            .Show();
    }

    /// <summary>Generates the PDF shielding report for the selected (saved) design.</summary>
    [RelayCommand]
    private async Task GenerateReport(Control? anchor)
    {
        if (SelectedSite is not { } site || SelectedUnit is not { } unit || LoadSelectedDesign() is not { } design)
            return;

        await TryAsync("Shielding report", async () =>
        {
            var data = ShieldingReportService.CreateData(site, unit, design);
            var path = await ExportService.SaveAsync(anchor, "Save Shielding Report",
                ExportService.DefaultFileName(site, unit, "Shielding Design", design.Revision, ".pdf"),
                ExportService.PdfFile,
                () => Task.Run(() => ShieldingReportService.GeneratePdf(data)));

            if (path is not null)
                NotifyUser("Shielding report", $"Saved to {path}");
        }, failure: "Could not create the report.");
    }

    // ------------------------------------------------------------- verifications

    [RelayCommand(CanExecute = nameof(DesignSelected))]
    private Task ViewDesignReport() => ShowReportPreview(CreateDesignReportPreviewAsync);

    [RelayCommand(CanExecute = nameof(VerificationSelected))]
    private Task ViewVerificationReport() => ShowReportPreview(CreateVerificationReportPreviewAsync);

    internal Task<DocumentViewerViewModel?> CreateDesignReportPreviewAsync()
    {
        if (SelectedSite is not { } site || SelectedUnit is not { } unit || SelectedDesign?.DesignID is not { } id)
            return Task.FromResult<DocumentViewerViewModel?>(null);
        var design = ShieldingManager.GetDesign(id)
            ?? throw new InvalidOperationException("The selected design no longer exists.");
        if (design.UnitID != unit.id) throw new InvalidOperationException("Select a design belonging to the current unit.");
        var data = ShieldingReportService.CreateData(site, unit, design);
        return CreateReportPreviewAsync($"{design.Name} ({design.RevisionDisplay})", () => ShieldingReportService.GeneratePdf(data));
    }

    internal Task<DocumentViewerViewModel?> CreateVerificationReportPreviewAsync()
    {
        if (SelectedSite is not { } site || SelectedUnit is not { } unit || SelectedDesign?.DesignID is not { } designId
            || SelectedVerification?.Verification.Id is not { } id) return Task.FromResult<DocumentViewerViewModel?>(null);
        var design = ShieldingManager.GetDesign(designId)
            ?? throw new InvalidOperationException("The selected design no longer exists.");
        if (design.UnitID != unit.id) throw new InvalidOperationException("Select a design belonging to the current unit.");
        var verification = ShieldingVerificationManager.Get(id)
            ?? throw new InvalidOperationException("The selected verification no longer exists.");
        if (verification.DesignId != design.DesignID || verification.UnitId != unit.id)
            throw new InvalidOperationException("Select a verification belonging to the current design and unit.");
        var data = ShieldingVerificationReportService.CreateData(site, unit, design, verification);
        return CreateReportPreviewAsync($"Shielding verification · {verification.Date:d} · v{verification.Version}",
            () => ShieldingVerificationReportService.GeneratePdf(data));
    }

    private async Task<DocumentViewerViewModel?> CreateReportPreviewAsync(string title, Func<byte[]> generate)
    {
        var file = Path.Combine(Path.GetTempPath(), "Olympus", "Reports", $"shielding-preview-{Guid.NewGuid():N}.pdf");
        try
        {
            var pdf = await Task.Run(generate);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            await File.WriteAllBytesAsync(file, pdf);
            return new DocumentViewerViewModel(Dialog, title, file, ownsTemporaryFile: true);
        }
        catch
        {
            try { File.Delete(file); }
            catch (Exception cleanupError) when (cleanupError is IOException or UnauthorizedAccessException)
            {
                LogService.Warn($"ShieldingViewModel: could not remove temporary report {file}", cleanupError);
            }
            throw;
        }
    }

    private async Task ShowReportPreview(Func<Task<DocumentViewerViewModel?>> create)
    {
        DocumentViewerViewModel? viewer = null;
        if (!await TryAsync("Shielding report", async () =>
            {
                viewer = await create();
                if (viewer is null) return;
                Dialog.CreateDialog(viewer).Dismissible().Show();
                await viewer.LoadAsync();
            }, failure: "Could not open the report."))
            viewer?.Dispose();
    }

    [RelayCommand(CanExecute = nameof(VerificationSelected))]
    private async Task GenerateVerificationReport(Control? anchor)
    {
        if (SelectedSite is not { } site || SelectedUnit is not { } unit || LoadSelectedDesign() is not { } design
            || SelectedVerification?.Verification.Id is not { } id) return;
        await TryAsync("Shielding verification report", async () =>
        {
            var verification = ShieldingVerificationManager.Get(id)
                ?? throw new InvalidOperationException("The selected verification no longer exists.");
            if (verification.DesignId != design.DesignID || verification.UnitId != unit.id)
                throw new InvalidOperationException("Select a verification belonging to the current design and unit.");
            var data = ShieldingVerificationReportService.CreateData(site, unit, design, verification);
            var path = await ExportService.SaveAsync(anchor, "Save Shielding Verification Report",
                ExportService.DefaultFileName(site, unit, $"Shielding Verification {verification.Date.ToIsoDay()} ID {id}", verification.Version, ".pdf"),
                ExportService.PdfFile, () => Task.Run(() => ShieldingVerificationReportService.GeneratePdf(data)));
            if (path is not null)
                NotifyUser("Shielding verification report", $"Saved to {path}");
        }, failure: "Could not create the report.");
    }

    [RelayCommand]
    private void NewVerification()
    {
        if (SelectedSite is not { } site || SelectedUnit is not { } unit || LoadSelectedDesign() is not { } design) return;
        if (design.Barriers.Count == 0)
        {
            NotifyUser("Shielding verification", "The design has no barriers to verify. Add barriers to the design first.", false);
            return;
        }

        // Ask for the date and surveyor first; the full-page editor opens only after Start, and nothing is saved yet.
        var start = new ShieldingVerificationStartViewModel(Dialog, site.Name ?? "Unnamed site",
            SelectedUnitTitle ?? unit.Model ?? "Unit", design.Name ?? "Untitled design", design.Barriers.Count);
        Dialog.CreateDialog(start)
            .WithSuccessCallback(_ => OpenVerificationEditor(site, unit, design, null, editor =>
            {
                editor.Date = start.ChosenDate;
                editor.Surveyor = start.ChosenSurveyor;
            }))
            .Dismissible()
            .Show();
    }

    [RelayCommand(CanExecute = nameof(VerificationSelected))]
    private void OpenVerification()
    {
        if (SelectedSite is not { } site || SelectedUnit is not { } unit || LoadSelectedDesign() is not { } design
            || SelectedVerification?.Verification.Id is not { } id) return;
        if (ShieldingVerificationManager.Get(id) is { } verification)
            OpenVerificationEditor(site, unit, design, verification);
    }

    [RelayCommand(CanExecute = nameof(VerificationSelected))]
    private void DeleteVerification()
    {
        if (SelectedVerification is not { } row || row.Verification.Id is not { } id) return;
        if (row.Verification.IsSigned)
        {
            NotifyUser("Shielding verification", "A signed verification can't be deleted; amend it instead.", false);
            return;
        }

        Dialog.CreateDialog($"Delete the verification of {row.DateText}?",
                "Its points and results will be permanently removed. This can't be undone.")
            .WithPrimaryButton("Delete", () =>
                {
                    Try("Shielding verification", () => ShieldingVerificationManager.Delete(id),
                        "Verification deleted", "Could not delete the verification.");

                    Dialog.Close(true);
                    RefreshVerifications(SelectedDesign?.DesignID);
                },
                DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () => Dialog.Close(false))
            .Dismissible()
            .Show();
    }

    private void OpenVerificationEditor(Sites site, Units unit, ShieldingDesign design, ShieldingVerification? verification,
        Action<ShieldingVerificationEditorViewModel>? prepare = null)
    {
        var editor = new ShieldingVerificationEditorViewModel(Dialog, site, unit, design, verification);
        prepare?.Invoke(editor);
        Dialog.CreateDialog(editor)
            .WithSuccessCallback(_ => RefreshVerifications(design.DesignID, editor.Verification.Id))
            .Show();
    }

    /// <summary>Model name cell: full text in a tooltip, trimmed with an ellipsis when the column is narrow.</summary>
    private static Control ModelCell(Units? unit)
    {
        var text = new TextBlock
        {
            Text = unit?.Model,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center
        };
        ToolTip.SetTip(text, unit?.Model);
        return text;
    }

    private ShieldingDesign? LoadSelectedDesign()
    {
        if (SelectedDesign is not { } summary) return null;
        ShieldingDesign? design = null;
        return Try("Shielding", () => design = ShieldingManager.GetDesign(summary.DesignID), failure: "Could not load the design.")
            ? design
            : null;
    }

    private void OpenEditor(ShieldingEditorMode mode, Sites site, Units unit, ShieldingDesign? design, string successMessage)
    {
        var editor = new ShieldingDesignEditorViewModel(mode, site, unit, design, Dialog);
        Dialog.CreateDialog(editor)
            .Dismissible()
            .WithSuccessCallback(_ =>
            {
                RefreshCountsAndDesigns();
                NotifyUser("Shielding", successMessage);
            })
            .Show();
    }
}
