using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

public partial class ShieldingDesignEditorViewModel
{
    /// <summary>
    /// Set Scale and the PDF drawing import. The editor redraws its preview on
    /// <see cref="DrawingImportViewModel.Changed"/>.
    /// </summary>
    public DrawingImportViewModel DrawingImport { get; }

    partial void OnToolChanged(FloorplanTool value)
    {
        if (value == FloorplanTool.SetScale) return;
        DrawingImport.MeasuredScaleLength = null;
        DrawingImport.ScaleMessage = null;
    }

    /// <summary>The Tool hint reads <see cref="DrawingImportViewModel.IsScaleMeasured"/>: follow it.</summary>
    private void OnDrawingImportPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DrawingImportViewModel.IsScaleMeasured))
            OnPropertyChanged(nameof(ToolHint));
    }

    /// <summary>What the Insert tool places (see <see cref="FloorplanSymbols"/>).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ToolHint), nameof(InsertDisplay))]
    private string? _insertKind;

    /// <summary>Asset path of the image waiting to be placed.</summary>
    [ObservableProperty] private string? _insertImagePath;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedWall), nameof(SelectedZone), nameof(SelectedSource),
        nameof(IsWallSelected), nameof(IsZoneSelected), nameof(IsSourceSelected), nameof(IsNothingSelected),
        nameof(SelectedWallZoneChoice), nameof(SelectedWallDistanceDisplay), nameof(SelectedWallLengthDisplay),
        nameof(SelectedWallAreaDisplay), nameof(SelectedZoneGoalDisplay), nameof(SelectedSourceWorkloadDisplay),
        nameof(SelectedWallRequiredDisplay), nameof(SelectedWallAdditionalDisplay),
        nameof(SelectedElement), nameof(IsElementSelected), nameof(IsSymbolSelected), nameof(IsTextSelected),
        nameof(IsImageSelected), nameof(SelectedElementTitle), nameof(DeleteItemText),
        nameof(SelectedWallVerdict), nameof(HasSelectedWallVerdict), nameof(IsSelectedWallSufficient), nameof(IsSelectedWallNotEnough),
        nameof(SelectedZoneOccupancySuggestion), nameof(ShowZoneOccupancySuggestion), nameof(SelectedWallAssemblyText))]
    private object? _selectedFloorplanItem;

    [ObservableProperty] private bool _snapToGrid = true;
    [ObservableProperty] private bool _showDistances = true;

    /// <summary>Grid lines on the floorplan canvas (and in the PNG export). The report never shows them.</summary>
    [ObservableProperty] private bool _showGrid = true;

    /// <summary>Confirmation shown after an export (path of the saved file).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasInfoMessage))]
    private string? _infoMessage;

    public bool HasInfoMessage => !string.IsNullOrWhiteSpace(InfoMessage) && !HasValidationMessage;

    [ObservableProperty] private bool _isExporting;

    /// <summary>True when there is a drawing or traced image to export.</summary>
    public bool HasFloorplanContent => !Floorplan.IsEmpty || UnderlayImage is not null;

    private readonly Sites _site;
    private readonly Units _unit;

    /// <summary>The unit (room) the design is for.</summary>
    public int? UnitId => _unit.id;

    /// <summary>The editor frame's back path (SHD-03): "Site / Room · Modality / Design".</summary>
    public string PathText => string.Join(" / ", new[] { _site.Name?.Trim(), ShieldingLens.RoomUnit(_unit) }.Where(p => !string.IsNullOrWhiteSpace(p)));
    [ObservableProperty] private string? _cursorText;

    public ShieldingDesignEditorViewModel(ShieldingEditorMode mode, Sites site, Units unit,
        ShieldingDesign? design, DialogManager dialog)
    {
        _dialog = dialog;
        // An approved design is locked (D127): it opens read-only whatever was asked.
        IsLocked = IsStoredApproved(design);
        _mode = IsLocked && mode == ShieldingEditorMode.Edit ? ShieldingEditorMode.View : mode;
        _site = site;
        _unit = unit;
        UnitDisplay = $"{site.Name} · {unit.Modality} · {unit.Make} {unit.Model}" +
                      (string.IsNullOrWhiteSpace(unit.Room) ? "" : $" · Room {unit.Room}");

        _design = design ?? new ShieldingDesign { UnitID = unit.id };
        ChangedBanner = new RecordChangedBannerViewModel("ShieldingDesigns", design?.DesignID, ReloadFromDatabase);

        // The floorplan must exist before any barrier row is added: rows linked to a drawn wall
        // write their values back to it when they change.
        Floorplan = FloorplanModel.FromJson(design?.FloorplanData);

        // The CT and nuclear medicine inputs recalculate the barriers when they change, as they did when they were
        // the editor's own (the outside designer's record fields do not).
        MethodInputs = new ShieldingMethodInputsViewModel();
        MethodInputs.Changed += (_, _) => Recalculate();
        Workload = new RadiographicWorkloadViewModel();
        Workload.Changed += (_, _) => Recalculate();
        DrawingImport = new DrawingImportViewModel(
            isReadOnly: () => IsReadOnly,
            underlayWidth: () => Floorplan.UnderlayWidth,
            rescale: factor => Floorplan.Rescale(factor),
            showPage: page =>
            {
                UnderlayImage = page;
                _underlayChanged = true;
            },
            setTool: tool => Tool = tool,
            showError: message => ValidationMessage = message);
        DrawingImport.Changed += (_, _) => RefreshPreview();
        DrawingImport.PropertyChanged += OnDrawingImportPropertyChanged;

        Barriers.CollectionChanged += OnBarriersChanged;

        if (design is null)
        {
            RevisionText = 1.ToString(CultureInfo.CurrentCulture);
            Status = "Draft";
            DesignType = ShieldingOptions.DesignTypes[0];
            Designer = string.Join(" ", new[] { GlobalConfig.currentUser?.FirstName, GlobalConfig.currentUser?.LastName }
                .Where(s => !string.IsNullOrWhiteSpace(s)));
            Workload.WorkloadDistribution = DefaultDistributionFor(unit.Modality);
            CalculationMethod = ShieldingOptions.DefaultCalculationMethodFor(unit.Modality);
        }
        else ShowDesign(design);

        // Traced underlay and the stored image
        UnderlayImage = ImageService.TryLoad(Floorplan.UnderlayPath);
        _storedImage = ImageService.TryLoad(design?.FloorplanImagePath);

        _tracker = new FloorplanChangeTracker(Floorplan);
        _tracker.Changed += OnFloorplanChanged;
        RebuildZoneChoices();
        SyncBarriersFromFloorplan();
        UpdateRowLocks();
        Recalculate();
        RefreshPreview();
        MarkSaved();
        if (IsLocked) InfoMessage = ShieldingManager.LockMessage(design?.Status);
    }

    /// <summary>"Changed on another computer by …. Reload" while a saved design is open (3b W6).</summary>
    public RecordChangedBannerViewModel ChangedBanner { get; }

    /// <summary>Shows a stored design's fields and barrier rows (as the constructor opens it, and Reload).</summary>
    private void ShowDesign(ShieldingDesign design)
    {
        Name = design.Name;
        RevisionText = design.Revision?.ToString(CultureInfo.CurrentCulture);
        DesignType = design.DesignType;
        CalculationMethod = design.EffectiveCalculationMethod;
        Status = design.Status;
        Designer = design.Designer;
        // Shown rounded; the stored numbers stay as they are until their text changes (A17-07).
        Workload.ShowStored(design);
        Notes = design.Notes;
        MethodInputs.ShowStored(design);
        MethodInputs.CtKvpChoice = KvpLabel(design.CtKvp is { } ck && NcrpCtData.KvpValues.Contains(ck) ? ck : NcrpCtData.DefaultKvp);
        MethodInputs.NmHourlyCheck = design.NmHourlyCheck ?? true;
        MethodInputs.OutsideDesigner = design.OutsideDesigner;
        MethodInputs.OutsideCompany = design.OutsideCompany;
        MethodInputs.OutsideReportReference = design.OutsideReportReference;
        // Loading saved rows is not an edit: nothing is written back to the walls here.
        _suppressSync = true;
        try
        {
            Barriers.Clear();
            foreach (var b in design.Barriers)
            {
                var row = BarrierRowViewModel.From(b);
                row.CorrectionNote = LeadEquivalentReview.ForDisplay(design, b).Note;
                Barriers.Add(row);
            }
        }
        finally
        {
            _suppressSync = false;
        }
    }

    /// <summary>
    /// Reload (the banner): the design as it is now in the database; unsaved edits here are dropped. The drawing is the same
    /// object the canvas and the change tracker watch, so its contents are replaced, not the object.
    /// </summary>
    private void ReloadFromDatabase()
    {
        if (IsClosed || _design.DesignID is not { } id) return;
        ShieldingDesign? fresh = null;
        if (Attempt(() => fresh = ShieldingManager.GetDesign(id), "Could not reload the design.") is { } problem)
        {
            ValidationMessage = problem;
            return;
        }

        if (fresh is null) return;
        _design = fresh;
        ShowDesign(fresh);

        var plan = FloorplanModel.FromJson(fresh.FloorplanData);
        Floorplan.Walls.Clear();
        Floorplan.Zones.Clear();
        Floorplan.Items.Clear();
        Floorplan.Sources.Clear();
        foreach (var wall in plan.Walls) Floorplan.Walls.Add(wall);
        foreach (var zone in plan.Zones) Floorplan.Zones.Add(zone);
        foreach (var item in plan.Items) Floorplan.Items.Add(item);
        foreach (var source in plan.Sources) Floorplan.Sources.Add(source);
        Floorplan.GridSize = plan.GridSize;
        Floorplan.GridOpacity = plan.GridOpacity;
        Floorplan.OccupiedPointOffset = plan.OccupiedPointOffset;
        Floorplan.UnderlayPath = plan.UnderlayPath;
        Floorplan.UnderlayWidth = plan.UnderlayWidth;
        Floorplan.UnderlayOpacity = plan.UnderlayOpacity;
        var (oldUnderlay, oldStored) = (UnderlayImage, _storedImage);
        UnderlayImage = ImageService.TryLoad(Floorplan.UnderlayPath);
        _storedImage = ImageService.TryLoad(fresh.FloorplanImagePath);
        _underlayChanged = false;
        // The view shows the new pictures by now; the old ones go (unless the same bitmap was handed back).
        if (!ReferenceEquals(oldUnderlay, UnderlayImage)) oldUnderlay?.Dispose();
        if (!ReferenceEquals(oldStored, _storedImage)) oldStored?.Dispose();

        // Approved or archived since it was opened: shown read-only (a save is refused for it anyway).
        if (!IsLocked && IsStoredApproved(fresh))
        {
            Mode = ShieldingEditorMode.View;
            InfoMessage = ShieldingManager.LockMessage(fresh.Status);
        }

        RebuildZoneChoices();
        SyncBarriersFromFloorplan();
        UpdateRowLocks();
        Recalculate();
        RefreshPreview();
        ValidationMessage = null;
        MarkSaved();
    }

    public string UnitDisplay { get; }

    public FloorplanModel Floorplan { get; }

    public ObservableCollection<BarrierRowViewModel> Barriers { get; } = new();

    public BulkObservableCollection<ZoneChoice> ZoneChoices { get; } = new();

    /// <summary>The selected barrier's sources, ticked when included in its calculation.</summary>
    public BulkObservableCollection<SourceChoice> SelectedWallSourceChoices { get; } = new();

    /// <summary>The checklist only matters once there is more than one source.</summary>
    public bool ShowWallSourceChoices => IsWallSelected && Floorplan.Sources.Count > 1;

    public string SelectedWallSourcesDisplay => SelectedWall is { } w
        ? Floorplan.IncludedSources(w).Count is var k && k == Floorplan.Sources.Count
            ? $"All sources ({k})"
            : $"{k} of {Floorplan.Sources.Count} sources"
        : "—";

    /// <summary>The kind of source the Source tool adds, from the calculation method.</summary>
    public string NewSourceKind => ShieldingOptions.EffectiveCalculationMethod(CalculationMethod) switch
    {
        ShieldingOptions.MethodCt => FloorplanSourceKinds.CtIsocentre,
        ShieldingOptions.MethodNuclearMedicine => FloorplanSourceKinds.NmSourceLocation,
        _ => FloorplanSourceKinds.XrayTube
    };

    public string[] SourceKindNames { get; } = FloorplanSourceKinds.All.Select(FloorplanSourceKinds.DisplayName).ToArray();

    /// <summary>The selected source's kind, by display name.</summary>
    public string? SelectedSourceKindName
    {
        get => SelectedSource is { } s ? FloorplanSourceKinds.DisplayName(s.Kind) : null;
        set
        {
            var kind = FloorplanSourceKinds.All.FirstOrDefault(k => FloorplanSourceKinds.DisplayName(k) == value);
            if (SelectedSource is { } s && kind is not null && s.Kind != kind)
            {
                s.Kind = kind;
                OnPropertyChanged();
            }
        }
    }

    /// <summary>Several sources each carry their own workload; one source uses the design's.</summary>
    public bool HasSeveralSources => Floorplan.Sources.Count > 1;

    private void RebuildWallSourceChoices()
    {
        var wanted = SelectedWall is { } w
            ? Floorplan.Sources.Select(s => (s.Id, Label: Floorplan.SourceLabel(s), Included: Floorplan.IncludedSources(w).Contains(s))).ToList()
            : new List<(string Id, string Label, bool Included)>();
        if (wanted.SequenceEqual(SelectedWallSourceChoices.Select(c => (c.Id, c.Label, Included: c.IsIncluded))))
            return;

        SelectedWallSourceChoices.ReplaceAll(
            wanted.Select(w => new SourceChoice(w.Id, w.Label, w.Included, OnSourceChoiceToggled)));
    }

    private void OnSourceChoiceToggled(SourceChoice choice)
    {
        if (SelectedWall is not { } w || IsReadOnly) return;
        var ids = SelectedWallSourceChoices.Where(c => c.IsIncluded).Select(c => c.Id).ToList();
        if (ids.Count == 0)
        {
            // A barrier needs at least one source.
            choice.IsIncluded = true;
            return;
        }

        w.SourceIds = ids.Count == Floorplan.Sources.Count ? null : ids;
        OnPropertyChanged(nameof(SelectedWallSourcesDisplay));
    }

    public bool HasBarriers => Barriers.Count > 0;
    public string BarrierCountDisplay => Barriers.Count.Plural("barrier");

    public string[] DesignTypeOptions => ShieldingOptions.DesignTypes;
    public string[] CalculationMethodOptions => ShieldingOptions.CalculationMethods;

    /// <summary>The method picker only appears once there is more than one method to choose from.</summary>
    public bool ShowCalculationMethod => ShieldingOptions.CalculationMethods.Length > 1;
    public string[] StatusOptions => ShieldingOptions.Statuses;
    public string[] BarrierTypeOptions => ShieldingOptions.BarrierTypes;
    public string[] MaterialOptions => ShieldingOptions.Materials;
    public string[] AreaTypeOptions { get; } = { "Controlled", "Uncontrolled" };

    public bool IsReadOnly => Mode == ShieldingEditorMode.View;
    public bool IsEditable => !IsReadOnly;
    public bool IsViewMode => Mode == ShieldingEditorMode.View;
    public bool HasValidationMessage => !string.IsNullOrWhiteSpace(ValidationMessage);

    public bool HasFloorplanPreview => FloorplanPreview is not null;
    public bool HasUnderlay => UnderlayImage is not null;
    public bool CanRemoveFloorplanImage => IsEditable && (UnderlayImage is not null || _storedImage is not null);

    public string Title => Mode switch
    {
        ShieldingEditorMode.Create => "New Shielding Design",
        ShieldingEditorMode.Edit => "Edit Shielding Design",
        _ => string.IsNullOrWhiteSpace(Name) ? "Shielding Design" : Name!
    };

    public string Description => Mode switch
    {
        ShieldingEditorMode.View => "Read-only view. Select Edit to make changes.",
        // The header's "* required" legend says which fields are required (shown while editing).
        _ => "Describe the room's workload and each barrier to be shielded."
    };

    public string PrimaryButtonText => Mode == ShieldingEditorMode.Create ? "Create Design" : "Save";

    /// <summary>The footer's Cancel button: "Close" in View mode, where there is nothing to cancel.</summary>
    public string CancelButtonText => IsViewMode ? "Close" : "Cancel";

}
