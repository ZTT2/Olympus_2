namespace Olympus_2.Models.SimMed;

/// <summary>
/// The engine's teaching parts: the difficulty (SMD.12) and events the console records for the team's work outside the
/// patient's body (released answers, lab orders, the 12-lead, screening, handover, alarms, teaching notes).
/// </summary>
public sealed partial class PatientPhysiology
{
    private SimDifficulty _difficulty = SimDifficulty.Standard;

    /// <summary>
    /// How hard the run is (SMD.12): bleeding, complications and timed phase changes run faster on Hard and slower on Gentle;
    /// drugs act less strongly on Hard and more strongly on Gentle. A scenario start sets it; the instructor can change it live.
    /// </summary>
    public SimDifficulty Difficulty
    {
        get => _difficulty;
        set
        {
            if (_difficulty == value) return;
            _difficulty = value;
            if (Scenario is { } run) run.Deterioration = SimDifficulties.Deterioration(value);
            Log($"Difficulty: {value}");
        }
    }

    /// <summary>
    /// Logs an event the console records (an answer released, a lab result, the 12-lead, a screening answer, the handover, an
    /// alarm, a teaching note). With an action key, it counts as the team doing that action: expectations and triggers see it.
    /// </summary>
    public void Record(string text, SimEventKind kind = SimEventKind.Note, SimEventLane lane = SimEventLane.Other, string? actionKey = null)
    {
        Log(text, kind, lane, actionKey);
        if (actionKey is not null) Acted(actionKey);
    }
}
