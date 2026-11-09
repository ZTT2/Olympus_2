using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Data.Sqlite;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// The shielding verification editor (dialog opened from the Shielding page; architecture.md D24–D26).
///
/// Setup: date, surveyor, verification method, check source from the Test Equipment inventory (with + Add / Edit)
/// or x-ray beam settings, meter (an expired one can't be chosen), reading unit, detection mode, background and
/// tolerances, and the survey planner (guidance only). Measurements: the design's floorplan with a marker per point
/// (green Pass, red Fail, amber Inconclusive/Incomplete, grey no readings); Place Points adds a point where a wall is
/// clicked; floors, ceilings and other listed barriers get points from + Add Point. Every edit re-evaluates the whole
/// verification, so expected readings and results follow the typing. Results: per-barrier and overall result.
///
/// Draft → Complete → Signed: Save Draft, Complete (refused with an expired meter or check source; failed barriers
/// open follow-ups), Sign (locks it), Amend (a reason, a new version). Admin and Physicist only; others see it read-only.
/// </summary>
public partial class ShieldingVerificationEditorViewModel : ViewModelBase
{
    private readonly DialogManager _pageDialog;
    private readonly ShieldingDesign _design;
    private ShieldingVerification _v;
    private List<TestInstrument> _inventory = new();
    private bool _loading;
    private bool _suppressSelection;
    private readonly bool _nuclearMedicine;
    private readonly VerificationSectionContext _context;

    public ShieldingVerificationEditorViewModel(DialogManager pageDialog, Sites site, Units unit, ShieldingDesign design,
        ShieldingVerification? existing)
    {
        _pageDialog = pageDialog;
        _design = design;
        Dialog = new DialogManager();
        Dialog.Register<InstrumentEditorView, InstrumentEditorViewModel>();
        Dialog.Register<SignTestView, SignTestViewModel>();

        UnitDisplay = $"{site.Name} · {unit.Modality} · {unit.Make} {unit.Model}" +
                      (string.IsNullOrWhiteSpace(unit.Room) ? "" : $" · Room {unit.Room}");
        DesignDisplay = design.Revision is null ? design.Name ?? "Shielding design" : $"{design.Name} · {design.RevisionDisplay}";
        CanEditAccess = GlobalConfig.currentUser is not { } user || ClientAccess.CanEdit(user);

        Floorplan = FloorplanModel.FromJson(design.FloorplanData);
        UnderlayImage = ImageService.TryLoad(Floorplan.UnderlayPath);
        TubeOutputDisplay = design.TubeOutput is { } output
            ? $"Design tube output {output.ToString("0.###", CultureInfo.CurrentCulture)} mGy/mA·min at 1 m (used to cross-check the open reading)"
            : "The design has no measured tube output, so open readings aren't cross-checked.";

        // Inspection height defaults to full height for nuclear medicine and PET rooms, 2.1 m otherwise.
        _nuclearMedicine = design.IsNm || ShieldingOptions.DefaultCalculationMethodFor(unit.Modality) == ShieldingOptions.MethodNuclearMedicine;
        _v = existing ?? new ShieldingVerification
        {
            DesignId = design.DesignID ?? 0, UnitId = unit.id ?? 0, Date = DateTime.Today,
            Surveyor = GlobalConfig.currentUser?.DisplayName,
            Barriers = ShieldingVerificationManager.BarriersFromDesign(design, _nuclearMedicine)
        };
        _context = new VerificationSectionContext(() => _v, Guid.NewGuid().ToString("N"), () => Changed(), () => IsReadOnly);
        IsNew = existing is null;
        LoadInventory();
        Load(_v);
    }

    // ------------------------------------------------------------------ dialog, context and state

    /// <summary>Nested dialogs (check source, sign) open in the editor's own host.</summary>
    public DialogManager Dialog { get; }

    public string UnitDisplay { get; }
    public string DesignDisplay { get; }
    public FloorplanModel Floorplan { get; }
    public Bitmap? UnderlayImage { get; }
    public string TubeOutputDisplay { get; }
    public bool HasFloorplan => !Floorplan.IsEmpty;

    /// <summary>The signed-in user may change verifications (Admin, Physicist).</summary>
    public bool CanEditAccess { get; }

    public bool IsNew { get; private set; }

    /// <summary>Something was saved or signed; the Shielding page refreshes its list.</summary>
    public bool HasSaved { get; private set; }

    /// <summary>The verification as it stands (for tests and the page).</summary>
    public ShieldingVerification Verification => _v;

    [ObservableProperty] private int _selectedTabIndex;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEditable), nameof(IsReadOnly), nameof(CanSaveDraft), nameof(CanComplete), nameof(CanSign),
        nameof(CanAmend), nameof(Title), nameof(StatusText))]
    private bool _isAmending;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanSign))]
    private bool _isDirty;

    [ObservableProperty] private string? _amendmentReason;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasValidationMessage))]
    private string? _validationMessage;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasInfoMessage))]
    private string? _infoMessage;

    public bool HasValidationMessage => !string.IsNullOrWhiteSpace(ValidationMessage);
    public bool HasInfoMessage => !string.IsNullOrWhiteSpace(InfoMessage) && !HasValidationMessage;

    partial void OnValidationMessageChanged(string? value) => OnPropertyChanged(nameof(HasInfoMessage));

    public bool IsSigned => _v.IsSigned;
    public bool IsEditable => CanEditAccess && (!IsSigned || IsAmending);
    public bool IsReadOnly => !IsEditable;
    public bool CanSaveDraft => IsEditable && !IsSigned;
    public bool CanComplete => IsEditable && !IsSigned;
    public bool CanSign => CanEditAccess && !IsSigned && _v.Id is not null && _v.Status == VerificationStatuses.Complete && !IsDirty;
    public bool CanAmend => CanEditAccess && IsSigned && !IsAmending;

    public string Title => IsAmending ? "Amend Signed Shielding Verification"
        : IsNew ? "New Shielding Verification" : "Shielding Verification";

    public string Description => $"Measure each barrier of \"{_design.Name}\" and compare its lead equivalent with the specification.";

    public string StatusText
    {
        get
        {
            var status = _v.IsSigned
                ? $"Signed by {_v.SignedBy}{(string.IsNullOrWhiteSpace(_v.SignedCredentials) ? "" : $", {_v.SignedCredentials}")} on {_v.SignedDate!.Value.ToLocalTime():d}"
                : _v.Id is null ? "Not saved yet" : _v.Status;
            return _v.Version > 1 ? $"{status} · version {_v.Version.ToString(CultureInfo.CurrentCulture)}" : status;
        }
    }

    // ------------------------------------------------------------------ setup

    public IReadOnlyList<string> MethodOptions => VerificationMethods.All;
    public IReadOnlyList<string> DetectionModeOptions => DetectionModes.All;
    public IReadOnlyList<string> ReadingUnitOptions => IsXRayMethod ? ReadingUnits.IntegrateUnits : ReadingUnits.RateUnits;

    [ObservableProperty] private DateTime? _date;
    [ObservableProperty] private string? _surveyor;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCheckSourceMethod), nameof(IsXRayMethod), nameof(ReadingUnitOptions), nameof(ShowPlanner))]
    private string _method = VerificationMethods.CheckSource;

    public bool IsCheckSourceMethod => Method == VerificationMethods.CheckSource;
    public bool IsXRayMethod => Method == VerificationMethods.XRayBeam;

    public ObservableCollection<TestInstrument> CheckSources { get; } = new();
    public ObservableCollection<TestInstrument> Meters { get; } = new();

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanEditCheckSource))]
    private TestInstrument? _selectedCheckSource;

    [ObservableProperty] private TestInstrument? _selectedMeter;

    public bool CanEditCheckSource => IsEditable && SelectedCheckSource is not null;

    /// <summary>The check source as recorded on the verification (its snapshot) with the activity on the survey date.</summary>
    [ObservableProperty] private string _checkSourceText = "No check source chosen.";

    [ObservableProperty] private string _meterText = "No meter chosen.";

    /// <summary>A meter or check source that is (or will be, at the survey date) out of calibration.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasInstrumentWarning))]
    private string? _instrumentWarning;

    public bool HasInstrumentWarning => !string.IsNullOrWhiteSpace(InstrumentWarning);

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsCountMode))]
    private string _readingUnit = ReadingUnits.MicroSievertPerHour;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsCountMode))]
    private string _detectionMode = DetectionModes.Rate;

    public bool IsCountMode => DetectionMode == DetectionModes.Count;

    [ObservableProperty] private string? _backgroundText;
    [ObservableProperty] private string? _tolerancePercentText;
    [ObservableProperty] private string? _passPercentText;
    [ObservableProperty] private string? _xrayKvpText;
    [ObservableProperty] private string? _xrayMasText;
    [ObservableProperty] private string? _xrayFiltration;
    [ObservableProperty] private string? _notes;

    partial void OnDateChanged(DateTime? value) { UpdateInstrumentTexts(); Changed(setup: true); }
    partial void OnSurveyorChanged(string? value) => Changed();
    partial void OnBackgroundTextChanged(string? value) => Changed(setup: true);
    partial void OnTolerancePercentTextChanged(string? value) => Changed();
    partial void OnPassPercentTextChanged(string? value) => Changed();
    partial void OnXrayKvpTextChanged(string? value) => Changed();
    partial void OnXrayMasTextChanged(string? value) => Changed();
    partial void OnXrayFiltrationChanged(string? value) => Changed();
    partial void OnNotesChanged(string? value) => Changed();

    partial void OnMethodChanged(string value)
    {
        if (_loading) return;
        // Keep the reading unit valid for the method: integrated units for an x-ray exposure, rates or counts for a source.
        if (IsXRayMethod && !ReadingUnits.IsIntegrate(ReadingUnit)) ReadingUnit = ReadingUnits.MicroGray;
        else if (IsCheckSourceMethod && ReadingUnits.IsIntegrate(ReadingUnit)) ReadingUnit = ReadingUnits.MicroSievertPerHour;
        Changed(setup: true);
    }

    partial void OnReadingUnitChanged(string value)
    {
        if (_loading) return;
        DetectionMode = ReadingUnits.ModeFor(value);
        if (SelectedMeter is { } meter) { _v.ReadingUnit = value; _v.UseMeter(meter); }
        Changed(setup: true);
    }

    partial void OnDetectionModeChanged(string value) => Changed(setup: true);

    partial void OnSelectedCheckSourceChanged(TestInstrument? value)
    {
        if (_loading || _suppressSelection || value is null) return;
        _v.UseCheckSource(value);
        UpdateInstrumentTexts();
        Changed(setup: true);
    }

    partial void OnSelectedMeterChanged(TestInstrument? oldValue, TestInstrument? newValue)
    {
        if (_loading || _suppressSelection || newValue is null) return;
        var day = Date ?? DateTime.Today;
        if (newValue.IsExpiredOn(day))
        {
            ValidationMessage = $"{newValue.Label}'s calibration expired on {newValue.CalibrationDueDisplay}. Choose another meter, or record its new calibration on the Test Equipment page.";
            _suppressSelection = true;
            SelectedMeter = oldValue;
            _suppressSelection = false;
            return;
        }

        ValidationMessage = null;
        _v.ReadingUnit = ReadingUnit;
        _v.UseMeter(newValue);
        UpdateInstrumentTexts();
        Changed(setup: true);
    }

    // ------------------------------------------------------------------ survey planner

    [ObservableProperty] private string? _plannerSourceDistanceText = VerificationText.Format(SurveyPlanner.DefaultSourceDistance);
    [ObservableProperty] private string? _plannerDetectorDistanceText = VerificationText.Format(SurveyPlanner.DefaultDetectorDistance);
    [ObservableProperty] private string? _plannerCountTimeText;
    [ObservableProperty] private string? _plannerDetectionLimitText;
    [ObservableProperty] private string? _plannerCountsPerUnitText;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasPlannerMessage))]
    private string? _plannerMessage;

    public ObservableCollection<PlannerRow> PlannerRows { get; } = new();
    public bool ShowPlanner => IsCheckSourceMethod;
    public bool HasPlannerMessage => !string.IsNullOrWhiteSpace(PlannerMessage);

    partial void OnPlannerSourceDistanceTextChanged(string? value) => UpdatePlanner();
    partial void OnPlannerDetectorDistanceTextChanged(string? value) => UpdatePlanner();
    partial void OnPlannerCountTimeTextChanged(string? value) => UpdatePlanner();
    partial void OnPlannerDetectionLimitTextChanged(string? value) => UpdatePlanner();
    partial void OnPlannerCountsPerUnitTextChanged(string? value) => UpdatePlanner();

    // ------------------------------------------------------------------ measurements

    public ObservableCollection<VerificationBarrierViewModel> Barriers { get; } = new();

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasSelectedBarrier), nameof(CanAddPoint))]
    private VerificationBarrierViewModel? _selectedBarrier;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanRemovePoint))]
    private VerificationPointViewModel? _selectedPoint;

    /// <summary>The floorplan's marker selection (a <see cref="VerificationPointViewModel"/>).</summary>
    [ObservableProperty] private object? _selectedMarkerTag;

    [ObservableProperty] private IReadOnlyList<FloorplanMarker> _markers = Array.Empty<FloorplanMarker>();

    /// <summary>Place Points mode: a click on a wall adds a point there.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(PointHint))]
    private bool _isPlacingPoints;

    /// <summary>Place Voids mode: a click on a wall records a void there (✕ marker).</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(PointHint))]
    private bool _isPlacingVoids;

    /// <summary>The selected barrier's section tab: 0 Thickness, 1 Inspection, 2 Void Test, 3 Notes.</summary>
    [ObservableProperty] private int _barrierTabIndex;

    public const int ThicknessTab = 0;
    public const int InspectionTab = 1;
    public const int VoidTestTab = 2;
    public const int NotesTab = 3;

    /// <summary>Photos of the verification as a whole (Setup tab).</summary>
    [ObservableProperty] private PhotoListViewModel? _verificationPhotos;

    partial void OnIsPlacingPointsChanged(bool value)
    {
        if (value) IsPlacingVoids = false;
    }

    partial void OnIsPlacingVoidsChanged(bool value)
    {
        if (!value) return;
        IsPlacingPoints = false;
        BarrierTabIndex = VoidTestTab;
    }

    public bool HasSelectedBarrier => SelectedBarrier is not null;
    public bool CanAddPoint => IsEditable && SelectedBarrier is not null;
    public bool CanRemovePoint => IsEditable && SelectedPoint is not null;
    public bool CanAddVoid => IsEditable && SelectedBarrier is not null;

    public string PointHint => IsPlacingPoints
        ? "Click a wall to add a point there. Floors, ceilings and other listed barriers: select them on the right and use + Add Point."
        : IsPlacingVoids
            ? "Click a wall where you found a void to mark it ✕. Floors, ceilings and other listed barriers: use + Add Void on the Void Test tab."
            : "Click a wall or a marker to select it. Turn on Place Points or Place Voids to add them by clicking walls.";

    partial void OnSelectedMarkerTagChanged(object? value)
    {
        switch (value)
        {
            case VerificationPointViewModel point:
                if (SelectedBarrier != point.Barrier) SelectedBarrier = point.Barrier;
                SelectedPoint = point;
                break;
            case VoidViewModel gap:
                if (SelectedBarrier != gap.Barrier) SelectedBarrier = gap.Barrier;
                gap.Barrier.VoidTest.SelectedVoid = gap;
                BarrierTabIndex = VoidTestTab;
                break;
        }
    }

    partial void OnSelectedPointChanged(VerificationPointViewModel? value)
    {
        if (!ReferenceEquals(SelectedMarkerTag, value)) SelectedMarkerTag = value;
    }

    partial void OnSelectedBarrierChanged(VerificationBarrierViewModel? value)
    {
        if (SelectedPoint is { } p && p.Barrier != value) SelectedPoint = null;
        OnPropertyChanged(nameof(CanAddVoid));
    }

    // ------------------------------------------------------------------ results

    [ObservableProperty] private string? _overallResult;
    [ObservableProperty] private string? _overallReason;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(OverallBrush))] [NotifyPropertyChangedFor(nameof(OverallForegroundBrush))]
    private FloorplanMarkerState _overallState;

    public Avalonia.Media.IBrush OverallBrush => FloorplanMarkerRenderer.BrushFor(OverallState);
    public Avalonia.Media.IBrush OverallForegroundBrush => FloorplanMarkerRenderer.ForegroundFor(OverallState);

    /// <summary>The check energy every lead equivalent is quoted at, or why there isn't one yet.</summary>
    [ObservableProperty] private string? _energyText;

    // ------------------------------------------------------------------ loading

    private void LoadInventory()
    {
        try { _inventory = InstrumentManager.GetInstruments(); }
        catch (Exception e) when (e is SqliteException or InvalidOperationException) { _inventory = new List<TestInstrument>(); }

        _suppressSelection = true;
        CheckSources.Clear();
        foreach (var source in _inventory.Where(i => i.IsCheckSource)) CheckSources.Add(source);
        Meters.Clear();
        foreach (var meter in _inventory.Where(i => i.Category is { } c && TestInstrument.ReadingCategories.Contains(c))) Meters.Add(meter);
        SelectedCheckSource = CheckSources.FirstOrDefault(s => s.Id == _v.SourceInstrumentId);
        SelectedMeter = Meters.FirstOrDefault(m => m.Id == _v.MeterInstrumentId);
        _suppressSelection = false;
    }

    private void Load(ShieldingVerification v)
    {
        _loading = true;
        _v = v;

        // A draft picks up barriers added to the design since it was started; a completed or signed one keeps its own.
        if (!v.IsComplete)
            foreach (var barrier in ShieldingVerificationManager.BarriersFromDesign(_design, _nuclearMedicine))
                if (v.Barriers.All(b => b.BarrierKey != barrier.BarrierKey))
                    v.Barriers.Add(barrier);

        // Verifications from before Phase 8 have no inspection height yet.
        foreach (var barrier in v.Barriers.Where(b => b.InspectionHeight is null && !b.InspectionFullHeight))
            barrier.UseDefaultInspectionHeight(_nuclearMedicine);

        Date = v.Date;
        Surveyor = v.Surveyor;
        Method = v.Method;
        ReadingUnit = v.ReadingUnit;
        DetectionMode = v.DetectionMode;
        BackgroundText = VerificationText.Format(v.Background);
        TolerancePercentText = VerificationText.Format(v.ReferenceTolerancePercent);
        PassPercentText = VerificationText.Format(Math.Round(v.PassFraction * 100, 4));
        XrayKvpText = v.XrayKvp?.ToString(CultureInfo.CurrentCulture);
        XrayMasText = VerificationText.Format(v.XrayMas);
        XrayFiltration = v.XrayFiltration;
        Notes = v.Notes;
        AmendmentReason = null;

        _suppressSelection = true;
        SelectedCheckSource = CheckSources.FirstOrDefault(s => s.Id == v.SourceInstrumentId);
        SelectedMeter = Meters.FirstOrDefault(m => m.Id == v.MeterInstrumentId);
        _suppressSelection = false;

        var walls = Floorplan.Walls.Select(w => w.Id).ToHashSet();
        var keep = SelectedBarrier?.Key;
        Barriers.Clear();
        foreach (var barrier in v.Barriers)
        {
            var row = new VerificationBarrierViewModel(barrier, walls.Contains(barrier.BarrierKey), _context);
            foreach (var point in v.PointsFor(barrier).OrderBy(p => p.SortOrder))
                row.Points.Add(new VerificationPointViewModel(point, row, () => Changed(), () => IsReadOnly));
            Barriers.Add(row);
        }

        SelectedBarrier = Barriers.FirstOrDefault(b => b.Key == keep) ?? Barriers.FirstOrDefault();
        SelectedPoint = null;
        VerificationPhotos = new PhotoListViewModel(_context, PhotoOwnerKinds.Verification);
        _loading = false;

        UpdateInstrumentTexts();
        Recalculate();
        UpdatePlanner();
        IsDirty = false;
        RaiseStateChanged();
    }

    private void RaiseStateChanged()
    {
        foreach (var name in new[]
                 {
                     nameof(IsSigned), nameof(IsEditable), nameof(IsReadOnly), nameof(CanSaveDraft), nameof(CanComplete), nameof(CanSign),
                     nameof(CanAmend), nameof(CanAddPoint), nameof(CanRemovePoint), nameof(CanEditCheckSource), nameof(Title), nameof(StatusText),
                     nameof(IsNew), nameof(CanAddVoid)
                 })
            OnPropertyChanged(name);
        foreach (var barrier in Barriers) barrier.RefreshAccess();
        VerificationPhotos?.RefreshAccess();
    }

    // ------------------------------------------------------------------ live calculation

    private void Changed(bool setup = false)
    {
        if (_loading) return;
        IsDirty = true;
        Recalculate();
        if (setup) UpdatePlanner();
    }

    /// <summary>Copies the Setup fields onto the verification (blank or unreadable numbers count as missing).</summary>
    private void ApplySetup()
    {
        _v.Date = (Date ?? DateTime.Today).Date;
        _v.Surveyor = string.IsNullOrWhiteSpace(Surveyor) ? null : Surveyor.Trim();
        _v.Method = Method;
        _v.ReadingUnit = ReadingUnit;
        _v.DetectionMode = DetectionMode;
        _v.Background = VerificationText.Parse(BackgroundText);
        if (VerificationText.Parse(TolerancePercentText) is { } tol and >= 0) _v.ReferenceTolerancePercent = tol;
        else if (string.IsNullOrWhiteSpace(TolerancePercentText)) _v.ReferenceTolerancePercent = 0;
        if (VerificationText.Parse(PassPercentText) is { } pass and > 0 and <= 100) _v.PassFraction = pass / 100;
        _v.XrayKvp = VerificationText.Parse(XrayKvpText) is { } kvp ? (int)Math.Round(kvp) : null;
        _v.XrayMas = VerificationText.Parse(XrayMasText);
        _v.XrayFiltration = string.IsNullOrWhiteSpace(XrayFiltration) ? null : XrayFiltration.Trim();
        _v.Notes = string.IsNullOrWhiteSpace(Notes) ? null : Notes.Trim();

        var order = 0;
        var number = 0;
        _v.Points = new List<ShieldingVerificationPoint>();
        foreach (var barrier in Barriers)
        foreach (var point in barrier.Points)
        {
            point.Point.SortOrder = order++;
            point.Point.BarrierKey = barrier.Key;
            point.Number = ++number;
            _v.Points.Add(point.Point);
        }

        // Inspection items with an answer or a note, and every void, from the barrier sections.
        _v.InspectionItems = Barriers.SelectMany(b => b.Inspection.StoredItems).ToList();
        _v.Voids = new List<ShieldingVoid>();
        foreach (var barrier in Barriers)
        foreach (var gap in barrier.VoidTest.Voids)
        {
            gap.Void.BarrierKey = barrier.Key;
            _v.Voids.Add(gap.Void);
        }
    }

    /// <summary>Re-evaluates every point, barrier and the verification, and redraws the markers.</summary>
    public void Recalculate()
    {
        if (_loading) return;
        ApplySetup();
        ShieldingVerificationCalculator.Evaluate(_v, _design);

        var energy = ShieldingVerificationCalculator.EnergyFor(_v, out var problem);
        EnergyText = energy is not null ? $"Lead equivalents at {energy.Label}." : problem;
        foreach (var barrier in Barriers)
        {
            foreach (var point in barrier.Points)
            {
                var evaluation = ShieldingVerificationCalculator.EvaluatePoint(_v, barrier.Barrier, point.Point, energy, problem, _design.TubeOutput);
                // Show the expected open reading as soon as the distances are in, before any reading is typed.
                var openDistance = point.Point.OpenDistance ?? point.Point.ShieldedDistance;
                var expected = evaluation.ExpectedOpenReading ??
                               (openDistance is { } d && d > 0 ? ShieldingVerificationCalculator.ExpectedOpenReading(_v, d, _design.TubeOutput) : null);
                point.Show(evaluation with { ExpectedOpenReading = expected }, _v.ReadingUnit, energy?.Label);
            }

            var points = barrier.Points.Select(p => p.Point).ToList();
            var voidTest = ShieldingVerificationSections.EvaluateVoidTest(_v, barrier.Barrier, points,
                barrier.VoidTest.Voids.Select(x => x.Void).ToList(), energy, _design.TubeOutput,
                (VerificationText.Parse(PlannerSourceDistanceText) ?? SurveyPlanner.DefaultSourceDistance) +
                (VerificationText.Parse(PlannerDetectorDistanceText) ?? SurveyPlanner.DefaultDetectorDistance));
            barrier.VoidTest.Show(voidTest, _v.ReadingUnit, barrier.Points);
            barrier.Refresh();
        }

        OverallResult = _v.Result;
        OverallReason = _v.ResultReason;
        OverallState = VerificationText.StateFor(_v.Result, Barriers.Any(b => b.Points.Any(p => p.HasReadings)));
        Markers = Barriers.SelectMany(b => b.Points)
            .Where(p => p.Point.X is not null && p.Point.Y is not null)
            .Select(p => new FloorplanMarker(p.Point.X!.Value, p.Point.Y!.Value, p.Number.ToString(CultureInfo.CurrentCulture), p.State, p))
            .Concat(Barriers.SelectMany(b => b.VoidTest.Voids)
                .Where(x => x.IsOnFloorplan)
                .Select(x => new FloorplanMarker(x.Void.X!.Value, x.Void.Y!.Value, x.DisplayName, FloorplanMarkerState.Void, x)))
            .ToList();
    }

    private void UpdateInstrumentTexts()
    {
        var day = (Date ?? DateTime.Today).Date;
        if (string.IsNullOrWhiteSpace(_v.SourceNuclide) && _v.SourceActivity is null)
            CheckSourceText = "No check source chosen.";
        else
        {
            var activity = _v.SourceActivity is { } a ? TestInstrument.FormatActivity(a, _v.SourceActivityUnit) : "activity not recorded";
            var reference = _v.SourceReferenceDate is { } r ? $" on {r:d}" : "";
            var today = "";
            if (_v.SourceActivity is { } original && _v.SourceReferenceDate is { } refDate &&
                RadionuclideDataService.Get(_v.SourceNuclide) is { } n)
                today = $" → {TestInstrument.FormatActivity(n.ActivityAt(original, refDate, day), _v.SourceActivityUnit)} on {day:d}";
            CheckSourceText = $"{_v.SourceName ?? "Check source"} · {_v.SourceNuclide} · {activity}{reference}{today}";
        }

        MeterText = _v.MeterName is null
            ? "No meter chosen."
            : $"{_v.MeterName}{(string.IsNullOrWhiteSpace(_v.MeterSerialNumber) ? "" : $" (S/N {_v.MeterSerialNumber})")} · calibration due " +
              $"{_v.MeterCalibrationDue?.ToString("d", CultureInfo.CurrentCulture) ?? "not recorded"}" +
              (_v.MeterMaxReading is { } max ? $" · max {VerificationText.Show(max, _v.ReadingUnit)}" : "");

        var problems = new List<string>();
        if (_v.MeterCalibrationDue is { } meterDue && TestInstrument.StateOf(meterDue, day) == CalibrationState.Expired)
            problems.Add($"The meter's calibration expired on {meterDue:d}.");
        if (IsCheckSourceMethod && _v.SourceCalibrationDue is { } sourceDue && TestInstrument.StateOf(sourceDue, day) == CalibrationState.Expired)
            problems.Add($"The check source's certificate or leak test was due on {sourceDue:d}.");
        InstrumentWarning = problems.Count == 0 ? null : string.Join(" ", problems) + " The verification can be saved as a draft but not completed.";
    }

    private void UpdatePlanner()
    {
        if (_loading) return;
        PlannerRows.Clear();
        foreach (var barrier in Barriers) barrier.PlanText = null;
        if (!IsCheckSourceMethod)
        {
            PlannerMessage = null;
            return;
        }

        ApplySetup();
        if (string.IsNullOrWhiteSpace(_v.SourceNuclide))
        {
            PlannerMessage = "Choose a check source to see the expected readings and which sources are strong enough.";
            return;
        }

        var settings = PlannerSettings.From(_v, VerificationText.Parse(PlannerCountTimeText), VerificationText.Parse(PlannerDetectionLimitText),
            VerificationText.Parse(PlannerCountsPerUnitText),
            VerificationText.Parse(PlannerSourceDistanceText) is { } sd and > 0 ? sd : SurveyPlanner.DefaultSourceDistance,
            VerificationText.Parse(PlannerDetectorDistanceText) is { } dd and >= 0 ? dd : SurveyPlanner.DefaultDetectorDistance);
        var candidates = SurveyPlanner.FromInventory(_inventory);
        var source = PlannerSource.From(_v);
        foreach (var barrier in Barriers)
        {
            var plan = SurveyPlanner.Plan(barrier.Barrier, source, settings);
            PlannerRows.Add(PlannerRow.From(plan, _v.ReadingUnit, SurveyPlanner.StrongEnough(barrier.Barrier, candidates, settings)));
            barrier.PlanText = plan.ExpectedOpenReading is null
                ? plan.Problem
                : $"Planner ({source.Name}, {VerificationText.Show(settings.SourceDistance)} m + {VerificationText.Show(settings.DetectorDistance)} m): " +
                  $"open {VerificationText.Show(plan.ExpectedOpenReading, _v.ReadingUnit)}, shielded {VerificationText.Show(plan.ExpectedShieldedReading, _v.ReadingUnit)}" +
                  (plan.Detectable == false ? " — below the detection limit" : "") + (plan.OverMaximum ? " — over the meter maximum" : "");
        }

        PlannerMessage = settings.IsCount && settings.CountsPerMicroSievertPerHour is null
            ? "In count mode the planner needs the meter's response (cpm per µSv/h) to predict readings."
            : null;
    }

    // ------------------------------------------------------------------ check sources

    [RelayCommand]
    private void AddCheckSource() => OpenCheckSourceEditor(null);

    [RelayCommand]
    private void EditCheckSource()
    {
        if (SelectedCheckSource is { } source) OpenCheckSourceEditor(source);
    }

    private void OpenCheckSourceEditor(TestInstrument? existing)
    {
        if (!IsEditable) return;
        var editor = InstrumentEditorViewModel.ForCheckSource(Dialog, existing);
        Dialog.CreateDialog(editor)
            .WithSuccessCallback(_ => CheckSourceSaved(editor.Result))
            .Dismissible()
            .Show();
    }

    /// <summary>After the check-source dialog saves: reload the inventory and use the saved source.</summary>
    public void CheckSourceSaved(TestInstrument? saved)
    {
        LoadInventory();
        if (saved?.Id is not { } id) return;
        var source = CheckSources.FirstOrDefault(s => s.Id == id);
        if (source is null) return;
        if (SelectedCheckSource?.Id == id)
        {
            _v.UseCheckSource(source);         // edited: take the new snapshot
            _suppressSelection = true;
            SelectedCheckSource = source;
            _suppressSelection = false;
            UpdateInstrumentTexts();
            Changed(setup: true);
        }
        else
        {
            SelectedCheckSource = source;
        }
    }

    // ------------------------------------------------------------------ points

    [RelayCommand]
    private void Pick(FloorplanPick? pick)
    {
        if (pick is null) return;
        if (pick.Wall is not { } wall)
        {
            if (IsPlacingPoints && IsEditable) InfoMessage = "Click on a wall to place a point there.";
            return;
        }

        var barrier = Barriers.FirstOrDefault(b => b.Key == wall.Id);
        if (barrier is null)
        {
            InfoMessage = $"\"{wall.Name}\" has no barrier on this verification. Save the design so the wall becomes a barrier, then start a new verification.";
            return;
        }

        SelectedBarrier = barrier;
        if (IsPlacingPoints && IsEditable) AddPointTo(barrier, pick.World.X, pick.World.Y);
        else if (IsPlacingVoids && IsEditable) AddVoidTo(barrier, pick.World.X, pick.World.Y);
    }

    [RelayCommand]
    private void AddVoid()
    {
        if (SelectedBarrier is { } barrier && IsEditable) AddVoidTo(barrier, null, null);
    }

    /// <summary>Records a void on a barrier (at a floorplan position for walls) and shows it on the Void Test tab.</summary>
    public VoidViewModel AddVoidTo(VerificationBarrierViewModel barrier, double? x, double? y)
    {
        var row = barrier.VoidTest.AddVoid(x, y);
        SelectedBarrier = barrier;
        BarrierTabIndex = VoidTestTab;
        InfoMessage = null;
        return row;
    }

    [RelayCommand]
    private void RemoveVoid()
    {
        if (!IsEditable || SelectedBarrier?.VoidTest is not { SelectedVoid: { } gap } voidTest) return;
        voidTest.RemoveVoid(gap);
    }

    [RelayCommand]
    private void AddPoint()
    {
        if (SelectedBarrier is { } barrier && IsEditable) AddPointTo(barrier, null, null);
    }

    /// <summary>Adds a point to a barrier (at a floorplan position for walls), with the planner's distances.</summary>
    public VerificationPointViewModel AddPointTo(VerificationBarrierViewModel barrier, double? x, double? y)
    {
        var point = new ShieldingVerificationPoint
        {
            BarrierKey = barrier.Key, X = x, Y = y,
            Label = $"{barrier.Label} {(barrier.Points.Count + 1).ToString(CultureInfo.CurrentCulture)}",
            SourceDistance = VerificationText.Parse(PlannerSourceDistanceText) ?? SurveyPlanner.DefaultSourceDistance,
            DetectorDistance = VerificationText.Parse(PlannerDetectorDistanceText) ?? SurveyPlanner.DefaultDetectorDistance
        };
        var row = new VerificationPointViewModel(point, barrier, () => Changed(), () => IsReadOnly);
        barrier.Points.Add(row);
        Changed();
        SelectedBarrier = barrier;
        SelectedPoint = row;
        InfoMessage = null;
        return row;
    }

    [RelayCommand]
    private void RemovePoint()
    {
        if (SelectedPoint is not { } point || !IsEditable) return;
        point.Photos.RemoveAll();
        point.Barrier.Points.Remove(point);
        SelectedPoint = null;
        Changed();
    }

    // ------------------------------------------------------------------ saving, signing, amending

    /// <summary>The first field that isn't a number, or another reason the verification can't be saved.</summary>
    private string? InputProblem()
    {
        foreach (var (name, text) in new[]
                 {
                     ("background", BackgroundText), ("reference tolerance", TolerancePercentText), ("pass percentage", PassPercentText),
                     ("kVp", XrayKvpText), ("mAs", XrayMasText)
                 })
        {
            VerificationText.Parse(text, out var valid);
            if (!valid) return $"The {name} \"{text}\" isn't a number.";
        }

        if (VerificationText.Parse(PassPercentText) is { } pass && pass is <= 0 or > 100)
            return "The pass percentage must be between 0 and 100.";
        if (Date is null) return "Choose the survey date.";
        return Barriers.SelectMany(b => b.Points).Select(p => p.InvalidField()).FirstOrDefault(p => p is not null) ??
               Barriers.Select(b => b.InvalidField()).FirstOrDefault(p => p is not null);
    }

    [RelayCommand]
    private void SaveDraft() => Save(VerificationStatuses.Draft);

    [RelayCommand]
    private void Complete() => Save(VerificationStatuses.Complete);

    [RelayCommand]
    private void SaveAmendment()
    {
        if (string.IsNullOrWhiteSpace(AmendmentReason))
        {
            ValidationMessage = "Give a reason for the amendment.";
            return;
        }

        Save(VerificationStatuses.Signed);
    }

    /// <summary>Saves with the given status; returns true when it was stored.</summary>
    public bool Save(string status)
    {
        ValidationMessage = null;
        InfoMessage = null;
        if (!IsEditable) return false;
        if (InputProblem() is { } problem)
        {
            ValidationMessage = problem;
            return false;
        }

        Recalculate();
        var previousStatus = _v.Status;
        _v.Status = IsSigned ? VerificationStatuses.Signed : status;
        _v.AmendmentReason = IsSigned ? AmendmentReason?.Trim() : null;
        int failed;
        try
        {
            ShieldingVerificationManager.Save(_v);
            failed = _v.IsComplete ? _v.Barriers.Count(b => b.Result == VerificationResults.Fail) : 0;
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException or UnauthorizedAccessException or SqliteException)
        {
            _v.Status = previousStatus;
            ValidationMessage = e.Message;
            return false;
        }

        HasSaved = true;
        IsNew = false;
        _context.Imported.Clear();
        var stored = _v.Id is { } id ? ShieldingVerificationManager.Get(id) : null;
        var wasAmending = IsAmending;
        IsAmending = false;
        if (stored is not null) Load(stored);
        IsDirty = false;
        InfoMessage = wasAmending ? $"Amendment saved as version {_v.Version.ToString(CultureInfo.CurrentCulture)}."
            : status == VerificationStatuses.Draft ? "Draft saved."
            : failed > 0 ? $"Completed: {_v.Result}. {failed.ToString(CultureInfo.CurrentCulture)} failed barrier{(failed == 1 ? "" : "s")} added to Follow-ups. Sign it when you're ready."
            : $"Completed: {_v.Result}. Sign it when you're ready.";
        RaiseStateChanged();
        return true;
    }

    [RelayCommand]
    private void Sign()
    {
        ValidationMessage = null;
        if (!CanSign || _v.Id is not { } id)
        {
            ValidationMessage = IsDirty ? "Save your changes before signing." : "Complete the verification before signing it.";
            return;
        }

        var signer = new SignTestViewModel(Dialog, "Sign Shielding Verification",
            $"{_design.Name} · {_v.DateDisplay} · {_v.Result}", _v.Surveyor,
            (by, credentials) => ShieldingVerificationManager.Sign(id, by, credentials, DateTime.UtcNow));
        Dialog.CreateDialog(signer)
            .WithSuccessCallback(_ => Signed())
            .Dismissible()
            .Show();
    }

    /// <summary>After signing: reload the locked verification.</summary>
    public void Signed()
    {
        HasSaved = true;
        if (_v.Id is { } id && ShieldingVerificationManager.Get(id) is { } stored) Load(stored);
        InfoMessage = "Signed and locked. Later changes need an amendment with a reason.";
    }

    [RelayCommand]
    private void Amend()
    {
        if (!CanAmend) return;
        IsAmending = true;
        RaiseStateChanged();
        InfoMessage = $"Amending version {_v.Version.ToString(CultureInfo.CurrentCulture)}: give a reason, make the changes, then Save Amendment.";
    }

    [RelayCommand]
    private void CancelAmendment()
    {
        IsAmending = false;
        ValidationMessage = null;
        if (_v.Id is { } id && ShieldingVerificationManager.Get(id) is { } stored) Load(stored);
        InfoMessage = null;
    }

    [RelayCommand]
    private void Close()
    {
        if (IsDirty && IsEditable)
        {
            Dialog.CreateDialog("Discard unsaved changes?", "The changes since the last save will be lost.")
                .WithPrimaryButton("Discard", () =>
                {
                    Dialog.Close(true);
                    CloseNow();
                }, DialogButtonStyle.Destructive)
                .WithCancelButton("Keep Editing", () => Dialog.Close(false))
                .Dismissible()
                .Show();
            return;
        }

        CloseNow();
    }

    private void CloseNow()
    {
        DiscardUnsavedPhotos();
        _pageDialog.Close(this, new CloseDialogOptions { Success = HasSaved });
    }

    /// <summary>
    /// Deletes the files of photos added since the last save (the changes are being discarded) and the editor's
    /// staging folder. Files a stored photo still refers to are kept.
    /// </summary>
    public void DiscardUnsavedPhotos()
    {
        if (_context.Imported.Count > 0)
        {
            var stored = _v.Id is { } id ? ShieldingVerificationManager.Get(id)?.Photos.Select(p => p.FilePath).ToHashSet() : null;
            foreach (var path in _context.Imported.Where(p => stored is null || !stored.Contains(p)))
            {
                try
                {
                    if (GlobalConfig.ResolveAssetPath(path) is { } file) System.IO.File.Delete(file);
                }
                catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
                {
                    LogService.Warn($"Could not delete discarded verification photo {path}", e);
                }
            }

            _context.Imported.Clear();
        }

        VerificationPhotoStore.DeleteStaging(_context.StagingSession);
    }
}
