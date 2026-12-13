using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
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
    private bool _opened;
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

        // Today's design until Load shows the verification's own snapshot once it is Complete or Signed (D127).
        _floorplan = FloorplanModel.FromJson(design.FloorplanData);
        _underlayImage = ImageService.TryLoad(_floorplan.UnderlayPath);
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
        _context = new VerificationSectionContext(() => _v, Guid.NewGuid().ToString("N"), () => Changed(), () => IsReadOnly)
        {
            FindWall = key => Floorplan.Walls.FirstOrDefault(w => w.Id == key)
        };
        IsNew = existing is null;
        _ = new WeakThemeSubscription<ShieldingVerificationEditorViewModel>(this, editor => editor.RefreshThemeBrushes());
        LoadInventory();
        Load(_v);
        _opened = true;
    }

    // ------------------------------------------------------------------ dialog, context and state

    /// <summary>Nested dialogs (check source, sign) open in the editor's own host.</summary>
    public DialogManager Dialog { get; }

    public string UnitDisplay { get; }
    public string DesignDisplay { get; }
    /// <summary>The plan drawn (see <see cref="ShowFloorplanFor"/>).</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasFloorplan))]
    private FloorplanModel _floorplan;

    [ObservableProperty] private Bitmap? _underlayImage;
    public string TubeOutputDisplay { get; }
    public bool HasFloorplan => !Floorplan.IsEmpty;

    /// <summary>The floorplan drawn is the verification's stored snapshot (Complete or Signed), not today's design.</summary>
    [ObservableProperty] private bool _floorplanIsSnapshot;

    /// <summary>The snapshot JSON drawn now (null: today's design), so a reload that changes nothing doesn't redraw.</summary>
    private string? _drawnSnapshot;

    /// <summary>
    /// Draws the verification's floorplan snapshot once it is Complete or Signed, else today's design (D127). Runs on every
    /// load, so completing the verification switches the drawing.
    /// </summary>
    private void ShowFloorplanFor(ShieldingVerification v)
    {
        var snapshot = VerificationFloorplanSnapshot.DrawnFor(v);
        var json = snapshot?.ToJson();
        if (json == _drawnSnapshot) return;
        _drawnSnapshot = json;
        Floorplan = FloorplanModel.FromJson(snapshot is not null ? snapshot.FloorplanData : _design.FloorplanData);
        UnderlayImage = ImageService.TryLoad(Floorplan.UnderlayPath);
        FloorplanIsSnapshot = snapshot is not null;
    }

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
        nameof(CanAmend), nameof(Title), nameof(StatusText), nameof(PrimaryStage), nameof(IsSaveDraftPrimary), nameof(IsCompletePrimary),
        nameof(IsSignPrimary), nameof(FrameSaveState))]
    private bool _isAmending;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanSign), nameof(PrimaryStage), nameof(IsSaveDraftPrimary), nameof(IsCompletePrimary),
        nameof(IsSignPrimary), nameof(FrameSaveState))]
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

    /// <summary>
    /// The one Primary action of the footer: the next step for the survey as it stands. Not saved yet: Save Draft;
    /// a saved draft (or a completed one with unsaved changes): Complete; completed, saved and unchanged: Sign.
    /// While amending, Save Amendment (beside the reason) is the Primary; signed or read-only: none. The other
    /// available actions stay visible as Outline buttons. This only picks the emphasis: when an action is allowed
    /// is still <see cref="CanSaveDraft" />, <see cref="CanComplete" /> and <see cref="CanSign" />.
    /// </summary>
    public VerificationPrimaryStage PrimaryStage =>
        IsAmending ? VerificationPrimaryStage.SaveAmendment
        : CanSign ? VerificationPrimaryStage.Sign
        : !CanComplete ? VerificationPrimaryStage.None
        : _v.Id is null ? VerificationPrimaryStage.SaveDraft
        : VerificationPrimaryStage.Complete;

    public bool IsSaveDraftPrimary => PrimaryStage == VerificationPrimaryStage.SaveDraft;
    public bool IsCompletePrimary => PrimaryStage == VerificationPrimaryStage.Complete;
    public bool IsSignPrimary => PrimaryStage == VerificationPrimaryStage.Sign;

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

    // ------------------------------------------------------------------ measurements

    public BulkObservableCollection<VerificationBarrierViewModel> Barriers { get; } = new();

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

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(FrameStateText), nameof(FrameStateTone))]
    private string? _overallResult;
    [ObservableProperty] private string? _overallReason;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(OverallBrush))] [NotifyPropertyChangedFor(nameof(OverallForegroundBrush))]
    private FloorplanMarkerState _overallState;

    public Avalonia.Media.IBrush OverallBrush => FloorplanMarkerRenderer.BrushFor(OverallState);
    public Avalonia.Media.IBrush OverallForegroundBrush => FloorplanMarkerRenderer.ForegroundFor(OverallState);

    /// <summary>
    ///     The result brushes are read from the theme when a binding evaluates them, and nothing else tells the bindings
    ///     that the theme changed: re-raise them here and on the rows. The subscription is weak, so a closed editor is not kept alive.
    /// </summary>
    private void RefreshThemeBrushes()
    {
        OnPropertyChanged(nameof(OverallBrush));
        OnPropertyChanged(nameof(OverallForegroundBrush));
        foreach (var barrier in Barriers) barrier.RefreshThemeBrushes();
    }

    /// <summary>The check energy every lead equivalent is quoted at, or why there isn't one yet.</summary>
    [ObservableProperty] private string? _energyText;

    // ------------------------------------------------------------------ loading

    private void LoadInventory()
    {
        _ = Loading.Run("the instrument inventory", () => InstrumentManager.GetInstruments(), inventory =>
        {
            _inventory = inventory;
            _suppressSelection = true;
            CheckSources.ReplaceAll(_inventory.Where(i => i.IsCheckSource));
            Meters.ReplaceAll(_inventory.Where(i => i.Category is { } c && TestInstrument.ReadingCategories.Contains(c)));
            SelectedCheckSource = CheckSources.FirstOrDefault(s => s.Id == _v.SourceInstrumentId);
            SelectedMeter = Meters.FirstOrDefault(m => m.Id == _v.MeterInstrumentId);
            _suppressSelection = false;
            // The planner and the instrument texts were built from the previous inventory (empty when the first load failed).
            // Not while the constructor runs: Load follows it and does the same.
            if (!_opened) return;
            UpdateInstrumentTexts();
            UpdatePlanner();
        });
    }

    private void Load(ShieldingVerification v)
    {
        _loading = true;
        _v = v;
        ShowFloorplanFor(v);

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
        // Shown rounded; ApplySetup leaves the stored numbers alone until their text changes (A19-09).
        Numbers.Show(nameof(BackgroundText), v.Background, VerificationText.Format(v.Background), t => BackgroundText = t);
        Numbers.Show(nameof(TolerancePercentText), v.ReferenceTolerancePercent, VerificationText.Format(v.ReferenceTolerancePercent), t => TolerancePercentText = t);
        Numbers.Show(nameof(PassPercentText), v.PassFraction, VerificationText.Format(Math.Round(v.PassFraction * 100, 4)), t => PassPercentText = t);
        XrayKvpText = v.XrayKvp?.ToString(CultureInfo.CurrentCulture);
        Numbers.Show(nameof(XrayMasText), v.XrayMas, VerificationText.Format(v.XrayMas), t => XrayMasText = t);
        XrayFiltration = v.XrayFiltration;
        Notes = v.Notes;
        AmendmentReason = null;

        _suppressSelection = true;
        SelectedCheckSource = CheckSources.FirstOrDefault(s => s.Id == v.SourceInstrumentId);
        SelectedMeter = Meters.FirstOrDefault(m => m.Id == v.MeterInstrumentId);
        _suppressSelection = false;

        var walls = Floorplan.Walls.Select(w => w.Id).ToHashSet();
        var keep = SelectedBarrier?.Key;
        var rows = new List<VerificationBarrierViewModel>();
        foreach (var barrier in v.Barriers)
        {
            var row = new VerificationBarrierViewModel(barrier, walls.Contains(barrier.BarrierKey), _context);
            foreach (var point in v.PointsFor(barrier).OrderBy(p => p.SortOrder))
                row.Points.Add(new VerificationPointViewModel(point, row, () => Changed(), () => IsReadOnly));
            rows.Add(row);
        }

        Barriers.ReplaceAll(rows);

        SelectedBarrier = Barriers.FirstOrDefault(b => b.Key == keep) ?? Barriers.FirstOrDefault();
        SelectedPoint = null;
        VerificationPhotos = new PhotoListViewModel(_context, PhotoOwnerKinds.Verification);
        _loading = false;

        UpdateInstrumentTexts();
        // A Complete or Signed verification shows its stored results; a Draft recalculates (D125).
        var stored = v.IsComplete ? null : LeadSpecificationResults(v);
        Recalculate(evaluate: !v.IsComplete);
        if (stored is not null && LeadSpecificationChanged(stored)) InfoMessage = LeadSpecificationRecalculatedNotice;
        else if (v.IsComplete && ReevaluationNotice() is { } notice) InfoMessage = notice;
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
                     nameof(IsNew), nameof(CanAddVoid), nameof(PrimaryStage), nameof(IsSaveDraftPrimary), nameof(IsCompletePrimary),
                     nameof(IsSignPrimary), nameof(FrameSaveState)
                 })
            OnPropertyChanged(name);
        foreach (var barrier in Barriers) barrier.RefreshAccess();
        VerificationPhotos?.RefreshAccess();
    }
}

/// <summary>Which footer action of the verification editor is the Primary (see <see cref="ShieldingVerificationEditorViewModel.PrimaryStage" />).</summary>
public enum VerificationPrimaryStage
{
    None,
    SaveDraft,
    Complete,
    Sign,
    SaveAmendment
}
