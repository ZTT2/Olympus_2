using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Views;

namespace Olympus_2.ViewModels.Simulation;

/// <summary>
/// Study compare (SRD.18): ⋯ › Compare with… keeps the selected study as the reference; the user selects another study and presses
/// Compare, which opens both in a read-only viewer window side by side with linked slice, window and zoom and the difference image
/// (the shared image compare, block #25).
/// </summary>
public sealed partial class StudiesTabViewModel
{
    /// <summary>Opens two simulated studies for comparison (current, reference, their names); a <see cref="DicomViewerWindow"/> by default (tests set their own).</summary>
    public Func<IReadOnlyList<string>, IReadOnlyList<string>, string, string, Task> CompareInViewer { get; set; } = DicomViewerWindow.CompareSimulatedAsync;

    /// <summary>The study kept by Compare with… (the reference); null when no compare is being set up.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsChoosingCompare), nameof(CompareText))]
    [NotifyCanExecuteChangedFor(nameof(CompareCommand))]
    private StudyRow? _compareReference;

    /// <summary>True while Compare with… waits for the second study.</summary>
    public bool IsChoosingCompare => CompareReference is not null;

    /// <summary>"Compare with ACR FBP: select another study with images, then Compare."</summary>
    public string CompareText => CompareReference is { } r ? $"Compare with {r.Name}: select another study with images, then Compare." : string.Empty;

    /// <summary>Compare with… (⋯): keeps the selected study as the reference.</summary>
    [RelayCommand(CanExecute = nameof(HasSelectedImages))]
    private void CompareWith() => CompareReference = SelectedStudy;

    private bool CanCompare() => CompareReference is { ReconstructionFolder: not null } r && SelectedStudy is { ReconstructionFolder: not null } s && s.Id != r.Id;

    /// <summary>Compare: the selected study (current) against the kept one (reference) in a viewer window.</summary>
    [RelayCommand(CanExecute = nameof(CanCompare))]
    private Task Compare()
    {
        if (CompareReference is not { ReconstructionFolder: { } reference } r || SelectedStudy is not { ReconstructionFolder: { } current } s) return Task.CompletedTask;
        CompareReference = null;
        return TryAsync("Compare", () => CompareInViewer([current], [reference], s.Name, r.Name), failure: "Could not open the two studies.");
    }

    [RelayCommand]
    private void CancelCompare() => CompareReference = null;
}
