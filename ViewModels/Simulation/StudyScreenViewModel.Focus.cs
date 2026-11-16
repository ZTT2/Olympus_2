using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Olympus_2.ViewModels.Simulation;

public sealed partial class StudyScreenViewModel
{
    /// <summary>The parameter of <see cref="ToggleFocusImageCommand"/> that only leaves Focus Image (Esc).</summary>
    public const string LeaveFocusImage = "leave";

    /// <summary>
    /// Focus Image (glossary; the header button, Ctrl+Shift+F): every workspace gives the image most of the space (Ribbon
    /// and Instrument collapse their side columns, Pipeline expands the Image node, Notebook pins the Result cell); the same
    /// button, or Esc when the viewer did not use it, restores.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsSideColumns), nameof(ShowsHeaderNotes))]
    [NotifyCanExecuteChangedFor(nameof(ToggleFocusImageCommand))]
    private bool _isFocusImage;

    /// <summary>False under Focus Image: a workspace hides its side columns (the study browser and the side panel).</summary>
    public bool ShowsSideColumns => !IsFocusImage;

    /// <summary>The Focus Image button and Ctrl+Shift+F toggle; Esc passes <see cref="LeaveFocusImage"/> and only leaves it.</summary>
    [RelayCommand(CanExecute = nameof(CanToggleFocusImage))]
    private void ToggleFocusImage(string? mode) => IsFocusImage = mode != LeaveFocusImage && !IsFocusImage;

    /// <summary>Esc does nothing (and is left for others) while the image is not in focus.</summary>
    private bool CanToggleFocusImage(string? mode) => mode != LeaveFocusImage || IsFocusImage;
}
