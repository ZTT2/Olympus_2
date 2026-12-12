using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.SimMed;

/// <summary>
/// A scenario being run: which phase the patient is in, when it started, every phase visited so far, and the review of
/// the expected actions. Owned by <see cref="PatientPhysiology"/>, which moves it on.
/// </summary>
public sealed class ScenarioRun
{
    private readonly List<(int Phase, double Start, double? End)> _visits = [];

    internal ScenarioRun(Scenario scenario, double startedAt)
    {
        Scenario = scenario;
        StartedAt = startedAt;
    }

    public Scenario Scenario { get; }
    public double StartedAt { get; }
    public int PhaseIndex { get; private set; } = -1;
    public double PhaseStartedAt { get; private set; }
    public ScenarioPhase Phase => Scenario.Phases[PhaseIndex];

    /// <summary>Every phase visited, in order, with when it started and ended (null while current).</summary>
    public IReadOnlyList<(int Phase, double Start, double? End)> Visits => _visits;

    internal void Enter(int phase, double now)
    {
        if (_visits.Count > 0) _visits[^1] = (_visits[^1].Phase, _visits[^1].Start, now);
        PhaseIndex = phase;
        PhaseStartedAt = now;
        _visits.Add((phase, now, null));
    }

    /// <summary>The phase a time trigger will move to, and in how many seconds; null when no timed trigger is set.</summary>
    public (string PhaseName, double InSeconds)? NextTimedTrigger(double now)
    {
        var t = Phase.Triggers.Where(t => t.Kind == PhaseTriggerKind.AfterSeconds).OrderBy(t => t.Seconds).FirstOrDefault();
        return t is null ? null : (Scenario.Phases[t.GoTo].Name, Math.Max(0, PhaseStartedAt + TriggerSeconds(t) - now));
    }

    /// <summary>
    /// The difficulty's deterioration factor (SMD.12): a timed trigger fires after its seconds divided by it (Hard sooner,
    /// Gentle later). Set by <see cref="PatientPhysiology.Difficulty"/>.
    /// </summary>
    public double Deterioration { get; internal set; } = 1;

    /// <summary>Seconds after the phase start that a timed trigger fires, at this run's difficulty.</summary>
    public double TriggerSeconds(PhaseTrigger t) => t.Seconds / (Deterioration > 0 ? Deterioration : 1);

    /// <summary>
    /// The expected actions of every phase visited: met (done in time), late (done after its time, or still not done
    /// past its time in the current phase), missed (not done before the phase ended) or due.
    /// </summary>
    public IReadOnlyList<ExpectationResult> Expectations(double now, Func<string, double?> firstDone)
    {
        var results = new List<ExpectationResult>();
        foreach (var (phase, start, end) in _visits)
        {
            var p = Scenario.Phases[phase];
            foreach (var e in p.Expected)
            {
                var done = firstDone(e.ActionKey);
                var deadline = start + e.BySeconds;
                var state = done is { } d
                    ? d <= deadline ? ExpectationState.Met : ExpectationState.Late
                    : end is not null ? ExpectationState.Missed
                    : now > deadline ? ExpectationState.Late : ExpectationState.Due;
                results.Add(new(phase, p.Name, e.ActionKey, SimActions.Name(e.ActionKey), e.BySeconds, state, done));
            }
        }
        return results;
    }
}

/// <summary>Something set to happen to the patient later ("in 2 min: VT").</summary>
public sealed record ScheduledStep(double At, string Label, Action<PatientPhysiology> Run);

/// <summary>Vitals a scenario phase asks the patient monitor to move to, over <see cref="Seconds"/>.</summary>
public sealed record VitalsRequest(VitalsPatch Patch, double Seconds);
