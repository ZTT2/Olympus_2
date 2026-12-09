using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Input.Platform;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lucide.Avalonia;
using Olympus.Simulation.Pipeline;
using Olympus_2.Controls;
using Olympus_2.Models.Simulation;
using Olympus_2.Services.Simulation;
using Olympus_2.ViewModels.Simulation.Workspaces;

namespace Olympus_2.ViewModels.Simulation;

/// <summary>
/// Acquire and the job strip (step 6.6a): Acquire (the Primary of a Draft, Retry of a Failed study, Acquire Again of an Interrupted
/// one, Ctrl+Enter) saves the set-up, builds the request from the stored set-up (<see cref="SimulationRequestMapper"/>) and queues it
/// (the free-space check comes first; a short disk says so and nothing is queued). The job strip shows the stage stepper, the
/// progress, the elapsed time, the time left and <b>Cancel</b>. Job events arrive on worker threads and are posted to the UI thread
/// (architecture §6.8); when the acquisition ends the study is read again, which opens its default reconstruction in the viewer.
/// </summary>
public sealed partial class StudyScreenViewModel
{
    /// <summary>Below this progress the time left comes from the set-up estimate, above it from the rate measured so far.</summary>
    private const double MeasuredRateFromProgress = 0.05;

    /// <summary>How often the job strip's elapsed time is redrawn.</summary>
    private static readonly TimeSpan JobClockTick = TimeSpan.FromSeconds(1);

    /// <summary>The pipeline's share of a job's progress (the rest is writing the raw data and the images; SimulationJobs.Acquisition).</summary>
    private const double PipelineShare = 0.9;

    private DispatcherTimer? _jobClock;
    private bool _hadJob;
    private bool _jobsSubscribed;

    /// <summary>Queues an acquisition (the simulation jobs by default; tests set their own). Returns the job's id.</summary>
    public Func<SimulatedStudy, CtAcquisitionRequest, Action?, long> EnqueueAcquisition { get; set; } = SimulationJobs.EnqueueAcquisition;

    /// <summary>Puts text on the clipboard (the main window's by default; tests set their own).</summary>
    public Func<string, Task> CopyToClipboard { get; set; } = CopyToMainClipboardAsync;

    /// <summary>The study's acquisition job while one is queued or running.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasJob), nameof(IsQueued), nameof(Chip), nameof(ShowsJobStrip), nameof(HasReconstructionJob))]
    [NotifyCanExecuteChangedFor(nameof(CancelJobCommand))]
    private SimulationJobInfo? _job;

    public bool HasJob => Job is not null;

    /// <summary>The acquisition waits for its turn (one acquisition at a time).</summary>
    public bool IsQueued => Job is { State: SimulationJobState.Queued };

    /// <summary>The job strip is shown while the study is Running (queued or running) and while a reconstruction of it waits or runs.</summary>
    public bool ShowsJobStrip => !IsMissing && (State == SimulatedStudyState.Running || HasReconstructionJob);

    /// <summary>A reconstruction of this study is queued or running (Reconstruct… waits for it).</summary>
    public bool HasReconstructionJob => Job is { Kind: SimulationJobKind.Reconstruction };

    /// <summary>The stage stepper: rasterise → primary → scatter → detector → noise → reconstruct.</summary>
    [ObservableProperty] private IReadOnlyList<StageStep> _stageSteps = StepsFor(null, 0);

    /// <summary>The whole job's progress, 0–100.</summary>
    [ObservableProperty] private double _jobPercent;

    /// <summary>"Scatter · 42 %", "Queued: 2nd in line", "Saving the raw data and images".</summary>
    [ObservableProperty] private string _jobStageText = string.Empty;

    /// <summary>"2 min 41 s elapsed · about 4 min left".</summary>
    [ObservableProperty] private string _jobTimeText = string.Empty;

    /// <summary>The job strip's device pill (SRD-08): "GPU", "CPU" or "CPU (GPU not used)"; empty while the job waits.</summary>
    [ObservableProperty] private string _jobDeviceText = string.Empty;

    /// <summary>The device pill's tone: Info (GPU), Neutral (CPU by choice or no GPU), Warn (a fallback to the CPU).</summary>
    [ObservableProperty] private string _jobDeviceTone = "Neutral";

    /// <summary>The acquisition that Acquire started (tests await it).</summary>
    public Task AcquireTask { get; private set; } = Task.CompletedTask;

    private bool CanAcquire() =>
        !IsMissing && HasSetup && State is SimulatedStudyState.Draft or SimulatedStudyState.Failed or SimulatedStudyState.Interrupted;

    /// <summary>Acquire (Ctrl+Enter; the Primary in Draft, Failed and Interrupted).</summary>
    [RelayCommand(CanExecute = nameof(CanAcquire))]
    private void Acquire()
    {
        if (!CanAcquire() || _stored is not { } stored) return;
        if (!FlushSetup()) return;
        var settings = State == SimulatedStudyState.Draft ? Setup.Current() : SafeSettings(stored);
        if (settings is null)
        {
            NotifyUser("Acquire", "Correct the set-up values marked in red first.", success: false);
            return;
        }
        // plan step 8.7b: the method's rule (Siemens-style kernel; ADMIRE-style's 1.25 mm sub-slices), said as Set-up says it
        if (IterativeMethods.Problem(settings.Method, settings.Kernel, settings.SliceThicknessMm) is { } problem)
        {
            NotifyUser("Acquire", problem, success: false);
            return;
        }
        var acquired = Try("Acquire", () =>
        {
            var request = SimulationRequestMapper.Request(stored, settings);
            EnqueueAcquisition(stored, request, SimulationNavigator.OpenAction(stored.Uid));
        }, failure: "The study could not be acquired.");
        if (!acquired) return;
        AcquireTask = Load();
    }

    private static StudySettings? SafeSettings(SimulatedStudy study)
    {
        try
        {
            return SimulationRequestMapper.Settings(study);
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    private bool CanCancelJob() => Job is not null;

    /// <summary>Cancel (Outline, in the job strip, shown once): the job stops and stores nothing; the study goes back to Draft.</summary>
    [RelayCommand(CanExecute = nameof(CanCancelJob))]
    private void CancelJob()
    {
        if (Job is not { } job) return;
        if (!SimulationJobs.Cancel(job.Id)) return;
        JobStageText = "Cancelling…";
    }

    /// <summary>Copy Details (beside a Failed or Interrupted study's message): the error, the study and its recipe, for a support note.</summary>
    [RelayCommand]
    private Task CopyDetails()
    {
        var text = string.Join(Environment.NewLine,
            $"Study: {Name}", $"State: {State}", $"Error: {Message}", "Recipe: " + string.Join(" · ", RecipeParts.Select(p => p.Text)),
            $"Seed: {_stored?.Seed.ToString(CultureInfo.InvariantCulture)}");
        return CopyAsync("Copy Details", text, "The error details are on the clipboard.");
    }

    /// <summary>Puts <paramref name="text"/> on the clipboard and toasts <paramref name="done"/>; a failure toasts "The details could not be copied."</summary>
    private Task CopyAsync(string title, string text, string done) => TryAsync(title, async () =>
    {
        await CopyToClipboard(text);
        NotifyUser(title, done);
    }, failure: "The details could not be copied.");

    // ------------------------------------------------------------------ job events (worker threads → Post)

    private void SubscribeJobs()
    {
        if (_jobsSubscribed) return;
        _jobsSubscribed = true;
        SimulationJobs.Changed += OnJobsChanged;
        SimulationJobs.Completed += OnJobEnded;
        SimulationJobs.Failed += OnJobFailed;
        ComputeSetup.Changed += OnComputeChanged;
    }

    private void UnsubscribeJobs()
    {
        if (!_jobsSubscribed) return;
        _jobsSubscribed = false;
        SimulationJobs.Changed -= OnJobsChanged;
        SimulationJobs.Completed -= OnJobEnded;
        SimulationJobs.Failed -= OnJobFailed;
        ComputeSetup.Changed -= OnComputeChanged;
    }

    private void OnJobsChanged() => Dispatcher.UIThread.Post(RefreshJob);

    /// <summary>
    /// The compute choice or the GPU's state changed (Settings, a probe, a lost GPU; raised on any thread): the estimate names where the
    /// job runs. The posted refresh holds the screen weakly: a change raised just as the page is left must not keep the screen alive.
    /// </summary>
    private void OnComputeChanged()
    {
        var screen = new WeakReference<StudyScreenViewModel>(this);
        Dispatcher.UIThread.Post(() =>
        {
            if (screen.TryGetTarget(out var s)) s.RefreshEstimate();
        });
    }

    private void OnJobEnded(SimulationJobInfo info) => Dispatcher.UIThread.Post(() => AfterJob(info));

    private void OnJobFailed(SimulationJobInfo info, string error) => Dispatcher.UIThread.Post(() =>
    {
        RecordJobFailure(info, error);
        AfterJob(info);
    });

    /// <summary>An acquisition of this study ended (stored or failed): the study is read again (the viewer opens the reconstruction).</summary>
    private void AfterJob(SimulationJobInfo info)
    {
        // Previews, reference images and dose tables change nothing stored: reading the study again would start its ground truth again.
        if (_disposed || info.Kind is not (SimulationJobKind.Acquisition or SimulationJobKind.Reconstruction) || _stored?.Uid != info.StudyUid) return;
        _hadJob = false;
        _queuedReconstructionNames.Clear();
        Job = null;
        AcquireTask = Load();
    }

    /// <summary>The study's jobs as they are now: the job strip, and the preview pane's "paused" note.</summary>
    internal void RefreshJob()
    {
        if (_disposed || _stored is not { } stored) return;
        var jobs = SimulationJobs.Jobs.Where(j => j.StudyUid == stored.Uid).ToList();
        var job = jobs.FirstOrDefault(j => j.Kind is SimulationJobKind.Acquisition or SimulationJobKind.Reconstruction);
        ApplyPreviewJob(jobs.Any(j => j.Kind == SimulationJobKind.Preview && j.State == SimulationJobState.Paused));
        if (job is null)
        {
            Job = null;
            StopJobClock();
            // A job that left without Completed or Failed was cancelled: the study is back to Draft.
            if (_hadJob)
            {
                _hadJob = false;
                _queuedReconstructionNames.Clear();
                AcquireTask = Load();
            }
            return;
        }
        _hadJob = true;
        Job = job;
        ApplyJob(job);
        if (job.State == SimulationJobState.Running) StartJobClock();
    }

    private void ApplyJob(SimulationJobInfo job)
    {
        StageSteps = StepsFor(job.State == SimulationJobState.Queued ? null : job.Stage, job.Progress);
        JobPercent = Math.Round(job.Progress * 100);
        JobStageText = StageText(job);
        JobTimeText = TimeText(job, _estimateSeconds, DateTime.UtcNow);
        (JobDeviceText, JobDeviceTone) = job.Device is { } device
            ? SimulationRates.DevicePill(device, ComputeSetup.Policy, ComputeSetup.State)
            : (string.Empty, "Neutral");
        OnPropertyChanged(nameof(Chip));
    }

    /// <summary>"Queued: next in line", "Scatter · 42 %", "Saving the raw data and images".</summary>
    internal static string StageText(SimulationJobInfo job)
    {
        if (job.State == SimulationJobState.Queued)
            return job.QueuePosition is > 1 ? string.Create(CultureInfo.CurrentCulture, $"Queued: {Ordinal(job.QueuePosition.Value)} in line") : "Queued: next in line";
        if (job.State == SimulationJobState.Paused) return PreviewPausedText;
        if (job.Kind == SimulationJobKind.DoseTable) return "Working: one dose run (about 15 s)…";
        if (job.Kind == SimulationJobKind.Reconstruction && job.State == SimulationJobState.Running)
            return string.Create(CultureInfo.CurrentCulture, $"Reconstructing{LoopText(job)} · {Math.Round(job.Progress * 100):0} %");
        if (job.Stage is null) return "Starting…";
        if (job.Stage is SimulationJobs.RawDataStage or SimulationJobs.ImagesStage) return "Saving the raw data and images";
        return string.Create(CultureInfo.CurrentCulture, $"{StageLabel(job.Stage)}{LoopText(job)} · {Math.Round(job.Progress * 100):0} %");
    }

    /// <summary>" · loop 3 of 10" while SAFIRE-style or ADMIRE-style reconstructs (plan step 8.7: 2 raw-data + Ni image loops per slice); empty otherwise.</summary>
    internal static string LoopText(SimulationJobInfo job) =>
        job is { Loops: > 0, Loop: > 0 } && job.Stage == SimulationStageNames.Reconstruct
            ? string.Create(CultureInfo.CurrentCulture, $" · loop {job.Loop} of {job.Loops}")
            : string.Empty;

    /// <summary>"2 min 41 s elapsed · about 4 min left" (the rate measured so far, or the set-up estimate early on).</summary>
    internal static string TimeText(SimulationJobInfo job, double? estimateSeconds, DateTime nowUtc)
    {
        if (job.StartedUtc is not { } started) return string.Empty;
        var elapsed = Math.Max(0, (nowUtc - started).TotalSeconds);
        double? left = job.Progress >= MeasuredRateFromProgress ? elapsed * (1 - job.Progress) / job.Progress
            : estimateSeconds is { } e ? Math.Max(0, e - elapsed) : null;
        var text = ElapsedText(elapsed) + " elapsed";
        return left is { } l ? text + " · " + SimulationEstimates.DurationText(l) + " left" : text;
    }

    internal static string ElapsedText(double seconds)
    {
        var t = TimeSpan.FromSeconds(Math.Round(seconds));
        return t.TotalMinutes >= 1
            ? string.Create(CultureInfo.CurrentCulture, $"{(int)t.TotalMinutes} min {t.Seconds} s")
            : string.Create(CultureInfo.CurrentCulture, $"{t.Seconds} s");
    }

    /// <summary>
    /// The stepper's steps for a job at <paramref name="stage"/> with whole-job progress <paramref name="progress"/>. A Siemens-style kernel's
    /// calibration ("Calibrate kernel", <see cref="CtAcquisitionPipeline.KernelCalibrationStage"/>) is a step only while the job reports it
    /// (the pipeline reports it only when it is slow), just before Reconstruct, whose slot of the progress it shares; so is SAFIRE-style's and
    /// ADMIRE-style's one-point water check ("Check strength", <see cref="CtAcquisitionPipeline.StrengthCheckStage"/>, plan step 8.7) while it runs.
    /// </summary>
    internal static IReadOnlyList<StageStep> StepsFor(string? stage, double progress)
    {
        var pipeline = CtAcquisitionPipeline.StageNames;
        var calibrating = stage is CtAcquisitionPipeline.KernelCalibrationStage or CtAcquisitionPipeline.StrengthCheckStage;
        var names = calibrating ? pipeline.Take(ReconstructIndex).Append(stage!).Concat(pipeline.Skip(ReconstructIndex)).ToList() : pipeline.ToList();
        var saving = stage is SimulationJobs.RawDataStage or SimulationJobs.ImagesStage;
        var current = stage is null ? -1 : saving ? names.Count : names.IndexOf(stage);
        // the share of the progress of the stage's slot in the pipeline's own list (the calibration reports in Reconstruct's slot)
        var slot = calibrating ? ReconstructIndex : current;
        var withinStage = current >= 0 && current < names.Count
            ? Math.Clamp(progress / PipelineShare * pipeline.Count - slot, 0, 1) : 0;
        return names.Select((n, i) =>
            i < current ? new StageStep(StageLabel(n), StageStepState.Done)
            : i == current ? new StageStep(StageLabel(n), StageStepState.Running, (int)Math.Round(withinStage * 100))
            : new StageStep(StageLabel(n), StageStepState.Pending)).ToList();
    }

    /// <summary>Where Reconstruct sits in the pipeline's stage list (the kernel calibration runs just before it).</summary>
    private static readonly int ReconstructIndex = CtAcquisitionPipeline.StageNames.ToList().IndexOf(SimulationStageNames.Reconstruct);

    /// <summary>A pipeline stage's name as the stepper shows it ("rasterise" → "Rasterise").</summary>
    internal static string StageLabel(string stage) =>
        stage.Length == 0 ? stage : char.ToUpper(stage[0], CultureInfo.CurrentCulture) + stage[1..];

    private static string Ordinal(int n) => n switch
    {
        2 => "2nd",
        3 => "3rd",
        _ => string.Create(CultureInfo.CurrentCulture, $"{n}th"),
    };

    /// <summary>The chip while Running: "Queued" (clock) while the job waits, "Running n %" (loader) while it runs.</summary>
    private StudyStateChip? JobChip() => State != SimulatedStudyState.Running || Job is not { } job ? null
        : job.State == SimulationJobState.Queued ? new StudyStateChip("Queued", LucideIconKind.Clock, StudyStates.Info)
        : new StudyStateChip(string.Create(CultureInfo.CurrentCulture, $"Running {Math.Round(job.Progress * 100):0} %"), LucideIconKind.Loader, StudyStates.Info);

    private double? _estimateSeconds;

    private void StartJobClock()
    {
        if (_jobClock is not null) return;
        _jobClock = new DispatcherTimer { Interval = JobClockTick };
        _jobClock.Tick += (_, _) =>
        {
            if (Job is { } job) JobTimeText = TimeText(job, _estimateSeconds, DateTime.UtcNow);
        };
        _jobClock.Start();
    }

    private void StopJobClock()
    {
        _jobClock?.Stop();
        _jobClock = null;
    }

    private static async Task CopyToMainClipboardAsync(string text)
    {
        if (ImageSeriesPicker.MainTopLevel()?.Clipboard is { } clipboard) await clipboard.SetTextAsync(text);
    }

    private void DisposeJob()
    {
        UnsubscribeJobs();
        StopJobClock();
    }
}
