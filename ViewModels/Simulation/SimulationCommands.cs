using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;
using Olympus_2.Models.Simulation;

namespace Olympus_2.ViewModels.Simulation;

/// <summary>One command of the study screen: its name, the command, and the states in which a workspace must show a control for it.</summary>
public sealed record SimulationCommand(string Name, ICommand Command, Func<SimulatedStudyState, bool> ShownIn)
{
    /// <summary>
    /// A further condition on the study screen (missing files, a reconstruction job): the command is shown only when both hold. Null:
    /// the state alone decides.
    /// </summary>
    public Func<StudyScreenViewModel, bool>? When { get; init; }
}

/// <summary>
/// The command surface of the study screen (plan §3.0): every command a workspace must reach through a visible control or
/// the ⋯ menu (a shortcut alone does not count), and the states in which each is shown. <c>LayoutParityTests</c> render
/// every workspace in every state and check that the commands bound to its visible controls, the ⋯ menu's entries and the
/// Workspace menu's rows are exactly <see cref="ShownIn"/>. A command that a state refuses is disabled by its own
/// CanExecute, not hidden, unless the plan hides it (the Primary while Running).
/// </summary>
public sealed class SimulationCommands
{
    public SimulationCommands(StudyScreenViewModel study)
    {
        ArgumentNullException.ThrowIfNull(study);
        _study = study;
        All =
        [
            new("Back to Studies", study.BackCommand, Always),
            new("Primary by state", study.RunPrimaryCommand, state => StudyStates.PrimaryFor(state) != StudyPrimary.None),
            new("Recipe part (open Set-up at its section)", study.OpenSetupSectionCommand, Always),
            new("Focus Image", study.ToggleFocusImageCommand, Always),
            new("Workspace menu row", study.SwitchWorkspaceCommand, Always),
            new("Dismiss the workspace hint", study.DismissLayoutHintCommand, Always),
            new("Study browser: expand or collapse", study.ToggleStudyBrowserCommand, Always),
            new("Study browser: open a study", study.OpenBrowserStudyCommand, Always),
            // Set-up, Preview Image and the job strip (steps 6.5a-6.6a). Acquire, Retry and Acquire Again are the Primary by state
            // (Ctrl+Enter runs the same AcquireCommand); Duplicate to Change… over a read-only set-up is Duplicate.
            new("Preview Image", study.PreviewImageCommand, state => state == SimulatedStudyState.Draft),
            // The job strip shows while the study is Running and while a reconstruction of a Complete study waits or runs.
            new("Cancel (job strip)", study.CancelJobCommand, state => state is SimulatedStudyState.Running or SimulatedStudyState.Complete)
            {
                When = s => s.ShowsJobStrip,
            },
            // ⋯ only: Acquire Again of a Complete study whose raw data or reconstruction files are not on this computer.
            new("Acquire Again (⋯)", study.AcquireAgainCommand, state => state == SimulatedStudyState.Complete)
            {
                When = s => s.ShowsRawDataChip || s.ShowsFilesMissing,
            },
            new("Copy Details", study.CopyDetailsCommand, state => state is SimulatedStudyState.Failed or SimulatedStudyState.Interrupted),
            new("Reconstruct…", study.ReconstructCommand, Always),
            // Reconstructions, Ground truth and Details (steps 6.7-6.7c): toolbars that stay in every state (disabled until they apply),
            // so the side panel's tabs never change between states. The job strip's Cancel also cancels a reconstruction job.
            new("Reconstructions: Open in Viewer", study.OpenReconstructionCommand, Always),
            new("Reconstructions: Set as Default", study.SetDefaultReconstructionCommand, Always),
            new("Reconstructions: Delete", study.DeleteReconstructionCommand, Always),
            new("Ground truth: window preset", study.GroundTruth.ApplyWindowPresetCommand, Always),
            new("Ground truth: Export CSV…", study.GroundTruth.ExportCsvCommand, Always),
            new("Details: Copy", study.CopyFingerprintCommand, Always),
            // The failed-row state of the Reconstructions list (step 8.7): shown while a failed reconstruction job's row is.
            new("Reconstructions: Retry (failed row)", study.RetryReconstructionCommand, state => state == SimulatedStudyState.Complete)
            {
                When = s => s.HasFailedReconstruction,
            },
            new("Reconstructions: Copy Details (failed row)", study.CopyReconstructionDetailsCommand, state => state == SimulatedStudyState.Complete)
            {
                When = s => s.HasFailedReconstruction,
            },
            new("Reconstructions: dismiss the failed row", study.DismissFailedReconstructionCommand, state => state == SimulatedStudyState.Complete)
            {
                When = s => s.HasFailedReconstruction,
            },
            // The Ribbon console's ribbon (step 6.12b): side-panel tabs, the View tab's window presets and Export DICOM… beside the Primary.
            new("Show a side-panel tab", study.ShowSidePanelTabCommand, Always),
            new("View: window preset", study.ApplyWindowPresetCommand, Always),
            new("Export DICOM…", study.ExportDicomCommand, Always),
            // The study actions of the ⋯ menu (steps 6.9b, 6.10a); a state that refuses one disables it or says why.
            new("Open in DICOM Viewer", study.OpenInDicomViewerCommand, Always),
            new("Add to CBT…", study.AddToCbtCommand, Always),   // SRD-10: disabled until the study is complete
            new("Rename", study.StartRenameCommand, Always),
            new("Duplicate", study.DuplicateCommand, Always),
            new("Acquire a Series…", study.AcquireSeriesCommand, Always),
            new("Delete", study.DeleteCommand, Always),
        ];
    }

    private readonly StudyScreenViewModel _study;

    private static bool Always(SimulatedStudyState state) => true;

    /// <summary>Every command of the study screen.</summary>
    public IReadOnlyList<SimulationCommand> All { get; }

    /// <summary>
    /// The commands the study screen must show in <paramref name="state"/> as it is now (each command's <see cref="SimulationCommand.When"/>
    /// too). The ⋯ menu's entries are not added here: the parity tests read them from the menu itself, so an entry that is missing is
    /// reported, not assumed.
    /// </summary>
    public IReadOnlyList<ICommand> ShownIn(SimulatedStudyState state) =>
        All.Where(c => c.ShownIn(state) && (c.When?.Invoke(_study) ?? true)).Select(c => c.Command).Distinct().ToList();
}
