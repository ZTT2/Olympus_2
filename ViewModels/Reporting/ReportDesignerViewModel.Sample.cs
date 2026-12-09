using System.Collections.Generic;
using System.Linq;
using Olympus_2.Services.Reporting;

namespace Olympus_2.ViewModels;

/// <summary>One choice of the canvas bar's Sample select: a modality (null when the template's scope fixes it) and a scenario.</summary>
public sealed record SampleChoice(string? Modality, SampleScenario Scenario, string Label)
{
    /// <summary>The label shown in the select.</summary>
    public override string ToString() => Label;
}

public sealed partial class ReportDesignerViewModel
{
    private IReadOnlyList<SampleChoice>? _sampleChoices;

    /// <summary>The scenarios in the order the select lists them, with their names.</summary>
    private static readonly (SampleScenario Scenario, string Name)[] Scenarios =
    {
        (SampleScenario.Typical, "Typical"), (SampleScenario.AllPass, "All pass"),
        (SampleScenario.NothingRecorded, "Nothing recorded"), (SampleScenario.LongText, "Long text"),
    };

    /// <summary>
    /// The canvas bar's one Sample select (RPT-07): "Sample: CT · Typical". For a template of scope Any every modality with every
    /// scenario; for a modality template its scenarios only. Sample data is data, so it is a select, not a view switch.
    /// </summary>
    public IReadOnlyList<SampleChoice> SampleChoices => _sampleChoices ??= ShowsModalityPicker
        ? SampleModalities.SelectMany(m => Scenarios.Select(s => new SampleChoice(m, s.Scenario, $"Sample: {m} · {s.Name}"))).ToList()
        : Scenarios.Select(s => new SampleChoice(null, s.Scenario, $"Sample: {SampleModality} · {s.Name}")).ToList();

    /// <summary>The sample the canvas draws, as one of <see cref="SampleChoices"/>; setting it sets the modality and the scenario.</summary>
    public SampleChoice? SelectedSample
    {
        get => SampleChoices.FirstOrDefault(c => c.Scenario == SampleScenario && (c.Modality is null || c.Modality == SampleModality));
        set
        {
            if (value is null) return;
            if (value.Modality is { } modality) SampleModality = modality;
            SampleScenario = value.Scenario;
        }
    }
}
