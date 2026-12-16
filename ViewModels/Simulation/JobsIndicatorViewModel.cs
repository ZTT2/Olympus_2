using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Services.Simulation;

namespace Olympus_2.ViewModels.Simulation;

/// <summary>One job in the jobs flyout: its kind, its study, stage stepper, progress and time left, with Cancel and Open.</summary>
public sealed record JobRow(SimulationJobInfo Info, IReadOnlyList<StageStep> Steps, string StageText, string TimeText,
    IRelayCommand<JobRow> CancelCommand, IRelayCommand<JobRow> OpenCommand)
{
    public string StudyName => Info.StudyName;

    /// <summary>"Acquisition", "Reconstruction", "Preview Image", "Reference image" or "Dose table".</summary>
    public string KindLabel => SimulationJobs.KindLabel(Info.Kind);

    /// <summary>Open is offered for a job of a study (a unit's dose table has none).</summary>
    public bool CanOpen => Info.StudyUid.Length > 0;

    /// <summary>"Cancel the acquisition of ACR CT 120 kV" (the button's accessible name).</summary>
    public string CancelName => $"Cancel the {KindLabel.ToLowerInvariant()} of {Info.StudyName}";

    /// <summary>"Open ACR CT 120 kV" (the button's accessible name).</summary>
    public string OpenName => $"Open {Info.StudyName}";

    /// <summary>Background work (a reference image, a dose table): its own row, not the acquisition's stage stepper (checkpoint B, F1).</summary>
    public bool IsBackground => SimulationJobs.IsBackground(Info.Kind);

    /// <summary>The acquisition stage stepper is shown (acquisitions, reconstructions, previews).</summary>
    public bool ShowsStepper => !IsBackground;

    /// <summary>A running background job that reports progress shows a bar.</summary>
    public bool ShowsProgressBar => IsBackground && Info.State == SimulationJobState.Running && !JobsIndicatorViewModel.IsIndeterminate(Info);

    /// <summary>The bar's value, 0–100.</summary>
    public double Percent => System.Math.Round(Info.Progress * 100);

    /// <summary>A running job that can't report progress reads "working…" (F2), never "0 %".</summary>
    public bool ShowsWorking => Info.State == SimulationJobState.Running && JobsIndicatorViewModel.IsIndeterminate(Info);

    /// <summary>Move to Top (SRD-08): set by the indicator; offered for a waiting acquisition or reconstruction that is not next.</summary>
    public IRelayCommand<JobRow>? MoveToTopCommand { get; init; }

    /// <summary>Move to Top is offered: an acquisition or reconstruction waiting behind another.</summary>
    public bool CanMoveToTop => MoveToTopCommand is not null && Info.State == SimulationJobState.Queued && Info.QueuePosition is > 1
        && Info.Kind is SimulationJobKind.Acquisition or SimulationJobKind.Reconstruction;

    /// <summary>"Move ACR CT 120 kV to the top of the queue" (the button's accessible name).</summary>
    public string MoveToTopName => $"Move {Info.StudyName} to the top of the queue";

    /// <summary>What a screen reader hears for the row: kind, name and stage.</summary>
    public string AccessibleName => $"{KindLabel}: {Info.StudyName}, {StageText}";
}

/// <summary>
/// The global jobs indicator (plan §3.1, step 6.6b): the shell's top-bar pill "Simulation 42 %" on every page while an acquisition
/// is queued or running, except the one whose study is on screen (it shows its own job strip). It opens the jobs flyout: each
/// job's name, stage stepper, progress and time left, with Cancel and Open (Open goes to the Simulation page with the study on
/// screen, through <see cref="SimulationNavigator"/>). Job events arrive on worker threads and are posted to the UI thread. A child
/// view model of the shell (D52): it knows the study on screen only through the delegate it is given.
/// </summary>
public sealed partial class JobsIndicatorViewModel : ObservableObject, IDisposable
{
    private readonly Func<string?> _studyOnScreen;
    private readonly Action _handler;
    private bool _disposed;

    /// <param name="studyOnScreen">The Uid of the simulated study on screen, if any (its job is left out).</param>
    public JobsIndicatorViewModel(Func<string?> studyOnScreen)
    {
        _studyOnScreen = studyOnScreen ?? throw new ArgumentNullException(nameof(studyOnScreen));
        // Weak: the indicator's delegate reaches the shell and its open page, which the static event would keep for good.
        var weak = new WeakReference<JobsIndicatorViewModel>(this);
        Action? handler = null;
        handler = () =>
        {
            if (weak.TryGetTarget(out var indicator)) indicator.OnJobsChanged();
            else SimulationJobs.Changed -= handler;
        };
        _handler = handler;
        SimulationJobs.Changed += _handler;
        Refresh();
    }

    /// <summary>The acquisitions the flyout lists, oldest first.</summary>
    public BulkObservableCollection<JobRow> Jobs { get; } = new();

    /// <summary>The indicator is shown (an acquisition exists that is not the one on screen).</summary>
    [ObservableProperty] private bool _hasJobs;

    /// <summary>"Simulation 42 %", "Simulation queued" or "2 simulations · 42 %".</summary>
    [ObservableProperty] private string _indicatorText = string.Empty;

    /// <summary>The indicator's accessible name and tooltip: "Simulation jobs: …; open the list".</summary>
    [ObservableProperty] private string _indicatorTip = string.Empty;

    private void OnJobsChanged() => Dispatcher.UIThread.Post(Refresh);

    /// <summary>Reads the jobs again (on the UI thread): after a job event, a page change or another study on screen.</summary>
    public void Refresh()
    {
        if (_disposed) return;
        var onScreen = _studyOnScreen();
        var now = DateTime.UtcNow;
        // Every kind of job (labelled in the flyout), except the acquisitions, reconstructions and previews of the study on screen, which
        // shows its own; its background work (the Ground truth tab's reference image) is listed, queued too (checkpoint B, F3).
        var jobs = SimulationJobs.Jobs.Where(j => j.StudyUid.Length == 0 || j.StudyUid != onScreen || SimulationJobs.IsBackground(j.Kind)).ToList();
        Jobs.ReplaceAll(jobs.Select(j => new JobRow(j, StudyScreenViewModel.StepsFor(j.State == SimulationJobState.Queued ? null : j.Stage, j.Progress),
            StudyScreenViewModel.StageText(j), RowTimeText(j, now), CancelCommand, OpenCommand) { MoveToTopCommand = MoveToTopCommand }).ToList());
        HasJobs = jobs.Count > 0;
        IndicatorText = TextFor(jobs);
        IndicatorTip = HasJobs ? $"Simulation jobs: {IndicatorText}. Open the list of jobs." : string.Empty;
    }

    /// <summary>
    /// The row's time (SRD-08): "Takes about 2 min once it starts" for a waiting job with a set-up estimate, else elapsed and time left
    /// (the measured rate, or the estimate early on).
    /// </summary>
    internal static string RowTimeText(SimulationJobInfo job, DateTime nowUtc) =>
        job.StartedUtc is null && job.EstimateSeconds is { } seconds
            ? $"Takes {SimulationEstimates.DurationText(seconds)} once it starts"
            : StudyScreenViewModel.TimeText(job, job.EstimateSeconds, nowUtc);

    /// <summary>True for a job that can't report its progress (a dose table's single dose run): shown as "working", never "0 %" (F2).</summary>
    public static bool IsIndeterminate(SimulationJobInfo job) => job.Kind == SimulationJobKind.DoseTable;

    /// <summary>The pill's text for <paramref name="jobs"/> (pure, for tests): "Simulation 42 %", "Dose table working", "2 simulations · 42 %".</summary>
    internal static string TextFor(IReadOnlyList<SimulationJobInfo> jobs)
    {
        if (jobs.Count == 0) return string.Empty;
        var running = jobs.FirstOrDefault(j => j.State == SimulationJobState.Running && !IsIndeterminate(j))
                      ?? jobs.FirstOrDefault(j => j.State == SimulationJobState.Running);
        var percent = running is null ? null
            : IsIndeterminate(running) ? $"{SimulationJobs.KindLabel(running.Kind)} working"
            : string.Create(CultureInfo.CurrentCulture, $"{Math.Round(running.Progress * 100):0} %");
        if (jobs.Count == 1)
            return percent is null ? "Simulation queued" : running is not null && IsIndeterminate(running) ? percent : $"Simulation {percent}";
        var count = string.Create(CultureInfo.CurrentCulture, $"{jobs.Count} simulations");
        return percent is null ? count + " queued" : $"{count} · {percent}";
    }

    /// <summary>Cancel: the job stops and stores nothing; its study goes back to Draft.</summary>
    [RelayCommand]
    private void Cancel(JobRow? row)
    {
        if (row is null) return;
        SimulationJobs.Cancel(row.Info.Id);
    }

    /// <summary>Move to Top: the waiting job runs next, after the one running now (SRD-08).</summary>
    [RelayCommand]
    private void MoveToTop(JobRow? row)
    {
        if (row is not { CanMoveToTop: true }) return;
        SimulationJobs.MoveToTop(row.Info.Id);
    }

    /// <summary>Open: the Simulation page with the job's study on screen.</summary>
    [RelayCommand]
    private void Open(JobRow? row)
    {
        if (row is not { CanOpen: true }) return;
        SimulationNavigator.Open(row.Info.StudyUid);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        SimulationJobs.Changed -= _handler;
    }
}
