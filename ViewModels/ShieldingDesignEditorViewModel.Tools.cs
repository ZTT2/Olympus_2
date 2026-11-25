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
    // ----------------------------------------------------- CAD tool state

    public bool IsSelectTool => Tool == FloorplanTool.Select;
    public bool IsWallTool => Tool == FloorplanTool.Wall;
    public bool IsDoorTool => Tool == FloorplanTool.Door;
    public bool IsWindowTool => Tool == FloorplanTool.Window;

    /// <summary>Barrier kinds for the barrier panel (Wall, Door, Window).</summary>
    public string[] WallKindOptions => WallKinds.All;

    /// <summary>Sets the grid / snap size (metres, invariant number) and turns snapping on.</summary>
    [RelayCommand]
    private void SetGridSize(string? metres)
    {
        if (!double.TryParse(metres, NumberStyles.Float, CultureInfo.InvariantCulture, out var g) || g <= 0) return;
        Floorplan.GridSize = g;
        SnapToGrid = true;
    }
    public bool IsZoneTool => Tool == FloorplanTool.Zone;
    public bool IsSourceTool => Tool == FloorplanTool.Source;
    public bool IsPanTool => Tool == FloorplanTool.Pan;
    public bool IsInsertTool => Tool == FloorplanTool.Insert;

    public string InsertDisplay => FloorplanSymbols.Get(InsertKind)?.Name ?? "Insert";

    /// <summary>
    /// The Symbols menu, built from the <see cref="FloorplanSymbols"/> catalogue so every symbol appears.
    /// Text boxes and images have their own toolbar buttons.
    /// </summary>
    public static IReadOnlyList<SymbolMenuGroup> SymbolGroups { get; } = FloorplanSymbols.All
        .Where(s => s.Group != "Annotation")
        .GroupBy(s => s.Group)
        .Select(g => new SymbolMenuGroup(g.Key.ToUpperInvariant(), g
            .Select(s => new SymbolMenuItem(s.Kind, s.Name,
                Enum.TryParse<Lucide.Avalonia.LucideIconKind>(s.Icon, out var icon) ? icon : Lucide.Avalonia.LucideIconKind.Shapes))
            .ToList()))
        .ToList();

    /// <summary>The selected symbol can be a source location and isn't one yet.</summary>
    public bool CanUseAsSourceLocation => !IsReadOnly && SelectedElement is { } e
        && FloorplanSymbols.Get(e.Kind)?.SourceKind is not null && Floorplan.LinkedSourceFor(e) is null;

    /// <summary>The selected symbol already carries a source location.</summary>
    public bool IsSourceLocation => SelectedElement is { } e && Floorplan.LinkedSourceFor(e) is not null;

    /// <summary>The selected source sits on a symbol and moves with it.</summary>
    public string? SelectedSourceLinkDisplay => SelectedSource is { LinkedItemId: { } id }
        ? Floorplan.Items.FirstOrDefault(i => i.Id == id) is { } item
            ? $"Moves with the {(string.IsNullOrWhiteSpace(item.Label) ? item.DisplayName : item.Label)}"
            : null
        : null;

    public bool IsSelectedSourceLinked => SelectedSourceLinkDisplay is not null;

    /// <summary>Adds a source at the selected symbol's centre that follows the symbol.</summary>
    [RelayCommand]
    private void UseAsSourceLocation()
    {
        if (IsReadOnly || SelectedElement is not { } item) return;
        Floorplan.LinkSource(item);
        NotifyLinkState();
    }

    /// <summary>Stops the selected source (or the selected symbol's source) following its symbol.</summary>
    [RelayCommand]
    private void UnlinkSource()
    {
        if (IsReadOnly) return;
        var source = SelectedSource ?? (SelectedElement is { } e ? Floorplan.LinkedSourceFor(e) : null);
        if (source is null) return;
        source.LinkedItemId = null;
        NotifyLinkState();
    }

    private void NotifyLinkState()
    {
        OnPropertyChanged(nameof(CanUseAsSourceLocation));
        OnPropertyChanged(nameof(IsSourceLocation));
        OnPropertyChanged(nameof(SelectedSourceLinkDisplay));
        OnPropertyChanged(nameof(IsSelectedSourceLinked));
    }

    public FloorplanItem? SelectedElement => SelectedFloorplanItem as FloorplanItem;

    partial void OnSelectedFloorplanItemChanged(object? value)
    {
        // Editing a text box (loaded from a saved design) lets its height follow the text again.
        if (value is FloorplanItem { IsText: true } t && !IsReadOnly)
            t.AutoFit = true;

        RebuildWallSourceChoices();
        OnPropertyChanged(nameof(ShowWallSourceChoices));
        OnPropertyChanged(nameof(SelectedWallSourcesDisplay));
        OnPropertyChanged(nameof(SelectedSourceKindName));
        OnPropertyChanged(nameof(SelectedSourceBodyTransmissionText));
        OnPropertyChanged(nameof(SelectedSourceBodyTransmissionHint));
        OnPropertyChanged(nameof(SelectedSourceActivityMciDisplay));
        NotifyLinkState();
    }
    public bool IsElementSelected => SelectedElement is not null;
    public bool IsSymbolSelected => SelectedElement is { IsSymbol: true };
    public bool IsTextSelected => SelectedElement is { IsText: true };
    public bool IsImageSelected => SelectedElement is { IsImage: true };
    public string SelectedElementTitle => SelectedElement?.DisplayName ?? string.Empty;

    public string ToolHint => Tool switch
    {
        FloorplanTool.Wall => "Drag to draw a barrier. Hold Shift for horizontal/vertical. Ends snap to other walls.",
        FloorplanTool.Door => "Drag to draw a door (a thinner barrier). Ends snap to walls; Shift for horizontal/vertical.",
        FloorplanTool.Window => "Drag to draw a window (a thin, hollow barrier). Ends snap to walls; Shift for horizontal/vertical.",
        FloorplanTool.Zone => "Drag a rectangle over the room on the other side of a barrier.",
        FloorplanTool.Source => "Click to add a source; click an existing source to move it. Every barrier combines all sources unless you single some out.",
        FloorplanTool.Pan => "Drag to move the view. Scroll or + / − to zoom.",
        FloorplanTool.SetScale => DrawingImport.IsScaleMeasured
            ? "Type the real distance between the two points, then Apply. Click again to measure another line."
            : "Click two points a known distance apart on the drawing (a dimensioned wall or door). Esc to cancel.",
        FloorplanTool.Insert => InsertKind switch
        {
            FloorplanSymbols.Text => "Click where the text box should go.",
            FloorplanSymbols.Image => "Click where the image should go.",
            _ => $"Click to place a {InsertDisplay.ToLowerInvariant()}; keep clicking to place more. Esc to finish."
        },
        _ => "Click to select; drag to move; square handle resizes, round handle rotates. R rotates 90°, Ctrl+D duplicates, Delete removes."
    };

    public FloorplanWall? SelectedWall => SelectedFloorplanItem as FloorplanWall;
    public FloorplanZone? SelectedZone => SelectedFloorplanItem as FloorplanZone;
    public FloorplanSource? SelectedSource => SelectedFloorplanItem as FloorplanSource;
    public bool IsWallSelected => SelectedWall is not null;
    public bool IsZoneSelected => SelectedZone is not null;
    public bool IsSourceSelected => SelectedSource is not null;
    public bool IsNothingSelected => SelectedFloorplanItem is null;

    /// <summary>Adjacent-area choice for the selected wall ("Auto-detect" or a specific zone).</summary>
    public ZoneChoice? SelectedWallZoneChoice
    {
        get => SelectedWall is { } w ? ZoneChoices.FirstOrDefault(c => c.Id == w.AdjacentZoneId) ?? ZoneChoices.FirstOrDefault() : null;
        set
        {
            if (SelectedWall is { } w && value is not null && w.AdjacentZoneId != value.Id)
                w.AdjacentZoneId = value.Id;
        }
    }

    public string SelectedWallDistanceDisplay => SelectedWall is { } w && Floorplan.DistanceFor(w) is { } d
        ? string.Format(CultureInfo.CurrentCulture, "{0:0.00} m  (includes {1:0.##} m to occupied point)", d, Floorplan.OccupiedPointOffset)
        : "Place a source to calculate";

    public string SelectedWallLengthDisplay => SelectedWall is { } w
        ? string.Format(CultureInfo.CurrentCulture, "{0:0.00} m", w.Length)
        : "—";

    public string SelectedWallAreaDisplay => SelectedWall is { } w
        ? Floorplan.AdjacentZoneFor(w) is { } z
            ? $"{z.Name}  ·  T = {Format(z.Occupancy)}  ·  P = {Format(z.DesignGoal)} mGy/wk"
            : "No area found beyond this barrier"
        : "—";

    public string SelectedZoneGoalDisplay => SelectedZone is { } z
        ? $"P = {Format(z.DesignGoal)} mGy/wk ({z.AreaType.ToLowerInvariant()} area)"
        : "—";

    public string SelectedSourceWorkloadDisplay => SelectedSource is { } s && s.PatientsPerWeek > 0 && s.WorkloadPerPatient > 0
        ? (s.PatientsPerWeek * s.WorkloadPerPatient).ToString("0.##", CultureInfo.CurrentCulture) + " mA·min/wk"
        : "—";

    partial void OnModeChanged(ShieldingEditorMode value) => UpdateRowLocks();

    // Any input that feeds the NCRP 147 calculation triggers a recalculation of every barrier.
    partial void OnWorkloadDistributionChanged(string? value) => Recalculate();
    partial void OnPatientsPerWeekTextChanged(string? value) => Recalculate();
    partial void OnWorkloadPerPatientTextChanged(string? value) => Recalculate();
    partial void OnBeamKvpChoiceChanged(string? value) => Recalculate();
    partial void OnTubeOutputTextChanged(string? value)
    {
        OnPropertyChanged(nameof(TubeOutputHint));
        Recalculate();
    }

    /// <summary>Below this the tube output (mGy/mA·min at 1 m) is far under the typical 3 to 6 and is most likely a value in mGy/mAs.</summary>
    public const double LowTubeOutput = 0.5;

    /// <summary>
    /// Soft warning under the tube-output box when the typed value is above 0 and below <see cref="LowTubeOutput"/>;
    /// null otherwise. It never blocks saving.
    /// </summary>
    public string? TubeOutputHint => ParseNumber(TubeOutputText) is > 0 and < LowTubeOutput
        ? "Low for mGy/mA·min at 1 m (typical 3 to 6). A value in mGy/mAs is multiplied by 60."
        : null;

    /// <summary>Summary under the barrier table (e.g. which constants are missing).</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasCalculationStatus))]
    private string? _calculationStatus;

    public bool HasCalculationStatus => !string.IsNullOrWhiteSpace(CalculationStatus);

    public string ConstantsFilePath => ShieldingConstantsService.FilePath;

    /// <summary>The note under the barrier table: how the Required column is worked out for this design's method.</summary>
    public string BarrierMethodNote => ShieldingOptions.EffectiveCalculationMethod(CalculationMethod) switch
    {
        ShieldingOptions.MethodCt =>
            "Required thickness: NCRP 147 CT (DLP method) from the CT workload above, with the CT-scatter fits for lead and concrete at the selected kVp. Hover a value for the working.",
        ShieldingOptions.MethodNuclearMedicine =>
            "Required thickness: AAPM TG-108 method from the source locations on the Floorplan tab, each through its own nuclide's transmission curve (values can be overridden in radionuclide-data.json). Hover a value for the working.",
        ShieldingOptions.MethodOutside =>
            "Outside design: Specified and Required are recorded as the outside designer gave them; Olympus doesn't calculate them.",
        _ => $"Required thickness: NCRP 147 / Archer equation. Constants (α, β, γ, K¹, W_norm, x_pre) are read from {ConstantsFilePath}"
    };

    public string[] PreshieldingOptions => ShieldingConstantsService.PreshieldingOptions;

    public string[] SecondaryKermaOptions => NcrpTable47.Components;

    /// <summary>Additional shielding for the selected floorplan wall (from its barrier row).</summary>
    public string SelectedWallAdditionalDisplay =>
        SelectedWall is { } w && Barriers.FirstOrDefault(r => r.WallId == w.Id) is { } row
            ? row.AdditionalLongDisplay
            : "—";

    /// <summary>Required thickness of the selected floorplan wall (from its barrier row).</summary>
    public string SelectedWallRequiredDisplay =>
        SelectedWall is { } w && Barriers.FirstOrDefault(r => r.WallId == w.Id) is { } row
            ? row.RequiredLongDisplay
            : "—";

    /// <summary>Re-reads shielding-constants.json (after it was edited) and recalculates.</summary>
    [RelayCommand]
    private void ReloadConstants()
    {
        ShieldingConstantsService.Reload();
        OnPropertyChanged(nameof(PreshieldingOptions));
        Recalculate();
    }

    private bool _recalculating;

    /// <summary>Runs the NCRP 147 / Archer calculation for every barrier row.</summary>
    private void Recalculate()
    {
        if (_recalculating) return;
        _recalculating = true;
        try
        {
            var n = ParseNumber(PatientsPerWeekText);
            var w = ParseNumber(WorkloadPerPatientText);
            var problems = 0;
            string? firstProblem = null;

            foreach (var row in Barriers)
            {
                var wall = row.WallId is null ? null : Floorplan.Walls.FirstOrDefault(x => x.Id == row.WallId);
                var result = IsOutsideMethod ? OutsideDesign.RequirementFrom(row.RequiredByDesigner, row.Material)
                    : IsNmMethod ? CalculateNm(row, wall) : IsCtMethod ? CalculateCt(row, wall) : ArcherCalculator.Calculate(new BarrierInputs(
                    WorkloadDistribution, n, w,
                    IsPrimary: row.IsPrimary,
                    Material: row.Material,
                    Distance: ParseNumber(row.DistanceText),
                    Occupancy: ParseNumber(row.OccupancyText),
                    UseFactor: ParseNumber(row.UseFactorText),
                    DesignGoal: ParseNumber(row.DesignGoalText),
                    Preshielding: row.Preshielding,
                    CustomPreshielding: ParseNumber(row.PreshieldingCustomText),
                    Kvp: BeamKvp,
                    TubeOutput: ParseNumber(TubeOutputText),
                    SecondaryComponent: row.SecondaryKerma,
                    Sources: Floorplan.CombinedSourcesFor(wall, n, w)));
                row.ApplyResult(result);
                if (!result.Ok)
                {
                    problems++;
                    firstProblem ??= $"{row.Name}: {result.Problem}";
                }
            }

            CalculationStatus = problems == 0
                ? null
                : $"{problems} of {Barriers.Count} barrier(s) not calculated — {firstProblem}.";
            OnPropertyChanged(nameof(SelectedWallRequiredDisplay));
            OnPropertyChanged(nameof(SelectedWallAdditionalDisplay));
            NotifyResultCard();
        }
        finally
        {
            _recalculating = false;
        }
    }

    private void OnRowPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (sender is BarrierRowViewModel { IsLinked: true } row)
            WriteBackToWall(row, e.PropertyName);
        if (e.PropertyName == nameof(BarrierRowViewModel.HasLeadSpecificationHint))
            OnPropertyChanged(nameof(LeadSpecificationHintText));

        if (BarrierRowViewModel.IsInputProperty(e.PropertyName))
            Recalculate();
    }

    /// <summary>
    /// Shielding specification edited in the barrier table for a drawn barrier (existing thickness,
    /// material, preshielding, K_sec¹) is stored on its floorplan wall, so the drawing stays the
    /// source of truth and the value survives the next sync and saving.
    /// </summary>
    private void WriteBackToWall(BarrierRowViewModel row, string? property)
    {
        if (_suppressSync || IsReadOnly) return;
        var wall = Floorplan.Walls.FirstOrDefault(w => w.Id == row.WallId);
        if (wall is null) return;

        _suppressSync = true; // the row already holds the value; don't re-sync it while typing
        try
        {
            switch (property)
            {
                case nameof(BarrierRowViewModel.Thickness):
                    wall.Thickness = string.IsNullOrWhiteSpace(row.Thickness) ? null : row.Thickness;
                    break;
                case nameof(BarrierRowViewModel.Material):
                    wall.Material = row.Material;
                    break;
                case nameof(BarrierRowViewModel.Preshielding):
                    wall.Preshielding = row.Preshielding;
                    break;
                case nameof(BarrierRowViewModel.PreshieldingCustomText):
                    wall.PreshieldingCustom = ParseNumber(row.PreshieldingCustomText) ?? 0;
                    break;
                case nameof(BarrierRowViewModel.SecondaryKerma):
                    wall.SecondaryKerma = row.SecondaryKerma;
                    break;
            }
        }
        finally
        {
            _suppressSync = false;
        }
    }

    partial void OnSelectedTabIndexChanged(int value)
    {
        // The Details tab shows the floorplan preview: redraw it from the drawing.
        if (value == DetailsTab)
            RefreshPreview();
    }
}
