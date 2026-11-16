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
    private bool _disposed;

    /// <param name="studyOnScreen">The Uid of the simulated study on screen, if any (its job is left out).</param>
    public JobsIndicatorViewModel(Func<string?> studyOnScreen)
    {
        _studyOnScreen = studyOnScreen ?? throw new ArgumentNullException(nameof(studyOnScreen));
        SimulationJobs.Changed += OnJobsChanged;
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
        // Every kind of job (labelled in the flyout), except those of the study on screen, which shows its own.
        var jobs = SimulationJobs.Jobs.Where(j => j.StudyUid.Length == 0 || j.StudyUid != onScreen).ToList();
        Jobs.ReplaceAll(jobs.Select(j => new JobRow(j, StudyScreenViewModel.StepsFor(j.State == SimulationJobState.Queued ? null : j.Stage, j.Progress),
            StudyScreenViewModel.StageText(j), StudyScreenViewModel.TimeText(j, null, now), CancelCommand, OpenCommand)).ToList());
        HasJobs = jobs.Count > 0;
        IndicatorText = TextFor(jobs);
        IndicatorTip = HasJobs ? $"Simulation jobs: {IndicatorText}. Open the list of jobs." : string.Empty;
    }

    /// <summary>The pill's text for <paramref name="jobs"/> (pure, for tests).</summary>
    internal static string TextFor(IReadOnlyList<SimulationJobInfo> jobs)
    {
        if (jobs.Count == 0) return string.Empty;
        var running = jobs.FirstOrDefault(j => j.State == SimulationJobState.Running);
        var percent = running is null ? null : string.Create(CultureInfo.CurrentCulture, $"{Math.Round(running.Progress * 100):0} %");
        if (jobs.Count == 1) return percent is null ? "Simulation queued" : $"Simulation {percent}";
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
        SimulationJobs.Changed -= OnJobsChanged;
    }
}
