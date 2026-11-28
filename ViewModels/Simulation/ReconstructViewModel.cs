using System;
using System.Collections.Generic;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus.Simulation.Physics.Ct;
using Olympus_2.Models.Simulation;
using Olympus_2.Models;
using Olympus_2.Services.Simulation;
using ShadUI;

namespace Olympus_2.ViewModels.Simulation;

/// <summary>
/// The Reconstruct… dialog (step 6.7; 6.7 amended: the kernel section is the KernelPicker; step 8.7: the shared method and strength picker):
/// method (FBP, OS-SART, SAFIRE-style or ADMIRE-style) with the IR strength, the kernel, OS-SART iterations, subsets and total-variation smoothing,
/// the image matrix, the field of view, the slice thickness and the increment. Reconstruct makes a new, immutable reconstruction as a
/// simulation job (the study's own reconstructions never change); the dialog starts from the reconstruction on screen.
/// </summary>
public sealed partial class ReconstructViewModel : ViewModelBase
{
    /// <summary>Field-of-view limits the dialog accepts, mm (our choice: the ACR phantom is 200 mm; the unit's bore bounds the top).</summary>
    public const double MinFieldOfViewMm = 50, MaxFieldOfViewMm = 500;

    /// <summary>Slice thickness and increment limits, mm (our choice).</summary>
    public const double MinSliceMm = 0.5, MaxSliceMm = 20;

    /// <summary>The widest increment, mm: the Set-up's widest slice spacing, so a study with one slice per ACR module (40 mm apart) reconstructs as acquired.</summary>
    public const double MaxIncrementMm = StudySetupViewModel.MaxSpacingMm;


    private readonly DialogManager? _dialog;
    private readonly ReconstructionSettings _original;
    private readonly double _sliceRangeMm;

    /// <param name="kernelPicker">The kernel section (step 6.7 amended: the shared KernelPicker); null keeps <see cref="Kernel"/> as started.</param>
    /// <param name="sliceRangeMm">The study's slice range, first centre to last (<see cref="StudySettings.SliceRangeMm"/>): the increment's slice count is checked over it.</param>
    /// <param name="physicsNotice">What the study's physics version means for this run (<see cref="SimulationPhysicsVersion.Notice"/>); null for none.</param>
    public ReconstructViewModel(ReconstructionSettings start, ReconstructionSettings original, DialogManager? dialog = null,
        KernelPickerViewModel? kernelPicker = null, double sliceRangeMm = 0, string? physicsNotice = null)
    {
        ArgumentNullException.ThrowIfNull(start);
        ArgumentNullException.ThrowIfNull(original);
        _dialog = dialog;
        _sliceRangeMm = sliceRangeMm;
        PhysicsNotice = physicsNotice;
        KernelPicker = kernelPicker;
        if (kernelPicker is not null) kernelPicker.KernelChanged += (_, _) => Kernel = kernelPicker.KernelName;
        _original = original;
        MethodPicker = new ReconstructionMethodViewModel(includeOsSart: true, start.Method, start.IrStrength);
        MethodPicker.Changed += (_, _) => OnMethodChanged();
        _kernel = start.Kernel;
        _iterations = start.Iterations.ToString(CultureInfo.CurrentCulture);
        _subsets = start.Subsets.ToString(CultureInfo.CurrentCulture);
        _isTotalVariation = start.TotalVariation;
        _tvWeight = start.TvWeight.ToString("0.##", CultureInfo.CurrentCulture);
        _matrix = start.Matrix;
        _fieldOfView = start.FieldOfViewMm.ToString("0.#", CultureInfo.CurrentCulture);
        _sliceThickness = start.SliceThicknessMm.ToString("0.##", CultureInfo.CurrentCulture);
        _sliceIncrement = start.SliceIncrementMm.ToString("0.##", CultureInfo.CurrentCulture);
        Validate();
    }

    public string DialogTitle => "Reconstruct";

    public string Subtitle => "Makes a new reconstruction of the study's acquisition. The reconstructions it has stay as they are.";

    /// <summary>The study was acquired with another physics version (M08-1): told before Reconstruct starts; null when the versions agree.</summary>
    public string? PhysicsNotice { get; }

    public bool HasPhysicsNotice => !string.IsNullOrWhiteSpace(PhysicsNotice);

    /// <summary>The method and IR strength (the same picker as Set-up's Default reconstruction, with OS-SART added).</summary>
    public ReconstructionMethodViewModel MethodPicker { get; }

    /// <summary>The kernel section: the shared KernelPicker (Generic | Siemens-style, name box, decode line, index, MTF curve).</summary>
    public KernelPickerViewModel? KernelPicker { get; }

    public bool HasKernelPicker => KernelPicker is not null;

    public IReadOnlyList<int> Matrices => ReconstructionSettings.Matrices;

    [ObservableProperty] private string _kernel;
    [ObservableProperty] private string _iterations;
    [ObservableProperty] private string _subsets;
    [ObservableProperty] private bool _isTotalVariation;
    [ObservableProperty] private string _tvWeight;
    [ObservableProperty] private int _matrix;
    [ObservableProperty] private string _fieldOfView;
    [ObservableProperty] private string _sliceThickness;
    [ObservableProperty] private string _sliceIncrement;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasValidationMessage))]
    [NotifyCanExecuteChangedFor(nameof(ReconstructCommand))]
    private string? _validationMessage;

    /// <summary>The name the new reconstruction gets ("FBP Bone · 1 mm").</summary>
    [ObservableProperty] private string _namePreview = string.Empty;

    /// <summary>"Makes 12 slices of 512² (about 6 MB of images)." for valid settings; empty otherwise.</summary>
    [ObservableProperty] private string _sliceCountText = string.Empty;

    /// <summary>Shown when the slices change: the projections are then computed again, as long as the acquisition took.</summary>
    [ObservableProperty] private bool _changesSlices;

    public bool IsOsSart => MethodPicker.Method == ReconstructionMethod.OsSart;

    /// <summary>A kernel is used: FBP, SAFIRE-style and ADMIRE-style (the iterative methods need a Siemens-style one).</summary>
    public bool IsFbp => !IsOsSart;

    public bool HasValidationMessage => !string.IsNullOrWhiteSpace(ValidationMessage);

    /// <summary>What Reconstruct chose (null until then, and after Cancel).</summary>
    public ReconstructionSettings? Result { get; private set; }

    /// <summary>The settings as typed, or null with <see cref="ValidationMessage"/> saying what is wrong.</summary>
    public ReconstructionSettings? Current { get; private set; }

    private void OnMethodChanged()
    {
        OnPropertyChanged(nameof(IsOsSart));
        OnPropertyChanged(nameof(IsFbp));
        Validate();
    }
    partial void OnKernelChanged(string value) => Validate();
    partial void OnIterationsChanged(string value) => Validate();
    partial void OnSubsetsChanged(string value) => Validate();
    partial void OnIsTotalVariationChanged(bool value) => Validate();
    partial void OnTvWeightChanged(string value) => Validate();
    partial void OnMatrixChanged(int value) => Validate();
    partial void OnFieldOfViewChanged(string value) => Validate();
    partial void OnSliceThicknessChanged(string value) => Validate();
    partial void OnSliceIncrementChanged(string value) => Validate();

    private void Validate()
    {
        string? problem = null;
        int iterations = 0, subsets = 0;
        double tv = 0, fov = 0, thickness = 0, increment = 0;
        if (IsOsSart && !TryInt(Iterations, 1, ReconstructionSettings.MaxIterations, out iterations))
            problem = $"Iterations must be a whole number from 1 to {ReconstructionSettings.MaxIterations}.";
        else if (IsOsSart && !TryInt(Subsets, 1, ReconstructionSettings.MaxSubsets, out subsets))
            problem = $"Subsets must be a whole number from 1 to {ReconstructionSettings.MaxSubsets}.";
        else if (IsOsSart && IsTotalVariation && !TryDouble(TvWeight, 0, 1, out tv)) problem = "The TV weight must be from 0 to 1.";
        else if (!TryDouble(FieldOfView, MinFieldOfViewMm, MaxFieldOfViewMm, out fov))
            problem = string.Create(CultureInfo.CurrentCulture, $"The field of view must be from {MinFieldOfViewMm:0} to {MaxFieldOfViewMm:0} mm.");
        else if (!TryDouble(SliceThickness, MinSliceMm, MaxSliceMm, out thickness))
            problem = string.Create(CultureInfo.CurrentCulture, $"The slice thickness must be from {MinSliceMm} to {MaxSliceMm:0} mm.");
        else if (!TryDouble(SliceIncrement, MinSliceMm, MaxIncrementMm, out increment))
            problem = string.Create(CultureInfo.CurrentCulture, $"The increment must be from {MinSliceMm} to {MaxIncrementMm:0} mm.");
        // M08-3: the slice cap of acquisition, over the study's range at this increment (the request mapper checks it again)
        var slices = ReconstructionSettings.SliceCountOver(_sliceRangeMm, increment);
        if (problem is null) problem = StudySettings.SliceCountProblem(slices);
        // step 8.7: an iterative method needs a Siemens-style kernel, ADMIRE-style whole 1.25 mm sub-slices (shown under the method too)
        MethodPicker.Check(Kernel, problem is null ? thickness : _original.SliceThicknessMm);
        problem ??= MethodPicker.Problem;
        Current = problem is not null ? null : new ReconstructionSettings
        {
            Method = MethodPicker.Method, Kernel = Kernel, IrStrength = MethodPicker.Strength,
            Iterations = IsOsSart ? iterations : _original.Iterations, Subsets = IsOsSart ? subsets : _original.Subsets,
            TotalVariation = IsOsSart && IsTotalVariation, TvWeight = IsOsSart && IsTotalVariation ? tv : _original.TvWeight,
            Matrix = Matrix, FieldOfViewMm = fov, SliceThicknessMm = thickness, SliceIncrementMm = increment,
        };
        ValidationMessage = problem;
        NamePreview = Current?.NameAgainst(_original) ?? string.Empty;
        SliceCountText = Current is null ? string.Empty : SliceText(slices, Matrix);
        ChangesSlices = Current?.ChangesSlices(_original) ?? false;
    }

    /// <summary>The slice count and the series' size on disk (16-bit pixels), e.g. "Makes 12 slices of 512² (about 6 MB of images)."</summary>
    private static string SliceText(int slices, int matrix)
    {
        var megabytes = (double)matrix * matrix * slices * sizeof(ushort) / (1024 * 1024);
        return string.Create(CultureInfo.CurrentCulture,
            $"Makes {slices.Plural("slice")} of {matrix}² (about {Math.Max(1, Math.Round(megabytes)):0} MB of images).");
    }

    private static bool TryInt(string text, int min, int max, out int value) =>
        int.TryParse(text, NumberStyles.Integer, CultureInfo.CurrentCulture, out value) && value >= min && value <= max;

    private static bool TryDouble(string text, double min, double max, out double value)
    {
        value = NumberText.ParseTyped(text, CultureInfo.CurrentCulture).Value ?? double.NaN;
        return value >= min && value <= max;
    }

    private bool CanReconstruct() => Current is not null;

    /// <summary>Reconstruct (the dialog's Primary): keeps <see cref="Result"/> and closes.</summary>
    [RelayCommand(CanExecute = nameof(CanReconstruct))]
    private void Reconstruct()
    {
        if (Current is not { } settings) return;
        Result = settings;
        _dialog?.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel()
    {
        Result = null;
        _dialog?.Close(this);
    }
}
