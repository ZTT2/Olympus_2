using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus.Simulation.Physics.Ct;
using Olympus_2.Models.Simulation;

namespace Olympus_2.ViewModels.Simulation;

/// <summary>A row of the Method box: the method, its label and its one- or two-line hint.</summary>
public sealed record MethodChoice(ReconstructionMethod Method, string Label, string Hint)
{
    public override string ToString() => Label;
}

/// <summary>A row of the Strength box: "3 · ≈ 67 % of FBP noise (water)".</summary>
public sealed record StrengthChoice(int Strength, string Label)
{
    public override string ToString() => Label;
}

/// <summary>
/// The method and IR strength of a reconstruction (plan step 8.7), shared by Reconstruct… (FBP, OS-SART, SAFIRE-style, ADMIRE-style) and
/// Set-up's Default reconstruction in every workspace (FBP, SAFIRE-style, ADMIRE-style: OS-SART is a Reconstruct… choice only): the Method
/// box with each method's hint, the Strength box (SAFIRE-style and ADMIRE-style only) whose items give the strength table's noise ratio on
/// water, the two hints, and the rule a kernel or slice thickness breaks (<see cref="IterativeMethods.Problem"/>), shown under the boxes.
/// </summary>
public sealed partial class ReconstructionMethodViewModel : ObservableObject
{
    public const string FbpHint = "Filtered backprojection with the kernel: the scanner's classic method.";
    public const string OsSartHint = "OS-SART: an algebraic iterative method, with optional total-variation smoothing.";
    public const string SafireStyleHint = "SAFIRE-style (2D): less noise, coarser grain, softer faint edges. HU and sharp edges kept.";

    /// <summary>ADMIRE-style's hint (lead's decision: no claim of fewer streaks; the addendum's claim was dropped).</summary>
    public const string AdmireStyleHint = "ADMIRE-style (3D, count-weighted): finer grain than SAFIRE-style, less noise at edges. A looser match to ADMIRE.";

    public const string StrengthHint = "Strength changes noise and texture, not time. Most protocols use 3 (adult head 2).";

    /// <summary>Lead's decision L6: no "and Compare" until Compare ships (Phase 8).</summary>
    public const string PickHint = "Pick the method your scanner's protocol uses. Not sure? Reconstruct both.";

    /// <summary>The preview pane's label while the method is iterative (plan step 8.7b: Preview runs either profile on SAFIRE-style's 2D path).</summary>
    public const string IrPreviewLabel = IterativeDetails.Preview2DText;

    /// <summary>The preview pane's note with ADMIRE-style (lead's decision: no streak claim).</summary>
    public const string AdmirePreviewNote = "Preview shows ADMIRE-style in 2D. Its edge gains appear after Acquire.";

    private bool _loading;

    /// <param name="includeOsSart">True in Reconstruct… (OS-SART is offered there only).</param>
    public ReconstructionMethodViewModel(bool includeOsSart, ReconstructionMethod method, int strength)
    {
        var methods = new List<MethodChoice> { new(ReconstructionMethod.Fbp, IterativeMethods.FbpLabel, FbpHint) };
        if (includeOsSart) methods.Add(new(ReconstructionMethod.OsSart, IterativeMethods.OsSartLabel, OsSartHint));
        methods.Add(new(ReconstructionMethod.SafireStyle, IterativeMethods.SafireStyleLabel, SafireStyleHint));
        methods.Add(new(ReconstructionMethod.AdmireStyle, IterativeMethods.AdmireStyleLabel, AdmireStyleHint));
        Methods = methods;
        Load(method, strength);
    }

    /// <summary>Raised after the user changes the method or the strength (not while values are loaded).</summary>
    public event EventHandler? Changed;

    public IReadOnlyList<MethodChoice> Methods { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Method), nameof(IsIterative), nameof(MethodHint), nameof(Summary), nameof(PreviewLabel), nameof(HasPreviewLabel),
        nameof(PreviewNote), nameof(HasPreviewNote))]
    private MethodChoice? _selectedMethod;

    /// <summary>The strengths of the selected method's profile (empty for FBP and OS-SART).</summary>
    [ObservableProperty] private IReadOnlyList<StrengthChoice> _strengths = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Strength), nameof(Summary))]
    private StrengthChoice? _selectedStrength;

    /// <summary>The values can change (a Draft study's Set-up, the dialog); otherwise the boxes are read-only.</summary>
    [ObservableProperty] private bool _isEditable = true;

    /// <summary>Why the method can't run with the kernel or slice thickness shown (<see cref="IterativeMethods.Problem"/>), or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProblem))]
    private string? _problem;

    public bool HasProblem => Problem is not null;

    public ReconstructionMethod Method => SelectedMethod?.Method ?? ReconstructionMethod.Fbp;

    /// <summary>The IR strength (kept while FBP or OS-SART is chosen, so switching back keeps it).</summary>
    public int Strength => SelectedStrength?.Strength ?? _strength;

    private int _strength = IterativeMethods.DefaultStrength;

    public bool IsIterative => IterativeMethods.IsIterative(Method);

    public string MethodHint => SelectedMethod?.Hint ?? string.Empty;

    /// <summary>"SAFIRE-style 3", "FBP".</summary>
    public string Summary => IterativeMethods.Summary(Method, Strength);

    public string StrengthHintText => StrengthHint;

    /// <summary>"IR preview (2D)" while the method is iterative; empty otherwise.</summary>
    public string PreviewLabel => IsIterative ? IrPreviewLabel : string.Empty;

    public bool HasPreviewLabel => PreviewLabel.Length > 0;

    /// <summary>ADMIRE-style's preview note; empty otherwise.</summary>
    public string PreviewNote => Method == ReconstructionMethod.AdmireStyle ? AdmirePreviewNote : string.Empty;

    public bool HasPreviewNote => PreviewNote.Length > 0;

    public string PickHintText => PickHint;

    /// <summary>Shows <paramref name="method"/> and <paramref name="strength"/> (no change is reported); a method not offered shows FBP.</summary>
    public void Load(ReconstructionMethod method, int strength)
    {
        _loading = true;
        try
        {
            _strength = strength is >= SiemensStyleIrSettings.MinStrength and <= SiemensStyleIrSettings.MaxStrength ? strength : IterativeMethods.DefaultStrength;
            SelectedMethod = Methods.FirstOrDefault(m => m.Method == method) ?? Methods[0];
            SelectStrengths();
        }
        finally
        {
            _loading = false;
        }
    }

    /// <summary>Checks the method against the kernel and slice thickness shown (<see cref="Problem"/>).</summary>
    public void Check(string? kernel, double sliceThicknessMm) => Problem = IterativeMethods.Problem(Method, kernel, sliceThicknessMm);

    partial void OnSelectedMethodChanged(MethodChoice? value)
    {
        if (_loading) return;
        SelectStrengths();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    partial void OnSelectedStrengthChanged(StrengthChoice? value)
    {
        if (value is not null) _strength = value.Strength;
        if (!_loading) Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The strength items of the chosen profile, with the kept strength selected.</summary>
    private void SelectStrengths()
    {
        var was = _loading;
        _loading = true;
        try
        {
            var method = Method;
            Strengths = IterativeMethods.IsIterative(method)
                ? Enumerable.Range(SiemensStyleIrSettings.MinStrength, SiemensStyleIrSettings.MaxStrength - SiemensStyleIrSettings.MinStrength + 1)
                    .Select(s => new StrengthChoice(s, IterativeMethods.StrengthLabel(method, s))).ToList()
                : [];
            SelectedStrength = Strengths.FirstOrDefault(s => s.Strength == _strength);
            OnPropertyChanged(nameof(Strength));
            OnPropertyChanged(nameof(Summary));
        }
        finally
        {
            _loading = was;
        }
    }
}
