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
        var count = 0;
        const string openFailure = "That PDF could not be opened. Check it isn't password-protected or damaged.";
        if (await AttemptAsync(async () => count = await Task.Run(() => PdfDrawingImporter.PageCount(pdf)), openFailure) is not null)
        {
            // The fixed sentence, not the exception's own text.
            ValidationMessage = openFailure;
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
        var showFailure = $"Page {number} of the PDF could not be shown.";
        if (await AttemptAsync(async () =>
            {
                var page = await Task.Run(() => PdfDrawingImporter.RenderPage(pdf, number - 1));
                UnderlayImage = DocumentViewerViewModel.ToBitmap(page);
            }, showFailure) is not null)
        {
            // The fixed sentence, not the exception's own text.
            ValidationMessage = showFailure;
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
}
