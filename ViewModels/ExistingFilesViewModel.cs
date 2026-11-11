using System;
using System.Collections.Generic;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Olympus_2.ViewModels;

/// <summary>The existing files prompt: the names already in the folder and the user's choice (Replace All, Keep Both or Cancel).</summary>
public sealed partial class ExistingFilesViewModel : ObservableObject
{
    private readonly Action<ExistingFileChoice>? _chosen;

    /// <summary>Creates the prompt; <paramref name="chosen"/> runs once with the user's choice.</summary>
    /// <param name="existingNames">The file names that already exist in the folder.</param>
    /// <param name="chosen">Called with the choice.</param>
    public ExistingFilesViewModel(IReadOnlyList<string> existingNames, Action<ExistingFileChoice> chosen)
    {
        _fileNames = existingNames;
        _chosen = chosen;
    }

    /// <summary>The question the prompt asks.</summary>
    [ObservableProperty] private string _prompt = "These files already exist in the folder. Replace them, or keep both?";

    /// <summary>The file names that already exist in the folder, one per line in the view.</summary>
    [ObservableProperty] private IReadOnlyList<string> _fileNames = Array.Empty<string>();

    /// <summary>The choice the user made, or null while the prompt is open.</summary>
    [ObservableProperty] private ExistingFileChoice? _result;

    private void Choose(ExistingFileChoice choice)
    {
        if (Result is not null) return;
        Result = choice;
        _chosen?.Invoke(choice);
    }

    /// <summary>Overwrites the files that already exist.</summary>
    [RelayCommand]
    private void ReplaceAll() => Choose(ExistingFileChoice.ReplaceAll);

    /// <summary>Writes the export next to the files that already exist, under new numbered names.</summary>
    [RelayCommand]
    private void KeepBoth() => Choose(ExistingFileChoice.KeepBoth);

    /// <summary>Stops the export and writes no file.</summary>
    [RelayCommand]
    private void Cancel() => Choose(ExistingFileChoice.Cancel);
}
