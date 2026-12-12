using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.SimMed;
using Olympus_2.Services;
using Olympus_2.ViewModels.SimMed;

namespace Olympus_2.ViewModels;

/// <summary>
/// Teaching controls of the console: the difficulty dial (SMD.12), Time out with teaching notes (SMD.14) and the patient
/// monitor's alarms with their limits, tones and Silence (SMD.01).
/// </summary>
public sealed partial class SimMedViewModel
{
    /// <summary>Seconds Silence keeps the alarm tones quiet.</summary>
    public const int SilenceSeconds = 120;

    private readonly Func<DateTime> _wallClock;

    // ------------------------------------------------------------------ difficulty (SMD.12)

    public IReadOnlyList<SimDifficulty> Difficulties => SimDifficulties.All;

    /// <summary>The difficulty of the next scenario start (Prepare), and of the run going on (changed live while it runs).</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(RunDifficultyText))]
    private SimDifficulty _runDifficulty = SimDifficulty.Standard;

    public string RunDifficultyText => SimDifficulties.Description(RunDifficulty);

    partial void OnRunDifficultyChanged(SimDifficulty value)
    {
        if (RunStage == SimMedRunStage.Running && Physiology.Scenario is not null) Physiology.Difficulty = value;
    }

    // ------------------------------------------------------------------ time out (SMD.14)

    private DateTime? _frozenAt;

    /// <summary>The patient and the run clock stand still (Time out): nothing moves and frozen time never counts against the team.</summary>
    public bool IsTimeOut => Monitor.IsFrozen;

    public string TimeOutButtonText => IsTimeOut ? "Resume" : "Time Out";

    /// <summary>The teaching note the instructor types during a time out.</summary>
    [ObservableProperty] private string _teachingNote = string.Empty;

    /// <summary>Freezes the patient and the clock, or resumes. Both are logged.</summary>
    [RelayCommand]
    private void ToggleTimeOut()
    {
        if (IsDisposed) return;
        if (!Monitor.IsFrozen)
        {
            Physiology.Record("Time out: the patient and the clock are frozen", SimEventKind.Warning, SimEventLane.Phase);
            Monitor.IsFrozen = true;
            _frozenAt = _wallClock();
        }
        else
        {
            if (!string.IsNullOrWhiteSpace(TeachingNote)) AddTeachingNote();
            Monitor.IsFrozen = false;
            var frozen = _frozenAt is { } at ? SimMedText.Clock((_wallClock() - at).TotalSeconds) : "00:00";
            _frozenAt = null;
            Physiology.Record($"Resumed after a time out of {frozen}", SimEventKind.Note, SimEventLane.Phase);
        }
        OnPropertyChanged(nameof(IsTimeOut));
        OnPropertyChanged(nameof(TimeOutButtonText));
        Tick();
    }

    /// <summary>Puts the teaching note on the event log (for the debrief) and clears it.</summary>
    [RelayCommand]
    private void AddTeachingNote()
    {
        if (IsDisposed || string.IsNullOrWhiteSpace(TeachingNote)) return;
        Physiology.Record("Teaching note: " + TeachingNote.Trim(), SimEventKind.TeamDecision, SimEventLane.Decisions);
        TeachingNote = string.Empty;
        Tick();
    }

    // ------------------------------------------------------------------ alarms (SMD.01)

    private readonly HashSet<string> _activeAlarms = [];
    private DateTime _lastTone = DateTime.MinValue;

    /// <summary>The alarm limits, one row per vital (Run › Alarm limits).</summary>
    public ObservableCollection<AlarmLimitRow> AlarmLimits { get; } = new(MonitorAlarms.Defaults.Select(l => new AlarmLimitRow(l, () => { })));

    /// <summary>The monitor checks its alarms (on by default).</summary>
    [ObservableProperty] private bool _alarmsOn = true;

    /// <summary>The alarms sound on this computer while the patient monitor window is open (on by default).</summary>
    [ObservableProperty] private bool _alarmSoundOn = true;

    /// <summary>SMD.15: the monitor window also shows the event log and the team's decisions, read-only, for observers and a projector.</summary>
    [ObservableProperty] private bool _observerView;

    /// <summary>Until when Silence keeps the tones quiet; null when not silenced.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(SilenceText), nameof(IsSilenced))]
    private DateTime? _silencedUntil;

    /// <summary>The alarm on the monitor now, as the console shows it (empty when none).</summary>
    [ObservableProperty] private string _alarmNowText = string.Empty;

    [ObservableProperty] private string _alarmNowTone = "Info";

    public bool HasAlarm => AlarmNowText.Length > 0;

    partial void OnAlarmNowTextChanged(string value) => OnPropertyChanged(nameof(HasAlarm));

    public bool IsSilenced => SilencedUntil is { } until && until > _wallClock();

    public string SilenceText => IsSilenced ? $"Silenced until {SilencedUntil:HH:mm:ss}" : $"Silence {SilenceSeconds / 60} min";

    partial void OnAlarmsOnChanged(bool value)
    {
        if (value) return;
        _activeAlarms.Clear();
        Monitor.AlarmText = string.Empty;
        Monitor.AlarmTier = AlarmTier.None;
        AlarmNowText = string.Empty;
    }

    /// <summary>Silences the tones for two minutes (the alarm stays on screen), or ends the silence.</summary>
    [RelayCommand]
    private void SilenceAlarms()
    {
        if (IsDisposed) return;
        if (IsSilenced)
        {
            SilencedUntil = null;
            return;
        }
        SilencedUntil = _wallClock().AddSeconds(SilenceSeconds);
        Physiology.Record($"Alarms silenced for {SilenceSeconds / 60} min");
    }

    /// <summary>Puts every limit back to the defaults.</summary>
    [RelayCommand]
    private void ResetAlarmLimits()
    {
        foreach (var (row, d) in AlarmLimits.Zip(MonitorAlarms.Defaults))
        {
            row.Low = d.Low;
            row.High = d.High;
        }
    }

    /// <summary>The limits as set now; a row whose low is not below its high keeps the default.</summary>
    internal IReadOnlyList<AlarmLimit> CurrentAlarmLimits() =>
        AlarmLimits.Zip(MonitorAlarms.Defaults).Select(x =>
        {
            var l = x.First.Build(x.Second);
            return l.Low < l.High ? l : x.Second;
        }).ToList();

    /// <summary>Called by every tick: checks the alarms on the numerics the monitor shows, logs new ones and sounds the tones.</summary>
    private void TickTeaching()
    {
        OnPropertyChanged(nameof(SilenceText));
        TickRoster();
        TickReplay();
        if (!AlarmsOn) return;
        var alarms = MonitorAlarms.Check(Monitor.Shown, Physiology.RhythmInfo, CurrentAlarmLimits());
        foreach (var a in alarms.Where(a => _activeAlarms.Add(a.Key)))
            Physiology.Record("Alarm: " + a.Text, a.Tier == AlarmTier.Crisis ? SimEventKind.Danger : SimEventKind.Warning);
        _activeAlarms.IntersectWith(alarms.Select(a => a.Key));
        var top = alarms.FirstOrDefault();
        var text = top is null ? string.Empty : alarms.Count == 1 ? top.Text : $"{top.Text} (+{alarms.Count - 1})";
        Monitor.AlarmText = text;
        Monitor.AlarmTier = top?.Tier ?? AlarmTier.None;
        AlarmNowText = text;
        AlarmNowTone = top?.Tier == AlarmTier.Crisis ? "Bad" : "Warn";
        if (top is null || !AlarmSoundOn || IsSilenced || IsTimeOut || !IsMonitorOpen) return;
        var now = _wallClock();
        var every = top.Tier == AlarmTier.Crisis ? 6 : 15;
        if ((now - _lastTone).TotalSeconds < every) return;
        _lastTone = now;
        SimMedAlarmSound.Play(top.Tier);
    }

    /// <summary>A scenario start: alarms start fresh (each alarm already on is logged again for the new run).</summary>
    private void ResetTeachingForRun()
    {
        _activeAlarms.Clear();
        SilencedUntil = null;
    }
}
