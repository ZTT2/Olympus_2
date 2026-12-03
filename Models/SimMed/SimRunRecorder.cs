using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.SimMed;

/// <summary>
/// Records a sim run while it goes (D152): from <see cref="Start"/> it samples the patient's vitals and rhythm once a second
/// (<see cref="Sample"/>), and <see cref="Finish"/> makes the <see cref="SimRunRecord"/> to save: the events since the start
/// with their times counted from it, the trend, the patient as it was at the start and the scenario started during the run
/// (a snapshot). The engine's clock keeps going across runs; a run is a window on it.
/// </summary>
public sealed class SimRunRecorder(Func<DateTime>? utcNow = null)
{
    private readonly Func<DateTime> _now = utcNow ?? (() => DateTime.UtcNow);

    public DateTime StartedAt { get; private set; }

    /// <summary>The engine's seconds when the run started.</summary>
    public double StartSeconds { get; private set; }

    public SimPatient PatientAtStart { get; private set; } = SimPatient.Default;

    public SimTrend Trend { get; private set; } = new();

    private double _lastSample = double.NegativeInfinity;

    /// <summary>Starts a new run at the engine's current time (the previous one, saved or not, is forgotten).</summary>
    public void Start(PatientPhysiology physiology)
    {
        StartedAt = _now();
        StartSeconds = physiology.Seconds;
        PatientAtStart = physiology.Patient;
        Trend = new SimTrend();
        _lastSample = double.NegativeInfinity;
        Sample(physiology);
    }

    /// <summary>Adds a sample when a second has passed since the last one. Call it as often as you like.</summary>
    public void Sample(PatientPhysiology physiology)
    {
        if (physiology.Seconds - _lastSample < 1) return;
        _lastSample = physiology.Seconds;
        Trend.Add(physiology.Seconds - StartSeconds, physiology.Current, physiology.Rhythm);
    }

    /// <summary>Seconds the run has lasted.</summary>
    public double Duration(PatientPhysiology physiology) => Math.Max(0, physiology.Seconds - StartSeconds);

    /// <summary>The events of this run, timed from its start.</summary>
    public IReadOnlyList<SimEvent> Events(PatientPhysiology physiology) =>
        physiology.Events.Where(e => e.Seconds >= StartSeconds).Select(e => e with { Seconds = e.Seconds - StartSeconds }).ToList();

    /// <summary>The run to save: everything recorded so far, with no id (a new row) and the given scenario row, if any.</summary>
    public SimRunRecord Finish(PatientPhysiology physiology, int? savedScenarioId = null)
    {
        var scenario = physiology.Scenario is { } run && run.StartedAt >= StartSeconds ? run.Scenario : null;
        return new SimRunRecord
        {
            Scenario = scenario,
            ScenarioName = scenario?.Name,
            ScenarioId = scenario is null ? null : savedScenarioId,
            Patient = PatientAtStart,
            Events = [.. Events(physiology)],
            Trend = Trend,
            StartedAt = StartedAt,
            EndedAt = _now(),
            DurationSeconds = Math.Round(Duration(physiology), 1),
        };
    }
}
