using System;

namespace Olympus_2.Models.Simulation;

/// <summary>
/// A debouncer for a Draft simulated study's autosave: every change replaces the pending value and restarts the wait;
/// the value is saved once nothing has changed for <see cref="Delay"/>. Pure: it keeps no timer and no thread; the owner
/// calls <see cref="Tick"/> from its own timer (or a test with a fake clock), and <see cref="Flush"/> when the screen is
/// left or the study is acquired, so nothing typed is lost. The save itself (<see cref="SimulationManager.SaveDraft"/>)
/// is not audited.
/// </summary>
/// <typeparam name="T">What is saved, e.g. a <see cref="SimulatedStudy"/> snapshot.</typeparam>
public sealed class DraftAutosave<T> where T : class
{
    /// <summary>The wait after the last change before the Draft is saved (phantom-simulation plan, step 4.2b: 1 s).</summary>
    public static readonly TimeSpan DefaultDelay = TimeSpan.FromSeconds(1);

    private readonly Func<T, bool> _save;
    private readonly Func<DateTime> _clock;
    private T? _pending;
    private T? _failed;
    private DateTime _dueAt;

    /// <summary>Creates the debouncer; <paramref name="clock"/> defaults to <see cref="DateTime.UtcNow"/>.</summary>
    public DraftAutosave(Action<T> save, TimeSpan? delay = null, Func<DateTime>? clock = null)
        : this(Wrap(save), delay, clock)
    {
    }

    private DraftAutosave(Func<T, bool> save, TimeSpan? delay, Func<DateTime>? clock)
    {
        _save = save ?? throw new ArgumentNullException(nameof(save));
        Delay = delay ?? DefaultDelay;
        if (Delay < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(delay), "The delay can't be negative.");
        _clock = clock ?? (() => DateTime.UtcNow);
    }

    /// <summary>
    /// Creates the debouncer for an owner whose save reports failure (returns false) instead of throwing: the failed value is
    /// kept, a tick does not repeat it, and <see cref="Flush"/> tries it once more.
    /// </summary>
    public static DraftAutosave<T> Reporting(Func<T, bool> save, TimeSpan? delay = null, Func<DateTime>? clock = null) => new(save, delay, clock);

    private static Func<T, bool> Wrap(Action<T> save)
    {
        ArgumentNullException.ThrowIfNull(save);
        return value => { save(value); return true; };
    }

    public TimeSpan Delay { get; }

    /// <summary>True while a change waits to be saved.</summary>
    public bool HasPending => _pending is not null;

    /// <summary>True when the last save failed and nothing newer has changed since; <see cref="Flush"/> retries it.</summary>
    public bool HasFailed => _failed is not null;

    /// <summary>A change: <paramref name="value"/> replaces any pending value and the wait starts again.</summary>
    public void Changed(T value)
    {
        _pending = value ?? throw new ArgumentNullException(nameof(value));
        _failed = null;
        _dueAt = _clock() + Delay;
    }

    /// <summary>Saves the pending value when the wait has passed; returns true when it saved.</summary>
    public bool Tick() => HasPending && _clock() >= _dueAt && Save();

    /// <summary>Saves the pending value now, whatever the wait (or retries a failed one once); returns true when there was one.</summary>
    public bool Flush()
    {
        if (!HasPending && _failed is { } failed) _pending = failed;
        return HasPending && Save();
    }

    /// <summary>Forgets the pending and the failed value without saving them (the Draft was deleted).</summary>
    public void Cancel()
    {
        _pending = null;
        _failed = null;
    }

    /// <summary>
    /// Clears the pending value before saving, so a save that throws or fails doesn't repeat on every tick; the owner shows
    /// the error, a failed value waits for <see cref="Flush"/>, and the next change starts a new wait.
    /// </summary>
    private bool Save()
    {
        var value = _pending!;
        _pending = null;
        _failed = value;
        if (_save(value)) _failed = null;
        return true;
    }
}
