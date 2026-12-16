using System;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Olympus_2.ViewModels;

/// <summary>
/// The header clock: today's date and the time in the shell's header, in the culture of this computer (short weekday, month
/// and day, short time), with the full date in its tooltip. It reads the time again on the minute: its timer (a dispatcher
/// timer in the app, a fake in tests) waits until just after the next whole minute each time, so it never polls.
/// </summary>
public sealed partial class HeaderClockViewModel : ObservableObject
{
    /// <summary>Waited past the whole minute, so a tick that comes a little early still shows the new minute.</summary>
    internal static readonly TimeSpan PastTheMinute = TimeSpan.FromMilliseconds(250);

    private readonly TimeProvider _time;
    private IDraftTimer? _timer;

    [ObservableProperty] private string _dateText = string.Empty;
    [ObservableProperty] private string _timeText = string.Empty;
    [ObservableProperty] private string _toolTip = string.Empty;

    /// <summary>
    /// The widest time of day in this culture's short time (10:58 PM, 22:58): the view keeps the clock this wide, so the header
    /// around it does not move when the minutes change.
    /// </summary>
    public string WidestTimeText { get; } = new DateTime(2000, 1, 1, 22, 58, 0).ToString("t", CultureInfo.CurrentCulture);

    /// <summary>The same late in the morning (10:58 AM, 10:58): with <see cref="WidestTimeText"/>, the widest the clock gets.</summary>
    public string WidestMorningTimeText { get; } = new DateTime(2000, 1, 1, 10, 58, 0).ToString("t", CultureInfo.CurrentCulture);

    /// <summary>Creates the clock on the system time.</summary>
    public HeaderClockViewModel() : this(TimeProvider.System) { }

    /// <summary>Creates the clock on the given time (tests use a hand-set one).</summary>
    internal HeaderClockViewModel(TimeProvider time)
    {
        _time = time;
        Refresh();
    }

    /// <summary>
    /// Starts the clock on the given timer: each tick reads the time and waits for the next whole minute. A second timer is ignored
    /// until the first is taken away (<see cref="DetachTimer"/>).
    /// </summary>
    public void AttachTimer(IDraftTimer timer)
    {
        ArgumentNullException.ThrowIfNull(timer);
        if (_timer is not null) return;
        _timer = timer;
        timer.Tick += OnTick;
        Refresh();   // the shell may have been off screen for a while
        timer.Start(DelayToNextMinute());
    }

    /// <summary>The view that gave <paramref name="timer"/> left the window: the clock stops until a view attaches a timer again.</summary>
    public void DetachTimer(IDraftTimer timer)
    {
        if (!ReferenceEquals(_timer, timer)) return;
        _timer = null;
        timer.Tick -= OnTick;
        timer.Stop();
    }

    private void OnTick()
    {
        Refresh();
        _timer?.Start(DelayToNextMinute());
    }

    /// <summary>How long until just after the next whole minute of local time.</summary>
    internal TimeSpan DelayToNextMinute()
    {
        var now = _time.GetLocalNow();
        var intoMinute = TimeSpan.FromTicks(now.TimeOfDay.Ticks % TimeSpan.TicksPerMinute);
        return TimeSpan.FromMinutes(1) - intoMinute + PastTheMinute;
    }

    /// <summary>Reads the time and sets the date, time and tooltip text.</summary>
    internal void Refresh()
    {
        var now = _time.GetLocalNow().DateTime;
        var culture = CultureInfo.CurrentCulture;
        DateText = $"{now.ToString("ddd", culture)} {now.ToString(MonthDayPattern(culture), culture)}";
        TimeText = now.ToString("t", culture);
        ToolTip = $"{now.ToString("D", culture)}, {now.ToString("t", culture)}";
    }

    /// <summary>The culture's month and day without the year, e.g. "December 11" (en-US) or "11 December" (en-GB), as "MMM d" or "d MMM".</summary>
    private static string MonthDayPattern(CultureInfo culture) =>
        culture.DateTimeFormat.MonthDayPattern.Replace("MMMM", "MMM", StringComparison.Ordinal);
}
