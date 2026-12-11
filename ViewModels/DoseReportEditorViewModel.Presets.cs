using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;

namespace Olympus_2.ViewModels;

/// <summary>
/// The dose report editor's exam presets (DOS.07), the patient's earlier reports with the running total (DOS.02) and the skin dose
/// map of a fluoroscopy report filled from an RDSR (DOS.03).
/// </summary>
public partial class DoseReportEditorViewModel
{
    // ------------------------------------------------------------------ Exam presets (DOS.07)

    private IReadOnlyList<DoseExamPreset> _presets = Array.Empty<DoseExamPreset>();

    /// <summary>The practice's exam presets (the page reads them); Apply Preset lists them.</summary>
    public IReadOnlyList<DoseExamPreset> Presets
    {
        get => _presets;
        init => _presets = value;
    }

    public IReadOnlyList<DoseExamPreset> PresetChoices => _presets;

    public bool HasPresets => _presets.Count > 0;

    /// <summary>Save as Preset's name box.</summary>
    [ObservableProperty] private string? _newPresetName;

    /// <summary>What the last preset action did, or why it could not ("Preset 'Adult head CT' saved.").</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasPresetMessage))]
    private string? _presetMessage;

    public bool HasPresetMessage => !string.IsNullOrWhiteSpace(PresetMessage);

    /// <summary>
    /// Applies a preset: its exam type and method, then its values into the worksheet (a value already typed is replaced: applying a
    /// preset is a choice). The patient, dates and units are left as they are.
    /// </summary>
    [RelayCommand]
    private void ApplyPreset(DoseExamPreset? preset)
    {
        if (preset is null) return;
        if (ExamType != preset.ExamType) ExamType = preset.ExamType;
        if (preset.Method is { } method && Methods.Contains(method) && Method != method) Method = method;
        var applied = 0;
        foreach (var field in Fields)
            if (preset.Inputs.TryGetValue(field.Field.Key, out var value) && !string.IsNullOrWhiteSpace(value))
            {
                field.Value = value;
                applied++;
            }
        PresetMessage = $"Preset '{preset.Name}' applied: {applied.Plural("value")}.";
    }

    /// <summary>Save as Preset: the worksheet's values now (no patient details) under the name typed; a preset of that name is replaced.</summary>
    [RelayCommand]
    private void SavePreset()
    {
        var preset = DoseExamPresets.FromWorksheet(NewPresetName ?? string.Empty, ExamType, Method, CurrentInputs());
        if (DoseExamPresets.Problem(preset) is { } problem)
        {
            PresetMessage = problem;
            return;
        }

        if (Attempt(() => DoseExamPresets.Save(preset), "Could not save the preset.") is { } failure)
        {
            PresetMessage = failure;
            return;
        }

        _presets = _presets.Where(p => !string.Equals(p.Name, preset.Name, StringComparison.CurrentCultureIgnoreCase)).Append(preset)
            .OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        Attempt(() => _presets = DoseExamPresets.GetAll(), "Could not read the presets.");   // on failure the local list stays
        OnPropertyChanged(nameof(PresetChoices));
        OnPropertyChanged(nameof(HasPresets));
        PresetMessage = $"Preset '{preset.Name}' saved.";
        NewPresetName = null;
    }

    /// <summary>Removes a preset from the practice's list.</summary>
    [RelayCommand]
    private void DeletePreset(DoseExamPreset? preset)
    {
        if (preset?.Id is not { } id) return;
        if (Attempt(() => DoseExamPresets.Delete(id), "Could not delete the preset.") is { } failure)
        {
            PresetMessage = failure;
            return;
        }

        _presets = _presets.Where(p => p.Id != id).ToList();
        OnPropertyChanged(nameof(PresetChoices));
        OnPropertyChanged(nameof(HasPresets));
        PresetMessage = $"Preset '{preset.Name}' deleted.";
    }

    // ------------------------------------------------------------------ Earlier reports of the patient (DOS.02)

    private Func<int, string, IReadOnlyList<DoseReport>>? _earlierReportsOf;

    /// <summary>The reports of a site's patient by MRN (the page gives its loaded reports); none without it.</summary>
    public Func<int, string, IReadOnlyList<DoseReport>>? EarlierReportsOf
    {
        get => _earlierReportsOf;
        init
        {
            _earlierReportsOf = value;
            UpdateHistory();
        }
    }

    /// <summary>The notification levels in force for a site and exam type (the running total is compared with the lowest).</summary>
    public Func<int?, string, IReadOnlyList<double>>? LevelsFor { get; init; }

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasHistory), nameof(HistoryRows), nameof(HistoryTotal), nameof(HistoryTotalWarns))]
    private DoseHistorySummary _history = DoseHistorySummary.None;

    public bool HasHistory => History.HasEarlier;
    public IReadOnlyList<string> HistoryRows => History.Rows.Select(r => r.Text).ToList();
    public string? HistoryTotal => History.TotalText;
    public bool HistoryTotalWarns => History.TotalReachesLevel;

    /// <summary>Lists the patient's earlier reports at the site again (MRN, site, exam type, date or result changed).</summary>
    private void UpdateHistory()
    {
        if (_earlierReportsOf is not { } of || Site?.SiteID is not { } siteId || string.IsNullOrWhiteSpace(PatientMrn))
        {
            History = DoseHistorySummary.None;
            return;
        }

        IReadOnlyList<DoseReport> reports = Array.Empty<DoseReport>();
        Attempt(() => reports = of(siteId, PatientMrn.Trim()), "Couldn't read the patient's earlier reports.");
        var levels = LevelsFor?.Invoke(siteId, ExamType) ?? Array.Empty<double>();
        History = DosePatientHistory.Build(reports, _existing?.Id, ExamType, ExamDate ?? DateTime.Today, Calculation.Results, levels);
    }

    // ------------------------------------------------------------------ Skin dose map (DOS.03)

    private string? _skinDoseEvents;

    /// <summary>The irradiation events kept with a fluoroscopy report (filled from an RDSR), as stored.</summary>
    public string? SkinDoseEvents
    {
        get => _skinDoseEvents;
        private set
        {
            if (!SetProperty(ref _skinDoseEvents, value)) return;
            MarkChanged();
            OnPropertyChanged(nameof(SkinDoseMap));
            OnPropertyChanged(nameof(HasSkinDoseMap));
        }
    }

    /// <summary>The estimated skin dose map of the events (fluoroscopy only).</summary>
    public SkinDoseMap? SkinDoseMap => ExamType == DoseReport.Fluoroscopy && SkinDoseMaps.Parse(_skinDoseEvents) is { Count: > 0 } events
        ? SkinDoseMaps.Build(events)
        : null;

    public bool HasSkinDoseMap => SkinDoseMap is not null;

    /// <summary>Remove Map: forgets the irradiation events (the worksheet values stay).</summary>
    [RelayCommand]
    private void ClearSkinDoseMap() => SkinDoseEvents = null;
}
