using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Controls.Models.TreeDataGrid;
using Avalonia.Controls.Templates;
using Avalonia.Data.Converters;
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
    /// <summary>The designs table: one flat row per design (its verifications are listed in the design summary).</summary>
    [ObservableProperty] private FlatTreeDataGridSource<ShieldingDocumentRow> _sourceDesign = null!;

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

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(SiteUnitCountText))]
    private int _siteUnitCount;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(SiteDesignCountText))]
    private int _siteDesignCount;

    /// <summary>The Units panel header's muted count ("4 shielded units").</summary>
    public string SiteUnitCountText => SiteUnitCount.Plural("shielded unit", "shielded units");

    /// <summary>The Designs panel header's muted count ("3 designs at this site").</summary>
    public string SiteDesignCountText => $"{SiteDesignCount.Plural("design", "designs")} at this site";

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowEmptyDesigns))]
    private int _unitDesignCount;

    // Selected design preview
    [ObservableProperty] private string? _designName;
    [ObservableProperty] private string? _designRevision;

    /// <summary>The design summary's revision line ("Revision 3").</summary>
    [ObservableProperty] private string? _designRevisionText;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(DesignIsApproved), nameof(DesignStatusText), nameof(DesignStatusTone))]
    private string? _designStatus;

    /// <summary>The design status is "Approved".</summary>
    public bool DesignIsApproved => IsApprovedStatus(DesignStatus);

    /// <summary>The design summary's status pill (SHD-04): the same word and tone as the designs list.</summary>
    public string DesignStatusText => ShieldingPills.DesignWord(DesignStatus);

    public string DesignStatusTone => ShieldingPills.DesignTone(DesignStatus);

    /// <summary>The "Approved" rule shared by the details pane and the designs grid.</summary>
    public static bool IsApprovedStatus(string? status) => string.Equals(status, "Approved", StringComparison.OrdinalIgnoreCase);

    /// <summary>Pill tone of a design status (SHD-04): Ok when approved, Info in review, otherwise Neutral.</summary>
    public static string DesignStatusBadgeClass(string? status) => ShieldingPills.DesignTone(status);
    [ObservableProperty] private string? _designType;
    [ObservableProperty] private string? _designDesigner;
    [ObservableProperty] private string? _designWorkloadDistribution;
    [ObservableProperty] private string? _designWorkload;
    [ObservableProperty] private string? _designModified;
    [ObservableProperty] private string? _designNotes;
    /// <summary>The selected design's barriers as shown: copies, with the corrected lead equivalent and its note where one applies.</summary>
    [ObservableProperty] private IReadOnlyList<LeadEquivalentDisplay> _designBarriers = Array.Empty<LeadEquivalentDisplay>();

    /// <summary>The design-goals panel, following the selected design's calculation method (NCRP 147 when none).</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(DesignGoalsTitle), nameof(DesignGoalsLine))]
    private DesignGoalSummary _designGoals = DesignGoalSummary.For(null);

    /// <summary>The site band's design-goals box title, sentence case ("Design goals (NCRP 147)").</summary>
    public string DesignGoalsTitle => DesignGoals.Title.StartsWith("DESIGN GOALS", StringComparison.Ordinal)
        ? "Design goals" + DesignGoals.Title["DESIGN GOALS".Length..]
        : DesignGoals.Title;

    /// <summary>The design-goals box's one line ("Controlled 0.1 mGy/wk · Uncontrolled 0.02 mGy/wk"); the note when there are no values.</summary>
    public string DesignGoalsLine => DesignGoals.ShowValues
        ? $"Controlled {GoalValue(DesignGoals.Controlled)} · Uncontrolled {GoalValue(DesignGoals.Uncontrolled)}"
        : DesignGoals.Hint;

    private static string? GoalValue(string? value) =>
        value is not null && value.StartsWith("P = ", StringComparison.Ordinal) ? value[4..] : value;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasDesignFloorplan))]
    private Avalonia.Media.Imaging.Bitmap? _designFloorplan;

    public bool HasDesignFloorplan => DesignFloorplan is not null;

    /// <summary>Show only units whose rooms need shielding: x-ray, fluoroscopy, CT, mammography, gamma camera and PET.</summary>
    [ObservableProperty] private bool _shieldedModalitiesOnly = true;

    private string _siteFilterString = string.Empty;
    private Dictionary<int, int> _designCounts = new();

    /// <summary>The modalities' standard test intervals (the units' Status column); null until read.</summary>
    private IReadOnlyDictionary<string, int>? _dueIntervals;

    /// <summary>The design to select once the designs list has reloaded (after the editor saved it).</summary>
    private int? _selectDesignAfterLoad;

    /// <summary>
    /// The design editor while a design is open: it fills the page in place of the site band and the three panes.
    /// Null shows the panes, with the same site, unit and design selected as when the editor opened.
    /// </summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsDesignEditorOpen))]
    private ShieldingDesignEditorViewModel? _designEditor;

    public bool IsDesignEditorOpen => DesignEditor is not null;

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
        Dialog.Register<ShieldingVerificationEditorView, ShieldingVerificationEditorViewModel>();
        Dialog.Register<ShieldingVerificationStartView, ShieldingVerificationStartViewModel>();
        Dialog.Register<ShieldingLeadEquivalentReviewView, ShieldingLeadEquivalentReviewViewModel>();
        Dialog.Register<ShieldingNewDesignView, ShieldingNewDesignViewModel>();
        Dialog.Register<ShieldingDuplicateDesignView, ShieldingDuplicateDesignViewModel>();
        Dialog.Register<ShieldingRevisionHistoryView, ShieldingRevisionHistoryViewModel>();
        Dialog.Register<ShieldingWallAssembliesView, ShieldingWallAssembliesViewModel>();
        Dialog.Register<ShieldingFloorplan3DView, ShieldingFloorplan3DViewModel>();
        Dialog.Register<DesignReturnToDraftView, DesignReturnToDraftViewModel>();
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

    /// <summary>A site is selected but no unit passes the unit filter: show the empty state over the units list.</summary>
    [ObservableProperty] private bool _showEmptyUnits;

    /// <summary>Text of the units empty state; mentions the Shielded modalities filter when it is on.</summary>
    [ObservableProperty] private string _emptyUnitsText = "No units at this site";

    private Sites? SelectedSite => Source?.RowSelection?.SelectedItem?.Item;
    private Units? SelectedUnit => SourceUnit?.RowSelection?.SelectedItem?.Item;

    private ShieldingDesign? SelectedDesign => SourceDesign?.RowSelection?.SelectedItem?.Design;

    partial void OnDesignBarriersChanged(IReadOnlyList<LeadEquivalentDisplay> value)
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

    // ------------------------------------------------------------- loading

    /// <summary>Reloads the sites, units and design counts. A failed reload keeps the rows and shows the banner.</summary>
    [RelayCommand]
    public void LoadSource()
    {
        _ = Loading.Run("the shielding data",
            () => (Sites: EquipmentManager.GetSites(), Units: EquipmentManager.GetUnits(),
                   Counts: ShieldingManager.GetDesignCountsByUnit(), Intervals: Olympus_2.Models.Testing.TestSchedule.GetIntervals()),
            data =>
            {
                var keepUnit = SelectedUnit?.id;
                SiteList.ReplaceAll(data.Sites);
                UnitList.ReplaceAll(data.Units);
                _designCounts = data.Counts;
                _dueIntervals = data.Intervals;

                OnPropertyChanged(nameof(HasNoSites));

                if (!string.IsNullOrWhiteSpace(_siteFilterString))
                    SiteFilterString = _siteFilterString;
                else
                    RebuildSites();

                // A reload keeps the selected site and unit when they are still listed.
                UpdateSelectedSite(keepUnit);
            });
        RefreshLeadEquivalentReview();
        LoadLens();
    }

    /// <summary>Builds the three grids once; <see cref="LoadSource"/> only replaces the rows behind them.</summary>
    private void BuildSources()
    {
        Source = GridColumns.Grouped(SiteGroups, "State / facility / site")
            .WithItemText<Sites, string>("Shortcode", s => s.Shortcode);

        // Units: the unit's name (make and model) takes the width left over, so nothing is clipped or scrolled sideways.
        var unitColumn = new TemplateColumn<GroupRow<Units>>("Unit",
            new FuncDataTemplate<GroupRow<Units>>((row, _) => UnitNameCell(row)), null!, TrimmedGridColumns.Share(),
            new TemplateColumnOptions<GroupRow<Units>>
            {
                CanUserResizeColumn = true,
                CanUserSortColumn = true,
                CompareAscending = (left, right) => string.Compare(left?.Label, right?.Label, StringComparison.CurrentCultureIgnoreCase),
                CompareDescending = (left, right) => string.Compare(right?.Label, left?.Label, StringComparison.CurrentCultureIgnoreCase)
            });
        SourceUnit = new HierarchicalTreeDataGridSource<GroupRow<Units>>(UnitGroups)
        {
            Columns = { new HierarchicalExpanderColumn<GroupRow<Units>>(unitColumn, row => row.Children) }
        }
            .WithItemText<Units, string>("Serial", u => u.SerialNumber)
            .WithItemText<Units, string>("Room", u => u.Room)
            .WithItemTemplate<Units>("Status", UnitStatusCell, UnitStatusText);

        // Designs: Design / Rev / Status / Verification / Modified, one row per design.
        var designs = new FlatTreeDataGridSource<ShieldingDocumentRow>(DesignRows);
        designs.Columns.Add(new TemplateColumn<ShieldingDocumentRow>("Design",
            new FuncDataTemplate<ShieldingDocumentRow>((row, _) => BoldCell(row?.Label)), null!, TrimmedGridColumns.Share(),
            new TemplateColumnOptions<ShieldingDocumentRow>
            {
                CanUserResizeColumn = true,
                CanUserSortColumn = true,
                CompareAscending = (left, right) => string.Compare(left?.Label, right?.Label, StringComparison.CurrentCultureIgnoreCase),
                CompareDescending = (left, right) => string.Compare(right?.Label, left?.Label, StringComparison.CurrentCultureIgnoreCase)
            }));
        designs.WithReadOnlyText("Rev", d => d.Design.Revision);
        designs.Columns.Add(new TemplateColumn<ShieldingDocumentRow>("Status",
            new FuncDataTemplate<ShieldingDocumentRow>((row, _) => StatusBadgeCell.Create(row?.Status, row?.StatusBadgeClass)), null!, null,
            new TemplateColumnOptions<ShieldingDocumentRow>
            {
                CanUserResizeColumn = true,
                CanUserSortColumn = true,
                CompareAscending = (left, right) => string.Compare(left?.Status, right?.Status, StringComparison.CurrentCultureIgnoreCase),
                CompareDescending = (left, right) => string.Compare(right?.Status, left?.Status, StringComparison.CurrentCultureIgnoreCase)
            }));
        designs.Columns.Add(new TemplateColumn<ShieldingDocumentRow>("Verification",
            new FuncDataTemplate<ShieldingDocumentRow>((row, _) => VerificationCell(row)), null!, null,
            new TemplateColumnOptions<ShieldingDocumentRow>
            {
                CanUserResizeColumn = true,
                CanUserSortColumn = true,
                CompareAscending = (left, right) => string.Compare(VerificationSortText(left), VerificationSortText(right), StringComparison.CurrentCultureIgnoreCase),
                CompareDescending = (left, right) => string.Compare(VerificationSortText(right), VerificationSortText(left), StringComparison.CurrentCultureIgnoreCase)
            }));
        SourceDesign = designs.WithReadOnlyText("Modified", d => d.DateText);

        UpdateSelectedSite();

        Source.RowSelection!.SelectionChanged += (_, _) => UpdateSelectedSite();
        SourceUnit.RowSelection!.SelectionChanged += (_, _) => UpdateSelectedUnit();
        SourceDesign.RowSelection!.SelectionChanged += (_, _) => UpdateSelectedDesign();
    }

    private void ApplyUnitFilter()
    {
        var siteId = SelectedSite?.SiteID;
        var shown = siteId is null
            ? new List<Units>()
            : UnitList.Where(u => u.SiteID == siteId && (!ShieldedModalitiesOnly || ShieldingOptions.IsShielded(u.Modality))).ToList();
        UnitGroups.ReplaceAll(GroupedRows.Build(shown, UnitName, u => Modalities.Normalize(u.Modality), order: Modalities.All));
        SourceUnit.ExpandAll();

        var visible = siteId is null ? 0
            : UnitList.Count(u => u.SiteID == siteId && (!ShieldedModalitiesOnly || ShieldingOptions.IsShielded(u.Modality)));
        ShowEmptyUnits = siteId is not null && visible == 0;
        EmptyUnitsText = ShieldedModalitiesOnly
            ? "No shielded units at this site. Untick Shielded modalities only to see all."
            : "No units at this site";
    }

    private void UpdateSelectedSite(int? keepUnitId = null)
    {
        var site = SelectedSite;
        FacilitySelected = site != null;
        OnPropertyChanged(nameof(SwitcherSite));
        if (site is null && !_rebuildingSites) IsSitePickerOpen = true;   // nothing to show in the site band
        ParentFacility = site?.FacilityName;
        Shortcode = site?.Shortcode;
        TestStatus = site?.CurrentTestStatus;
        SiteOwner = site?.Owner;
        SitePhoto = ImageService.TryLoad(site?.PhotoPath);
        LoadContact(site);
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
            // A design whose delete waits for its Undo time stays hidden (Services/PendingDeletes).
            var shown = PendingDeletes.Current.Visible(loaded.Designs, "ShieldingDesigns", d => d.DesignID).ToList();
            DesignList.ReplaceAll(shown);
            DesignRows.ReplaceAll(shown.Select(d => new ShieldingDocumentRow(d,
                d.DesignID is { } id && loaded.Verifications.TryGetValue(id, out var verifications) ? verifications : null)));
            UnitDesignCount = DesignList.Count;
            // Back from the editor after a save: the design it saved stays selected.
            if (_selectDesignAfterLoad is { } keep && DesignRows.FirstOrDefault(r => r.Design.DesignID == keep) is { } kept)
                SourceDesign.RowSelection!.SelectedIndex = new IndexPath(DesignRows.IndexOf(kept));
            _selectDesignAfterLoad = null;
            UpdateSelectedDesign();
        });
    }

    private void UpdateSelectedDesign()
    {
        DesignSelected = SelectedDesign != null;
        RefreshRadionuclideDataNotice();
        RefreshStaleDesignNotice();
        LoadDesignDetail();
        var select = _selectVerificationAfterLoad;
        _selectVerificationAfterLoad = null;
        RefreshVerifications(SelectedDesign?.DesignID, select);
    }

    /// <summary>
    /// Keeps <paramref name="verifications"/> on their design's row (after a load, a save, a signature or a delete), so
    /// the designs table's Verification column follows them. The rows themselves stay, and so does the selection.
    /// </summary>
    private void ShowVerificationRows(int designId, IReadOnlyList<ShieldingVerification> verifications)
    {
        var row = DesignRows.FirstOrDefault(r => r.Design.DesignID == designId);
        if (row is null || row.Children.Select(c => c.Key).SequenceEqual(verifications.Select(ShieldingDocumentRow.KeyOf))) return;
        row.ReplaceChildren(verifications);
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
            IsFloorplanLoading = false;
            Loading.Forget("the shielding design");
            return;
        }

        // The floor plan is decoded off the UI thread at the summary's size (and kept for the next visit), so arrowing
        // through designs stays instant (SHD-05); the summary shows a skeleton meanwhile.
        IsFloorplanLoading = true;
        _ = Loading.Run("the shielding design", () => ShieldingManager.GetDesign(designId) is { } design
                ? (Design: design, Barriers: BarriersForDisplay(design), Floorplan: FloorplanThumbnails.Get(design.FloorplanImagePath))
                : default,
            detail =>
            {
                IsFloorplanLoading = false;
                ShowDesign(detail.Design, detail.Barriers, detail.Floorplan);
            });
    }

    /// <summary>The summary's floor plan is being read (a skeleton shows in its place).</summary>
    [ObservableProperty] private bool _isFloorplanLoading;

    private void ShowDesign(ShieldingDesign? design, IReadOnlyList<LeadEquivalentDisplay>? barriers = null, Bitmap? floorplan = null)
    {
        DesignName = design?.Name;
        DesignRevision = design?.RevisionDisplay;
        DesignRevisionText = design?.Revision is { } revision ? $"Revision {revision.ToString(CultureInfo.CurrentCulture)}" : null;
        DesignStatus = design?.Status;
        DesignType = design?.DesignType;
        DesignDesigner = design?.Designer;
        DesignWorkloadDistribution = design?.WorkloadDistribution;
        DesignWorkload = design?.TotalWorkload is { } w
            ? w.ToString("0.##", CultureInfo.CurrentCulture) + " mA·min/wk"
            : null;
        DesignModified = design?.ModifiedDisplay;
        DesignNotes = design?.Notes;
        DesignFloorplan = design is null ? null : floorplan;
        DesignBarriers = design is null ? Array.Empty<LeadEquivalentDisplay>() : barriers ?? BarriersForDisplay(design);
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
        LoadLens();
    }

    // ------------------------------------------------------------- commands

    /// <summary>New Design in the site view: the selected unit's room; with no unit selected, the New Design dialog (site filled in).</summary>
    [RelayCommand]
    private void NewDesign()
    {
        if (SelectedSite is { } site && SelectedUnit is { } unit)
            OpenEditor(ShieldingEditorMode.Create, site, unit, null, "Shielding design created");
        else
            ChooseRoomForNewDesign(SelectedSite);
    }

    /// <summary>The New Design dialog shown last (for tests); null until one is shown.</summary>
    internal ShieldingNewDesignViewModel? NewDesignChooser { get; private set; }

    /// <summary>The New Design dialog: asks for the site and the room (filled in when given), then opens the design editor.</summary>
    internal void ChooseRoomForNewDesign(Sites? site, Units? unit = null)
    {
        NewDesignChooser = new ShieldingNewDesignViewModel(Dialog, SiteList, UnitList, site, unit, NewDesignFor);
        Dialog.CreateDialog(NewDesignChooser).Dismissible().Show();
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
        if (SelectedDesign is not { DesignID: { } id } design) return;

        Dialog.CreateDialog($"Delete \"{design.Name}\"?",
                "The design and all of its barriers will be removed. You can undo for 10 seconds.")
            .WithPrimaryButton("Delete", () =>
                {
                    Dialog.Close(true);
                    // A locked design or one with a signed verification can't be deleted: said now, not after the Undo time.
                    string? refusal = null;
                    if (!Try("Shielding", () => refusal = ShieldingManager.DesignDeleteRefusal(id), failure: "Could not delete the design.")) return;
                    if (refusal is not null)
                    {
                        NotifyUser("Shielding", refusal, success: false);
                        return;
                    }

                    DeleteWithUndo("Shielding", "ShieldingDesigns", id, $"design \"{design.Name}\"",
                        () => ShieldingManager.DeleteDesign(id), RefreshCountsAndDesigns, "Could not delete the design.", RefreshCountsAndDesigns);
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

    /// <summary>A unit's name in the units table: make and model ("Siemens Ysio Max").</summary>
    private static string UnitName(Units unit) => $"{unit.Make} {unit.Model}".Trim();

    /// <summary>First cell of the units table: the group bar for a modality, the unit's name in bold otherwise.</summary>
    private static Control UnitNameCell(GroupRow<Units>? row)
    {
        var cell = GroupHeaderCell.Create(row?.Label, row?.IsHeader == true);
        if (cell is TextBlock name) Embolden(name, row?.Label);
        return cell;
    }

    /// <summary>A bold, trimmed text cell with the full text in a tooltip (the design's name).</summary>
    private static Control BoldCell(string? text)
    {
        var cell = new TextBlock { Text = text ?? string.Empty, VerticalAlignment = VerticalAlignment.Center };
        Embolden(cell, text);
        return cell;
    }

    private static void Embolden(TextBlock cell, string? text)
    {
        cell.Classes.Add("RowTitle");
        cell.TextTrimming = TextTrimming.CharacterEllipsis;
        if (!string.IsNullOrWhiteSpace(text)) ToolTip.SetTip(cell, text);
    }

    /// <summary>The designs table's Verification chip; it follows the design's verifications as they are saved or deleted.</summary>
    private static Control VerificationCell(ShieldingDocumentRow? row)
    {
        var host = new ContentControl { VerticalAlignment = VerticalAlignment.Center };
        if (row is null) return host;

        void Show()
        {
            var summary = VerificationSummary(row.Children.Select(c => c.Verification!).ToList(), row.Design.Status);
            host.Content = StatusBadgeCell.Create(summary.Text, summary.BadgeClass, summary.ToolTip);
        }

        void Changed(object? sender, NotifyCollectionChangedEventArgs e) => Show();
        host.AttachedToVisualTree += (_, _) =>
        {
            row.Children.CollectionChanged -= Changed;
            row.Children.CollectionChanged += Changed;
            Show();
        };
        host.DetachedFromVisualTree += (_, _) => row.Children.CollectionChanged -= Changed;
        Show();
        return host;
    }

    private static string? VerificationSortText(ShieldingDocumentRow? row) =>
        row is null ? null : VerificationSummary(row.Children.Select(c => c.Verification!).ToList(), row.Design.Status).Text;

    /// <summary>
    /// A design's verification state from its verifications (newest first), as the designs tables show it (SHD-04): the latest
    /// verification decides ("Pass · 2026-09-28", "Fail · …"); none, or none with a result yet, is "Not verified" (warn once the design
    /// is approved).
    /// </summary>
    public static (string Text, string BadgeClass, string? ToolTip) VerificationSummary(IReadOnlyList<ShieldingVerification> newestFirst,
        string? designStatus = ShieldingManager.ApprovedStatus)
    {
        var pill = ShieldingPills.Latest(newestFirst, designStatus);
        return (pill.Text, pill.Tone, pill.Tip);
    }

    /// <summary>Pill tone of a verification result: Pass ok, Fail bad, Inconclusive and Incomplete warn, none neutral.</summary>
    public static string ResultBadgeClass(string? result) => ShieldingPills.ResultTone(result);

    /// <summary>A verification's status pill tone: Ok once complete or signed, Neutral while a draft.</summary>
    public static readonly IValueConverter FinalTone = new FuncValueConverter<bool, string>(final => final ? StatusBadgeCell.Ok : StatusBadgeCell.Neutral);

    /// <summary>The result chip of a verification row in the design summary.</summary>
    public static readonly IValueConverter VerificationResultChip = new FuncValueConverter<VerificationListRow?, Control?>(row =>
        row is null ? null : StatusBadgeCell.Create(row.Verification.Result ?? "No result yet",
            ResultBadgeClass(row.Verification.Result), row.ResultReason));

    private ShieldingDesign? LoadSelectedDesign()
    {
        if (SelectedDesign is not { } summary) return null;
        ShieldingDesign? design = null;
        return Try("Shielding", () => design = ShieldingManager.GetDesign(summary.DesignID), failure: "Could not load the design.")
            ? design
            : null;
    }

    /// <summary>
    /// Opens the design editor as the page's content (no dialog). Closing it shows the panes again with the same site,
    /// unit and design selected; after a save the designs and counts reload and the saved design is selected.
    /// </summary>
    private void OpenEditor(ShieldingEditorMode mode, Sites site, Units unit, ShieldingDesign? design, string successMessage)
    {
        var editor = new ShieldingDesignEditorViewModel(mode, site, unit, design, Dialog);
        editor.Closed = saved =>
        {
            if (ReferenceEquals(DesignEditor, editor)) DesignEditor = null;
            if (!saved) return;
            _selectDesignAfterLoad = editor.DesignId;
            RefreshCountsAndDesigns();
            NotifyUser("Shielding", successMessage);
        };
        editor.RevisionCreated = revisionId => OpenRevision(editor, site, unit, revisionId);
        editor.ReviewDecided = message =>   // Approve or Return with Comments in the header: the decided design opens again
        {
            _selectDesignAfterLoad = editor.DesignId;
            RefreshCountsAndDesigns();
            NotifyUser("Shielding", message);
            if (editor.DesignId is { } id && LoadDesign(id) is { } decided)
                OpenEditor(ShieldingEditorMode.View, site, unit, decided, successMessage);
        };
        DesignEditor = editor;
    }

    // ------------------------------------------------------------- units' due state (Status column)

    /// <summary>The unit's status chip in the units list (as in the Equipment Manager): up to date, N days overdue, due in N days.</summary>
    private Control UnitStatusCell(Units unit)
    {
        if (_dueIntervals is not { } intervals) return new TextBlock();
        var due = Olympus_2.Models.Testing.TestSchedule.Evaluate(unit, intervals, DateTime.Today);
        return StatusBadgeCell.Create(due.StateText, UnitStatusClass(due.State));
    }

    private string? UnitStatusText(Units unit) =>
        _dueIntervals is { } intervals ? Olympus_2.Models.Testing.TestSchedule.Evaluate(unit, intervals, DateTime.Today).StateText : null;

    /// <summary>The chip class of a due state, as on the Equipment Manager's units and the Dashboard.</summary>
    internal static string UnitStatusClass(Olympus_2.Models.Testing.DueState state) => state switch
    {
        Olympus_2.Models.Testing.DueState.Overdue or Olympus_2.Models.Testing.DueState.NeverTested => StatusBadgeCell.Fail,
        Olympus_2.Models.Testing.DueState.DueSoon => StatusBadgeCell.Warning,
        Olympus_2.Models.Testing.DueState.UpToDate => StatusBadgeCell.Pass,
        _ => StatusBadgeCell.Neutral
    };
}
