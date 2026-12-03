using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Models.SimMed;

namespace Olympus_2.ViewModels.SimMed;

/// <summary>A unit with its label, for the drug editor's pickers.</summary>
public sealed record UnitChoice(DoseUnit Unit)
{
    public string Name => DoseUnits.Label(Unit);
    public override string ToString() => Name;

    public static IReadOnlyList<UnitChoice> Doses { get; } = Enum.GetValues<DoseUnit>().Where(u => !DoseUnits.IsRate(u)).Select(u => new UnitChoice(u)).ToList();
    public static IReadOnlyList<UnitChoice> Rates { get; } = Enum.GetValues<DoseUnit>().Where(DoseUnits.IsRate).Select(u => new UnitChoice(u)).ToList();
    public static IReadOnlyList<UnitChoice> Concentrations { get; } = new[] { DoseUnit.Mg, DoseUnit.Mcg, DoseUnit.Ml }.Select(u => new UnitChoice(u)).ToList();
}

/// <summary>
/// Prepare › My drugs: one saved drug being edited (D152). The effect is what the reference dose does at its peak; other
/// doses scale it. Teaching values, to be reviewed by the site's clinical educator.
/// </summary>
public sealed partial class DrugEditor : ObservableObject
{
    public DrugEditor(SavedDrug saved, bool canEdit)
    {
        Saved = saved;
        CanEdit = canEdit;
        var d = saved.Drug;
        _name = d.Name;
        _drugClass = d.DrugClass;
        _bolusUnit = UnitChoice.Doses.FirstOrDefault(u => u.Unit == d.BolusUnit) ?? UnitChoice.Doses[0];
        _referenceBolus = (decimal)d.ReferenceBolus;
        _concentration = (decimal)d.Concentration.AmountPerMl;
        _concentrationUnit = UnitChoice.Concentrations.FirstOrDefault(u => u.Unit == d.Concentration.Unit) ?? UnitChoice.Concentrations[0];
        _halfLifeMinutes = (decimal)Math.Round(d.HalfLifeSeconds / 60, 2);
        _onsetSeconds = (decimal)Math.Round(Math.Log(2) / Math.Max(1e-6, d.EffectSiteRatePerSecond), 1);
        _heartRate = (decimal)d.Effect.HeartRate;
        _systolic = (decimal)d.Effect.Systolic;
        _diastolic = (decimal)d.Effect.Diastolic;
        _respiratoryRate = (decimal)d.Effect.RespiratoryRate;
        _spO2 = (decimal)d.Effect.SpO2;
        _etCo2 = (decimal)d.Effect.EtCo2;
        _canBolus = d.CanBolus;
        _canInfuse = d.CanInfuse;
        _infusionUnit = UnitChoice.Rates.FirstOrDefault(u => u.Unit == d.InfusionUnit) ?? UnitChoice.Rates[0];
        _referenceRate = (decimal)d.ReferenceInfusionRate;
        _isLytic = d.IsLytic;
        _bleedingFactor = (decimal)d.BleedingFactor;
    }

    public SavedDrug Saved { get; }
    public bool CanEdit { get; }
    public string Title => Saved.Id == 0 ? "New drug" : Saved.Drug.Name;

    [ObservableProperty] private string _name;
    [ObservableProperty] private string _drugClass;
    [ObservableProperty] private UnitChoice _bolusUnit;
    [ObservableProperty] private decimal? _referenceBolus;
    [ObservableProperty] private decimal? _concentration;
    [ObservableProperty] private UnitChoice _concentrationUnit;
    [ObservableProperty] private decimal? _halfLifeMinutes;
    [ObservableProperty] private decimal? _onsetSeconds;
    [ObservableProperty] private decimal? _heartRate;
    [ObservableProperty] private decimal? _systolic;
    [ObservableProperty] private decimal? _diastolic;
    [ObservableProperty] private decimal? _respiratoryRate;
    [ObservableProperty] private decimal? _spO2;
    [ObservableProperty] private decimal? _etCo2;
    [ObservableProperty] private bool _canBolus;
    [ObservableProperty] private bool _canInfuse;
    [ObservableProperty] private UnitChoice _infusionUnit;
    [ObservableProperty] private decimal? _referenceRate;
    [ObservableProperty] private bool _isLytic;
    [ObservableProperty] private decimal? _bleedingFactor;

    public IReadOnlyList<UnitChoice> DoseUnitChoices => UnitChoice.Doses;
    public IReadOnlyList<UnitChoice> RateUnitChoices => UnitChoice.Rates;
    public IReadOnlyList<UnitChoice> ConcentrationUnitChoices => UnitChoice.Concentrations;

    /// <summary>What stops the drug from being saved; empty when it can be.</summary>
    public string Problem =>
        string.IsNullOrWhiteSpace(Name) ? "Enter a name."
        : ReferenceBolus is not > 0 ? "Enter the reference dose."
        : Concentration is not > 0 ? "Enter the concentration."
        : HalfLifeMinutes is not > 0 ? "Enter the half-life."
        : OnsetSeconds is not > 0 ? "Enter the time to half effect."
        : !CanBolus && !CanInfuse ? "Allow a bolus, an infusion or both."
        : CanInfuse && ReferenceRate is not > 0 ? "Enter the usual infusion rate."
        : string.Empty;

    // Problem follows every field.
    protected override void OnPropertyChanged(System.ComponentModel.PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName is not nameof(Problem) and not nameof(HasProblem)) { base.OnPropertyChanged(new System.ComponentModel.PropertyChangedEventArgs(nameof(Problem))); base.OnPropertyChanged(new System.ComponentModel.PropertyChangedEventArgs(nameof(HasProblem))); }
    }

    public bool HasProblem => Problem.Length > 0;

    public SimDrug Build()
    {
        double D(decimal? d, double fallback = 0) => d is { } x ? (double)x : fallback;
        return new SimDrug(Saved.Drug.Key, (Name ?? string.Empty).Trim(), string.IsNullOrWhiteSpace(DrugClass) ? "Other" : DrugClass.Trim(),
            BolusUnit.Unit, D(ReferenceBolus, 1), new DrugConcentration(D(Concentration, 1), ConcentrationUnit.Unit),
            D(HalfLifeMinutes, 10) * 60, Math.Log(2) / D(OnsetSeconds, 6),
            new VitalsEffect(D(HeartRate), D(Systolic), D(Diastolic), D(RespiratoryRate), D(SpO2), D(EtCo2)))
        {
            CanBolus = CanBolus,
            InfusionUnit = CanInfuse ? InfusionUnit.Unit : null,
            ReferenceInfusionRate = CanInfuse ? D(ReferenceRate) : 0,
            IsLytic = IsLytic,
            BleedingFactor = D(BleedingFactor, 1),
        };
    }
}

/// <summary>Prepare › My comorbidities: one saved comorbidity being edited (response modifiers; 1 = no change).</summary>
public sealed partial class ComorbidityEditor : ObservableObject
{
    public ComorbidityEditor(SavedComorbidity saved, bool canEdit)
    {
        Saved = saved;
        CanEdit = canEdit;
        var c = saved.Comorbidity;
        _name = c.Name;
        _shortName = c.ShortName;
        _group = c.Group;
        _effect = c.Effect;
        var m = c.Modifiers;
        _heartRateRise = (decimal)m.HeartRateRise;
        _pressureFall = (decimal)m.PressureFall;
        _respiratoryDepression = (decimal)m.RespiratoryDepression;
        _halfLife = (decimal)m.HalfLife;
        _bleeding = (decimal)m.Bleeding;
        _shock = (decimal)m.Shock;
        _apnoeaDesaturation = (decimal)m.ApnoeaDesaturation;
    }

    public SavedComorbidity Saved { get; }
    public bool CanEdit { get; }
    public string Title => Saved.Id == 0 ? "New comorbidity" : Saved.Comorbidity.Name;
    public IReadOnlyList<string> Groups { get; } = [.. Comorbidities.Groups, "Other"];

    [ObservableProperty] private string _name;
    [ObservableProperty] private string _shortName;
    [ObservableProperty] private string _group;
    [ObservableProperty] private string _effect;
    [ObservableProperty] private decimal? _heartRateRise;
    [ObservableProperty] private decimal? _pressureFall;
    [ObservableProperty] private decimal? _respiratoryDepression;
    [ObservableProperty] private decimal? _halfLife;
    [ObservableProperty] private decimal? _bleeding;
    [ObservableProperty] private decimal? _shock;
    [ObservableProperty] private decimal? _apnoeaDesaturation;

    public string Problem => string.IsNullOrWhiteSpace(Name) ? "Enter a name." : string.Empty;

    // Problem follows every field.
    protected override void OnPropertyChanged(System.ComponentModel.PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName is not nameof(Problem) and not nameof(HasProblem)) { base.OnPropertyChanged(new System.ComponentModel.PropertyChangedEventArgs(nameof(Problem))); base.OnPropertyChanged(new System.ComponentModel.PropertyChangedEventArgs(nameof(HasProblem))); }
    }

    public bool HasProblem => Problem.Length > 0;

    public CustomComorbidity Build()
    {
        double M(decimal? d) => d is > 0 ? (double)d.Value : 1;
        var name = (Name ?? string.Empty).Trim();
        return new CustomComorbidity(Saved.Comorbidity.Key, string.IsNullOrWhiteSpace(Group) ? "Other" : Group, name,
            string.IsNullOrWhiteSpace(ShortName) ? name : ShortName.Trim(), (Effect ?? string.Empty).Trim(),
            new ResponseModifiers(M(HeartRateRise), M(PressureFall), M(RespiratoryDepression), M(HalfLife), M(Bleeding), M(Shock), M(ApnoeaDesaturation)));
    }
}

/// <summary>A saved drug or comorbidity in the library list.</summary>
public sealed record LibraryRow(string Name, string Detail, string By, bool CanDelete, SavedDrug? Drug = null, SavedComorbidity? Comorbidity = null);
