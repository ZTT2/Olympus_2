using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>
/// The test timer (TST.03, glossary "Test timer"): an optional running clock in the testing dialog's header that times the section on
/// screen (the Data Entry tab counts as its own part). The time is kept as time entries on the test session (shared block 20,
/// <see cref="TimeEntries"/>) whenever the test is saved or closed; Summary lists the time per section.
/// </summary>
public partial class TestSessionEditorViewModel
{
    /// <summary>The part name of the Data Entry tab.</summary>
    public const string DataEntryPart = "Data Entry";

    private readonly TimeTracker _timer = new();
    private IDraftTimer? _timerTick;

    /// <summary>The clock the timer reads (tests set it).</summary>
    internal Func<DateTime> TimerClock { get; set; } = () => DateTime.UtcNow;

    /// <summary>The Timer chip: on, the clock runs on the section shown.</summary>
    [ObservableProperty] private bool _isTimerOn;

    /// <summary>The timer can be used: an editable test that is not a trial run.</summary>
    public bool CanUseTimer => CanEdit && !IsTrial;

    /// <summary>"0:12:40": the total time on this test (earlier saves included).</summary>
    [ObservableProperty] private string _timerText = "0:00:00";

    /// <summary>Time per section on Summary ("Image quality · 12 min").</summary>
    public BulkObservableCollection<SectionTime> SectionTimes { get; } = new();

    public bool HasSectionTimes => SectionTimes.Count > 0;

    private void InitTimer()
    {
        if (_sessionId is { } id && !IsTrial)
        {
            try { _timer.Seed(TimeEntries.ByPart(TimeEntries.For("TestSessions", id))); }
            catch (Exception e) when (e is Microsoft.Data.Sqlite.SqliteException or InvalidOperationException)
            {
                Services.LogService.Warn("The test's time entries could not be read.", e);
            }
        }
        PropertyChanged += SwitchTimerPart;
        RefreshTimerText();
    }

    /// <summary>The part the clock times now: the Data Entry tab, the section shown, or null for a session without sections.</summary>
    private string? CurrentTimerPart =>
        IsDataEntrySelected && HasDataEntryPages && !IsSideBySide ? DataEntryPart
        : HasGroupTabs ? SelectedGroup?.Name
        : null;

    partial void OnIsTimerOnChanged(bool value)
    {
        if (value && !CanUseTimer)
        {
            IsTimerOn = false;
            return;
        }
        var now = TimerClock();
        if (value)
        {
            _timer.Switch(CurrentTimerPart, now);
            if (_timerTick is null && AutosaveTimerFactory?.Invoke() is { } tick) UseTimerTick(tick);
            _timerTick?.Start(TimeSpan.FromSeconds(1));
        }
        else
        {
            _timer.Pause(now);
            _timerTick?.Stop();
        }
        RefreshTimerText();
    }

    /// <summary>Runs the display on <paramref name="tick"/> (the app's dispatcher timer; tests pass a fake).</summary>
    internal void UseTimerTick(IDraftTimer tick)
    {
        _timerTick = tick;
        tick.Tick += RefreshTimerText;
    }

    private void SwitchTimerPart(object? sender, PropertyChangedEventArgs e)
    {
        if (!IsTimerOn || e.PropertyName is not (nameof(SelectedGroup) or nameof(IsDataEntrySelected))) return;
        var part = CurrentTimerPart;
        if (part == _timer.Part) return;
        _timer.Switch(part, TimerClock());
        RefreshTimerText();
    }

    /// <summary>Shows the total and the time per section as of now.</summary>
    internal void RefreshTimerText()
    {
        var now = TimerClock();
        var total = TimeSpan.FromSeconds(_timer.Total(now));
        TimerText = $"{(int)total.TotalHours}:{total.Minutes:00}:{total.Seconds:00}";
        var rows = _timer.ByPart(now).Select(p => new SectionTime(p.Part.Length == 0 ? "Whole test" : p.Part, TimeEntries.Text(p.Seconds))).ToList();
        if (rows.Count != SectionTimes.Count || rows.Where((r, i) => r != SectionTimes[i]).Any())
        {
            SectionTimes.ReplaceAll(rows);
            OnPropertyChanged(nameof(HasSectionTimes));
        }
    }

    /// <summary>Stores the time measured since the last save as time entries on the saved session (nothing for a trial run).</summary>
    private void StoreTime()
    {
        if (IsTrial || _sessionId is not { } id) return;
        var spans = _timer.Drain(TimerClock());
        if (spans.Count == 0) return;
        try { TimeEntries.Add("TestSessions", id, spans); }
        catch (Exception e) when (e is Microsoft.Data.Sqlite.SqliteException or InvalidOperationException or UnauthorizedAccessException)
        {
            Services.LogService.Warn("The test timer's time could not be saved.", e);
        }
    }

    /// <summary>Closing: the clock stops and the time so far is kept when the test is saved.</summary>
    private void CloseTimer()
    {
        if (IsTimerOn) _timer.Pause(TimerClock());
        _timerTick?.Stop();
        if (_timerTick is not null) _timerTick.Tick -= RefreshTimerText;
        _timerTick = null;
        StoreTime();
        PropertyChanged -= SwitchTimerPart;
    }
}

/// <summary>One section's time on the Summary tab.</summary>
public sealed record SectionTime(string Section, string Time);
