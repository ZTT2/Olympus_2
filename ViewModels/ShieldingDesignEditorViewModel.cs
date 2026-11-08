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
using Microsoft.Data.Sqlite;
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

/// <summary>An entry in the "adjacent area" drop-down of a wall (Id null = detect automatically).</summary>
public sealed record ZoneChoice(string? Id, string Name);

/// <summary>A symbol in the Symbols menu.</summary>
public sealed record SymbolMenuItem(string Kind, string Name, Lucide.Avalonia.LucideIconKind Icon);

/// <summary>A section of the Symbols menu (X-ray, CT, Fluoroscopy, Nuclear medicine…).</summary>
public sealed record SymbolMenuGroup(string Title, IReadOnlyList<SymbolMenuItem> Items);

/// <summary>One source in the selected barrier's "Sources" checklist.</summary>
public sealed partial class SourceChoice : ObservableObject
{
    private readonly Action<SourceChoice> _toggled;

    public SourceChoice(string id, string label, bool included, Action<SourceChoice> toggled)
    {
        Id = id;
        Label = label;
        _isIncluded = included;
        _toggled = toggled;
    }

    public string Id { get; }
    public string Label { get; }

    [ObservableProperty] private bool _isIncluded;

    partial void OnIsIncludedChanged(bool value) => _toggled(this);
}

/// <summary>
/// Dialog used for creating, viewing and editing a shielding design. View mode shows the same
/// layout read-only, with an "Edit" button that switches the dialog into edit mode in place.
///
/// Tab 1 ("Design") holds the design data, the floorplan image and the barrier table.
/// Tab 2 ("Floorplan") is a 2D CAD editor; every wall drawn there becomes a linked barrier row
/// whose distance, adjacent area, occupancy and design goal are calculated from the drawing.
/// </summary>
public partial class ShieldingDesignEditorViewModel : PageViewModel
{
    private readonly DialogManager _dialog;
    private readonly ShieldingDesign _design;
    private readonly FloorplanChangeTracker _tracker;
    private Bitmap? _storedImage;
    private bool _underlayChanged;
    private bool _suppressSync;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsReadOnly), nameof(IsEditable), nameof(IsViewMode),
        nameof(Title), nameof(Description), nameof(PrimaryButtonText), nameof(CanRemoveFloorplanImage))]
    private ShieldingEditorMode _mode;

    [ObservableProperty] private string? _name;
    [ObservableProperty] private string? _revisionText;
    [ObservableProperty] private string? _designType;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NewSourceKind), nameof(IsCtMethod), nameof(IsRadiographicMethod), nameof(IsNmMethod),
        nameof(DesignGoalHeader), nameof(IsOutsideMethod), nameof(MethodColumnHeader), nameof(RequiredColumnHeader),
        nameof(BarrierMethodNote))]
    private string? _calculationMethod;

    // ----- Outside designs (no calculation)
    [ObservableProperty] private string? _outsideDesigner;
    [ObservableProperty] private string? _outsideCompany;
    [ObservableProperty] private string? _outsideReportReference;

    /// <summary>The design records an outside designer's specification: nothing is calculated.</summary>
    public bool IsOutsideMethod => ShieldingOptions.EffectiveCalculationMethod(CalculationMethod) == ShieldingOptions.MethodOutside;

    /// <summary>Barrier table heading of the preshielding / K¹sec column, which holds "Specified" for outside designs.</summary>
    public string MethodColumnHeader => IsOutsideMethod ? "SPECIFIED" : IsCtMethod || IsNmMethod ? "METHOD" : "PRESHIELDING / K¹ SEC";

    public string RequiredColumnHeader => IsOutsideMethod ? "REQUIRED (DESIGNER)" : "REQUIRED";

    // ----- Nuclear medicine (TG-108 method)
    /// <summary>Hold uncontrolled areas to 0.02 mSv in any hour as well as the weekly goal.</summary>
    [ObservableProperty] private bool _nmHourlyCheck = true;

    partial void OnNmHourlyCheckChanged(bool value) => Recalculate();

    /// <summary>The design uses the nuclear medicine (TG-108) method: workload lives on the source locations.</summary>
    public bool IsNmMethod => ShieldingOptions.EffectiveCalculationMethod(CalculationMethod) == ShieldingOptions.MethodNuclearMedicine;

    /// <summary>Barrier table heading for the design goal: air kerma for x-ray and CT, dose for nuclear medicine.</summary>
    public string DesignGoalHeader => IsNmMethod ? "P (mSv/wk)" : "P (mGy/wk)";

    /// <summary>Nuclides offered for a source location.</summary>
    public IReadOnlyList<string> NuclideOptions => RadionuclideDataService.Names;

    /// <summary>The nuclide a new source location starts with: F-18 for PET units, Tc-99m otherwise.</summary>
    public string DefaultNuclide => Modalities.Is(_unit.Modality, Modalities.NMPET) ? "F-18" : "Tc-99m";

    /// <summary>The selected source's body transmission as text; blank = the nuclide's default.</summary>
    public string? SelectedSourceBodyTransmissionText
    {
        get => SelectedSource?.BodyTransmission is { } b ? Format(b) : null;
        set
        {
            if (SelectedSource is not { } s) return;
            s.BodyTransmission = ParseNumber(value) is { } v and > 0 and <= 1 ? v : null;
            OnPropertyChanged();
        }
    }

    /// <summary>Default body transmission shown as a placeholder, e.g. "0.64 (F-18 default)".</summary>
    public string SelectedSourceBodyTransmissionHint => SelectedSource is { } s && RadionuclideDataService.Get(s.Nuclide) is { } n
        ? $"{Format(Math.Round(n.DefaultBodyTransmission, 2))} ({n.Name} default)"
        : "Nuclide default";

    /// <summary>The selected source's activity in mCi, e.g. "= 10 mCi".</summary>
    public string SelectedSourceActivityMciDisplay => SelectedSource is { ActivityMBq: > 0 } s
        ? string.Format(CultureInfo.CurrentCulture, "= {0:0.##} mCi", s.ActivityMBq / 37.0)
        : "";

    // ----- CT workload (NCRP 147 DLP method)
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CtWeeklyKermaDisplay))] private string? _headProceduresText;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CtWeeklyKermaDisplay))] private string? _bodyProceduresText;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CtWeeklyKermaDisplay))] private string? _headDlpText;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CtWeeklyKermaDisplay))] private string? _bodyDlpText;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CtWeeklyKermaDisplay))] private string? _ctContrastPercentText;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CtKvp))] private string? _ctKvpChoice = KvpLabel(NcrpCtData.DefaultKvp);

    public string[] CtKvpOptions { get; } = NcrpCtData.KvpValues.Select(KvpLabel).ToArray();

    public int? CtKvp => NcrpCtData.KvpValues.FirstOrDefault(k => KvpLabel(k) == CtKvpChoice) is var k && k > 0 ? k : null;

    /// <summary>The design uses the NCRP 147 CT (DLP) method: the CT workload replaces the radiographic one.</summary>
    public bool IsCtMethod => ShieldingOptions.EffectiveCalculationMethod(CalculationMethod) == ShieldingOptions.MethodCt;

    public bool IsRadiographicMethod => ShieldingOptions.EffectiveCalculationMethod(CalculationMethod) == ShieldingOptions.MethodRadiographic;

    /// <summary>Weekly secondary air kerma at 1 m from the isocentre, e.g. "0.98 mGy/wk at 1 m".</summary>
    public string CtWeeklyKermaDisplay => CtShieldingCalculator.WeeklyKermaAt1m(
            ParseNumber(HeadProceduresText), ParseNumber(BodyProceduresText), ParseNumber(HeadDlpText),
            ParseNumber(BodyDlpText), ParseNumber(CtContrastPercentText)) is { } k
        ? string.Format(CultureInfo.CurrentCulture, "{0:0.###} mGy/wk at 1 m", k)
        : "—";

    partial void OnCalculationMethodChanged(string? value)
    {
        // Switching a design to CT pre-fills NCRP 147 Table 5.2 typical values where nothing is entered yet.
        if (IsCtMethod && !IsReadOnly)
        {
            if (string.IsNullOrWhiteSpace(HeadDlpText)) HeadDlpText = Format(NcrpCtData.TypicalHeadDlp);
            if (string.IsNullOrWhiteSpace(BodyDlpText)) BodyDlpText = Format(NcrpCtData.TypicalBodyDlp);
            if (string.IsNullOrWhiteSpace(CtContrastPercentText)) CtContrastPercentText = Format(NcrpCtData.TypicalContrastRepeatPercent);
            CtKvpChoice ??= KvpLabel(NcrpCtData.DefaultKvp);
        }

        foreach (var row in Barriers)
        {
            row.IsCtMethod = IsCtMethod;
            row.IsNmMethod = IsNmMethod;
            row.IsOutsideMethod = IsOutsideMethod;
        }

        if (IsNmMethod && !IsReadOnly) FillDefaultNuclides();
        Recalculate();
    }

    /// <summary>Source locations of a nuclear medicine design start with the unit's usual nuclide.</summary>
    private void FillDefaultNuclides()
    {
        foreach (var s in Floorplan.Sources.Where(s => string.IsNullOrWhiteSpace(s.Nuclide)))
            s.Nuclide = DefaultNuclide;
    }

    partial void OnHeadProceduresTextChanged(string? value) => Recalculate();
    partial void OnBodyProceduresTextChanged(string? value) => Recalculate();
    partial void OnHeadDlpTextChanged(string? value) => Recalculate();
    partial void OnBodyDlpTextChanged(string? value) => Recalculate();
    partial void OnCtContrastPercentTextChanged(string? value) => Recalculate();
    partial void OnCtKvpChoiceChanged(string? value) => Recalculate();
    [ObservableProperty] private string? _status;
    [ObservableProperty] private string? _designer;
    [ObservableProperty] private string? _workloadDistribution;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(TotalWorkloadDisplay))]
    private string? _patientsPerWeekText;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(TotalWorkloadDisplay))]
    private string? _workloadPerPatientText;

    [ObservableProperty] private string? _notes;

    /// <summary>"Workload distribution fits" or e.g. "100 kVp" (NCRP 147 Table A.1).</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(BeamKvp), nameof(TransmissionSourceHint))]
    private string? _beamKvpChoice = UseDistributionFits;

    /// <summary>Measured tube output at 1 m, mGy/mA·min.</summary>
    [ObservableProperty] private string? _tubeOutputText;

    public const string UseDistributionFits = "Workload distribution fits";

    public static string KvpLabel(int kvp) => $"{kvp} kVp";

    public string[] BeamKvpOptions { get; } =
        new[] { UseDistributionFits }.Concat(NcrpTableA1.KvpValues.Select(KvpLabel)).ToArray();

    public int? BeamKvp => BeamKvpChoice is { } c && c.EndsWith(" kVp", StringComparison.Ordinal) &&
                           int.TryParse(c[..^4], NumberStyles.Integer, CultureInfo.InvariantCulture, out var k)
        ? k
        : null;

    public string TransmissionSourceHint => BeamKvp is { } k
        ? $"α, β, γ from NCRP 147 Table A.1 at {k} kVp" + (NcrpTableA1.IsMolybdenumAnode(k) ? " (Mo-anode fits)" : "")
        : "α, β, γ from the workload-distribution fits in the constants file";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasValidationMessage), nameof(HasInfoMessage))]
    private string? _validationMessage;

    // ----- Tabs / floorplan image
    [ObservableProperty] private int _selectedTabIndex;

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

    // ----- Set Scale
    /// <summary>Distance between the two Set Scale points, in current drawing metres (from the canvas).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsScaleMeasured), nameof(MeasuredScaleDisplay), nameof(ToolHint))]
    private double? _measuredScaleLength;

    /// <summary>The real distance between the two points, as typed ("3.5 m", "12' 6\"").</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ScalePreviewDisplay))] private string? _scaleRealDistanceText;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasScaleMessage))] private string? _scaleMessage;
    public bool HasScaleMessage => !string.IsNullOrEmpty(ScaleMessage);

    public bool IsScaleMeasured => MeasuredScaleLength is > 0;

    public string MeasuredScaleDisplay => MeasuredScaleLength is { } d
        ? string.Format(CultureInfo.CurrentCulture, "{0:0.00} m on the drawing", d)
        : "—";

    /// <summary>What applying the scale would do, e.g. "× 2.37 (drawing 47.4 m wide)".</summary>
    public string? ScalePreviewDisplay => MeasuredScaleLength is > 0 && LengthParser.ParseMetres(ScaleRealDistanceText) is { } real
        ? string.Format(CultureInfo.CurrentCulture, "× {0:0.###}  ·  imported drawing becomes {1:0.##} m wide",
            real / MeasuredScaleLength.Value, Floorplan.UnderlayWidth * real / MeasuredScaleLength.Value)
        : null;

    /// <summary>Rescales the imported drawing and everything traced over it so the two points are the real distance apart.</summary>
    [RelayCommand]
    private void ApplyScale()
    {
        if (IsReadOnly || MeasuredScaleLength is not > 0 || MeasuredScaleLength is not { } measured) return;
        if (LengthParser.ParseMetres(ScaleRealDistanceText) is not { } real)
        {
            ScaleMessage = "Enter the real distance, e.g. 3.5 m, 350 cm or 12' 6\".";
            return;
        }

        Floorplan.Rescale(real / measured);
        ScaleMessage = null;
        ScaleRealDistanceText = null;
        MeasuredScaleLength = null;
        Tool = FloorplanTool.Select;
        RefreshPreview();
    }

    [RelayCommand]
    private void CancelScale()
    {
        ScaleMessage = null;
        ScaleRealDistanceText = null;
        MeasuredScaleLength = null;
        Tool = FloorplanTool.Select;
    }

    partial void OnToolChanged(FloorplanTool value)
    {
        if (value == FloorplanTool.SetScale) return;
        MeasuredScaleLength = null;
        ScaleMessage = null;
    }

    // ----- PDF drawing import
    private byte[]? _pdfDrawing;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasPdfPages), nameof(PdfPageDisplay))] private int _pdfPageCount;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(PdfPageDisplay))] private int _pdfPageNumber;

    /// <summary>The imported drawing came from a PDF with more than one page: show the page stepper.</summary>
    public bool HasPdfPages => _pdfDrawing is not null && PdfPageCount > 1;
    public string PdfPageDisplay => $"Page {PdfPageNumber} of {PdfPageCount}";

    /// <summary>Imports a page of a PDF drawing as the floorplan underlay, then starts Set Scale.</summary>
    [RelayCommand]
    private async Task ImportFloorplanPdf(Control? anchor)
    {
        if (IsReadOnly) return;
        var pdf = await ImageService.PickPdfAsync(anchor, "Select Floorplan PDF");
        if (pdf is null) return;
        await LoadPdfDrawingAsync(pdf);
    }

    /// <summary>Shows page 1 of a PDF drawing; split from the command so it can be tested without a file picker.</summary>
    public async Task<bool> LoadPdfDrawingAsync(byte[] pdf)
    {
        if (IsReadOnly) return false;
        int count;
        try
        {
            count = await Task.Run(() => PdfDrawingImporter.PageCount(pdf));
        }
        catch (Exception e)
        {
            Console.WriteLine($"[Olympus] Could not open PDF drawing: {e.Message}");
            ValidationMessage = "That PDF could not be opened. Check it isn't password-protected or damaged.";
            return false;
        }

        if (count < 1)
        {
            ValidationMessage = "That PDF has no pages.";
            return false;
        }

        _pdfDrawing = pdf;
        PdfPageCount = count;
        if (!await ShowPdfPageAsync(1)) return false;

        // A drawing imported from a PDF is rarely at the right size yet: go straight to Set Scale.
        Tool = FloorplanTool.SetScale;
        return true;
    }

    [RelayCommand]
    private Task NextPdfPage() => ShowPdfPageAsync(PdfPageNumber + 1);

    [RelayCommand]
    private Task PreviousPdfPage() => ShowPdfPageAsync(PdfPageNumber - 1);

    private async Task<bool> ShowPdfPageAsync(int number)
    {
        if (_pdfDrawing is not { } pdf || number < 1 || number > PdfPageCount || IsReadOnly) return false;
        try
        {
            var page = await Task.Run(() => PdfDrawingImporter.RenderPage(pdf, number - 1));
            UnderlayImage = DocumentViewerViewModel.ToBitmap(page);
        }
        catch (Exception e)
        {
            Console.WriteLine($"[Olympus] Could not render page {number} of the PDF drawing: {e.Message}");
            ValidationMessage = $"Page {number} of the PDF could not be shown.";
            return false;
        }

        PdfPageNumber = number;
        _underlayChanged = true;
        OnPropertyChanged(nameof(HasPdfPages));
        RefreshPreview();
        return true;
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
        nameof(IsImageSelected), nameof(SelectedElementTitle))]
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
    [ObservableProperty] private string? _cursorText;

    public ShieldingDesignEditorViewModel(ShieldingEditorMode mode, Sites site, Units unit,
        ShieldingDesign? design, DialogManager dialog)
    {
        _dialog = dialog;
        _mode = mode;
        _site = site;
        _unit = unit;
        UnitDisplay = $"{site.Name} · {unit.Modality} · {unit.Make} {unit.Model}" +
                      (string.IsNullOrWhiteSpace(unit.Room) ? "" : $" · Room {unit.Room}");

        _design = design ?? new ShieldingDesign { UnitID = unit.id };

        // The floorplan must exist before any barrier row is added: rows linked to a drawn wall
        // write their values back to it when they change.
        Floorplan = FloorplanModel.FromJson(design?.FloorplanData);
        Barriers.CollectionChanged += OnBarriersChanged;

        if (design is null)
        {
            RevisionText = 1.ToString(CultureInfo.CurrentCulture);
            Status = "Draft";
            DesignType = ShieldingOptions.DesignTypes[0];
            Designer = string.Join(" ", new[] { GlobalConfig.currentUser?.FirstName, GlobalConfig.currentUser?.LastName }
                .Where(s => !string.IsNullOrWhiteSpace(s)));
            WorkloadDistribution = DefaultDistributionFor(unit.Modality);
            CalculationMethod = ShieldingOptions.DefaultCalculationMethodFor(unit.Modality);
        }
        else
        {
            Name = design.Name;
            RevisionText = design.Revision?.ToString(CultureInfo.CurrentCulture);
            DesignType = design.DesignType;
            CalculationMethod = design.EffectiveCalculationMethod;
            Status = design.Status;
            Designer = design.Designer;
            WorkloadDistribution = design.WorkloadDistribution;
            PatientsPerWeekText = Format(design.PatientsPerWeek);
            WorkloadPerPatientText = Format(design.WorkloadPerPatient);
            Notes = design.Notes;
            BeamKvpChoice = design.BeamKvp is { } kvp && NcrpTableA1.KvpValues.Contains(kvp)
                ? KvpLabel(kvp)
                : UseDistributionFits;
            TubeOutputText = design.TubeOutput?.ToString("0.######", CultureInfo.CurrentCulture);
            HeadProceduresText = Format(design.HeadProceduresPerWeek);
            BodyProceduresText = Format(design.BodyProceduresPerWeek);
            HeadDlpText = Format(design.HeadDlp);
            BodyDlpText = Format(design.BodyDlp);
            CtContrastPercentText = Format(design.CtContrastRepeatPercent);
            CtKvpChoice = KvpLabel(design.CtKvp is { } ck && NcrpCtData.KvpValues.Contains(ck) ? ck : NcrpCtData.DefaultKvp);
            NmHourlyCheck = design.NmHourlyCheck ?? true;
            OutsideDesigner = design.OutsideDesigner;
            OutsideCompany = design.OutsideCompany;
            OutsideReportReference = design.OutsideReportReference;
            // Loading saved rows is not an edit: nothing is written back to the walls here.
            _suppressSync = true;
            try
            {
                foreach (var b in design.Barriers)
                    Barriers.Add(BarrierRowViewModel.From(b));
            }
            finally
            {
                _suppressSync = false;
            }
        }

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
    }

    public string UnitDisplay { get; }

    public FloorplanModel Floorplan { get; }

    public ObservableCollection<BarrierRowViewModel> Barriers { get; } = new();

    public ObservableCollection<ZoneChoice> ZoneChoices { get; } = new();

    /// <summary>The selected barrier's sources, ticked when included in its calculation.</summary>
    public ObservableCollection<SourceChoice> SelectedWallSourceChoices { get; } = new();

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

        SelectedWallSourceChoices.Clear();
        foreach (var (id, label, included) in wanted)
            SelectedWallSourceChoices.Add(new SourceChoice(id, label, included, OnSourceChoiceToggled));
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
    public string BarrierCountDisplay => Barriers.Count == 1 ? "1 barrier" : $"{Barriers.Count} barriers";

    public string[] DesignTypeOptions => ShieldingOptions.DesignTypes;
    public string[] CalculationMethodOptions => ShieldingOptions.AvailableCalculationMethods;

    /// <summary>The method picker only appears once there is more than one method to choose from.</summary>
    public bool ShowCalculationMethod => ShieldingOptions.AvailableCalculationMethods.Length > 1;
    public string[] StatusOptions => ShieldingOptions.Statuses;
    public string[] WorkloadDistributionOptions => ShieldingOptions.WorkloadDistributions;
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
        _ => "Describe the room's workload and each barrier to be shielded. Fields marked * are required."
    };

    public string PrimaryButtonText => Mode == ShieldingEditorMode.Create ? "Create Design" : "Save Changes";

    /// <summary>Total weekly workload, recalculated as the inputs change.</summary>
    public string TotalWorkloadDisplay
    {
        get
        {
            var n = ParseNumber(PatientsPerWeekText);
            var w = ParseNumber(WorkloadPerPatientText);
            return n is { } a && w is { } b
                ? (a * b).ToString("0.##", CultureInfo.CurrentCulture) + " mA·min/wk"
                : "—";
        }
    }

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
        FloorplanTool.SetScale => IsScaleMeasured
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
    partial void OnTubeOutputTextChanged(string? value) => Recalculate();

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
        if (value == 0)
            RefreshPreview();
    }

    // ------------------------------------------------------------- commands

    [RelayCommand]
    private void AddBarrier()
    {
        Barriers.Add(new BarrierRowViewModel
        {
            Name = $"Barrier {Barriers.Count + 1}",
            BarrierType = "Secondary",
            Material = "Lead",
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

    [RelayCommand]
    private void SwitchToEdit()
    {
        Mode = ShieldingEditorMode.Edit;
    }

    /// <summary>
    /// Escape anywhere in the editor: leaves a temporary tool (Insert, Wall, Door, Window, Zone, Source, Pan, Set Scale)
    /// for Select. Returns false when Select was already active, so Escape can do its usual job.
    /// </summary>
    public bool CancelTool()
    {
        if (Tool == FloorplanTool.Select) return false;
        if (Tool == FloorplanTool.SetScale) CancelScale();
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

        var path = ImageService.SavePng(bitmap, GlobalConfig.assetPath_Shielding, $"item_{Guid.NewGuid():N}");
        if (path is null)
        {
            ValidationMessage = "Could not copy the image into the Olympus data folder.";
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
        SelectedTabIndex = 1;
    }

    // ------------------------------------------------------------- exports

    /// <summary>Saves the floorplan as a PNG (print colours; grid lines follow the Grid toggle).</summary>
    [RelayCommand]
    private async Task ExportFloorplanPng(Control? anchor)
    {
        ValidationMessage = null;
        InfoMessage = null;
        var png = ExportService.RenderFloorplanPng(Floorplan, UnderlayImage, ShowGrid);
        if (png is null)
        {
            ValidationMessage = "Draw the floorplan (or import a drawing) before exporting it.";
            return;
        }

        try
        {
            var path = await ExportService.SaveAsync(anchor, "Save Floorplan Image",
                ExportService.DefaultFileName(_site, _unit, "Floorplan", CurrentRevision, ".png"),
                ExportService.PngFile, () => Task.FromResult(png));
            if (path is not null) InfoMessage = $"Floorplan saved to {path}";
        }
        catch (Exception e)
        {
            ValidationMessage = $"Could not save the floorplan image: {e.Message}";
        }
    }

    /// <summary>
    /// Generates the PDF shielding report from what is currently in the dialog (saved or not): design
    /// details, workload, barrier results with their working, and the floorplan without grid lines.
    /// </summary>
    [RelayCommand]
    private async Task GenerateReport(Control? anchor)
    {
        ValidationMessage = null;
        InfoMessage = null;
        if (IsExporting) return;

        // Everything that touches Avalonia (rendering) happens here on the UI thread.
        var design = CurrentDesignSnapshot();
        var image = ExportService.RenderFloorplanPng(Floorplan, UnderlayImage, showGrid: false)
                    ?? ExportService.ToPng(_storedImage);
        var data = new ShieldingReportData(_site, _unit, design, Floorplan.IsEmpty ? null : Floorplan, image);

        try
        {
            IsExporting = true;
            var path = await ExportService.SaveAsync(anchor, "Save Shielding Report",
                ExportService.DefaultFileName(_site, _unit, "Shielding Design", CurrentRevision, ".pdf"),
                ExportService.PdfFile,
                // QuestPDF layout is CPU-bound: build the PDF off the UI thread.
                () => Task.Run(() => ShieldingReportService.GeneratePdf(data with { Letterhead = PracticeBrandManager.LoadLetterhead() })));
            if (path is not null) InfoMessage = $"Report saved to {path}";
        }
        catch (Exception e)
        {
            ValidationMessage = $"Could not create the report: {e.Message}";
        }
        finally
        {
            IsExporting = false;
        }
    }

    private int? CurrentRevision =>
        int.TryParse(RevisionText, NumberStyles.Integer, CultureInfo.CurrentCulture, out var r) ? r : _design.Revision;

    /// <summary>The design as currently entered, without changing the stored copy.</summary>
    private ShieldingDesign CurrentDesignSnapshot()
    {
        if (!IsReadOnly) SyncBarriersFromFloorplan();
        return new ShieldingDesign
        {
            DesignID = _design.DesignID,
            UnitID = _design.UnitID,
            Name = string.IsNullOrWhiteSpace(Name) ? "Untitled design" : Name.Trim(),
            Revision = CurrentRevision,
            DesignType = DesignType,
            CalculationMethod = CalculationMethod,
            Status = Status,
            Designer = Designer?.Trim(),
            WorkloadDistribution = WorkloadDistribution,
            PatientsPerWeek = ParseNumber(PatientsPerWeekText),
            WorkloadPerPatient = ParseNumber(WorkloadPerPatientText),
            BeamKvp = BeamKvp,
            TubeOutput = ParseNumber(TubeOutputText),
            HeadProceduresPerWeek = ParseNumber(HeadProceduresText),
            BodyProceduresPerWeek = ParseNumber(BodyProceduresText),
            HeadDlp = ParseNumber(HeadDlpText),
            BodyDlp = ParseNumber(BodyDlpText),
            CtKvp = CtKvp,
            CtContrastRepeatPercent = ParseNumber(CtContrastPercentText),
            NmHourlyCheck = NmHourlyCheck,
            OutsideDesigner = OutsideDesigner?.Trim(),
            OutsideCompany = OutsideCompany?.Trim(),
            OutsideReportReference = OutsideReportReference?.Trim(),
            Notes = Notes,
            CreatedDate = _design.CreatedDate,
            ModifiedDate = _design.ModifiedDate,
            Barriers = Barriers.Select(b => b.ToModel()).ToList()
        };
    }

    /// <summary>Imports an image (e.g. an architect's drawing). It is shown on the design and traced over in the editor.</summary>
    [RelayCommand]
    private async Task ImportFloorplanImage(Control? anchor)
    {
        if (IsReadOnly) return;
        var bitmap = await ImageService.PickImageAsync(anchor, "Select Floorplan Image");
        if (bitmap is null) return;

        ForgetPdfDrawing();
        UnderlayImage = bitmap;
        _underlayChanged = true;
        RefreshPreview();
    }

    private void ForgetPdfDrawing()
    {
        _pdfDrawing = null;
        PdfPageCount = 0;
        PdfPageNumber = 0;
        OnPropertyChanged(nameof(HasPdfPages));
    }

    [RelayCommand]
    private void RemoveFloorplanImage()
    {
        if (IsReadOnly) return;
        ForgetPdfDrawing();
        UnderlayImage = null;
        _underlayChanged = true;
        _storedImage = null;
        OnPropertyChanged(nameof(CanRemoveFloorplanImage));
        RefreshPreview();
    }

    [RelayCommand]
    private void Save()
    {
        if (IsReadOnly) return;

        var error = Validate(out var revision, out var patients, out var workload);
        if (error is not null)
        {
            ValidationMessage = error;
            return;
        }

        _design.Name = Name!.Trim();
        _design.Revision = revision;
        _design.DesignType = DesignType;
        _design.CalculationMethod = CalculationMethod;
        _design.Status = Status;
        _design.Designer = Designer?.Trim();
        _design.WorkloadDistribution = WorkloadDistribution;
        _design.PatientsPerWeek = patients;
        _design.WorkloadPerPatient = workload;
        _design.Notes = Notes;
        _design.BeamKvp = BeamKvp;
        _design.TubeOutput = ParseNumber(TubeOutputText);
        _design.HeadProceduresPerWeek = ParseNumber(HeadProceduresText);
        _design.BodyProceduresPerWeek = ParseNumber(BodyProceduresText);
        _design.HeadDlp = ParseNumber(HeadDlpText);
        _design.BodyDlp = ParseNumber(BodyDlpText);
        _design.CtKvp = CtKvp;
        _design.CtContrastRepeatPercent = ParseNumber(CtContrastPercentText);
        _design.NmHourlyCheck = NmHourlyCheck;
        _design.OutsideDesigner = OutsideDesigner?.Trim();
        _design.OutsideCompany = OutsideCompany?.Trim();
        _design.OutsideReportReference = OutsideReportReference?.Trim();

        SyncBarriersFromFloorplan();
        _design.Barriers = Barriers.Select(b => b.ToModel()).ToList();

        SaveFloorplanFiles();

        try
        {
            var manager = new ShieldingManager();
            if (_design.DesignID is null)
                manager.AddDesign(_design);
            else
                manager.UpdateDesign(_design);
        }
        catch (SqliteException e)
        {
            ValidationMessage = $"Could not save the design: {e.Message}";
            return;
        }

        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel()
    {
        _dialog.Close(this);
    }

    // ------------------------------------------------------ floorplan sync

    private void OnFloorplanChanged()
    {
        if (_suppressSync) return;
        _suppressSync = true;
        try
        {
            if (!IsReadOnly) Floorplan.SyncLinkedSources();
            if (IsNmMethod && !IsReadOnly) FillDefaultNuclides();
            OnPropertyChanged(nameof(SelectedSourceBodyTransmissionHint));
            OnPropertyChanged(nameof(SelectedSourceActivityMciDisplay));
            RebuildZoneChoices();
            SyncBarriersFromFloorplan();
            OnPropertyChanged(nameof(SelectedWallDistanceDisplay));
            OnPropertyChanged(nameof(SelectedWallLengthDisplay));
            OnPropertyChanged(nameof(SelectedWallAreaDisplay));
            OnPropertyChanged(nameof(SelectedZoneGoalDisplay));
            OnPropertyChanged(nameof(SelectedSourceWorkloadDisplay));
            OnPropertyChanged(nameof(HasFloorplanContent));
            RebuildWallSourceChoices();
            OnPropertyChanged(nameof(ShowWallSourceChoices));
            OnPropertyChanged(nameof(SelectedWallSourcesDisplay));
            OnPropertyChanged(nameof(HasSeveralSources));
            NotifyLinkState();
        }
        finally
        {
            _suppressSync = false;
        }
    }

    /// <summary>
    /// Creates/updates one barrier row per wall and removes rows whose wall was deleted.
    /// Distance, adjacent area, T and P are calculated from the drawing; rows entered by hand
    /// (no WallId) are left untouched. The source's workload feeds the workload fields.
    /// </summary>
    private void SyncBarriersFromFloorplan()
    {
        foreach (var wall in Floorplan.Walls)
        {
            var row = Barriers.FirstOrDefault(r => r.WallId == wall.Id);
            if (row is null)
            {
                row = new BarrierRowViewModel { WallId = wall.Id, DesignGoalText = Format(0.02) };
                Barriers.Add(row);
            }

            row.Name = string.IsNullOrWhiteSpace(wall.Name) ? "Barrier" : wall.Name;
            row.BarrierType = wall.BarrierType;
            row.Material = wall.Material;
            row.Thickness = wall.Thickness;
            row.UseFactorText = wall.BarrierType == "Primary" ? Format(wall.UseFactor) : null;
            row.Preshielding = string.IsNullOrWhiteSpace(wall.Preshielding) ? ShieldingConstantsService.PreshieldNone : wall.Preshielding;
            row.PreshieldingCustomText = wall.PreshieldingCustom > 0 ? Format(wall.PreshieldingCustom) : null;
            row.SecondaryKerma = NcrpTable47.Normalize(wall.SecondaryKerma);
            row.Notes = wall.Notes;
            row.DistanceText = Format(Floorplan.DistanceFor(wall));

            var zone = Floorplan.AdjacentZoneFor(wall);
            if (zone is not null)
            {
                row.AdjacentArea = zone.Name;
                row.OccupancyText = Format(zone.Occupancy);
                row.DesignGoalText = Format(zone.DesignGoal);
            }
            else
            {
                row.AdjacentArea = null;
            }
        }

        var wallIds = Floorplan.Walls.Select(w => w.Id).ToHashSet();
        foreach (var orphan in Barriers.Where(r => r.WallId is not null && !wallIds.Contains(r.WallId)).ToList())
            Barriers.Remove(orphan);

        // One source: its workload is the design's (as before the source list). Several: each keeps its own.
        if (Floorplan.Sources.Count == 1 && Floorplan.Sources[0] is { } src)
        {
            if (src.PatientsPerWeek > 0) PatientsPerWeekText = Format(src.PatientsPerWeek);
            if (src.WorkloadPerPatient > 0) WorkloadPerPatientText = Format(src.WorkloadPerPatient);
        }

        UpdateRowLocks();
        Recalculate();
    }

    private void RebuildZoneChoices()
    {
        var wanted = new[] { new ZoneChoice(null, "Auto-detect (area beyond the barrier)") }
            .Concat(Floorplan.Zones.Select(z => new ZoneChoice(z.Id, string.IsNullOrWhiteSpace(z.Name) ? "Area" : z.Name!)))
            .ToList();
        if (wanted.SequenceEqual(ZoneChoices)) return;

        ZoneChoices.Clear();
        foreach (var c in wanted) ZoneChoices.Add(c);
        OnPropertyChanged(nameof(SelectedWallZoneChoice));
    }

    private void UpdateRowLocks()
    {
        foreach (var row in Barriers)
        {
            row.IsReadOnly = IsReadOnly || row.IsLinked;
            row.IsSpecReadOnly = IsReadOnly;
        }
    }

    /// <summary>Updates the image shown in the Floorplan section of the Design tab.</summary>
    private void RefreshPreview()
    {
        try
        {
            if (!Floorplan.IsEmpty)
                FloorplanPreview = FloorplanRenderer.RenderToBitmap(Floorplan, UnderlayImage);
            else
                FloorplanPreview = UnderlayImage ?? _storedImage;
        }
        catch (Exception e)
        {
            Console.WriteLine($"[Olympus] Could not render floorplan: {e.Message}");
            FloorplanPreview = UnderlayImage ?? _storedImage;
        }
    }

    /// <summary>Writes the underlay and the floorplan image to Assets/Shielding and records their paths.</summary>
    private void SaveFloorplanFiles()
    {
        if (_underlayChanged)
        {
            Floorplan.UnderlayPath = UnderlayImage is null
                ? null
                : ImageService.SavePng(UnderlayImage, GlobalConfig.assetPath_Shielding,
                    ReuseName(Floorplan.UnderlayPath, "underlay"));
            _underlayChanged = false;
        }

        RefreshPreview();
        _design.FloorplanImagePath = FloorplanPreview is null
            ? null
            : ImageService.SavePng(FloorplanPreview, GlobalConfig.assetPath_Shielding,
                ReuseName(_design.FloorplanImagePath, "floorplan")) ?? _design.FloorplanImagePath;

        _design.FloorplanData = Floorplan.IsEmpty && Floorplan.UnderlayPath is null ? null : Floorplan.ToJson();
    }

    /// <summary>Keeps an existing file name so re-saving overwrites it instead of piling up copies.</summary>
    private static string ReuseName(string? storedPath, string prefix)
    {
        var existing = string.IsNullOrWhiteSpace(storedPath)
            ? null
            : Path.GetFileNameWithoutExtension(storedPath.Replace('\\', '/').Split('/').Last());
        return string.IsNullOrWhiteSpace(existing) ? $"{prefix}_{Guid.NewGuid():N}" : existing;
    }

    // -------------------------------------------------------------- helpers

    private string? Validate(out int? revision, out double? patients, out double? workload)
    {
        revision = null;
        patients = ParseNumber(PatientsPerWeekText);
        workload = ParseNumber(WorkloadPerPatientText);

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
        if (!string.IsNullOrWhiteSpace(TubeOutputText) && ParseNumber(TubeOutputText) is null or < 0)
            return "Tube output must be a non-negative number.";
        foreach (var (text, label) in new[]
                 {
                     (HeadProceduresText, "Head procedures per week"), (BodyProceduresText, "Body procedures per week"),
                     (HeadDlpText, "Head DLP"), (BodyDlpText, "Body DLP")
                 })
            if (!string.IsNullOrWhiteSpace(text) && ParseNumber(text) is null or < 0)
                return $"{label} must be a non-negative number.";
        if (!string.IsNullOrWhiteSpace(CtContrastPercentText) && ParseNumber(CtContrastPercentText) is null or < 0 or > 100)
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
        Recalculate();
    }

    /// <summary>One barrier of a CT design (NCRP 147 DLP method), from the CT workload and the drawing.</summary>
    private BarrierResult CalculateCt(BarrierRowViewModel row, FloorplanWall? wall) =>
        CtShieldingCalculator.Calculate(new CtBarrierInputs(
            ParseNumber(HeadProceduresText), ParseNumber(BodyProceduresText), ParseNumber(HeadDlpText), ParseNumber(BodyDlpText),
            ParseNumber(CtContrastPercentText), CtKvp, row.Material, ParseNumber(row.DistanceText),
            ParseNumber(row.OccupancyText), ParseNumber(row.DesignGoalText), row.IsPrimary, Floorplan.CtSharesFor(wall)));

    /// <summary>One barrier of a nuclear medicine design (TG-108 method): drawn walls use each source's distance;
    /// hand-entered rows put every source at the row's distance.</summary>
    private BarrierResult CalculateNm(BarrierRowViewModel row, FloorplanWall? wall)
    {
        var sources = Floorplan.NmSourcesFor(wall)
                      ?? (ParseNumber(row.DistanceText) is double d and > 0 ? Floorplan.NmSourcesAt(d) : new List<NmSourceInput>());
        return NmShieldingCalculator.Calculate(new NmBarrierInputs(sources, row.Material, ParseNumber(row.OccupancyText),
            ParseNumber(row.DesignGoalText), NmHourlyCheck));
    }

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

/// <summary>One barrier row in the design editor (entered by hand, or generated from a floorplan wall).</summary>
public partial class BarrierRowViewModel : ObservableObject
{
    [ObservableProperty] private string? _name;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPrimary), nameof(IsSecondary), nameof(UseFactorEditable), nameof(PreshieldingEditable),
        nameof(SecondaryKermaEditable), nameof(ShowPreshielding), nameof(ShowSecondaryKerma), nameof(UsesUseFactor))]
    private string? _barrierType;

    /// <summary>The design uses the CT (DLP) method: no use factor, preshielding or Table 4.7 component.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowPreshielding), nameof(ShowSecondaryKerma), nameof(UsesUseFactor), nameof(UseFactorEditable),
        nameof(HidesRadiographicInputs), nameof(MethodCellText), nameof(ShowMethodCellText))]
    private bool _isCtMethod;

    /// <summary>The design uses the nuclear medicine (TG-108) method: the workload is on the source locations.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowPreshielding), nameof(ShowSecondaryKerma), nameof(UsesUseFactor), nameof(UseFactorEditable),
        nameof(HidesRadiographicInputs), nameof(MethodCellText), nameof(ShowMethodCellText))]
    private bool _isNmMethod;

    /// <summary>Outside designs: the barrier records the designer's specification; nothing is calculated.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowPreshielding), nameof(ShowSecondaryKerma), nameof(UsesUseFactor), nameof(UseFactorEditable),
        nameof(HidesRadiographicInputs), nameof(MethodCellText), nameof(ShowMethodCellText), nameof(ShowCalculatedRequired))]
    private bool _isOutsideMethod;

    /// <summary>Shielding the design specifies to install (outside designs).</summary>
    [ObservableProperty] private string? _specifiedThickness;

    /// <summary>The required shielding as the outside designer gave it, e.g. "1/16 in Pb".</summary>
    [ObservableProperty] private string? _requiredByDesigner;

    /// <summary>CT, nuclear medicine and outside barriers have no use factor, preshielding or Table 4.7 component.</summary>
    public bool HidesRadiographicInputs => IsCtMethod || IsNmMethod || IsOutsideMethod;

    public bool ShowMethodCellText => (IsCtMethod || IsNmMethod) && !IsOutsideMethod;

    /// <summary>The Required cell shows the calculated value; outside designs type it in instead.</summary>
    public bool ShowCalculatedRequired => !IsOutsideMethod;

    public string MethodCellText => IsNmMethod ? "TG-108 sources" : IsCtMethod ? "CT scatter (DLP)" : "";

    public bool ShowPreshielding => IsPrimary && !HidesRadiographicInputs;
    public bool ShowSecondaryKerma => IsSecondary && !HidesRadiographicInputs;
    public bool UsesUseFactor => IsPrimary && !HidesRadiographicInputs;

    [ObservableProperty] private string? _adjacentArea;
    [ObservableProperty] private string? _material;
    [ObservableProperty] private string? _distanceText;
    [ObservableProperty] private string? _occupancyText;
    [ObservableProperty] private string? _useFactorText;
    [ObservableProperty] private string? _designGoalText;
    [ObservableProperty] private string? _thickness;
    [ObservableProperty] private string? _notes;

    /// <summary>NCRP 147 Table 4.7 K_sec¹ component (secondary barriers only).</summary>
    [ObservableProperty] private string? _secondaryKerma = NcrpTable47.DefaultComponent;

    /// <summary>Preshielding option (primary barriers only).</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsCustomPreshielding))]
    private string? _preshielding = ShieldingConstantsService.PreshieldNone;

    /// <summary>Custom x_pre (mm of the barrier material).</summary>
    [ObservableProperty] private string? _preshieldingCustomText;

    // ---- calculated outputs
    [ObservableProperty] private string _requiredDisplay = "—";
    [ObservableProperty] private string _requiredLongDisplay = "—";
    [ObservableProperty] private string? _requiredDetail;
    [ObservableProperty] private bool _hasCalculationProblem;

    /// <summary>max(0, required − existing).</summary>
    [ObservableProperty] private string _additionalDisplay = "—";
    [ObservableProperty] private string _additionalLongDisplay = "—";
    [ObservableProperty] private string? _additionalDetail;
    [ObservableProperty] private bool _needsAdditional;

    private BarrierResult? _result;

    /// <summary>Floorplan wall this row is generated from; such rows are edited on the Floorplan tab.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsLinked))]
    private string? _wallId;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEditable), nameof(CanRemove), nameof(UseFactorEditable), nameof(PreshieldingEditable),
        nameof(SecondaryKermaEditable))]
    private bool _isReadOnly;

    public string[] SecondaryKermaOptions => NcrpTable47.Components;
    public bool SecondaryKermaEditable => IsSecondary && !IsSpecReadOnly;

    /// <summary>
    /// Locks the shielding specification (existing thickness, material, preshielding, K_sec¹). Unlike
    /// <see cref="IsReadOnly"/> it stays unlocked for barriers drawn on the floorplan: those values are
    /// not derived from the drawing and are written back to the wall.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SpecEditable), nameof(PreshieldingEditable), nameof(SecondaryKermaEditable))]
    private bool _isSpecReadOnly;

    public bool SpecEditable => !IsSpecReadOnly;

    public string[] PreshieldingOptions => ShieldingConstantsService.PreshieldingOptions;
    public bool IsCustomPreshielding => Preshielding == ShieldingConstantsService.PreshieldCustom;
    public bool PreshieldingEditable => IsPrimary && !IsSpecReadOnly;

    private static readonly string[] InputProperties =
    {
        nameof(BarrierType), nameof(Material), nameof(DistanceText), nameof(OccupancyText), nameof(UseFactorText),
        nameof(DesignGoalText), nameof(Preshielding), nameof(PreshieldingCustomText), nameof(Name),
        nameof(SecondaryKerma), nameof(RequiredByDesigner)
    };

    /// <summary>True when a change to this property affects the calculated thickness.</summary>
    public static bool IsInputProperty(string? name) => name is not null && InputProperties.Contains(name);

    public void ApplyResult(BarrierResult result)
    {
        ApplyRequired(result);
        UpdateAdditional();
    }

    partial void OnThicknessChanged(string? value) => UpdateAdditional();

    /// <summary>Additional shielding = max(0, required − existing); negative values are reported as 0.</summary>
    private void UpdateAdditional()
    {
        var c = CultureInfo.CurrentCulture;
        if (_result is not { Ok: true, RequiredThickness: { } req } r)
        {
            AdditionalDisplay = "—";
            AdditionalLongDisplay = "—";
            AdditionalDetail = "Needs a calculated required thickness.";
            NeedsAdditional = false;
            return;
        }

        if (ThicknessParser.AdditionalNeeded(Thickness, req, r.RequiredLeadEquivalent, Material) is not { } add)
        {
            AdditionalDisplay = "—";
            AdditionalLongDisplay = "Existing thickness not understood";
            AdditionalDetail = $"Could not read the existing thickness '{Thickness}'. Enter e.g. 1.5, 1.5 mm, 1/16 in, 15 cm, or 0.8 mm Pb.";
            NeedsAdditional = false;
            return;
        }

        var unit = add.InLead ? " mm Pb" : " mm";
        AdditionalDisplay = add.Millimetres <= 0 ? "0 mm" : add.Millimetres.ToString("0.##", c) + unit;
        AdditionalLongDisplay = add.Millimetres <= 0
            ? "None – existing shielding is sufficient"
            : add.Millimetres.ToString("0.##", c) + (add.InLead ? " mm Pb" : " mm " + Material);
        NeedsAdditional = add.Millimetres > 0;

        var existing = string.IsNullOrWhiteSpace(Thickness)
            ? "none entered"
            : ThicknessParser.TryParse(Thickness, out var have, out var isLead)
                ? have.ToString("0.##", c) + (isLead ? " mm Pb" : " mm")
                : Thickness;
        var required = add.InLead && Material != "Lead"
            ? (r.RequiredLeadEquivalent ?? 0).ToString("0.##", c) + " mm Pb"
            : req.ToString("0.##", c) + " mm";
        AdditionalDetail = $"Additional = max(0, required − existing) = max(0, {required} − {existing})";
    }

    private void ApplyRequired(BarrierResult result)
    {
        _result = result;
        HasCalculationProblem = !result.Ok;
        RequiredDetail = result.Detail;
        if (!result.Ok || result.RequiredThickness is not { } x)
        {
            RequiredDisplay = "—";
            RequiredLongDisplay = result.Problem ?? "—";
            return;
        }

        var c = CultureInfo.CurrentCulture;
        if (x <= 0)
        {
            RequiredDisplay = "None";
            RequiredLongDisplay = "No shielding required";
            return;
        }

        RequiredDisplay = x.ToString("0.##", c) + " mm";
        RequiredLongDisplay = x.ToString("0.##", c) + " mm " + Material +
                              (Material != "Lead" && result.RequiredLeadEquivalent is { } pb
                                  ? "  (" + pb.ToString("0.##", c) + " mm Pb)"
                                  : "");
        if (Material != "Lead" && result.RequiredLeadEquivalent is { } pb2)
            RequiredDisplay += " (" + pb2.ToString("0.##", c) + " Pb)";
    }

    public string[] BarrierTypeOptions => ShieldingOptions.BarrierTypes;
    public string[] MaterialOptions => ShieldingOptions.Materials;

    /// <summary>The use factor only applies to primary barriers.</summary>
    public bool IsPrimary => BarrierType == "Primary";

    /// <summary>The K_sec¹ selection only applies to secondary barriers.</summary>
    public bool IsSecondary => !IsPrimary;

    public bool IsLinked => WallId is not null;
    public bool IsEditable => !IsReadOnly;
    public bool CanRemove => !IsReadOnly && !IsLinked;
    public bool UseFactorEditable => IsPrimary && !HidesRadiographicInputs && !IsReadOnly;

    public static BarrierRowViewModel From(ShieldingBarrier b) => new()
    {
        Name = b.Name,
        BarrierType = b.BarrierType,
        AdjacentArea = b.AdjacentArea,
        Material = b.Material,
        DistanceText = ShieldingDesignEditorViewModel.Format(b.Distance),
        OccupancyText = ShieldingDesignEditorViewModel.Format(b.OccupancyFactor),
        UseFactorText = ShieldingDesignEditorViewModel.Format(b.UseFactor),
        DesignGoalText = ShieldingDesignEditorViewModel.Format(b.DesignGoal),
        Thickness = b.Thickness,
        SpecifiedThickness = b.SpecifiedThickness,
        RequiredByDesigner = b.RequiredByDesigner,
        Notes = b.Notes,
        WallId = b.WallId,
        Preshielding = string.IsNullOrWhiteSpace(b.Preshielding) ? ShieldingConstantsService.PreshieldNone : b.Preshielding,
        PreshieldingCustomText = ShieldingDesignEditorViewModel.Format(b.PreshieldingCustom),
        SecondaryKerma = NcrpTable47.Normalize(b.SecondaryKerma)
    };

    public ShieldingBarrier ToModel() => new()
    {
        Name = Name?.Trim(),
        BarrierType = BarrierType,
        AdjacentArea = AdjacentArea?.Trim(),
        Material = Material,
        Distance = ShieldingDesignEditorViewModel.ParseNumber(DistanceText),
        OccupancyFactor = ShieldingDesignEditorViewModel.ParseNumber(OccupancyText),
        UseFactor = IsPrimary ? ShieldingDesignEditorViewModel.ParseNumber(UseFactorText) : null,
        DesignGoal = ShieldingDesignEditorViewModel.ParseNumber(DesignGoalText),
        Thickness = Thickness?.Trim(),
        SpecifiedThickness = string.IsNullOrWhiteSpace(SpecifiedThickness) ? null : SpecifiedThickness.Trim(),
        RequiredByDesigner = string.IsNullOrWhiteSpace(RequiredByDesigner) ? null : RequiredByDesigner.Trim(),
        Notes = Notes,
        WallId = WallId,
        Preshielding = IsPrimary ? Preshielding : ShieldingConstantsService.PreshieldNone,
        PreshieldingCustom = IsPrimary && IsCustomPreshielding ? ShieldingDesignEditorViewModel.ParseNumber(PreshieldingCustomText) : null,
        SecondaryKerma = IsSecondary ? NcrpTable47.Normalize(SecondaryKerma) : null,
        RequiredThickness = _result is { Ok: true } r ? r.RequiredThickness : null,
        RequiredLeadEquivalent = _result is { Ok: true } r2 ? r2.RequiredLeadEquivalent : null
    };

    public string? Validate()
    {
        if (string.IsNullOrWhiteSpace(Name)) return "a name is required.";

        if (!CheckNumber(DistanceText, 0, double.MaxValue, out var bad)) return $"distance '{bad}' is not a positive number.";
        if (ShieldingDesignEditorViewModel.ParseNumber(DistanceText) is 0) return "distance must be greater than 0 m.";
        if (!CheckNumber(OccupancyText, 0, 1, out bad)) return $"occupancy factor '{bad}' must be between 0 and 1.";
        if (IsPrimary && !CheckNumber(UseFactorText, 0, 1, out bad)) return $"use factor '{bad}' must be between 0 and 1.";
        if (!CheckNumber(DesignGoalText, 0, double.MaxValue, out bad)) return $"design goal '{bad}' is not a positive number.";
        if (IsPrimary && IsCustomPreshielding && !CheckNumber(PreshieldingCustomText, 0, double.MaxValue, out bad))
            return $"preshielding '{bad}' is not a positive number of mm.";
        return null;
    }

    private static bool CheckNumber(string? text, double min, double max, out string? bad)
    {
        bad = text;
        if (string.IsNullOrWhiteSpace(text)) return true;
        return ShieldingDesignEditorViewModel.ParseNumber(text) is { } v && v >= min && v <= max;
    }
}
