using System;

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

/// <summary>A choice of how quickly the patient monitor moves to new vitals (instructor console, "Transition").</summary>
public sealed record VitalsTransition(string Name, double Seconds)
{
    public static readonly VitalsTransition Instant = new("Instant", 0);
    public static readonly VitalsTransition HalfMinute = new("Over 30 s", 30);
    public static readonly VitalsTransition TwoMinutes = new("Over 2 min", 120);

    public static readonly VitalsTransition[] All = [Instant, HalfMinute, TwoMinutes];

    public override string ToString() => Name;
}
