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

public enum ShieldingEditorMode
{
    Create,
    View,
    Edit
}

/// <summary>
/// The shielding design editor: a full page inside the Shielding page (it replaces the site band and the three panes
/// while a design is open), for creating, viewing and editing a design. View mode shows the same layout read-only,
/// with an "Edit" button that switches the editor into edit mode in place.
///
/// Tab 1 ("Floorplan", where the editor opens) is a 2D CAD editor; every wall drawn there becomes a linked barrier
/// row whose distance, adjacent area, occupancy and design goal are calculated from the drawing.
/// Tab 2 ("Details") holds the design data, the floorplan image and the barrier table.
/// </summary>
public partial class ShieldingDesignEditorViewModel : PageViewModel
{
    private readonly DialogManager _dialog;
    private ShieldingDesign _design;

    /// <summary>The design the editor was opened on, or the copy a successful save replaced it with (tests).</summary>
    internal ShieldingDesign LiveDesign => _design;
    private readonly FloorplanChangeTracker _tracker;
    private Bitmap? _storedImage;
    private bool _underlayChanged;

    /// <summary>True while the underlay image has changes not yet written to its file (tests).</summary>
    internal bool UnderlayChanged => _underlayChanged;
    private bool _suppressSync;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsReadOnly), nameof(IsEditable), nameof(IsViewMode),
        nameof(Title), nameof(Description), nameof(PrimaryButtonText), nameof(CancelButtonText), nameof(CanRemoveFloorplanImage),
        nameof(HeaderTitle), nameof(DeleteItemText), nameof(ShowEditButton))]
    private ShieldingEditorMode _mode;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HeaderTitle))]
    private string? _name;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HeaderLine))]
    private string? _revisionText;
    [ObservableProperty] private string? _designType;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NewSourceKind), nameof(IsCtMethod), nameof(IsRadiographicMethod), nameof(IsNmMethod),
        nameof(DesignGoalHeader), nameof(IsOutsideMethod), nameof(MethodColumnHeader), nameof(RequiredColumnHeader),
        nameof(BarrierMethodNote), nameof(HeaderLine))]
    private string? _calculationMethod;

    // ----- Tabs / floorplan image
    /// <summary>The tab the editor opens on: the floor plan, its toolbar and the properties pane.</summary>
    public const int FloorplanTab = 0;

    /// <summary>The long form: design data, workload, barriers table and notes.</summary>
    public const int DetailsTab = 1;

    [ObservableProperty] private int _selectedTabIndex = FloorplanTab;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasFloorplanPreview))]
    private Bitmap? _floorplanPreview;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUnderlay), nameof(CanRemoveFloorplanImage), nameof(HasFloorplanContent))]
    private Bitmap? _underlayImage;

    // ----- CAD editor state
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSelectTool), nameof(IsWallTool), nameof(IsDoorTool), nameof(IsWindowTool),
        nameof(IsZoneTool), nameof(IsSourceTool), nameof(IsPanTool), nameof(IsInsertTool), nameof(IsSetScaleTool), nameof(ToolHint))]
    private FloorplanTool _tool = FloorplanTool.Select;

    public bool IsSetScaleTool => Tool == FloorplanTool.SetScale;

    // ------------------------------------------------------------- commands

    [RelayCommand]
    private void AddBarrier()
    {
        Barriers.Add(new BarrierRowViewModel
        {
            Name = $"Barrier {Barriers.Count + 1}",
            BarrierType = "Secondary",
            Material = ShieldingMaterials.Lead,
            DesignGoalText = Format(0.02) // uncontrolled area default; change to 0.1 for controlled areas
        });
        UpdateRowLocks();
    }

    [RelayCommand]
    private void RemoveBarrier(BarrierRowViewModel? row)
    {
        if (row is not null && !row.IsLinked)
            Barriers.Remove(row);
    }

    [RelayCommand(CanExecute = nameof(CanSwitchToEdit))]
    private void SwitchToEdit()
    {
        if (IsLocked) return;
        Mode = ShieldingEditorMode.Edit;
        MarkSaved();   // nothing could change in View mode: the comparison starts from here
    }

    /// <summary>
    /// Escape anywhere in the editor: leaves a temporary tool (Insert, Wall, Door, Window, Zone, Source, Pan, Set Scale)
    /// for Select. Returns false when Select was already active, so Escape can do its usual job.
    /// </summary>
    public bool CancelTool()
    {
        if (Tool == FloorplanTool.Select) return false;
        if (Tool == FloorplanTool.SetScale) DrawingImport.CancelScale();
        else Tool = FloorplanTool.Select;
        return true;
    }

    [RelayCommand]
    private void SetTool(string? tool)
    {
        if (Enum.TryParse<FloorplanTool>(tool, true, out var t))
            Tool = IsReadOnly && t != FloorplanTool.Pan ? FloorplanTool.Select : t;
    }

    [RelayCommand]
    private void DeleteSelectedItem()
    {
        if (IsReadOnly) return;
        switch (SelectedFloorplanItem)
        {
            case FloorplanWall w:
                Floorplan.Walls.Remove(w);
                break;
            case FloorplanZone z:
                Floorplan.Zones.Remove(z);
                foreach (var wall in Floorplan.Walls.Where(x => x.AdjacentZoneId == z.Id))
                    wall.AdjacentZoneId = null;
                break;
            case FloorplanSource src:
                Floorplan.RemoveSource(src);
                break;
            case FloorplanItem i:
                Floorplan.Items.Remove(i);
                break;
        }

        SelectedFloorplanItem = null;
    }

    // ------------------------------------------------------------- symbols, text, images

    /// <summary>Arms the Insert tool with a symbol kind (from the Insert menu) or "Text".</summary>
    [RelayCommand]
    private void InsertSymbol(string? kind)
    {
        if (IsReadOnly || FloorplanSymbols.Get(kind) is null) return;
        InsertKind = kind;
        Tool = FloorplanTool.Insert;
    }

    /// <summary>Picks an image file, copies it into the app's assets, then arms the Insert tool to place it.</summary>
    [RelayCommand]
    private async Task InsertImage(Control? anchor)
    {
        if (IsReadOnly) return;
        var bitmap = await ImageService.PickImageAsync(anchor, "Insert Image");
        if (bitmap is null) return;

        string? path = null;
        var failure = Attempt(() => path = ImageService.SavePng(bitmap, GlobalConfig.assetPath_Shielding, $"item_{Guid.NewGuid():N}"),
            "Could not copy the image into the Olympus data folder.");
        if (failure is not null || path is null)
        {
            ValidationMessage = failure ?? "Could not copy the image into the Olympus data folder.";
            return;
        }

        InsertImagePath = path;
        InsertKind = FloorplanSymbols.Image;
        Tool = FloorplanTool.Insert;
    }

    [RelayCommand]
    private void RotateSelected(string? degrees)
    {
        if (IsReadOnly || SelectedElement is not { } item) return;
        if (double.TryParse(degrees, NumberStyles.Float, CultureInfo.InvariantCulture, out var d))
            FloorplanCanvas.RotateBy(item, d);
    }

    [RelayCommand]
    private void MirrorSelected()
    {
        if (IsReadOnly || SelectedElement is not { } item) return;
        item.Mirrored = !item.Mirrored;
    }

    [RelayCommand]
    private void DuplicateSelected()
    {
        if (IsReadOnly || SelectedElement is not { } item) return;
        var copy = item.Clone();
        copy.X += 0.5;
        copy.Y += 0.5;
        Floorplan.Items.Add(copy);
        SelectedFloorplanItem = copy;
    }

    // ------------------------------------------------------------- barrier labels

    [RelayCommand]
    private void AlignWallLabel()
    {
        if (!IsReadOnly && SelectedWall is { } w) w.LabelRotation = w.AlongWallAngle;
    }

    [RelayCommand]
    private void LevelWallLabel()
    {
        if (!IsReadOnly && SelectedWall is { } w) w.LabelRotation = 0;
    }

    [RelayCommand]
    private void ResetWallLabel()
    {
        if (!IsReadOnly && SelectedWall is { } w) w.ResetLabel();
    }

    /// <summary>Moves the selected item to the front (drawn last) or back (drawn first).</summary>
    [RelayCommand]
    private void ArrangeSelected(string? where)
    {
        if (IsReadOnly || SelectedElement is not { } item) return;
        var i = Floorplan.Items.IndexOf(item);
        if (i < 0) return;
        Floorplan.Items.Move(i, where == "Back" ? 0 : Floorplan.Items.Count - 1);
    }

    [RelayCommand]
    private void OpenFloorplanTab()
    {
        SelectedTabIndex = FloorplanTab;
    }

    // -------------------------------------------------------------- helpers

    private string? Validate(out int? revision, out double? patients, out double? workload)
    {
        revision = null;
        patients = PatientsPerWeek;
        workload = WorkloadPerPatient;

        if (string.IsNullOrWhiteSpace(Name))
            return "Required: Design Name";

        if (!string.IsNullOrWhiteSpace(RevisionText))
        {
            if (!int.TryParse(RevisionText, NumberStyles.Integer, CultureInfo.CurrentCulture, out var r) || r < 0)
                return "Revision must be a whole number.";
            revision = r;
        }

        if (!string.IsNullOrWhiteSpace(PatientsPerWeekText) && patients is null or < 0)
            return "Patients per week must be a non-negative number.";
        if (!string.IsNullOrWhiteSpace(WorkloadPerPatientText) && workload is null or < 0)
            return "Workload per patient must be a non-negative number.";
        if (!string.IsNullOrWhiteSpace(TubeOutputText) && TubeOutput is null or < 0)
            return "Tube output must be a non-negative number.";
        // The ranges are checked on the numbers that are saved (untouched = stored), not on the rounded text (A17-07).
        foreach (var (text, value, label) in new[]
                 {
                     (MethodInputs.HeadProceduresText, MethodInputs.HeadProcedures, "Head procedures per week"),
                     (MethodInputs.BodyProceduresText, MethodInputs.BodyProcedures, "Body procedures per week"),
                     (MethodInputs.HeadDlpText, MethodInputs.HeadDlp, "Head DLP"), (MethodInputs.BodyDlpText, MethodInputs.BodyDlp, "Body DLP")
                 })
            if (!string.IsNullOrWhiteSpace(text) && value is null or < 0)
                return $"{label} must be a non-negative number.";
        if (!string.IsNullOrWhiteSpace(MethodInputs.CtContrastPercentText) && MethodInputs.CtContrastPercent is null or < 0 or > 100)
            return "Contrast repeat must be a percentage from 0 to 100.";

        for (var i = 0; i < Barriers.Count; i++)
        {
            var error = Barriers[i].Validate();
            if (error is not null)
                return $"Barrier {i + 1} ({Barriers[i].Name ?? "unnamed"}): {error}";
        }

        return null;
    }

    private void OnBarriersChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.OldItems is not null)
            foreach (BarrierRowViewModel r in e.OldItems) r.PropertyChanged -= OnRowPropertyChanged;
        if (e.NewItems is not null)
            foreach (BarrierRowViewModel r in e.NewItems)
            {
                r.IsCtMethod = IsCtMethod;
                r.IsNmMethod = IsNmMethod;
                r.IsOutsideMethod = IsOutsideMethod;
                r.PropertyChanged += OnRowPropertyChanged;
            }

        OnPropertyChanged(nameof(HasBarriers));
        OnPropertyChanged(nameof(BarrierCountDisplay));
        OnPropertyChanged(nameof(LeadSpecificationHintText));
        Recalculate();
    }

    /// <summary>One barrier of a CT design (NCRP 147 DLP method), from the CT workload and the drawing.</summary>
    private BarrierResult CalculateCt(BarrierRowViewModel row, FloorplanWall? wall) =>
        CtShieldingCalculator.Calculate(new CtBarrierInputs(
            MethodInputs.HeadProcedures, MethodInputs.BodyProcedures, MethodInputs.HeadDlp,
            MethodInputs.BodyDlp, MethodInputs.CtContrastPercent, MethodInputs.CtKvp, row.Material, row.Distance,
            row.Occupancy, row.DesignGoal, row.IsPrimary, Floorplan.CtSharesFor(wall)));

    /// <summary>One barrier of a nuclear medicine design (TG-108 method): drawn walls use each source's distance;
    /// hand-entered rows put every source at the row's distance.</summary>
    private BarrierResult CalculateNm(BarrierRowViewModel row, FloorplanWall? wall)
    {
        var sources = Floorplan.NmSourcesFor(wall)
                      ?? (row.Distance is double d and > 0 ? Floorplan.NmSourcesAt(d) : new List<NmSourceInput>());
        return NmShieldingCalculator.Calculate(new NmBarrierInputs(sources, row.Material, row.Occupancy,
            row.DesignGoal, MethodInputs.NmHourlyCheck));
    }

    private UntouchedNumbers? _untouched;

    /// <summary>The stored numbers behind the design's own number boxes while their text is untouched (A17-07).</summary>
    private UntouchedNumbers Numbers => _untouched ??= new UntouchedNumbers();

    /// <summary>The numbers the workload boxes stand for: stored bit for bit while untouched, else the text as typed.</summary>
    internal double? PatientsPerWeek => Numbers.Value(nameof(PatientsPerWeekText), PatientsPerWeekText, ParseNumber);
    internal double? WorkloadPerPatient => Numbers.Value(nameof(WorkloadPerPatientText), WorkloadPerPatientText, ParseNumber);
    internal double? TubeOutput => Numbers.Value(nameof(TubeOutputText), TubeOutputText, ParseNumber);

    internal static double? ParseNumber(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        if (double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out var v)) return v;
        if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return v;
        return null;
    }

    internal static string? Format(double? value) => value?.ToString("0.###", CultureInfo.CurrentCulture);

    private static string DefaultDistributionFor(string? modality)
    {
        if (Modalities.Is(modality, Modalities.MammoRoom) || Modalities.Is(modality, Modalities.MammoStereotactic))
            return "Mammography Room";
        if (Modalities.Is(modality, Modalities.FluoroCathLab))
            return "Cardiac Angiography";
        if (Modalities.Is(modality, Modalities.FluoroRoom))
            return "Fluoroscopy Tube (R&F room)";
        if (Modalities.Is(modality, Modalities.XRayRoom))
            return "Rad Room (all barriers)";
        return "Other";
    }
}
