using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using Lucide.Avalonia;
using Olympus.Simulation.Pipeline;
using Olympus_2.Controls;
using Olympus_2.Models.Simulation;

namespace Olympus_2.ViewModels.Simulation.Workspaces;

/// <summary>A node of the Pipeline canvas's stage graph, in graph order (plan §3.0: phantom → unit and technique → stages → image).</summary>
public enum PipelineStage
{
    /// <summary>The synthetic phantom and its placement; the rasterise stage.</summary>
    Phantom,
    /// <summary>The simulated unit, technique and geometry (set-up only, no stage of its own).</summary>
    Technique,
    /// <summary>The primary stage: the beam through the phantom.</summary>
    Primary,
    /// <summary>The calibrate-scatter-correction and scatter stages.</summary>
    Scatter,
    /// <summary>The detector stage.</summary>
    Detector,
    /// <summary>The noise stage.</summary>
    Noise,
    /// <summary>The reconstruct stage and the default reconstruction's settings (the KernelPicker).</summary>
    Reconstruct,
    /// <summary>The image: the hosted viewer, saving the raw data and images, and the finished study.</summary>
    Image,
}

/// <summary>
/// What a node's status is worked out from: the study screen's state and job as the job strip shows them (the same
/// <c>SimulationJobs</c> events, posted to the UI thread by <see cref="StudyScreenViewModel"/>).
/// </summary>
public sealed record PipelineJobView(SimulatedStudyState State, bool IsMissing, bool IsQueued, bool HasReconstructionJob, double JobProgress,
    IReadOnlyList<StageStep> Steps, bool FilesMissing);

/// <summary>
/// One node of the Pipeline canvas (step 6.12c): its stage, title, status (icon + word, never colour alone), key value and stage
/// preview; its accessible name carries the stage, status and key value (plan §3.10). Presentation only: the wrapper view model
/// fills it from the study screen's view model.
/// </summary>
public sealed partial class PipelineNode : ObservableObject
{
    private PipelineNode(PipelineStage stage, string title, string kind, string tip, IReadOnlyList<string> stages, string? previewStage)
    {
        Stage = stage;
        Title = title;
        KindText = kind;
        Tip = tip;
        PipelineStages = stages;
        PreviewStage = previewStage;
    }

    public PipelineStage Stage { get; }

    /// <summary>"Scatter", "Unit · Technique".</summary>
    public string Title { get; }

    /// <summary>The small label over the title: "SET-UP", "STAGE 3", "RESULT".</summary>
    public string KindText { get; }

    /// <summary>One line on what the node stands for (its tooltip).</summary>
    public string Tip { get; }

    /// <summary>The pipeline stages (<see cref="CtAcquisitionPipeline.StageNames"/>) the node's status follows.</summary>
    public IReadOnlyList<string> PipelineStages { get; }

    /// <summary>The stage whose preview the node shows (<c>SimulationThumbnails.StagePreviewAsync</c>), or null.</summary>
    public string? PreviewStage { get; }

    /// <summary>False for the first node: every other node has an edge coming in from the left.</summary>
    public bool HasIncomingEdge => Stage != PipelineStage.Phantom;

    /// <summary>The node edits part of the set-up (every node but Image): its inspector shows the read-only note outside Draft.</summary>
    public bool HasSettings => Stage != PipelineStage.Image;

    /// <summary>The Unit · Technique node carries an mAs NodeSlider in Draft (noise against mAs, with Auto Preview, without opening the inspector).</summary>
    public bool HasMAsSlider => Stage == PipelineStage.Technique;

    /// <summary>
    /// The mAs slider's range and step (mAs): the mockup's 25–400 mAs a little widened; the Technique section's box takes any mAs the
    /// unit allows, and the slider then rests at its end.
    /// </summary>
    public const double SliderMinMAs = 25, SliderMaxMAs = 500, SliderStepMAs = 25;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AccessibleName))]
    private StudyStateChip _status = NotRun;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AccessibleName))]
    private string _keyValue = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPreview))]
    private Bitmap? _preview;

    public bool HasPreview => Preview is not null;

    /// <summary>Shows <paramref name="bitmap"/> as the stage preview and disposes the one it replaces (review finding 8 of 6B).</summary>
    internal void ShowPreview(Bitmap? bitmap)
    {
        var old = Preview;
        Preview = bitmap;
        if (!ReferenceEquals(old, bitmap)) old?.Dispose();
    }

    /// <summary>What a screen reader hears for the node: "Scatter: Running 42 %, Monte Carlo".</summary>
    public string AccessibleName => KeyValue.Length == 0 ? $"{Title}: {Status.Label}" : $"{Title}: {Status.Label}, {KeyValue}";

    // ------------------------------------------------------------------ the graph

    /// <summary>The eight nodes in graph order.</summary>
    public static IReadOnlyList<PipelineNode> CreateAll() =>
    [
        new(PipelineStage.Phantom, "Phantom", "SET-UP", "The synthetic phantom and its placement; the rasterise stage samples it onto the voxel grid",
            [SimulationStageNames.Rasterise], SimulationStageNames.Rasterise),
        new(PipelineStage.Technique, "Unit · Technique", "SET-UP", "The simulated unit, its technique and its geometry", [], null),
        new(PipelineStage.Primary, "Primary", "STAGE", "The beam through the phantom: projections with the spectrum and beam hardening",
            [SimulationStageNames.Primary], SimulationStageNames.Primary),
        new(PipelineStage.Scatter, "Scatter", "STAGE", "Scattered x-rays added to the projections (approximate model), and their correction",
            [CtAcquisitionPipeline.ScatterCalibrationStage, SimulationStageNames.Scatter], SimulationStageNames.Scatter),
        new(PipelineStage.Detector, "Detector", "STAGE", "The detector's response and blur; its output is the raw data",
            [SimulationStageNames.Detector], SimulationStageNames.Detector),
        new(PipelineStage.Noise, "Noise", "STAGE", "Quantum and electronic noise from the photon count at this technique",
            [SimulationStageNames.Noise], SimulationStageNames.Noise),
        new(PipelineStage.Reconstruct, "Reconstruct", "STAGE", "The default reconstruction: method and kernel",
            [CtAcquisitionPipeline.KernelCalibrationStage, SimulationStageNames.Reconstruct], SimulationStageNames.Reconstruct),
        new(PipelineStage.Image, "Image", "RESULT", "The images: saved with the raw data, shown in the viewer", [], null),
    ];

    // ------------------------------------------------------------------ status

    /// <summary>Not acquired yet (Draft, Failed, Interrupted): the stage has not run for this set-up.</summary>
    public static readonly StudyStateChip NotRun = new("Not run", LucideIconKind.Circle, StudyStates.Neutral);

    private static readonly StudyStateChip Waiting = new("Waiting", LucideIconKind.Clock, StudyStates.Neutral);
    private static readonly StudyStateChip Queued = new("Queued", LucideIconKind.Clock, StudyStates.Info);
    private static readonly StudyStateChip Done = new("Done", LucideIconKind.Check, StudyStates.Pass);
    private static readonly StudyStateChip Editable = new("Editable", LucideIconKind.Pencil, StudyStates.Neutral);
    private static readonly StudyStateChip ReadOnly = new("Read-only", LucideIconKind.Lock, StudyStates.Neutral);

    private static StudyStateChip Running(double fraction) =>
        new(string.Create(CultureInfo.CurrentCulture, $"Running {Math.Round(Math.Clamp(fraction, 0, 1) * 100):0} %"), LucideIconKind.Loader, StudyStates.Info);

    /// <summary>
    /// The node's status for the study as the job strip shows it: the set-up node is Editable in Draft, otherwise Read-only; a stage is
    /// Waiting, Running n % or Done while the acquisition runs (from the stage stepper), Done once the study is Complete and Not run
    /// before; the Image node is Running while the raw data and images are saved and carries a Failed, Interrupted or missing-files state.
    /// </summary>
    public static StudyStateChip StatusFor(PipelineStage stage, IReadOnlyList<string> stages, PipelineJobView job)
    {
        ArgumentNullException.ThrowIfNull(stages);
        ArgumentNullException.ThrowIfNull(job);
        if (job.IsMissing) return NotRun;
        if (stage == PipelineStage.Technique) return job.State == SimulatedStudyState.Draft ? Editable : ReadOnly;
        if (stage == PipelineStage.Reconstruct && job.HasReconstructionJob) return job.IsQueued ? Queued : Running(job.JobProgress);
        return job.State switch
        {
            SimulatedStudyState.Running when job.IsQueued => Queued,
            SimulatedStudyState.Running => RunningStatus(stage, stages, job),
            SimulatedStudyState.Complete when stage == PipelineStage.Image && job.FilesMissing => StudyStates.FilesMissingChip,
            SimulatedStudyState.Complete => Done,
            SimulatedStudyState.Failed or SimulatedStudyState.Interrupted when stage == PipelineStage.Image => StudyStates.ChipFor(job.State),
            _ => NotRun,
        };
    }

    private static StudyStateChip RunningStatus(PipelineStage stage, IReadOnlyList<string> stages, PipelineJobView job)
    {
        var steps = job.Steps;
        if (stage == PipelineStage.Image)
            // Every stage done while the job still runs: the raw data and images are being saved.
            return steps.Count > 0 && steps.All(s => s.IsDone) ? Running(job.JobProgress) : Waiting;
        var mine = stages.Select(s => steps.FirstOrDefault(step => step.Name == StudyScreenViewModel.StageLabel(s))).OfType<StageStep>().ToList();
        if (mine.Count == 0) return Waiting;
        if (mine.FirstOrDefault(s => s.IsRunning) is { } running) return Running((running.Percent ?? 0) / 100.0);
        return mine.All(s => s.IsDone) ? Done : Waiting;
    }
}

/// <summary>The names of the CT acquisition pipeline's stages (<see cref="CtAcquisitionPipeline.StageNames"/>) the stage graph follows.</summary>
public static class SimulationStageNames
{
    public const string Rasterise = "rasterise", Primary = "primary", Scatter = "scatter", Detector = "detector", Noise = "noise", Reconstruct = "reconstruct";
}
