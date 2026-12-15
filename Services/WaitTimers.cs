using System;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Olympus_2.Services;

/// <summary>One named countdown (Q56): a wait during a test, such as a film's development or a chamber warming up.</summary>
public sealed partial class WaitTimer : ObservableObject
{
    internal WaitTimer(int id, string name, TimeSpan total, DateTime endsAt)
    {
        Id = id;
        Name = name;
        Total = total;
        EndsAt = endsAt;
        Remaining = total;
    }

    public int Id { get; }
    public string Name { get; }
    public TimeSpan Total { get; }
    public DateTime EndsAt { get; }

    /// <summary>Time left; zero once it has finished.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(Text), nameof(Progress))] private TimeSpan _remaining;

    /// <summary>True from the moment the countdown reached zero until the chip is dismissed.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(Text))] private bool _isDone;

    /// <summary>"1:23" while counting (hours as "1:02:03"), "Done" when finished.</summary>
    public string Text => IsDone ? "Done" : WaitDuration.Format(Remaining);

    /// <summary>The share of the wait that has passed, 0 to 1.</summary>
    public double Progress => Total <= TimeSpan.Zero ? 1 : Math.Clamp(1 - Remaining / Total, 0, 1);

}

/// <summary>
/// The app-wide wait timers (Q56). They live here, not in a page or dialog, so they keep running when the user goes to another page
/// or closes the testing dialog. A small chip in the shell shows each one; when one ends, <see cref="Finished"/> is raised, a notice
/// goes through <see cref="UserNotices"/> (a toast on whatever page is open) and a soft chime plays through <see cref="WavPlayer"/>.
/// Time comes from an injected clock, so tests tick it by hand (<see cref="Tick"/>); the running app ticks it each second on the UI thread.
/// </summary>
public sealed class WaitTimers
{
    /// <summary>Most timers running at once.</summary>
    public const int MaxTimers = 8;

    private readonly Func<DateTime> _clock;
    private readonly Action<WaitTimer> _announce;
    private DispatcherTimer? _pump;
    private int _nextId = 1;

    public WaitTimers(Func<DateTime>? clock = null, Action<WaitTimer>? announce = null)
    {
        _clock = clock ?? (() => DateTime.UtcNow);
        _announce = announce ?? Announce;
    }

    /// <summary>The timers of the running app.</summary>
    public static WaitTimers Current { get; } = new();

    /// <summary>The running and just-finished timers, in the order they were started. Change it on the UI thread only.</summary>
    public ObservableCollection<WaitTimer> Timers { get; } = new();

    /// <summary>Raised when a timer reaches zero.</summary>
    public event Action<WaitTimer>? Finished;

    /// <summary>
    /// Starts a countdown of <paramref name="duration"/>. A blank name becomes "Timer". Returns null (and starts nothing) for a zero or
    /// negative duration, more than 24 hours, or when <see cref="MaxTimers"/> are already there.
    /// </summary>
    public WaitTimer? Start(string? name, TimeSpan duration)
    {
        if (duration <= TimeSpan.Zero || duration > TimeSpan.FromHours(24) || Timers.Count >= MaxTimers) return null;
        var timer = new WaitTimer(_nextId++, string.IsNullOrWhiteSpace(name) ? "Timer" : name.Trim(), duration, _clock() + duration);
        Timers.Add(timer);
        EnsurePump();
        return timer;
    }

    /// <summary>Removes a timer (cancels it while counting, dismisses its chip once done).</summary>
    public void Remove(WaitTimer timer)
    {
        Timers.Remove(timer);
        if (Timers.All(t => t.IsDone)) _pump?.Stop();
    }

    /// <summary>Updates every timer from the clock; one that has reached zero is marked done and announced once.</summary>
    public void Tick()
    {
        var now = _clock();
        foreach (var timer in Timers.Where(t => !t.IsDone).ToList())
        {
            var left = timer.EndsAt - now;
            if (left > TimeSpan.Zero)
            {
                // Whole seconds, rounded up, so "0:00" is only ever shown with "Done".
                timer.Remaining = TimeSpan.FromSeconds(Math.Ceiling(left.TotalSeconds));
                continue;
            }

            timer.Remaining = TimeSpan.Zero;
            timer.IsDone = true;
            _announce(timer);
            Finished?.Invoke(timer);
        }

        if (Timers.All(t => t.IsDone)) _pump?.Stop();
    }

    // The running app ticks on the UI thread; without a UI thread (tests) nothing ticks by itself.
    private void EnsurePump()
    {
        if (!Dispatcher.UIThread.CheckAccess()) return;
        _pump ??= CreatePump();
        if (!_pump.IsEnabled) _pump.Start();
    }

    private DispatcherTimer CreatePump()
    {
        var pump = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        pump.Tick += (_, _) => Tick();
        return pump;
    }

    private static void Announce(WaitTimer timer)
    {
        UserNotices.Info($"{timer.Name}: time is up", $"The {WaitDuration.Words(timer.Total)} wait has ended.");
        WaitTimerChime.Play();
    }
}

/// <summary>Typed wait lengths ("90", "2m", "1:30", "45s", "1.5 min", "1h") and how they are shown. Pure.</summary>
public static partial class WaitDuration
{
    [GeneratedRegex(@"^(?<n>\d+(?:[.,]\d+)?)\s*(?<u>s|sec|secs|seconds?|m|min|mins|minutes?|h|hr|hrs|hours?)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Plain();

    [GeneratedRegex(@"^(?<a>\d{1,3}):(?<b>\d{2})(?::(?<c>\d{2}))?$", RegexOptions.CultureInvariant)]
    private static partial Regex Clock();

    /// <summary>
    /// Reads a wait length: a bare number is minutes ("5"), with a unit "45s", "2 min", "1.5h"; "1:30" is one minute thirty seconds and
    /// "1:02:03" one hour two minutes three seconds. Null when it is not a length or is zero.
    /// </summary>
    public static TimeSpan? TryParse(string? text)
    {
        var typed = (text ?? "").Trim();
        if (Clock().Match(typed) is { Success: true } c)
        {
            var a = int.Parse(c.Groups["a"].Value, CultureInfo.InvariantCulture);
            var b = int.Parse(c.Groups["b"].Value, CultureInfo.InvariantCulture);
            if (b > 59) return null;
            if (!c.Groups["c"].Success) return Positive(TimeSpan.FromSeconds(a * 60 + b));
            var s = int.Parse(c.Groups["c"].Value, CultureInfo.InvariantCulture);
            return s > 59 ? null : Positive(TimeSpan.FromSeconds(a * 3600 + b * 60 + s));
        }

        if (Plain().Match(typed) is not { Success: true } m) return null;
        var number = double.Parse(m.Groups["n"].Value.Replace(',', '.'), CultureInfo.InvariantCulture);
        var unit = m.Groups["u"].Value.ToLowerInvariant();
        var seconds = unit switch
        {
            "" or "m" or "min" or "mins" or "minute" or "minutes" => number * 60,
            "h" or "hr" or "hrs" or "hour" or "hours" => number * 3600,
            _ => number,
        };
        return Positive(TimeSpan.FromSeconds(Math.Round(seconds)));
    }

    private static TimeSpan? Positive(TimeSpan span) => span > TimeSpan.Zero ? span : null;

    /// <summary>"1:23" for under an hour, "1:02:03" from an hour.</summary>
    public static string Format(TimeSpan span)
    {
        var total = (int)Math.Max(0, Math.Ceiling(span.TotalSeconds));
        return total >= 3600
            ? $"{total / 3600}:{total % 3600 / 60:00}:{total % 60:00}"
            : $"{total / 60}:{total % 60:00}";
    }

    /// <summary>"2 minute", "90 second", "1 hour": a length in words for a notice ("The 2 minute wait has ended.").</summary>
    public static string Words(TimeSpan span)
    {
        var seconds = (int)Math.Round(span.TotalSeconds);
        if (seconds % 3600 == 0) return $"{seconds / 3600} hour";
        if (seconds % 60 == 0) return $"{seconds / 60} minute";
        return seconds < 60 ? $"{seconds} second" : $"{Format(span)}";
    }
}

/// <summary>The soft two-note chime of a finished wait timer, made on this computer and played through <see cref="WavPlayer"/>; a failure is logged once.</summary>
public static class WaitTimerChime
{
    public const int SampleRate = 22050;
    private static int _playing;
    private static bool _failed;

    /// <summary>Two rising notes (E5, then A5) with a soft fade, mono in −1…1.</summary>
    public static float[] Samples()
    {
        double[] notes = [659.25, 880.0];
        const double Length = 0.35, Gap = 0.05;
        var samples = new float[(int)(notes.Length * (Length + Gap) * SampleRate)];
        for (var n = 0; n < notes.Length; n++)
        {
            var start = (int)(n * (Length + Gap) * SampleRate);
            var count = (int)(Length * SampleRate);
            for (var s = 0; s < count; s++)
            {
                var fade = Math.Min(1.0, Math.Min(s, count - s) / (0.03 * SampleRate));
                var decay = 1 - 0.6 * s / count;
                samples[start + s] = (float)(0.3 * fade * decay * Math.Sin(2 * Math.PI * notes[n] * s / SampleRate));
            }
        }

        return samples;
    }

    /// <summary>Plays the chime in the background unless one is still playing; never throws.</summary>
    public static void Play()
    {
        if (_failed || Interlocked.Exchange(ref _playing, 1) == 1) return;
        _ = Task.Run(async () =>
        {
            try
            {
                await WavPlayer.PlayAsync(Samples(), SampleRate, CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception e)
            {
                _failed = true;
                LogService.Warn("Wait timer chime failed; timers show on screen only", e);
            }
            finally
            {
                Interlocked.Exchange(ref _playing, 0);
            }
        });
    }
}
