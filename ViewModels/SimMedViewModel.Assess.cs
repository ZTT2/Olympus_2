using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.SimMed;
using Olympus_2.ViewModels.SimMed;

namespace Olympus_2.ViewModels;

/// <summary>The Assess workspace and the ABCDE rail: findings, assessed, team decisions, complications, comorbidities, the patient.</summary>
public sealed partial class SimMedViewModel
{
    public IReadOnlyList<FindingGroup> FindingGroups { get; private set; } = [];

    /// <summary>The rail's short list: the first findings of each letter.</summary>
    public IReadOnlyList<FindingGroup> RailFindingGroups { get; private set; } = [];

    public IReadOnlyList<ComplicationRow> ComplicationRows { get; private set; } = [];
    public IReadOnlyList<ComorbidityGroup> ComorbidityGroups { get; private set; } = [];

    /// <summary>Common team decisions, one click each.</summary>
    public IReadOnlyList<string> DecisionChoices { get; } =
    [
        "Call for help", "Activate massive transfusion", "Intubate", "Give fluids", "Start pressors", "CT head",
        "CT trauma series", "Give lytics", "Withhold lytics", "To theatre", "To the cath lab", "Cool the patient", "Warm the patient",
    ];

    [ObservableProperty] private string _decisionText = "";
    [ObservableProperty] private string _selectedDecision = "Call for help";
    public BulkObservableCollection<EventRow> TeamLog { get; } = [];

    // The patient form (Assess › Patient).
    [ObservableProperty] private string _patientName = "";
    [ObservableProperty] private decimal? _patientAge;
    [ObservableProperty] private PatientSex _patientSex;
    [ObservableProperty] private decimal? _patientWeight;
    [ObservableProperty] private decimal? _patientHeight;
    [ObservableProperty] private string _patientAllergies = "";
    [ObservableProperty] private string _patientComplaint = "";
    [ObservableProperty] private string _patientSummary = "";
    public IReadOnlyList<PatientSex> Sexes { get; } = Enum.GetValues<PatientSex>();

    private void BuildAssess()
    {
        var rows = AbcdeFindings.All.Select(f => new FindingRow(f,
            (k, v) => { Physiology.SetFinding(k, v); Tick(); },
            k => { Physiology.RecordAssessed(k); Tick(); })).ToList();
        string Name(AbcdeLetter l) => l switch
        {
            AbcdeLetter.A => "Airway", AbcdeLetter.B => "Breathing", AbcdeLetter.C => "Circulation", AbcdeLetter.D => "Disability",
            _ => "Exposure",
        };
        FindingGroups = Enum.GetValues<AbcdeLetter>()
            .Select(l => new FindingGroup(l.ToString(), Name(l), rows.Where(r => r.Info.Letter == l).ToList())).ToList();
        RailFindingGroups = FindingGroups.Select(g => g with { Items = g.Items.Take(g.Letter == "D" ? 3 : 2).ToList() }).ToList();
        _findingRows = rows;

        ComplicationRows = Complications.All.Select(c => new ComplicationRow(c, (kind, start) =>
        {
            if (start) Physiology.StartComplication(kind);
            else Physiology.ResolveComplication(kind);
            Tick();
        })).ToList();

        BuildComorbidityChips();
    }

    /// <summary>The comorbidity chips: the built-in groups, then the saved comorbidities (when there are any).</summary>
    private void BuildComorbidityChips()
    {
        _comorbidityChips = Comorbidities.All.Select(c => new ComorbidityChip(c, (k, on) => { Physiology.SetComorbidity(k, on); Tick(); }))
            .Concat(Comorbidities.Custom.Select(c => new ComorbidityChip(c, (k, on) => { Physiology.SetComorbidity(k, on); Tick(); })))
            .ToList();
        ComorbidityGroups = Comorbidities.Groups.Append(ComorbidityChip.SavedGroup)
            .Select(g => new ComorbidityGroup(g, _comorbidityChips.Where(c => c.Group == g).ToList()))
            .Where(g => g.Items.Count > 0)
            .ToList();
        OnPropertyChanged(nameof(ComorbidityGroups));
    }

    private List<FindingRow> _findingRows = [];
    private List<ComorbidityChip> _comorbidityChips = [];

    [RelayCommand]
    private void RecordDecision(string? decision)
    {
        if (IsDisposed || string.IsNullOrWhiteSpace(decision)) return;
        Physiology.RecordDecision(decision);
        Tick();
    }

    [RelayCommand]
    private void RecordDecisionText()
    {
        RecordDecision(DecisionText);
        DecisionText = "";
    }

    [RelayCommand]
    private void RecordSelectedDecision() => RecordDecision(SelectedDecision);

    /// <summary>Applies the patient form to the sim patient (comorbidities stay as they are).</summary>
    [RelayCommand]
    private void ApplyPatient()
    {
        if (IsDisposed) return;
        var p = Physiology.Patient with
        {
            Name = string.IsNullOrWhiteSpace(PatientName) ? "Sim Patient" : PatientName.Trim(),
            AgeYears = (int)(PatientAge ?? Physiology.Patient.AgeYears),
            Sex = PatientSex,
            WeightKg = (double)(PatientWeight ?? (decimal)Physiology.Patient.WeightKg),
            HeightCm = (double)(PatientHeight ?? (decimal)Physiology.Patient.HeightCm),
            Allergies = PatientAllergies.Trim(),
            PresentingComplaint = PatientComplaint.Trim(),
        };
        Physiology.SetPatient(p);
        LoadPatientFields(Physiology.Patient);
        Tick();
    }

    private void LoadPatientFields(SimPatient p)
    {
        PatientName = p.Name;
        PatientAge = p.AgeYears;
        PatientSex = p.Sex;
        PatientWeight = (decimal)p.WeightKg;
        PatientHeight = (decimal)p.HeightCm;
        PatientAllergies = p.Allergies;
        PatientComplaint = p.PresentingComplaint;
    }

    /// <summary>Assess's complication and comorbidity rows (the findings also feed the rail, so they always follow).</summary>
    private void RefreshAssessLists()
    {
        var p = Physiology;
        foreach (var r in ComplicationRows) r.IsActive = p.ComplicationsUnderWay.Any(c => c.Kind == r.Info.Kind && c.IsActive);
        foreach (var c in _comorbidityChips) c.Refresh(p.Patient);
    }

    private void RefreshAssess(bool lists = true)
    {
        var p = Physiology;
        foreach (var r in _findingRows) r.Refresh(p.Findings);
        if (lists) RefreshAssessLists();
        var pt = p.Patient;
        var names = pt.Comorbidities.Select(c => Comorbidities.Info(c).ShortName).Concat(pt.CustomComorbidities.Select(c => c.ShortName)).ToList();
        var comorbid = names.Count == 0 ? "no comorbidities" : string.Join(", ", names);
        PatientSummary = $"{pt.Name}, {pt.AgeYears} y, {pt.Sex.ToString().ToLowerInvariant()}, {pt.WeightKg.ToString("0.#", CultureInfo.CurrentCulture)} kg · {comorbid}";
    }
}
