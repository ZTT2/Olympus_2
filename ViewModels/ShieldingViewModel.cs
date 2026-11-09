using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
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

    // Built by LoadSource() in the constructor.
    [ObservableProperty] private FlatTreeDataGridSource<Sites> _source = null!;
    [ObservableProperty] private FlatTreeDataGridSource<Units> _sourceUnit = null!;
    [ObservableProperty] private FlatTreeDataGridSource<ShieldingDesign> _sourceDesign = null!;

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

    public ShieldingViewModel()
    {
        Dialog = new DialogManager();
        Dialog.Register<ShieldingDesignEditorView, ShieldingDesignEditorViewModel>();
        Dialog.Register<ShieldingVerificationEditorView, ShieldingVerificationEditorViewModel>();
        Dialog.Register<ShieldingVerificationStartView, ShieldingVerificationStartViewModel>();
        Dialog.Register<DocumentViewerView, DocumentViewerViewModel>();
        Toast = new ToastManager();
        LoadSource();
    }

    public ObservableCollection<Sites> SiteList { get; private set; } = new();
    public ObservableCollection<Units> UnitList { get; private set; } = new();
    public ObservableCollection<ShieldingDesign> DesignList { get; } = new();

    /// <summary>The selected design's shielding verifications, newest first.</summary>
    public ObservableCollection<VerificationListRow> VerificationList { get; } = new();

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
            if (string.IsNullOrWhiteSpace(value))
            {
                Source.Filter(null);
                IsFiltering = false;
            }
            else
            {
                Source.Filter(x => Matches(x.Name, value) || Matches(x.Shortcode, value) ||
                                   Matches(x.FacilityName, value) || Matches(x.State, value));
                IsFiltering = true;
            }

            Source.RefreshFilter();
            NoSitesMatch = IsFiltering && !SiteList.Any(x => Matches(x.Name, value!) || Matches(x.Shortcode, value!) ||
                                                              Matches(x.FacilityName, value!) || Matches(x.State, value!));
            OnPropertyChanged();
        }
    }

    private Sites? SelectedSite => Source?.RowSelection?.SelectedItem;
    private Units? SelectedUnit => SourceUnit?.RowSelection?.SelectedItem;
    private ShieldingDesign? SelectedDesign => SourceDesign?.RowSelection?.SelectedItem;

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

    [RelayCommand]
    public void LoadSource()
    {
        try
        {
            var equipment = new EquipmentManager();
            SiteList = new ObservableCollection<Sites>(equipment.GetSites());
            UnitList = new ObservableCollection<Units>(equipment.GetUnits());
            _designCounts = new ShieldingManager().GetDesignCountsByUnit();
        }
        catch (Exception e)
        {
            Console.WriteLine($"[Olympus] Could not load shielding data: {e.Message}");
            SiteList = new ObservableCollection<Sites>();
            UnitList = new ObservableCollection<Units>();
            _designCounts = new Dictionary<int, int>();
        }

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
            .WithTemplateColumn<Units>("Model", new FuncDataTemplate<Units>((unit, _) => ModelCell(unit)))
            .WithTextColumn("Room", u => u.Room, o =>
            {
                o.CanUserResize = true;
                o.IsReadOnly = true;
                o.CanUserSortColumn = true;
            });

        DesignList.Clear();
        var designs = new FlatTreeDataGridSource<ShieldingDesign>(DesignList)
            .WithTextColumn("Design", d => d.Name, o =>
            {
                o.CanUserResize = true;
                o.IsReadOnly = true;
                o.CanUserSortColumn = true;
            })
            .WithTextColumn("Revision", d => d.RevisionDisplay, o =>
            {
                o.CanUserResize = true;
                o.IsReadOnly = true;
                o.CanUserSortColumn = true;
            });
        designs.Columns.Add(new TemplateColumn<ShieldingDesign>("Status",
            new FuncDataTemplate<ShieldingDesign>((design, _) =>
                StatusBadgeCell.Create(design?.Status, DesignStatusBadgeClass(design?.Status))), null!, null,
            new TemplateColumnOptions<ShieldingDesign>
            {
                CanUserResizeColumn = true,
                CanUserSortColumn = true,
                CompareAscending = (left, right) => string.Compare(left?.Status, right?.Status, StringComparison.CurrentCultureIgnoreCase),
                CompareDescending = (left, right) => string.Compare(right?.Status, left?.Status, StringComparison.CurrentCultureIgnoreCase)
            }));
        SourceDesign = designs
            .WithTextColumn("Modified", d => d.ModifiedDisplay, o =>
            {
                o.CanUserResize = true;
                o.IsReadOnly = true;
                o.CanUserSortColumn = true;
            });

        OnPropertyChanged(nameof(HasNoSites));

        if (!string.IsNullOrWhiteSpace(_siteFilterString))
            SiteFilterString = _siteFilterString;

        UpdateSelectedSite();

        Source.RowSelection!.SelectionChanged += (_, _) => UpdateSelectedSite();
        SourceUnit.RowSelection!.SelectionChanged += (_, _) => UpdateSelectedUnit();
        SourceDesign.RowSelection!.SelectionChanged += (_, _) => UpdateSelectedDesign();
    }

    private void ApplyUnitFilter()
    {
        var siteId = SelectedSite?.SiteID;
        if (siteId is null)
            SourceUnit.Filter(_ => false);
        else if (ShieldedModalitiesOnly)
            SourceUnit.Filter(u => u.SiteID == siteId && ShieldingOptions.IsShielded(u.Modality));
        else
            SourceUnit.Filter(u => u.SiteID == siteId);
        SourceUnit.RefreshFilter();

        var visible = siteId is null ? 0
            : UnitList.Count(u => u.SiteID == siteId && (!ShieldedModalitiesOnly || ShieldingOptions.IsShielded(u.Modality)));
        ShowEmptyUnits = siteId is not null && visible == 0;
        EmptyUnitsText = ShieldedModalitiesOnly
            ? "No shielded units at this site. Untick Shielded modalities to see all."
            : "No units at this site";
    }

    private void UpdateSelectedSite()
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

    /// <summary>Reloads the selected unit's designs in place (the designs grid updates automatically).</summary>
    private void RefreshDesigns()
    {
        SourceDesign.RowSelection?.Clear();
        DesignList.Clear();

        var unit = SelectedUnit;
        if (unit is not null)
        {
            try
            {
                foreach (var d in new ShieldingManager().GetDesignsForUnit(unit.id))
                    DesignList.Add(d);
            }
            catch (Exception e)
            {
                Console.WriteLine($"[Olympus] Could not load shielding designs: {e.Message}");
            }
        }

        UnitDesignCount = DesignList.Count;
        UpdateSelectedDesign();
    }

    private void UpdateSelectedDesign()
    {
        var summary = SelectedDesign;
        DesignSelected = summary != null;

        ShieldingDesign? design = null;
        if (summary is not null)
        {
            try { design = new ShieldingManager().GetDesign(summary.DesignID); }
            catch (Exception e) { Console.WriteLine($"[Olympus] Could not load design: {e.Message}"); }
        }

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
        RefreshVerifications(design?.DesignID);
    }

    private void RefreshVerifications(int? designId, int? select = null)
    {
        VerificationList.Clear();
        if (designId is { } id)
        {
            try
            {
                foreach (var v in ShieldingVerificationManager.GetForDesign(id))
                    VerificationList.Add(new VerificationListRow(v));
            }
            catch (Exception e)
            {
                Console.WriteLine($"[Olympus] Could not load shielding verifications: {e.Message}");
            }
        }

        SelectedVerification = VerificationList.FirstOrDefault(r => r.Verification.Id == select);
        OnPropertyChanged(nameof(HasVerifications));
        OnPropertyChanged(nameof(ShowNoVerificationsHint));
    }

    private void RefreshCountsAndDesigns()
    {
        try { _designCounts = new ShieldingManager().GetDesignCountsByUnit(); }
        catch (Exception e) { Console.WriteLine($"[Olympus] Could not count designs: {e.Message}"); }

        var site = SelectedSite;
        SiteDesignCount = site is null
            ? 0
            : UnitList.Where(u => u.SiteID == site.SiteID)
                .Sum(u => u.id is { } id && _designCounts.TryGetValue(id, out var c) ? c : 0);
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
                    try
                    {
                        new ShieldingManager().DeleteDesign(design.DesignID);
                        Toast.CreateToast("Shielding")
                            .WithContent("Shielding design deleted")
                            .DismissOnClick()
                            .ShowSuccess();
                    }
                    catch (Exception e)
                    {
                        Toast.CreateToast("Shielding")
                            .WithContent($"Could not delete the design: {e.Message}")
                            .DismissOnClick()
                            .Show();
                    }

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

        try
        {
            var data = ShieldingReportService.CreateData(site, unit, design);
            var path = await ExportService.SaveAsync(anchor, "Save Shielding Report",
                ExportService.DefaultFileName(site, unit, "Shielding Design", design.Revision, ".pdf"),
                ExportService.PdfFile,
                () => Task.Run(() => ShieldingReportService.GeneratePdf(data)));

            if (path is not null)
                Toast.CreateToast("Shielding report")
                    .WithContent($"Saved to {path}")
                    .DismissOnClick()
                    .ShowSuccess();
        }
        catch (Exception e)
        {
            Toast.CreateToast("Shielding report")
                .WithContent($"Could not create the report: {e.Message}")
                .DismissOnClick()
                .Show();
        }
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
        var design = new ShieldingManager().GetDesign(id)
            ?? throw new InvalidOperationException("The selected design no longer exists.");
        if (design.UnitID != unit.id) throw new InvalidOperationException("Select a design belonging to the current unit.");
        var data = ShieldingReportService.CreateData(site, unit, design);
        return CreateReportPreviewAsync($"{design.Name} ({design.RevisionDisplay})", () => ShieldingReportService.GeneratePdf(data));
    }

    internal Task<DocumentViewerViewModel?> CreateVerificationReportPreviewAsync()
    {
        if (SelectedSite is not { } site || SelectedUnit is not { } unit || SelectedDesign?.DesignID is not { } designId
            || SelectedVerification?.Verification.Id is not { } id) return Task.FromResult<DocumentViewerViewModel?>(null);
        var design = new ShieldingManager().GetDesign(designId)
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
                Console.WriteLine($"[Olympus] Could not remove temporary report {file}: {cleanupError.Message}");
            }
            throw;
        }
    }

    private async Task ShowReportPreview(Func<Task<DocumentViewerViewModel?>> create)
    {
        DocumentViewerViewModel? viewer = null;
        try
        {
            viewer = await create();
            if (viewer is null) return;
            Dialog.CreateDialog(viewer).Dismissible().Show();
            await viewer.LoadAsync();
        }
        catch (Exception e)
        {
            viewer?.Dispose();
            Toast.CreateToast("Shielding report").WithContent($"Could not open the report: {e.Message}").DismissOnClick().Show();
        }
    }

    [RelayCommand(CanExecute = nameof(VerificationSelected))]
    private async Task GenerateVerificationReport(Control? anchor)
    {
        if (SelectedSite is not { } site || SelectedUnit is not { } unit || LoadSelectedDesign() is not { } design
            || SelectedVerification?.Verification.Id is not { } id) return;
        try
        {
            var verification = ShieldingVerificationManager.Get(id)
                ?? throw new InvalidOperationException("The selected verification no longer exists.");
            if (verification.DesignId != design.DesignID || verification.UnitId != unit.id)
                throw new InvalidOperationException("Select a verification belonging to the current design and unit.");
            var data = ShieldingVerificationReportService.CreateData(site, unit, design, verification);
            var path = await ExportService.SaveAsync(anchor, "Save Shielding Verification Report",
                ExportService.DefaultFileName(site, unit, $"Shielding Verification {verification.Date:yyyy-MM-dd} ID {id}", verification.Version, ".pdf"),
                ExportService.PdfFile, () => Task.Run(() => ShieldingVerificationReportService.GeneratePdf(data)));
            if (path is not null)
                Toast.CreateToast("Shielding verification report").WithContent($"Saved to {path}").DismissOnClick().ShowSuccess();
        }
        catch (Exception e)
        {
            Toast.CreateToast("Shielding verification report").WithContent($"Could not create the report: {e.Message}").DismissOnClick().Show();
        }
    }

    [RelayCommand]
    private void NewVerification()
    {
        if (SelectedSite is not { } site || SelectedUnit is not { } unit || LoadSelectedDesign() is not { } design) return;
        if (design.Barriers.Count == 0)
        {
            Toast.CreateToast("Shielding verification")
                .WithContent("The design has no barriers to verify. Add barriers to the design first.")
                .DismissOnClick()
                .Show();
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
            Toast.CreateToast("Shielding verification")
                .WithContent("A signed verification can't be deleted; amend it instead.")
                .DismissOnClick()
                .Show();
            return;
        }

        Dialog.CreateDialog($"Delete the verification of {row.DateText}?",
                "Its points and results will be permanently removed. This can't be undone.")
            .WithPrimaryButton("Delete", () =>
                {
                    try
                    {
                        ShieldingVerificationManager.Delete(id);
                        Toast.CreateToast("Shielding verification").WithContent("Verification deleted").DismissOnClick().ShowSuccess();
                    }
                    catch (Exception e) when (e is InvalidOperationException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
                    {
                        Toast.CreateToast("Shielding verification").WithContent($"Could not delete it: {e.Message}").DismissOnClick().Show();
                    }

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
        try
        {
            return new ShieldingManager().GetDesign(summary.DesignID);
        }
        catch (Exception e)
        {
            Console.WriteLine($"[Olympus] Could not load design: {e.Message}");
            return null;
        }
    }

    private void OpenEditor(ShieldingEditorMode mode, Sites site, Units unit, ShieldingDesign? design, string successMessage)
    {
        var editor = new ShieldingDesignEditorViewModel(mode, site, unit, design, Dialog);
        Dialog.CreateDialog(editor)
            .Dismissible()
            .WithSuccessCallback(_ =>
            {
                RefreshCountsAndDesigns();
                Toast.CreateToast("Shielding")
                    .WithContent(successMessage)
                    .DismissOnClick()
                    .Show();
            })
            .Show();
    }
}

/// <summary>A shielding verification in the Shielding page's list: date, method, status and result.</summary>
public sealed class VerificationListRow
{
    public VerificationListRow(ShieldingVerification verification) => Verification = verification;

    public ShieldingVerification Verification { get; }
    public string DateText => Verification.DateDisplay;
    public string MethodText => Verification.IsCheckSource && !string.IsNullOrWhiteSpace(Verification.SourceNuclide)
        ? $"Check source · {Verification.SourceNuclide}"
        : Verification.IsXRay && Verification.XrayKvp is { } kvp ? $"X-ray beam · {kvp.ToString(CultureInfo.CurrentCulture)} kVp" : Verification.Method;
    public string StatusText => Verification.IsSigned
        ? $"Signed{(Verification.Version > 1 ? $" · v{Verification.Version.ToString(CultureInfo.CurrentCulture)}" : "")}"
        : Verification.Status;
    /// <summary>Draft shows the Neutral badge; Complete and Signed show the Accent badge.</summary>
    public bool StatusIsFinal => !string.Equals(Verification.Status, "Draft", StringComparison.OrdinalIgnoreCase);
    public string ResultText => Verification.Result ?? "—";
    public string? ResultReason => Verification.ResultReason;
    public Controls.FloorplanMarkerState State => VerificationText.StateFor(Verification.Result, Verification.Points.Count > 0 || Verification.Result is not null);
    public Avalonia.Media.IBrush ResultBrush => Controls.FloorplanMarkerRenderer.BrushFor(State);
    public string? Surveyor => Verification.Surveyor;
}
