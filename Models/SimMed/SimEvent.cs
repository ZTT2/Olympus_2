namespace Olympus_2.Models.SimMed;

/// <summary>What kind of thing a Sim Med event records.</summary>
public enum SimEventKind
{
    /// <summary>Something the instructor or a scenario did, or the patient's state.</summary>
    Note,
    /// <summary>Worth the instructor's attention (a large dose, ST changes).</summary>
    Warning,
    /// <summary>Danger: arrest rhythm, a new complication, uncontrolled bleeding.</summary>
    Danger,
    /// <summary>The team examined an ABCDE finding (the value they found is recorded).</summary>
    Assessed,
    /// <summary>A decision the team made, in their words.</summary>
    TeamDecision,
}

/// <summary>The lane an event goes in on the score and in the review.</summary>
public enum SimEventLane { Phase, A, B, C, D, E, Drugs, Bleeding, Decisions, Other }

/// <summary>The vitals at the moment of an event (for the review).</summary>
public sealed record VitalsSnapshot(int HeartRate, int Systolic, int Diastolic, int SpO2, int RespiratoryRate)
{
    public static VitalsSnapshot Of(PatientVitals v) => new(v.HeartRate, v.ArtSystolic, v.ArtDiastolic, v.SpO2, v.RespiratoryRate);

    public override string ToString() => $"HR {HeartRate}, BP {Systolic}/{Diastolic}, SpO2 {SpO2}, RR {RespiratoryRate}";
}

/// <summary>
/// One entry of a sim run's event log: when (seconds into the run), what, its kind and lane, the action key it fulfils
/// (for scenarios and the review; null when none) and the vitals at that moment.
/// </summary>
public sealed record SimEvent(
    double Seconds,
    string Text,
    SimEventKind Kind,
    SimEventLane Lane,
    VitalsSnapshot Vitals,
    string? ActionKey = null);

/// <summary>Lane helpers.</summary>
public static class SimEventLanes
{
    public static SimEventLane Of(AbcdeLetter letter) => letter switch
    {
        AbcdeLetter.A => SimEventLane.A,
        AbcdeLetter.B => SimEventLane.B,
        AbcdeLetter.C => SimEventLane.C,
        AbcdeLetter.D => SimEventLane.D,
        _ => SimEventLane.E,
    };
}
