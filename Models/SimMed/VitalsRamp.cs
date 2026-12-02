using System;
using System.Globalization;

namespace Olympus_2.Models.SimMed;

/// <summary>
/// A transition on the Sim Med patient monitor: the vitals move in a straight line from <see cref="From"/> to
/// <see cref="To"/> over <see cref="Seconds"/> (0 = at once).
/// </summary>
public sealed record VitalsRamp(PatientVitals From, PatientVitals To, double Seconds)
{
    /// <summary>A ramp that is already at <paramref name="vitals"/>.</summary>
    public static VitalsRamp At(PatientVitals vitals) => new(vitals, vitals, 0);

    /// <summary>The vitals <paramref name="elapsedSeconds"/> into the ramp.</summary>
    public PatientVitals ValueAt(double elapsedSeconds) =>
        IsDoneAt(elapsedSeconds) ? To : PatientVitals.Blend(From, To, elapsedSeconds / Seconds);

    /// <summary>True once the ramp has reached <see cref="To"/>.</summary>
    public bool IsDoneAt(double elapsedSeconds) => Seconds <= 0 || elapsedSeconds >= Seconds;
}

/// <summary>
/// A choice of how quickly the patient monitor moves to new vitals (instructor console, "Transition"): the built-in
/// steps from Instant to 10 min, or a custom duration.
/// </summary>
public sealed record VitalsTransition(string Name, double Seconds)
{
    /// <summary>The longest custom transition, 2 hours.</summary>
    public const double MaxSeconds = 7200;

    public static readonly VitalsTransition Instant = new("Instant", 0);
    public static readonly VitalsTransition TenSeconds = new("Over 10 s", 10);
    public static readonly VitalsTransition HalfMinute = new("Over 30 s", 30);
    public static readonly VitalsTransition OneMinute = new("Over 1 min", 60);
    public static readonly VitalsTransition TwoMinutes = new("Over 2 min", 120);
    public static readonly VitalsTransition FiveMinutes = new("Over 5 min", 300);
    public static readonly VitalsTransition TenMinutes = new("Over 10 min", 600);

    public static readonly VitalsTransition[] All = [Instant, TenSeconds, HalfMinute, OneMinute, TwoMinutes, FiveMinutes, TenMinutes];

    /// <summary>A transition of any length ("Over 45 s", "Over 1.5 min"), clamped to 0 – 2 h.</summary>
    public static VitalsTransition Custom(double seconds)
    {
        var s = Math.Clamp(double.IsFinite(seconds) ? seconds : 0, 0, MaxSeconds);
        foreach (var t in All) if (t.Seconds == s) return t;
        return new VitalsTransition(Label(s), s);
    }

    /// <summary>"Over 45 s", "Over 1.5 min", "Over 1 h 30 min".</summary>
    public static string Label(double seconds)
    {
        if (seconds <= 0) return "Instant";
        var c = CultureInfo.CurrentCulture;
        if (seconds < 60) return $"Over {seconds.ToString("0.#", c)} s";
        if (seconds < 3600) return $"Over {(seconds / 60).ToString("0.#", c)} min";
        var h = (int)(seconds / 3600);
        var m = (int)Math.Round((seconds - h * 3600) / 60);
        return m == 0 ? $"Over {h} h" : $"Over {h} h {m} min";
    }

    public override string ToString() => Name;
}
