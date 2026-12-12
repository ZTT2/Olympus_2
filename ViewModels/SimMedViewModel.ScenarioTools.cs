using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.SimMed;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>Prepare's scenario tools: the phase map (SMD.09) and the printed instructor cue sheet (SMD.19).</summary>
public sealed partial class SimMedViewModel
{
    /// <summary>Prepare shows the chosen scenario's phases as a map instead of a list (a view option, off by default).</summary>
    [ObservableProperty] private bool _showPhaseMap;

    /// <summary>The chosen scenario's phases as a flow chart.</summary>
    public PhaseMap SelectedPhaseMap => PhaseMap.Of(SelectedScenario);

    /// <summary>Phases nothing reaches, or no end phase.</summary>
    public IReadOnlyList<string> SelectedPhaseMapWarnings => SelectedPhaseMap.Warnings();

    /// <summary>Called when the chosen scenario changes (Plan's handler): the map follows.</summary>
    private void ScenarioToolsChanged()
    {
        OnPropertyChanged(nameof(SelectedPhaseMap));
        OnPropertyChanged(nameof(SelectedPhaseMapWarnings));
    }

    /// <summary>Saves the chosen scenario's cue sheet as a PDF.</summary>
    [RelayCommand]
    private Task ExportCueSheet(Control? anchor) => TryAsync("Cue sheet", async () =>
    {
        var scenario = SelectedScenario;
        var saved = await ExportService.SaveAsync(anchor, "Save the cue sheet", GlobalConfig.SafeFileName(scenario.Name, "Scenario") + "_Cue sheet.pdf",
            ExportService.PdfFile, () => Task.Run(() => SimMedCueSheetService.GeneratePdf(scenario, PracticeBrandManager.LoadLetterhead())));
        if (saved is not null) PrepareMessage = $"Cue sheet saved to {saved}";
    }, failure: "Could not save the cue sheet.");
}
