using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Olympus_2.ViewModels;

/// <summary>
/// The suite home (the card screen for the open draft). The cards are empty until task 5.4 builds them from the open draft.
/// </summary>
public sealed partial class SuiteHomeViewModel : ObservableObject
{
    /// <summary>The cards in order: Tests and Outline, Input Pages, Scope, Preview and Try, Problems, Publish.</summary>
    public ObservableCollection<SuiteHomeCardViewModel> Cards { get; } = new();

    /// <summary>False until input pages exist; P6 sets it true to enable the Input Pages card.</summary>
    [ObservableProperty] private bool _inputPagesAvailable;
}
