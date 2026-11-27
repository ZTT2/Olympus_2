using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus.Simulation.Phantoms;
using Olympus_2.Models.Simulation;
using Olympus_2.Services.Simulation;

namespace Olympus_2.ViewModels.Simulation;

/// <summary>A row of the scan preset picker: a preset, or "Custom technique" when the values match none.</summary>
public sealed record ScanPresetChoice(string Label, ScanPreset? Preset)
{
    public const string CustomLabel = "Custom technique";

    /// <summary>The row's tooltip: the preset's kernel, slice and protocol method (with the assumed-method note), or what Custom means.</summary>
    public string Tip => Preset?.Tip ?? "The values match no preset.";

    public override string ToString() => Label;
}

/// <summary>
/// The Set-up sections of a study (plan §3.4, step 6.5a): Technique (scan preset, kV, mAs, rotation time, bowtie), Geometry
/// (rows × row width, slices, field of view, kernel), Detector, Physics (quality and the named toggles) and Placement. Each
/// workspace places the section controls (<c>Views/Simulation/Panels/*Section</c>) where it wants them. The values are editable
/// only while <see cref="IsEditable"/> (a Draft study); otherwise they are shown read-only. Every change calls the owner's
/// callback, which autosaves (<see cref="DraftAutosave{T}"/>) and re-runs Preview Image. A child view model (D52).
/// </summary>
public sealed partial class StudySetupViewModel : ObservableObject
{
    private readonly Action _changed;
    private bool _loading;
    private StudySettings? _loaded;

    /// <summary>The last set-up shown with every field in range (A24-28).</summary>
    private StudySettings? _lastValid;
    private SimulatedUnitDefinition? _unit;
    private PhantomDefinition? _phantom;

    /// <param name="changed">Called after every change the user makes (not while values are loaded).</param>
    public StudySetupViewModel(Action changed)
    {
        _changed = changed ?? throw new ArgumentNullException(nameof(changed));
        MethodPicker = new ReconstructionMethodViewModel(includeOsSart: false, Olympus.Simulation.Physics.Ct.ReconstructionMethod.Fbp, IterativeMethods.DefaultStrength);
        MethodPicker.Changed += OnMethodPickerChanged;
    }

    /// <summary>True once a set-up is shown (false when the study's simulated unit can't be read).</summary>
    [ObservableProperty] private bool _isLoaded;

    /// <summary>The values can change (a Draft study); otherwise the sections are read-only.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLocked))]
    private bool _isEditable;

    /// <summary>The sections are read-only (dashed outline, full-contrast text).</summary>
    public bool IsLocked => !IsEditable;

    // ------------------------------------------------------------------ the fields (made again for each unit, whose ranges they use)

    public UnitNumberField Kv { get; private set; } = Placeholder();
    public UnitNumberField MAs { get; private set; } = Placeholder();
    public UnitNumberField RotationTime { get; private set; } = Placeholder();
    public UnitNumberField Rows { get; private set; } = Placeholder();
    public UnitNumberField RowWidth { get; private set; } = Placeholder();
    public UnitNumberField SliceThickness { get; private set; } = Placeholder();
    public UnitNumberField SliceCount { get; private set; } = Placeholder();
    public UnitNumberField SliceSpacing { get; private set; } = Placeholder();
    public UnitNumberField SliceCentre { get; private set; } = Placeholder();
    public UnitNumberField FieldOfView { get; private set; } = Placeholder();
    public UnitNumberField ElectronicNoise { get; private set; } = Placeholder();
    public UnitNumberField OffsetX { get; private set; } = Placeholder();
    public UnitNumberField OffsetY { get; private set; } = Placeholder();
    public UnitNumberField OffsetZ { get; private set; } = Placeholder();
    public UnitNumberField Rotation { get; private set; } = Placeholder();

    /// <summary>Technique's number fields: kV, mAs, rotation time.</summary>
    public IReadOnlyList<UnitNumberField> TechniqueFields => [Kv, MAs, RotationTime];

    /// <summary>Geometry's number fields: rows, row width, slice thickness, count, spacing, centre, field of view.</summary>
    public IReadOnlyList<UnitNumberField> GeometryFields => [Rows, RowWidth, SliceThickness, SliceCount, SliceSpacing, SliceCentre, FieldOfView];

    /// <summary>Detector's number field: electronic noise.</summary>
    public IReadOnlyList<UnitNumberField> DetectorFields => [ElectronicNoise];

    /// <summary>Placement's number fields: offsets x, y, z and the rotation.</summary>
    public IReadOnlyList<UnitNumberField> PlacementFields => [OffsetX, OffsetY, OffsetZ, Rotation];

    private IEnumerable<UnitNumberField> AllFields => TechniqueFields.Concat(GeometryFields).Concat(DetectorFields).Concat(PlacementFields);

    // ------------------------------------------------------------------ the choices

    public IReadOnlyList<ScanPresetChoice> PresetChoices { get; } =
        ScanPreset.All.Select(p => new ScanPresetChoice(p.Name, p)).Append(new ScanPresetChoice(ScanPresetChoice.CustomLabel, null)).ToList();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ProtocolMethodText), nameof(HasProtocolMethod), nameof(PresetTip))]
    private ScanPresetChoice? _selectedPreset;

    [ObservableProperty] private IReadOnlyList<string> _bowties = [];
    [ObservableProperty] private string? _bowtie;

    /// <summary>The reconstruction kernel's stored name (the Default reconstruction section edits it with <see cref="KernelPicker"/>).</summary>
    [ObservableProperty] private string? _kernel;

    /// <summary>The Default reconstruction section's KernelPicker (step 6.7f), made again for each unit; null when its kernels can't be read.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasKernelPicker))]
    private KernelPickerViewModel? _kernelPicker;

    public bool HasKernelPicker => KernelPicker is not null;

    /// <summary>
    /// The Default reconstruction's method and IR strength (plan step 8.7): FBP, SAFIRE-style or ADMIRE-style, the same view model in every
    /// workspace (Set-up's section, the Ribbon's Reconstruct › Method flyout, the Instrument console, the Notebook's edit tray).
    /// </summary>
    public ReconstructionMethodViewModel MethodPicker { get; }

    /// <summary>The Default reconstruction's method as one phrase: "SAFIRE-style 3" or "FBP".</summary>
    public string MethodText => MethodPicker.Summary;

    /// <summary>The matching preset's protocol method: "Protocol: SAFIRE-style, strength 3. Method assumed SAFIRE-style; check your protocol."</summary>
    public string ProtocolMethodText => SelectedPreset?.Preset is { Strength: not null } p
        ? $"Protocol: {p.ProtocolMethodText}. {ScanPreset.AssumedMethodNote}"
        : string.Empty;

    public bool HasProtocolMethod => ProtocolMethodText.Length > 0;

    /// <summary>The scan preset picker's tooltip: what a preset sets, then the selected one's kernel and protocol method.</summary>
    public string PresetTip => "Sets kV, mAs, bowtie, kernel, slice thickness and field of view; editable examples, not a site's protocol."
        + (SelectedPreset?.Preset is { } p ? " " + p.Tip : string.Empty);

    /// <summary>Wire-measured kernels of the study's reconstructions by calibration key: the picker's readouts drop their "≈" for these.</summary>
    public IReadOnlyDictionary<string, MeasuredKernel> MeasuredKernels { get; private set; } = new Dictionary<string, MeasuredKernel>();

    /// <summary>Takes the study's measured kernels (its reconstructions were read): the picker's readouts follow.</summary>
    public void UseMeasuredKernels(IReadOnlyDictionary<string, MeasuredKernel> measured)
    {
        MeasuredKernels = measured ?? throw new ArgumentNullException(nameof(measured));
        KernelPicker?.UseMeasured(measured);
    }

    public IReadOnlyList<ScatterChoice> ScatterChoices { get; } =
    [
        new(ScatterModel.MonteCarlo, "Monte Carlo"), new(ScatterModel.Kernel, "Kernel"), new(ScatterModel.Off, "Off"),
    ];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UsesScatter))]
    private ScatterChoice? _scatter;

    /// <summary>Scatter correction applies only when scatter is simulated.</summary>
    public bool UsesScatter => Scatter is { Model: not ScatterModel.Off };

    [ObservableProperty] private bool _scatterCorrection;
    [ObservableProperty] private bool _boneCorrection;
    [ObservableProperty] private bool _noise;
    [ObservableProperty] private bool _antiScatterGrid;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPreviewQuality))]
    private bool _isRealisticQuality = true;

    public bool IsPreviewQuality
    {
        get => !IsRealisticQuality;
        set => IsRealisticQuality = !value;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFeetFirst))]
    private bool _isHeadFirst = true;

    public bool IsFeetFirst
    {
        get => !IsHeadFirst;
        set => IsHeadFirst = !value;
    }

    // ------------------------------------------------------------------ read-only facts

    /// <summary>"Collimation 64 × 0.625 mm = 40 mm".</summary>
    [ObservableProperty] private string _collimationText = string.Empty;

    /// <summary>"1 slice at z 0 mm" or "8 slices from −17.5 to +17.5 mm".</summary>
    [ObservableProperty] private string _sliceRangeText = string.Empty;

    /// <summary>The unit's detector: scintillator, channels, quarter-detector offset.</summary>
    [ObservableProperty] private string _detectorText = string.Empty;

    /// <summary>A problem of the values as a whole (a field's own problem shows under it).</summary>
    [ObservableProperty] private string? _problem;

    /// <summary>True when every field holds a value in its range.</summary>
    public bool HasErrors => AllFields.Any(f => f.HasError);

    /// <summary>
    /// Shows <paramref name="settings"/> for <paramref name="unit"/> (no change is reported); a scan preset then puts one slice on each
    /// module centre of <paramref name="phantom"/>, as a new study's slices are.
    /// </summary>
    public void Load(StudySettings settings, SimulatedUnitDefinition unit, bool editable, PhantomDefinition? phantom = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(unit);
        var ct = unit.Ct ?? throw new ArgumentException("Not a CT unit.", nameof(unit));
        _loading = true;
        try
        {
            foreach (var field in AllFields) field.PropertyChanged -= OnFieldChanged;
            _unit = unit;
            _phantom = phantom ?? _phantom;
            Kv = new UnitNumberField("Tube voltage", "kV", "Higher kV: less noise and contrast, harder beam", ct.Technique.KvMin, ct.Technique.KvMax, settings.Kv);
            MAs = new UnitNumberField("Tube current-time", "mAs", "Noise ∝ 1/√mAs; dose ∝ mAs", MinMAs, MaxMAs, settings.MAs);
            RotationTime = new UnitNumberField("Rotation time", "s", "Time for one rotation of the gantry", MinRotationS, MaxRotationS, settings.RotationTimeS);
            Rows = new UnitNumberField("Detector rows", "", "Rows used; the beam is rows × row width wide", 1, ct.Detector.Rows, settings.Rows, whole: true);
            RowWidth = new UnitNumberField("Row width", "mm", "Width of one row at the isocentre", MinRowWidthMm, MaxRowWidthMm, settings.RowWidthMm);
            SliceThickness = new UnitNumberField("Slice thickness", "mm", "Thinner slices: more noise, less partial volume", MinSliceMm, MaxSliceMm, settings.SliceThicknessMm);
            SliceCount = new UnitNumberField("Slices", "", "How many slices are reconstructed", 1, MaxSlices, settings.SliceCount, whole: true);
            SliceSpacing = new UnitNumberField("Slice spacing", "mm", "Distance between slice centres", MinSliceMm, MaxSpacingMm, settings.SliceSpacingMm);
            SliceCentre = new UnitNumberField("Centre of the range", "mm", "Scanner z of the middle slice", -MaxZMm, MaxZMm, settings.SliceCentreZMm);
            FieldOfView = new UnitNumberField("Field of view", "mm", "Reconstructed width; smaller gives finer pixels", MinFovMm, ct.Geometry.ScanFieldDiameterMm, settings.FieldOfViewMm);
            ElectronicNoise = new UnitNumberField("Electronic noise", "counts", "Detector noise added to every reading (0 = none)", 0, MaxElectronicNoise, settings.ElectronicNoiseCounts);
            OffsetX = new UnitNumberField("Offset x", "mm", "Moves the phantom to the patient's left", -MaxOffsetMm, MaxOffsetMm, settings.Placement.OffsetXMm);
            OffsetY = new UnitNumberField("Offset y", "mm", "Moves the phantom towards the back (posterior)", -MaxOffsetMm, MaxOffsetMm, settings.Placement.OffsetYMm);
            OffsetZ = new UnitNumberField("Offset z", "mm", "Moves the phantom along the table", -MaxZMm, MaxZMm, settings.Placement.OffsetZMm);
            Rotation = new UnitNumberField("Rotation", "°", "Turns the phantom about the scanner axis", -MaxRotationDeg, MaxRotationDeg, settings.Placement.RotationZDeg);
            foreach (var field in AllFields) field.PropertyChanged += OnFieldChanged;
            OnPropertyChanged(string.Empty);

            Bowties = SimulationDoseTables.BowtiesOf(unit);
            Bowtie = settings.Bowtie;
            Kernel = settings.Kernel;
            MakeKernelPicker(settings, unit, editable);
            MethodPicker.Load(settings.Method, settings.IrStrength);
            MethodPicker.IsEditable = editable;
            OnPropertyChanged(nameof(MethodText));
            Scatter = ScatterChoices.First(c => c.Model == settings.Physics.Scatter);
            ScatterCorrection = settings.Physics.ScatterCorrection;
            BoneCorrection = settings.Physics.BoneCorrection;
            Noise = settings.Physics.Noise;
            AntiScatterGrid = settings.Physics.AntiScatterGrid;
            IsRealisticQuality = settings.Quality == SimulationQuality.Realistic;
            IsHeadFirst = settings.Placement.Orientation == PatientOrientation.HeadFirst;
            DetectorText = string.Create(CultureInfo.CurrentCulture,
                $"Energy-integrating GOS scintillator · {ct.Detector.Channels} channels{(ct.Detector.QuarterDetectorOffset ? " · quarter-detector offset" : string.Empty)}");
            _loaded = settings;
            _lastValid = null;
            PresetNotice = null;
            IsEditable = editable;
            IsLoaded = true;
            Refresh();
        }
        finally
        {
            _loading = false;
        }
    }

    /// <summary>The set-up as shown, or null while a field is out of range (or nothing is loaded).</summary>
    public StudySettings? Current()
    {
        if (_loaded is not { } loaded || HasErrors) return null;
        return loaded with
        {
            Kv = Kv.Value, MAs = MAs.Value, RotationTimeS = RotationTime.Value, Bowtie = Bowtie ?? loaded.Bowtie, Rows = (int)Rows.Value,
            RowWidthMm = RowWidth.Value, SliceThicknessMm = SliceThickness.Value, SliceCount = (int)SliceCount.Value, SliceSpacingMm = SliceSpacing.Value,
            SliceCentreZMm = SliceCentre.Value, FieldOfViewMm = FieldOfView.Value, Kernel = Kernel ?? loaded.Kernel, ElectronicNoiseCounts = ElectronicNoise.Value,
            Method = MethodPicker.Method, IrStrength = MethodPicker.Strength,
            Physics = new StudyPhysics(Scatter?.Model ?? loaded.Physics.Scatter, ScatterCorrection, BoneCorrection, Noise, AntiScatterGrid),
            Quality = IsRealisticQuality ? SimulationQuality.Realistic : SimulationQuality.Preview,
            Placement = new PhantomPlacement(OffsetX.Value, OffsetY.Value, OffsetZ.Value, Rotation.Value,
                IsHeadFirst ? PatientOrientation.HeadFirst : PatientOrientation.FeetFirst),
        };
    }

    private void OnFieldChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(UnitNumberField.Text)) return;
        if (!_loading) PresetNotice = null;   // the user edits again: the notice of the last preset pick is done
        OnPropertyChanged(nameof(HasErrors));
        Changed();
    }

    partial void OnSelectedPresetChanged(ScanPresetChoice? value)
    {
        if (_loading || value?.Preset is not { } preset) return;
        PresetNotice = null;
        if ((Current() ?? WithInvalidFieldsReset()) is not { } current) return;
        var applied = preset.ApplyTo(current, Bowties, _phantom);
        _loading = true;
        try
        {
            Kv.Text = Format(applied.Kv);
            MAs.Text = Format(applied.MAs);
            Bowtie = applied.Bowtie;
            Kernel = applied.Kernel;
            SliceThickness.Text = Format(applied.SliceThicknessMm);
            SliceCount.Text = Format(applied.SliceCount);
            SliceSpacing.Text = Format(applied.SliceSpacingMm);
            SliceCentre.Text = Format(applied.SliceCentreZMm);
            FieldOfView.Text = Format(applied.FieldOfViewMm);
            MethodPicker.Load(applied.Method, applied.IrStrength);
            OnPropertyChanged(nameof(MethodText));
        }
        finally
        {
            _loading = false;
        }
        Changed();
    }

    /// <summary>
    /// A preset picked while a field is out of range (A24-28): each such field takes its saved value back, so the preset can apply
    /// as the user asked instead of being ignored while the picker shows it. The set-up after that, or null when it is still invalid.
    /// "Saved" is the last valid set-up shown (what the autosave stored), else the one loaded.
    /// </summary>
    private StudySettings? WithInvalidFieldsReset()
    {
        if ((_lastValid ?? _loaded) is not { } loaded) return null;
        var reset = new List<string>();
        _loading = true;
        try
        {
            foreach (var (field, saved) in FieldValues(loaded))
            {
                if (!field.HasError) continue;
                field.Text = Format(saved);
                reset.Add(string.Create(CultureInfo.CurrentCulture, $"{field.Label} reset to {Format(saved)}{UnitSuffix(field.Unit)}"));
            }
        }
        finally
        {
            _loading = false;
        }
        if (reset.Count > 0) PresetNotice = string.Join("; ", reset) + " (was out of range).";
        return Current();
    }

    private static string UnitSuffix(string unit) => unit.Length == 0 ? string.Empty : unit == "°" ? unit : " " + unit;

    /// <summary>"Rotation time reset to 0.5 s (was out of range)." after a preset pick put out-of-range fields back (A24-28); null otherwise.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPresetNotice))]
    private string? _presetNotice;

    public bool HasPresetNotice => PresetNotice is not null;

    /// <summary>Each number field with its value in <paramref name="s"/>.</summary>
    private IEnumerable<(UnitNumberField Field, double Value)> FieldValues(StudySettings s) =>
    [
        (Kv, s.Kv), (MAs, s.MAs), (RotationTime, s.RotationTimeS), (Rows, s.Rows), (RowWidth, s.RowWidthMm), (SliceThickness, s.SliceThicknessMm),
        (SliceCount, s.SliceCount), (SliceSpacing, s.SliceSpacingMm), (SliceCentre, s.SliceCentreZMm), (FieldOfView, s.FieldOfViewMm),
        (ElectronicNoise, s.ElectronicNoiseCounts), (OffsetX, s.Placement.OffsetXMm), (OffsetY, s.Placement.OffsetYMm),
        (OffsetZ, s.Placement.OffsetZMm), (Rotation, s.Placement.RotationZDeg),
    ];

    partial void OnBowtieChanged(string? value) => Changed();
    partial void OnKernelChanged(string? value)
    {
        if (value is not null && KernelPicker is { } picker && !string.Equals(picker.KernelName, value, StringComparison.Ordinal)) picker.Select(value);
        Changed();
    }

    partial void OnIsEditableChanged(bool value)
    {
        if (KernelPicker is { } picker) picker.IsEditable = value;
        MethodPicker.IsEditable = value;
    }

    /// <summary>The user chose another method or strength: the summary, the rule check and the autosave follow.</summary>
    private void OnMethodPickerChanged(object? sender, EventArgs e)
    {
        OnPropertyChanged(nameof(MethodText));
        Changed();
    }

    /// <summary>A new KernelPicker for the unit and the set-up's recipe; a unit whose kernel list can't be read gets none (the kernel stays as stored).</summary>
    private void MakeKernelPicker(StudySettings settings, SimulatedUnitDefinition unit, bool editable)
    {
        if (KernelPicker is { } old) old.KernelChanged -= OnPickerKernelChanged;
        try
        {
            var picker = new KernelPickerViewModel(unit, SimulationRequestMapper.RecipeFor(settings.Quality, settings.Physics), settings.Kernel, MeasuredKernels)
            {
                IsEditable = editable,
            };
            picker.KernelChanged += OnPickerKernelChanged;
            KernelPicker = picker;
        }
        catch (InvalidOperationException)
        {
            KernelPicker = null;
        }
    }

    private void OnPickerKernelChanged(object? sender, EventArgs e)
    {
        if (sender is KernelPickerViewModel picker) Kernel = picker.KernelName;
    }
    partial void OnScatterChanged(ScatterChoice? value) => Changed();
    partial void OnScatterCorrectionChanged(bool value) => Changed();
    partial void OnBoneCorrectionChanged(bool value) => Changed();
    partial void OnNoiseChanged(bool value) => Changed();
    partial void OnAntiScatterGridChanged(bool value) => Changed();
    partial void OnIsRealisticQualityChanged(bool value) => Changed();
    partial void OnIsHeadFirstChanged(bool value) => Changed();

    /// <summary>A user change: the facts and the preset follow; a change while read-only puts the shown values back.</summary>
    private void Changed()
    {
        if (_loading || !IsLoaded) return;
        if (!IsEditable)
        {
            if (_loaded is { } loaded && _unit is { } unit) Load(loaded, unit, editable: false);
            return;
        }
        Refresh();
        _changed();
    }

    /// <summary>The read-only facts and the preset picker from the values shown.</summary>
    private void Refresh()
    {
        var wasLoading = _loading;
        _loading = true;
        try
        {
            CollimationText = Rows.HasError || RowWidth.HasError ? string.Empty
                : string.Create(CultureInfo.CurrentCulture, $"Collimation {Rows.Value:0} × {RowWidth.Value:0.###} mm = {Rows.Value * RowWidth.Value:0.#} mm");
            // plan step 8.7b: an iterative method needs a Siemens-style kernel, ADMIRE-style a slice of whole 1.25 mm sub-slices
            MethodPicker.Check(Kernel, SliceThickness.Value);
            if (Current() is { } current)
            {
                _lastValid = current;
                SliceRangeText = current.Quality == SimulationQuality.Preview ? PreviewRangeText(current.SliceCentresMm()) : RangeText(current.SliceCentresMm());
                SelectedPreset = ScanPreset.Matching(current) is { } preset
                    ? PresetChoices.First(c => c.Preset == preset)
                    : PresetChoices[^1];
            }
            else SliceRangeText = string.Empty;
        }
        finally
        {
            _loading = wasLoading;
        }
    }

    internal static string RangeText(IReadOnlyList<double> slices) => slices.Count == 1
        ? string.Create(CultureInfo.CurrentCulture, $"1 slice at z {slices[0]:0.##} mm")
        : string.Create(CultureInfo.CurrentCulture, $"{slices.Count} slices from z {slices[0]:0.##} to {slices[^1]:0.##} mm");

    /// <summary>
    /// Preview quality reconstructs only the middle slice of the range (the Preview recipe's central slice): "Preview makes one slice, at
    /// z 80 mm. Realistic makes 4 slices from z 0 to 120 mm."
    /// </summary>
    internal static string PreviewRangeText(IReadOnlyList<double> slices)
    {
        var middle = slices[slices.Count / 2];
        var preview = string.Create(CultureInfo.CurrentCulture, $"Preview makes one slice, at z {middle:0.##} mm.");
        return slices.Count == 1 ? preview : preview + " Realistic makes " + RangeText(slices) + ".";
    }

    private static string Format(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    private static UnitNumberField Placeholder() => new(string.Empty, string.Empty, string.Empty, 0, 1, 0);

    // Ranges of the fields. Ours: wide enough for any CT technique a physicist sets up, narrow enough to catch a typing slip.
    public const double MinMAs = 1, MaxMAs = 2000, MinRotationS = 0.25, MaxRotationS = 2.0;
    public const double MinRowWidthMm = 0.25, MaxRowWidthMm = 10, MinSliceMm = 0.5, MaxSliceMm = 10, MaxSpacingMm = 40;
    public const int MaxSlices = StudySettings.MaxSlices;
    public const double MaxZMm = 500, MinFovMm = 50, MaxElectronicNoise = 50, MaxOffsetMm = 200, MaxRotationDeg = 180;
}
