using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Ct.ReconKernels;
using Olympus.Simulation.Pipeline;
using Olympus_2.Services.Simulation;
using SiemensName = Olympus.Simulation.Physics.Ct.ReconKernels.KernelName;

namespace Olympus_2.ViewModels.Simulation;

/// <summary>A kernel type of the KernelPicker (Body, Head, Quantitative; ultra-high resolution and special shown disabled with the reason).</summary>
public sealed record KernelTypeChoice(SiemensKernelType Type, string Label, string Hint, bool IsEnabled, string? Reason)
{
    /// <summary>The second line under the label: the hint, or why it can't be used.</summary>
    public string Line => IsEnabled ? Hint : Reason ?? string.Empty;

    /// <summary>What a screen reader hears.</summary>
    public string AccessibleName => IsEnabled ? $"{Label}: {Hint}" : $"{Label}, not available: {Reason}";

    public override string ToString() => Label;
}

/// <summary>A sub-type of the KernelPicker, as words with a one-line hint; one that is not modelled is disabled with the reason as inline text.</summary>
public sealed record KernelSubTypeChoice(char Letter, string Family, string Label, string Hint, bool IsEnabled, string? Reason)
{
    /// <summary>The second line under the label: the hint, or why it can't be used.</summary>
    public string Line => IsEnabled ? Hint : Reason ?? string.Empty;

    /// <summary>What a screen reader hears.</summary>
    public string AccessibleName => IsEnabled ? $"{Label} ({Family}): {Hint}" : $"{Label} ({Family}), not available: {Reason}";

    public override string ToString() => Label;
}

/// <summary>
/// The KernelPicker (step 6.7a, Siemens-kernels addendum §3), shared by Reconstruct… and Set-up's Default reconstruction: a segmented
/// Generic | Siemens-style choice; a name box (typing "Br40f" fills the pickers, a bad name shows the parser's error with the failing
/// position); the two-line decode line; Type and Sub-type as words with hints (a sub-type that is not modelled shows its reason inline);
/// the resolution-index slider over the sub-type's range with the part this simulated unit cannot reach hatched ("limit 64", the value
/// text "limited"); and the MTF curve of the target and the reached MTF with its 50 % and 10 % drop lines. The readouts come from the
/// calibration's analytic step and read "≈" until the kernel has been calibrated on this unit (a reconstruction's fingerprint holds the
/// wire's values). <see cref="KernelName"/> is the name a study stores ("Br40f" or "Standard").
/// </summary>
public sealed partial class KernelPickerViewModel : ObservableObject
{
    /// <summary>A study with no kernel yet starts on this Siemens-style kernel (the Adult Abdomen preset's).</summary>
    public const string DefaultSiemensStyle = "Br40f";

    /// <summary>The generic kernel the segmented control switches to first.</summary>
    public const string DefaultGeneric = "Standard";

    /// <summary>The slider's Page Up/Page Down step (resolution indices).</summary>
    public const double IndexLargeChange = 4;

    private readonly KernelCatalogue _catalogue;
    private readonly SystemMtf _system;
    private IReadOnlyDictionary<string, MeasuredKernel> _measured;
    private bool _updating;
    private char? _scanMode = 'f';
    private string _lastGeneric = DefaultGeneric;
    private string _lastSiemens = DefaultSiemensStyle;

    /// <param name="unit">The simulated unit the kernel is for (its catalogue and blur).</param>
    /// <param name="recipe">The recipe whose views and sub-rays the reached MTF is computed with.</param>
    /// <param name="kernelName">The stored kernel name to start from.</param>
    /// <param name="measured">Wire-measured ρ50 and ρ10 by calibration key (from the study's reconstructions); none: every readout is "≈".</param>
    public KernelPickerViewModel(SimulatedUnitDefinition unit, SimulationRecipe recipe, string? kernelName, IReadOnlyDictionary<string, MeasuredKernel>? measured = null)
    {
        ArgumentNullException.ThrowIfNull(unit);
        ArgumentNullException.ThrowIfNull(recipe);
        _catalogue = SimulationRequestMapper.CatalogueOf(unit);
        _system = SystemOf(unit, recipe);
        _measured = measured ?? new Dictionary<string, MeasuredKernel>();
        GenericChoices = _catalogue.GenericKernels.Select(k => k.Name).ToList();
        TypeChoices = BuildTypes();
        Select(string.IsNullOrWhiteSpace(kernelName) ? DefaultSiemensStyle : kernelName);
    }

    /// <summary>Raised after the user picks or types a kernel that can be used (not while one is loaded).</summary>
    public event EventHandler? KernelChanged;

    /// <summary>The kernel's stored name ("Br40f", "Standard"); the last usable one while the name box holds an error.</summary>
    public string KernelName { get; private set; } = DefaultSiemensStyle;

    /// <summary>The kernel the name stands for on this unit.</summary>
    public IReconKernel? Kernel { get; private set; }

    /// <summary>False when the set-up is read-only: the picker shows the kernel as read-only text and takes no change.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsGenericBox), nameof(ShowsGenericText))]
    private bool _isEditable = true;

    // ------------------------------------------------------------------ family

    /// <summary>Siemens-style kernels (else the generic kernels).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsGeneric), nameof(FamilyText), nameof(ShowsGenericBox), nameof(ShowsGenericText))]
    private bool _isSiemensStyle = true;

    /// <summary>The family as the read-only picker words it: "Siemens-style" or "Generic" (the segments' labels).</summary>
    public string FamilyText => IsSiemensStyle ? "Siemens-style" : "Generic";

    /// <summary>The generic kernel's box (editable) or its read-only text (locked), for the generic family only.</summary>
    public bool ShowsGenericBox => IsGeneric && IsEditable;

    /// <inheritdoc cref="ShowsGenericBox"/>
    public bool ShowsGenericText => IsGeneric && !IsEditable;

    /// <summary>The generic kernels' segment.</summary>
    public bool IsGeneric
    {
        get => !IsSiemensStyle;
        set => IsSiemensStyle = !value;
    }

    public IReadOnlyList<string> GenericChoices { get; }

    [ObservableProperty] private string? _selectedGeneric;

    // ------------------------------------------------------------------ Siemens-style pickers

    public IReadOnlyList<KernelTypeChoice> TypeChoices { get; }

    [ObservableProperty] private KernelTypeChoice? _selectedType;

    [ObservableProperty] private IReadOnlyList<KernelSubTypeChoice> _subTypeChoices = [];

    [ObservableProperty] private KernelSubTypeChoice? _selectedSubType;

    /// <summary>The slider's lowest index (the sub-type's Siemens range, widened to a typed index outside it).</summary>
    [ObservableProperty] private double _minIndex;

    /// <summary>The slider's highest index.</summary>
    [ObservableProperty] private double _maxIndex = 1;

    /// <summary>The resolution index (whole numbers).</summary>
    [ObservableProperty] private double _index;

    /// <summary>The highest index this unit reaches without limiting the kernel; null when it reaches the whole range.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLimit), nameof(LimitText))]
    private int? _limitIndex;

    public bool HasLimit => LimitIndex is not null;

    /// <summary>"limit 64": the tick at the end of the reachable part of the track.</summary>
    public string LimitText => LimitIndex is { } l ? string.Create(CultureInfo.CurrentCulture, $"limit {l}") : string.Empty;

    /// <summary>The reachable part of the track (star width).</summary>
    [ObservableProperty] private Avalonia.Controls.GridLength _reachableWidth = new(1, Avalonia.Controls.GridUnitType.Star);

    /// <summary>The hatched, unreachable part of the track (star width; 0 when there is none).</summary>
    [ObservableProperty] private Avalonia.Controls.GridLength _limitedWidth = new(0, Avalonia.Controls.GridUnitType.Star);

    /// <summary>The index as the slider reads it: "40", or "69 · limited" past the limit (not colour alone).</summary>
    [ObservableProperty] private string _indexText = string.Empty;

    /// <summary>True when the index lies past the unit's limit.</summary>
    [ObservableProperty] private bool _isLimited;

    // ------------------------------------------------------------------ name box and decode line

    /// <summary>The name box: a typed name fills the pickers once it reads as a kernel this unit offers.</summary>
    [ObservableProperty] private string _nameText = string.Empty;

    /// <summary>Decode line 1 ("Br40f · body, regular, index 40"); for a typed name that can't be used, its reading when it has one.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDecodeLine1))]
    private string _decodeLine1 = string.Empty;

    public bool HasDecodeLine1 => DecodeLine1.Length > 0;

    /// <summary>Decode line 2 ("50 % MTF 3.6 lp/cm (table 4.0)"; the tooltip, <see cref="DecodeInfo"/>, says what "table" and the scan-mode letter mean).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDecodeLine2))]
    private string _decodeLine2 = string.Empty;

    public bool HasDecodeLine2 => DecodeLine2.Length > 0;

    /// <summary>Why the typed name can't be used ("Position 3: Expected the two-digit resolution index…"); null when it can.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNameError))]
    private string? _nameError;

    public bool HasNameError => NameError is not null;

    /// <summary>A Siemens range the index lies outside (allowed), e.g. "Br70 is outside Siemens' Br range 32–69."</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasWarning))]
    private string? _warning;

    public bool HasWarning => Warning is not null;

    /// <summary>The decode line's info tooltip: why the target sits below Siemens' table and what the scan-mode letter means.</summary>
    public string DecodeInfo => SiemensName.TableNote + " " + SiemensName.MeasuredScannersNote + " " + SiemensName.ScanModeNote;

    partial void OnIsSiemensStyleChanged(bool value)
    {
        if (_updating) return;
        UserChose(value ? _lastSiemens : _lastGeneric);
    }

    partial void OnSelectedGenericChanged(string? value)
    {
        if (_updating || value is null) return;
        UserChose(value);
    }

    partial void OnSelectedTypeChanged(KernelTypeChoice? value)
    {
        if (_updating || value is null || !value.IsEnabled) return;
        var sub = SelectedSubType?.Letter ?? SiemensName.RegularSubType;
        var subs = SubTypesOf(value.Type);
        var keep = subs.FirstOrDefault(s => s.Letter == sub && s.IsEnabled) ?? subs.First(s => s.IsEnabled);
        UserChose(Compose(value.Type, keep.Letter, (int)Math.Round(Index)));
    }

    partial void OnSelectedSubTypeChanged(KernelSubTypeChoice? value)
    {
        if (_updating || value is null || !value.IsEnabled || SelectedType is not { } type) return;
        UserChose(Compose(type.Type, value.Letter, (int)Math.Round(Index)));
    }

    partial void OnIndexChanged(double value)
    {
        if (_updating || SelectedType is not { } type || SelectedSubType is not { } sub) return;
        UserChose(Compose(type.Type, sub.Letter, (int)Math.Round(value)));
    }

    partial void OnNameTextChanged(string value)
    {
        if (_updating) return;
        if (!IsEditable)
        {
            Select(KernelName);
            return;
        }
        if (Resolve(value, out var error) is { } kernel)
        {
            Apply(kernel, value);
            KernelChanged?.Invoke(this, EventArgs.Empty);
            return;
        }
        // keep the last usable kernel; show what is wrong with the typed one
        ShowError(value, error);
    }

    /// <summary>Takes newly known wire measurements (a reconstruction finished): the readouts drop their "≈" for a kernel among them.</summary>
    public void UseMeasured(IReadOnlyDictionary<string, MeasuredKernel> measured)
    {
        _measured = measured ?? throw new ArgumentNullException(nameof(measured));
        UpdateReadouts();
    }

    /// <summary>Shows <paramref name="kernelName"/> (a stored name) without raising <see cref="KernelChanged"/>; an unusable name keeps the picker on the default.</summary>
    public void Select(string kernelName)
    {
        var kernel = Resolve(kernelName, out var error) ?? Resolve(DefaultSiemensStyle, out _) ?? FirstOffered();
        if (kernel is null)
        {
            ShowError(kernelName, error ?? "This unit offers no reconstruction kernel.");
            return;
        }
        Apply(kernel, kernelName);
        if (error is not null) ShowError(kernelName, error);
    }

    /// <summary>The unit's first generic kernel, else the lowest index of its first Siemens-style family: where a unit that does not offer Br40f starts.</summary>
    private IReconKernel? FirstOffered() =>
        _catalogue.GenericKernels.FirstOrDefault() as IReconKernel
        ?? _catalogue.SiemensStyleFamilies.Select(f => Resolve($"{f.Family}{f.MinIndex}f", out _)).FirstOrDefault(k => k is not null);

    /// <summary>The decode line of a name that can't be used: its first line when it reads as a kernel, then why (the error with its position).</summary>
    private void ShowError(string? text, string? error)
    {
        NameError = error;
        var parsed = SiemensName.Parse(text, _catalogue.Table);
        DecodeLine1 = parsed.IsValid && parsed.DecodeLines.Count > 1 ? parsed.DecodeLines[0] : string.Empty;
        DecodeLine2 = string.Empty;
        Warning = null;
    }

    /// <summary>A pick by the user: shown, and reported when editable; a read-only picker puts the shown kernel back.</summary>
    private void UserChose(string name)
    {
        if (!IsEditable)
        {
            Select(KernelName);
            return;
        }
        if (Resolve(name, out _) is not { } kernel) return;
        Apply(kernel, null);
        KernelChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The kernel <paramref name="name"/> stands for on this unit, or null with <paramref name="error"/> saying why (with the position for a bad name).</summary>
    private IReconKernel? Resolve(string? name, out string? error)
    {
        error = null;
        var text = (name ?? string.Empty).Trim();
        if (FbpKernel.TryByName(text) is not null || SiemensName.Parse(text, _catalogue.Table).IsOffered)
        {
            if (_catalogue.TryResolve(text, out var reason) is { } kernel) return kernel;
            error = reason;
            return null;
        }
        var parsed = SiemensName.Parse(text, _catalogue.Table);
        error = parsed.Error is { } e
            ? string.Create(CultureInfo.CurrentCulture, $"Position {e.Position}: {e.Message}")
            : parsed.NotOfferedReason ?? $"'{text}' is not a kernel Olympus offers.";
        return null;
    }

    /// <summary>Shows <paramref name="kernel"/>: the family, the pickers, the name box (typed text kept), the decode line and the readouts.</summary>
    private void Apply(IReconKernel kernel, string? typed)
    {
        _updating = true;
        try
        {
            Kernel = kernel;
            KernelName = SimulationRequestMapper.StoredName(kernel);
            NameError = null;
            if (kernel is SiemensStyleKernel s)
            {
                IsSiemensStyle = true;
                _lastSiemens = KernelName;
                _scanMode = s.Kernel.ScanMode;
                SelectedType = TypeChoices.First(t => t.Type == s.Kernel.Type);
                SubTypeChoices = SubTypesOf(s.Kernel.Type);
                SelectedSubType = SubTypeChoices.First(c => c.Letter == s.Kernel.SubType);
                var family = _catalogue.Table.Family(s.Kernel.Family)!;
                MinIndex = Math.Min(family.MinIndex, s.Kernel.Index);
                MaxIndex = Math.Max(family.MaxIndex, s.Kernel.Index);
                Index = s.Kernel.Index;
                LimitIndex = LimitOf(s.Kernel.Type, s.Kernel.SubType, (int)MinIndex, (int)MaxIndex);
                var parsed = SiemensName.Parse(typed ?? KernelName, _catalogue.Table);
                DecodeLine1 = parsed.DecodeLines.Count > 0 ? parsed.DecodeLines[0] : KernelName;
                DecodeLine2 = parsed.DecodeLines.Count > 1 ? parsed.DecodeLines[1] : string.Empty;
                Warning = parsed.Warning;
            }
            else
            {
                IsSiemensStyle = false;
                _lastGeneric = KernelName;
                SelectedGeneric = GenericChoices.FirstOrDefault(g => string.Equals(g, KernelName, StringComparison.OrdinalIgnoreCase));
                LimitIndex = null;
                DecodeLine1 = $"{KernelName} · generic kernel";
                DecodeLine2 = string.Empty;
                Warning = null;
            }
            if (typed is null || !string.Equals(typed.Trim(), NameText.Trim(), StringComparison.Ordinal)) NameText = typed?.Trim() is { Length: > 0 } t ? t : KernelName;
            UpdateTrack();
            UpdateReadouts();
        }
        finally
        {
            _updating = false;
        }
    }

    private void UpdateTrack()
    {
        var index = (int)Math.Round(Index);
        IsLimited = IsSiemensStyle && LimitIndex is { } limit && index > limit;
        IndexText = IsLimited ? string.Create(CultureInfo.CurrentCulture, $"{index} · limited") : index.ToString(CultureInfo.CurrentCulture);
        var span = Math.Max(1.0, MaxIndex - MinIndex);
        var reachable = LimitIndex is { } l ? Math.Clamp(l - MinIndex, 0, span) : span;
        ReachableWidth = new Avalonia.Controls.GridLength(Math.Max(reachable, 1e-6), Avalonia.Controls.GridUnitType.Star);
        LimitedWidth = new Avalonia.Controls.GridLength(span - reachable, Avalonia.Controls.GridUnitType.Star);
    }

    private string Compose(SiemensKernelType type, char subType, int index)
    {
        var family = _catalogue.Table.Family(string.Concat(SiemensName.LetterOf(type), subType));
        var clamped = family is null ? index : Math.Clamp(index, family.MinIndex, family.MaxIndex);
        return new SiemensName(type, subType, clamped, _scanMode).Text;
    }

    private IReadOnlyList<KernelTypeChoice> BuildTypes()
    {
        string? Reason(SiemensKernelType type, string example) => _catalogue.SiemensStyleFamilies.Any(f => f.Family[0] == SiemensName.LetterOf(type))
            ? null
            : SiemensName.Parse(example, _catalogue.Table).NotOfferedReason ?? "Not offered on this simulated unit.";
        KernelTypeChoice Choice(SiemensKernelType type, string label, string hint, string example)
        {
            var reason = Reason(type, example);
            return new KernelTypeChoice(type, label, hint, reason is null, reason);
        }
        return
        [
            Choice(SiemensKernelType.Body, "Body", "Abdomen, chest and body parts", "Br40"),
            Choice(SiemensKernelType.Head, "Head", "Brain and head; uses the body shapes here (no posterior-fossa or bone correction)", "Hr40"),
            Choice(SiemensKernelType.Quantitative, "Quantitative", "No over- or undershoot at edges, for measuring CT numbers", "Qr40"),
            Choice(SiemensKernelType.UltraHighResolution, "Ultra-high resolution", string.Empty, "Ur40"),
            Choice(SiemensKernelType.Special, "Special", string.Empty, "Sa36"),
        ];
    }

    private IReadOnlyList<KernelSubTypeChoice> SubTypesOf(SiemensKernelType type)
    {
        var letter = SiemensName.LetterOf(type);
        var subs = SiemensName.SubTypeList(type).Split(", ").Select(s => s[0]);
        var list = new List<KernelSubTypeChoice>();
        foreach (var sub in subs)
        {
            var family = string.Concat(letter, sub);
            var offered = _catalogue.SiemensStyleFamilies.Any(f => f.Family == family);
            var index = _catalogue.Table.Family(family)?.MinIndex ?? 40;
            var reason = offered ? null
                : SiemensName.Parse(family + index.ToString("00", CultureInfo.InvariantCulture), _catalogue.Table).NotOfferedReason
                  ?? "Not offered on this simulated unit.";
            var word = new SiemensName(type, sub, 40).SubTypeWord;
            list.Add(new KernelSubTypeChoice(sub, family, char.ToUpperInvariant(word[0]) + word[1..], SubTypeHint(sub, type), offered, reason));
        }
        return list;
    }

    private static string SubTypeHint(char sub, SiemensKernelType type) => sub switch
    {
        'r' when type == SiemensKernelType.Quantitative => "No over- or undershoot at edges",
        'r' => "The usual edge shape",
        'f' => "Same sharpness, finer grain",
        'v' => "A little sharper, with mild edge enhancement",
        'l' => "Strong edge enhancement",
        _ => string.Empty,
    };
}
