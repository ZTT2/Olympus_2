using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Models.Cbt;
using Olympus_2.Models.SimMed;
using Olympus_2.Models.Simulation;

namespace Olympus_2.ViewModels;

/// <summary>
/// An exercise's fields (CBT-10): what Start Exercise opens, a Sim Rad study on this computer or a Sim Med scenario (built in or
/// saved), and the brief (the description field). The link is kept as <see cref="CbtExercise"/> text in the item's Url.
/// </summary>
public partial class CbtItemEditorViewModel
{
    public bool IsExercise => Kind == CbtKinds.Exercise;

    /// <summary>Opens a Sim Med scenario (else a Sim Rad study).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ExerciseOpensSimRad), nameof(ExercisePreviewPill))]
    private bool _exerciseOpensSimMed;

    public bool ExerciseOpensSimRad
    {
        get => !ExerciseOpensSimMed;
        set => ExerciseOpensSimMed = !value;
    }

    public List<CbtExerciseChoice> StudyChoices { get; private set; } = [];
    public List<CbtExerciseChoice> ScenarioChoices { get; private set; } = [];

    [ObservableProperty] private CbtExerciseChoice? _selectedStudy;
    [ObservableProperty] private CbtExerciseChoice? _selectedScenario;

    public bool HasNoStudies => StudyChoices.Count == 0;

    /// <summary>How the row's pill will read.</summary>
    public string ExercisePreviewPill => ExerciseOpensSimMed ? "Sim Med exercise" : "Sim Rad exercise";

    /// <summary>The chosen target as the item's Url; null when nothing is chosen.</summary>
    public string? ExerciseUrl => ExerciseOpensSimMed
        ? SelectedScenario is { } scenario ? CbtExercise.SimMed(scenario.Key) : null
        : SelectedStudy is { } study ? CbtExercise.SimRad(study.Key) : null;

    private void LoadExerciseChoices()
    {
        StudyChoices = StudyChoicesOf(SimulationManager.AllIfAny());
        ScenarioChoices = BuiltInScenarios.All.Select(s => s.Name)
            .Concat(SimMedStore.ScenariosIfAny().Select(s => s.Name))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(n => new CbtExerciseChoice(n, n))
            .ToList();
        switch (CbtExercise.Parse(Url))
        {
            case { Target: CbtExerciseTarget.SimMed } t:
                ExerciseOpensSimMed = true;
                SelectedScenario = ScenarioChoices.FirstOrDefault(c => string.Equals(c.Key, t.Key, StringComparison.OrdinalIgnoreCase))
                                    ?? Keep(ScenarioChoices, new CbtExerciseChoice(t.Key, t.Key + " (not on this computer)"));
                break;
            case { Target: CbtExerciseTarget.SimRad } t:
                SelectedStudy = StudyChoices.FirstOrDefault(c => c.Key == t.Key) ?? Keep(StudyChoices, new CbtExerciseChoice(t.Key, "A study not on this computer"));
                break;
        }
    }

    /// <summary>A saved link whose target is not here stays in its list, so the choice shows and saves unchanged.</summary>
    private static CbtExerciseChoice Keep(List<CbtExerciseChoice> list, CbtExerciseChoice choice)
    {
        list.Insert(0, choice);
        return choice;
    }

    /// <summary>The studies a Sim Rad exercise can open: "ACR 464 · kV teaching set (Complete, Zack T.)", newest first.</summary>
    internal static List<CbtExerciseChoice> StudyChoicesOf(IEnumerable<SimulatedStudy> studies) =>
        studies.Where(s => !string.IsNullOrWhiteSpace(s.Uid))
            .Select(s => new CbtExerciseChoice(s.Uid, $"{s.Name} ({s.State}{(string.IsNullOrWhiteSpace(s.CreatedBy) ? "" : ", " + s.CreatedBy)})"))
            .ToList();
}

/// <summary>A study or scenario an exercise can open: its key (study Uid or scenario name) and the line the list shows.</summary>
public sealed record CbtExerciseChoice(string Key, string Label)
{
    public override string ToString() => Label;
}
