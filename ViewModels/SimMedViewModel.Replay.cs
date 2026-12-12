using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.SimMed;
using Olympus_2.ViewModels.SimMed;

namespace Olympus_2.ViewModels;

/// <summary>
/// Plan › Review replay of a saved run (SMD.04): a scrub bar over the run, Play at 1×, 4× or 16×, and the vitals, rhythm and
/// newest events at that moment, so the debrief watches what happened again.
/// </summary>
public sealed partial class SimMedViewModel
{
    private DateTime? _replayLast;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ReplayClockText))]
    private double _replaySeconds;

    [ObservableProperty] private double _replayLength;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ReplayPlayText))]
    private bool _isReplayPlaying;

    public IReadOnlyList<int> ReplaySpeeds => SimRunReplay.Speeds;

    [ObservableProperty] private int _replaySpeed = 4;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasReplay))]
    private ReplayFrame? _replayFrame;

    public bool HasReplay => ReplayFrame is not null;

    public ObservableCollection<EventRow> ReplayEvents { get; } = [];

    public string ReplayClockText => $"{SimMedText.Clock(ReplaySeconds)} of {SimMedText.Clock(ReplayLength)}";

    public string ReplayPlayText => IsReplayPlaying ? "Pause" : "Play";

    partial void OnReplaySecondsChanged(double value) => ShowReplayFrame();

    partial void OnReviewedRunChanged(SimRunRecord? value)
    {
        IsReplayPlaying = false;
        ReplayLength = value is null ? 0 : SimRunReplay.Length(value);
        ReplaySeconds = 0;
        ShowReplayFrame();
    }

    [RelayCommand]
    private void ToggleReplay()
    {
        if (ReviewedRun is null) return;
        if (!IsReplayPlaying && ReplaySeconds >= ReplayLength) ReplaySeconds = 0;
        IsReplayPlaying = !IsReplayPlaying;
        _replayLast = _wallClock();
    }

    private void ShowReplayFrame()
    {
        ReplayFrame = ReviewedRun is { } run ? SimRunReplay.At(run, ReplaySeconds) : null;
        ReplayEvents.Clear();
        foreach (var e in ReplayFrame?.RecentEvents ?? []) ReplayEvents.Add(EventRow.Of(e));
    }

    /// <summary>Called every tick: moves the replay on by the wall time since the last tick, times the speed.</summary>
    private void TickReplay()
    {
        if (!IsReplayPlaying || ReviewedRun is null) return;
        var now = _wallClock();
        var dt = _replayLast is { } last ? Math.Clamp((now - last).TotalSeconds, 0, 1) : 0;
        _replayLast = now;
        var next = ReplaySeconds + dt * ReplaySpeed;
        if (next >= ReplayLength)
        {
            next = ReplayLength;
            IsReplayPlaying = false;
        }
        ReplaySeconds = next;
    }
}
