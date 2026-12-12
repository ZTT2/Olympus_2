using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Simulation;
using Olympus_2.Views;

namespace Olympus_2.ViewModels.Simulation;

/// <summary>A study-screen command that the Studies tab's ⋯ runs on the study (the page opens it, then runs the command).</summary>
public enum StudyScreenAction
{
    /// <summary>Reconstruct… (its dialog).</summary>
    Reconstruct,
    /// <summary>Export DICOM… (its folder picker and progress).</summary>
    ExportDicom,
}

/// <summary>
/// The preview pane's ⋯ (plan §3.3; Phase 6A review finding 9): Reconstruct…, Export DICOM…, Open in DICOM Viewer, Compare with… (SRD.18), Duplicate and Delete.
/// Reconstruct… and Export DICOM… are the study screen's own commands (<see cref="SimulationCommands"/>): the page opens the study and
/// runs them there, so each has one implementation; the others act on the selected row here.
/// </summary>
public sealed partial class StudiesTabViewModel
{
    private Action<int, StudyScreenAction>? _openAndRun;

    /// <summary>Opens simulated images read-only; a <see cref="DicomViewerWindow"/> by default (tests set their own).</summary>
    public Func<IReadOnlyList<string>, Task> OpenInViewer { get; set; } = DicomViewerWindow.OpenSimulatedAsync;

    /// <summary>The ⋯ menu's entries, in the plan's order.</summary>
    public IReadOnlyList<StudyMenuEntry> MoreEntries { get; private set; } = [];

    private void InitRowActions(Action<int, StudyScreenAction>? openAndRun)
    {
        _openAndRun = openAndRun;
        MoreEntries =
        [
            new StudyMenuEntry("Reconstruct…", ReconstructSelectedCommand),
            new StudyMenuEntry("Export DICOM…", ExportSelectedCommand),
            new StudyMenuEntry("Open in DICOM Viewer", OpenSelectedInViewerCommand),
            new StudyMenuEntry("Compare with…", CompareWithCommand),
            new StudyMenuEntry("Duplicate", DuplicateSelectedCommand),
            new StudyMenuEntry("Delete", DeleteCommand, IsDestructive: true),
        ];
    }

    private void RaiseRowActions()
    {
        ReconstructSelectedCommand.NotifyCanExecuteChanged();
        ExportSelectedCommand.NotifyCanExecuteChanged();
        OpenSelectedInViewerCommand.NotifyCanExecuteChanged();
        DuplicateSelectedCommand.NotifyCanExecuteChanged();
        CompareWithCommand.NotifyCanExecuteChanged();
        CompareCommand.NotifyCanExecuteChanged();
    }

    private bool CanReconstructSelected() => _openAndRun is not null && SelectedStudy is { Study.State: SimulatedStudyState.Complete, RawDataOnComputer: true };

    /// <summary>Reconstruct… (⋯): the study opens and its Reconstruct… dialog shows.</summary>
    [RelayCommand(CanExecute = nameof(CanReconstructSelected))]
    private void ReconstructSelected()
    {
        if (SelectedStudy is { } row) _openAndRun?.Invoke(row.Id, StudyScreenAction.Reconstruct);
    }

    private bool HasSelectedImages() => SelectedStudy is { ReconstructionFolder: not null };

    private bool CanExportSelected() => _openAndRun is not null && HasSelectedImages();

    /// <summary>Export DICOM… (⋯): the study opens and its export starts (folder picker, progress).</summary>
    [RelayCommand(CanExecute = nameof(CanExportSelected))]
    private void ExportSelected()
    {
        if (SelectedStudy is { } row) _openAndRun?.Invoke(row.Id, StudyScreenAction.ExportDicom);
    }

    /// <summary>Open in DICOM Viewer (⋯): the default reconstruction in a read-only viewer window.</summary>
    [RelayCommand(CanExecute = nameof(HasSelectedImages))]
    private Task OpenSelectedInViewer()
    {
        if (SelectedStudy?.ReconstructionFolder is not { } folder) return Task.CompletedTask;
        return TryAsync("Open in DICOM Viewer", () => OpenInViewer([folder]), failure: "Could not open the images.");
    }

    /// <summary>Duplicate (⋯): a new Draft with the same set-up and a new seed, selected in the list.</summary>
    [RelayCommand(CanExecute = nameof(HasSelectedStudy))]
    private void DuplicateSelected()
    {
        if (SelectedStudy is not { } row) return;
        var copy = 0;
        if (!Try("Duplicate", () => copy = SimulationManager.Duplicate(row.Id), "A copy of the study was made as a Draft.", "Could not copy the study.")) return;
        Reload();
        Select(copy);
    }
}
