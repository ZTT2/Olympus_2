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

/// <summary>One barrier row in the design editor (entered by hand, or generated from a floorplan wall).</summary>
public partial class BarrierRowViewModel : ObservableObject
{
    /// <summary>The stored numbers behind the number boxes while their text is untouched (A17-07).</summary>
    private readonly UntouchedNumbers _numbers = new();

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
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasLeadSpecificationHint), nameof(SpecifiedThicknessTip))]
    private string? _specifiedThickness;

    /// <summary>
    /// The specification a verification will take (specified, else existing) reads as mm Pb on a non-lead barrier: a
    /// requirement at the design energy, not lead lining (D125).
    /// </summary>
    public bool HasLeadSpecificationHint =>
        LeadSpecification.Applies(Material, string.IsNullOrWhiteSpace(SpecifiedThickness) ? Thickness : SpecifiedThickness);

    /// <summary>The specified-thickness box's tooltip, with the lead-specification hint when it applies.</summary>
    public string SpecifiedThicknessTip => HasLeadSpecificationHint
        ? "Shielding the outside design specifies to install. " + LeadSpecification.Hint
        : "Shielding the outside design specifies to install";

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
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CustomPreshieldingUnit), nameof(HasLeadSpecificationHint), nameof(SpecifiedThicknessTip))]
    private string? _material;
    [ObservableProperty] private string? _distanceText;
    [ObservableProperty] private string? _occupancyText;
    [ObservableProperty] private string? _useFactorText;
    [ObservableProperty] private string? _designGoalText;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasLeadSpecificationHint), nameof(SpecifiedThicknessTip))]
    private string? _thickness;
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

    /// <summary>
    /// The lead-equivalent review note of the loaded barrier (<see cref="LeadEquivalentReview.ForDisplay"/>), shown first in
    /// the Required tooltip; null when none applies. Never saved.
    /// </summary>
    [ObservableProperty] private string? _correctionNote;

    partial void OnCorrectionNoteChanged(string? value)
    {
        if (_result is { } result) RequiredDetail = WithCorrectionNote(result.Detail);
    }

    private string? WithCorrectionNote(string? detail) =>
        string.IsNullOrWhiteSpace(CorrectionNote) ? detail
        : string.IsNullOrWhiteSpace(detail) ? CorrectionNote
        : CorrectionNote + Environment.NewLine + Environment.NewLine + detail;
    [ObservableProperty] private bool _hasCalculationProblem;

    /// <summary>max(0, required − existing).</summary>
    [ObservableProperty] private string _additionalDisplay = "—";
    [ObservableProperty] private string _additionalLongDisplay = "—";
    [ObservableProperty] private string? _additionalDetail;
    [ObservableProperty] private bool _needsAdditional;

    private BarrierResult? _result;

    /// <summary>
    /// This row's result as the 3D Preview shows it (SHD.19): Pass when no added shielding is needed, Needs more when some is, else Not
    /// calculated; with the required lead equivalence (a lead barrier's required thickness is its own).
    /// </summary>
    internal Olympus_2.Models.Shielding.BarrierPreviewResult PreviewResult => new(
        _result is { Ok: true, RequiredThickness: not null } && AdditionalDisplay != "—"
            ? NeedsAdditional ? Olympus_2.Models.Shielding.BarrierResultTone.NeedsMore : Olympus_2.Models.Shielding.BarrierResultTone.Pass
            : Olympus_2.Models.Shielding.BarrierResultTone.NotCalculated,
        _result is { Ok: true } r ? r.RequiredLeadEquivalent ?? (ShieldingMaterials.IsLead(Material) ? r.RequiredThickness : null) : null);

    /// <summary>Floorplan wall this row is generated from; such rows are edited on the Floorplan tab.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsLinked))]
    private string? _wallId;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEditable), nameof(CanRemove), nameof(UseFactorEditable))]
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

    /// <summary>The unit of the Custom preshielding box: millimetres of this barrier's own material ("mm of Concrete").</summary>
    public string CustomPreshieldingUnit => string.IsNullOrWhiteSpace(Material) ? "mm of wall material" : "mm of " + Material;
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
            AdditionalDetail = ThicknessParser.TryParse(Thickness, out _, out _, out var problem)
                ? $"Could not read the existing thickness '{Thickness}'. Enter e.g. 1.5, 1.5 mm, 1/16 in, 15 cm, or 0.8 mm Pb."
                : $"Could not read the existing thickness: {problem}. Enter e.g. 1.5, 1.5 mm, 1/16 in, 15 cm, or 0.8 mm Pb.";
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
        var required = add.InLead && !ShieldingMaterials.IsLead(Material)
            ? (r.RequiredLeadEquivalent ?? 0).ToString("0.##", c) + " mm Pb"
            : req.ToString("0.##", c) + " mm";
        AdditionalDetail = $"Additional = max(0, required − existing) = max(0, {required} − {existing})";
    }

    private void ApplyRequired(BarrierResult result)
    {
        _result = result;
        HasCalculationProblem = !result.Ok;
        RequiredDetail = WithCorrectionNote(result.Detail);
        OnPropertyChanged(nameof(StockSheetText));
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
                              (!ShieldingMaterials.IsLead(Material) && result.RequiredLeadEquivalent is { } pb
                                  ? "  (" + pb.ToString("0.##", c) + " mm Pb)"
                                  : "");
        if (!ShieldingMaterials.IsLead(Material) && result.RequiredLeadEquivalent is { } pb2)
            RequiredDisplay += " (" + pb2.ToString("0.##", c) + " Pb)";
    }

    // ---- SHD.07: an occupancy factor suggested from the adjacent area's name (hand-entered rows; drawn rows take the area's T)

    /// <summary>The NCRP 147 Table 4.1 suggestion for the adjacent area's name; null for a drawn row or an unknown name.</summary>
    public OccupancySuggestion? OccupancySuggestion => IsLinked ? null : OccupancySuggestions.For(AdjacentArea);

    /// <summary>The suggestion line shows while it differs from the T typed in an editable row.</summary>
    public bool ShowOccupancySuggestion => !IsReadOnly && OccupancySuggestion is { } s && !OccupancySuggestions.Agrees(s, Occupancy);

    public string? OccupancySuggestionText => OccupancySuggestion?.Display;

    /// <summary>Apply on the suggestion line: types the suggested T into the box.</summary>
    [RelayCommand]
    private void ApplySuggestedOccupancy()
    {
        if (IsReadOnly || OccupancySuggestion is not { } s) return;
        OccupancyText = s.OccupancyText;
    }

    partial void OnAdjacentAreaChanged(string? value) => NotifySuggestion();
    partial void OnOccupancyTextChanged(string? value) => NotifySuggestion();
    partial void OnIsReadOnlyChanged(bool value) => NotifySuggestion();
    partial void OnWallIdChanged(string? value) => NotifySuggestion();

    private void NotifySuggestion()
    {
        OnPropertyChanged(nameof(OccupancySuggestion));
        OnPropertyChanged(nameof(ShowOccupancySuggestion));
        OnPropertyChanged(nameof(OccupancySuggestionText));
    }

    // ---- SHD.08: the stock lead sheet that meets the requirement

    /// <summary>
    /// The thinnest commercial lead sheet meeting the calculated requirement in lead (the required thickness of a lead barrier, else
    /// its lead equivalent), with its weight per area; null before it is calculated or when nothing is required.
    /// </summary>
    public string? StockSheetText => _result is { Ok: true } r
        ? LeadSheetStock.SuggestionFor(ShieldingMaterials.IsLead(Material) ? r.RequiredThickness : r.RequiredLeadEquivalent)
        : null;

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

    public static BarrierRowViewModel From(ShieldingBarrier b)
    {
        var row = new BarrierRowViewModel
        {
            Name = b.Name,
            BarrierType = b.BarrierType,
            AdjacentArea = b.AdjacentArea,
            Material = b.Material,
            Thickness = b.Thickness,
            SpecifiedThickness = b.SpecifiedThickness,
            RequiredByDesigner = b.RequiredByDesigner,
            Notes = b.Notes,
            WallId = b.WallId,
            Preshielding = string.IsNullOrWhiteSpace(b.Preshielding) ? ShieldingConstantsService.PreshieldNone : b.Preshielding,
            SecondaryKerma = NcrpTable47.Normalize(b.SecondaryKerma)
        };
        row.ShowDistance(b.Distance);
        row.ShowOccupancy(b.OccupancyFactor);
        row.ShowUseFactor(b.UseFactor);
        row.ShowDesignGoal(b.DesignGoal);
        row.ShowPreshieldingCustom(b.PreshieldingCustom);
        return row;
    }

    // ---- the numbers the boxes stand for: stored bit for bit while untouched, else the text as typed (A17-07)

    public double? Distance => Number(nameof(DistanceText), DistanceText);
    public double? Occupancy => Number(nameof(OccupancyText), OccupancyText);
    public double? UseFactor => Number(nameof(UseFactorText), UseFactorText);
    public double? DesignGoal => Number(nameof(DesignGoalText), DesignGoalText);
    public double? PreshieldingCustom => Number(nameof(PreshieldingCustomText), PreshieldingCustomText);

    private double? Number(string property, string? text) => _numbers.Value(property, text, ShieldingDesignEditorViewModel.ParseNumber);

    /// <summary>Shows a stored or drawn number in its box (rounded for display); the row keeps the number itself.</summary>
    internal void ShowDistance(double? value) => _numbers.Show(nameof(DistanceText), value, ShieldingDesignEditorViewModel.Format(value), t => DistanceText = t);
    internal void ShowOccupancy(double? value) => _numbers.Show(nameof(OccupancyText), value, ShieldingDesignEditorViewModel.Format(value), t => OccupancyText = t);
    internal void ShowUseFactor(double? value) => _numbers.Show(nameof(UseFactorText), value, ShieldingDesignEditorViewModel.Format(value), t => UseFactorText = t);
    internal void ShowDesignGoal(double? value) => _numbers.Show(nameof(DesignGoalText), value, ShieldingDesignEditorViewModel.Format(value), t => DesignGoalText = t);
    internal void ShowPreshieldingCustom(double? value) =>
        _numbers.Show(nameof(PreshieldingCustomText), value, ShieldingDesignEditorViewModel.Format(value), t => PreshieldingCustomText = t);

    /// <summary>
    /// A floorplan sync's number for a box (<see cref="UntouchedNumbers.Sync"/>): the first after loading keeps the stored number unless
    /// the box reads differently (opening and saving an unchanged design rewrites nothing); later the drawing's number replaces it
    /// whenever it changes, also below the display precision.
    /// </summary>
    internal void SyncNumber(string property, double? value)
    {
        var text = ShieldingDesignEditorViewModel.Format(value);
        switch (property)
        {
            case nameof(DistanceText): _numbers.Sync(property, value, text, DistanceText, t => DistanceText = t); break;
            case nameof(OccupancyText): _numbers.Sync(property, value, text, OccupancyText, t => OccupancyText = t); break;
            case nameof(UseFactorText): _numbers.Sync(property, value, text, UseFactorText, t => UseFactorText = t); break;
            case nameof(DesignGoalText): _numbers.Sync(property, value, text, DesignGoalText, t => DesignGoalText = t); break;
            case nameof(PreshieldingCustomText): _numbers.Sync(property, value, text, PreshieldingCustomText, t => PreshieldingCustomText = t); break;
            default: throw new ArgumentException($"Not a number box: {property}.", nameof(property));
        }
    }

    public ShieldingBarrier ToModel() => new()
    {
        Name = Name?.Trim(),
        BarrierType = BarrierType,
        AdjacentArea = AdjacentArea?.Trim(),
        Material = Material,
        Distance = Distance,
        OccupancyFactor = Occupancy,
        UseFactor = IsPrimary ? UseFactor : null,
        DesignGoal = DesignGoal,
        Thickness = Thickness?.Trim(),
        SpecifiedThickness = SpecifiedThickness.NullIfBlank(),
        RequiredByDesigner = RequiredByDesigner.NullIfBlank(),
        Notes = Notes,
        WallId = WallId,
        Preshielding = IsPrimary ? Preshielding : ShieldingConstantsService.PreshieldNone,
        PreshieldingCustom = IsPrimary && IsCustomPreshielding ? PreshieldingCustom : null,
        SecondaryKerma = IsSecondary ? NcrpTable47.Normalize(SecondaryKerma) : null,
        RequiredThickness = _result is { Ok: true } r ? r.RequiredThickness : null,
        RequiredLeadEquivalent = _result is { Ok: true } r2 ? r2.RequiredLeadEquivalent : null
    };

    public string? Validate()
    {
        if (string.IsNullOrWhiteSpace(Name)) return "a name is required.";

        if (!CheckNumber(DistanceText, Distance, 0, double.MaxValue, out var bad)) return $"distance '{bad}' is not a positive number.";
        if (Distance is 0) return "distance must be greater than 0 m.";
        if (!CheckNumber(OccupancyText, Occupancy, 0, 1, out bad)) return $"occupancy factor '{bad}' must be between 0 and 1.";
        if (IsPrimary && !CheckNumber(UseFactorText, UseFactor, 0, 1, out bad)) return $"use factor '{bad}' must be between 0 and 1.";
        if (!CheckNumber(DesignGoalText, DesignGoal, 0, double.MaxValue, out bad)) return $"design goal '{bad}' is not a positive number.";
        if (IsPrimary && IsCustomPreshielding && !CheckNumber(PreshieldingCustomText, PreshieldingCustom, 0, double.MaxValue, out bad))
            return $"preshielding '{bad}' is not a positive number of mm.";
        return null;
    }

    /// <summary>
    /// True for a blank box or one whose number is in range. The range is checked on <paramref name="value"/>, the number that is
    /// saved (a stored 1.0004 shows as "1" but is out of 0 to 1); the text only says whether there is a number at all.
    /// </summary>
    private static bool CheckNumber(string? text, double? value, double min, double max, out string? bad)
    {
        bad = value?.ToString("R", CultureInfo.CurrentCulture) ?? text;   // the full number: "1.0004", not the "1" shown
        if (string.IsNullOrWhiteSpace(text)) return true;
        return value is { } v && v >= min && v <= max;
    }
}
