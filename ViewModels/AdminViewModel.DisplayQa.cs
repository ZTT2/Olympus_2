using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// Administration › Practice › Display QA names (B5.26): the table of column and XML names of display QA exports (Barco QAWeb, EIZO RadiCS)
/// that mean each TG-270 quantity (<see cref="DisplayQaMapping"/>), editable as text, one line per quantity.
/// </summary>
public partial class AdminViewModel
{
    [ObservableProperty] private string _displayQaNames = DisplayQaMapping.Text();

    [ObservableProperty] private string? _displayQaMessage;

    [RelayCommand]
    private void SaveDisplayQaNames()
    {
        var problems = new System.Collections.Generic.List<string>();
        DisplayQaMapping.Parse(DisplayQaNames, problems);
        if (problems.Count > 0)
        {
            DisplayQaMessage = problems[0];
            return;
        }

        if (!Try("Display QA names", () => DisplayQaMapping.Save(DisplayQaNames), "The display QA names are saved.", "Could not save the display QA names.")) return;
        DisplayQaMessage = null;
    }

    [RelayCommand]
    private void ResetDisplayQaNames()
    {
        if (!Try("Display QA names", () => DisplayQaMapping.Save(null), "The display QA names are back to the shipped ones.", "Could not reset the display QA names.")) return;
        DisplayQaNames = DisplayQaMapping.Defaults;
        DisplayQaMessage = null;
    }
}
