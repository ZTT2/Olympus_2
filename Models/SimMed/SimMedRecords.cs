using System;
using System.Collections.Generic;

namespace Olympus_2.Models.SimMed;

/// <summary>Who made a stored Sim Med row and when: the owner decides who may change and delete it (<see cref="SimMedAccess"/>).</summary>
public abstract class SimMedOwned
{
    public int Id { get; set; }
    public string? Uid { get; set; }
    public int OwnerUserId { get; set; }

    /// <summary>The owner's display name, read with the row (empty when the account is gone).</summary>
    public string OwnerName { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; }
    public DateTime ModifiedAt { get; set; }
}

/// <summary>A saved scenario (<c>SimMedScenarios</c>).</summary>
public sealed class SavedScenario : SimMedOwned
{
    public Scenario Scenario { get; set; } = BuiltInScenarios.All[0];
    public string Name => Scenario.Name;
}

/// <summary>A saved drug (<c>SimMedDrugs</c>); its key starts with <see cref="SimDrugs.CustomPrefix"/>.</summary>
public sealed class SavedDrug : SimMedOwned
{
    public required SimDrug Drug { get; set; }
}

/// <summary>A saved comorbidity (<c>SimMedComorbidities</c>).</summary>
public sealed class SavedComorbidity : SimMedOwned
{
    public required CustomComorbidity Comorbidity { get; set; }
}

/// <summary>One person on a sim run: an Olympus account when they have one (<see cref="UserId"/>), else a typed name; with a role.</summary>
public sealed record SimRunTrainee(int? UserId, string? Name, string? Role)
{
    /// <summary>The account's name for a linked person (filled when read), else the typed name.</summary>
    public string DisplayName { get; init; } = Name ?? string.Empty;
}

/// <summary>
/// The vitals every second of a run, with the rhythm (D152): one list per value, so a 30 minute run is a few tens of KB.
/// Written by <see cref="Add"/> while the run goes; read back for the review and the CSV.
/// </summary>
public sealed class SimTrend
{
    public List<double> T { get; set; } = [];
    public List<int> Hr { get; set; } = [];
    public List<int> Sys { get; set; } = [];
    public List<int> Dia { get; set; } = [];
    public List<int> SpO2 { get; set; } = [];
    public List<int> Rr { get; set; } = [];
    public List<int> EtCo2 { get; set; } = [];
    public List<double> Temp { get; set; } = [];
    public List<string> Rhythm { get; set; } = [];

    public int Count => T.Count;

    public void Add(double seconds, PatientVitals v, CardiacRhythm rhythm)
    {
        T.Add(Math.Round(seconds, 1));
        Hr.Add(v.HeartRate);
        Sys.Add(v.ArtSystolic);
        Dia.Add(v.ArtDiastolic);
        SpO2.Add(v.SpO2);
        Rr.Add(v.RespiratoryRate);
        EtCo2.Add(v.EtCo2);
        Temp.Add(Math.Round(v.Temperature, 1));
        Rhythm.Add(rhythm.ToString());
    }
}

/// <summary>
/// A finished sim run (<c>SimMedRuns</c>): the scenario as it was run (a snapshot; null for a run without one), the patient
/// at the start, every event with its vitals, the 1 s trend with the rhythm, and the people on it.
/// </summary>
public sealed class SimRunRecord : SimMedOwned
{
    public int? ScenarioId { get; set; }
    public string? ScenarioName { get; set; }
    public Scenario? Scenario { get; set; }
    public SimPatient Patient { get; set; } = SimPatient.Default;
    public List<SimEvent> Events { get; set; } = [];
    public SimTrend Trend { get; set; } = new();
    public string? TeamLabel { get; set; }
    public string? Notes { get; set; }
    public DateTime StartedAt { get; set; }
    public DateTime EndedAt { get; set; }
    public double DurationSeconds { get; set; }
    public List<SimRunTrainee> Trainees { get; set; } = [];

    /// <summary>For lists: the scenario name or "Free run".</summary>
    public string Title => string.IsNullOrWhiteSpace(ScenarioName) ? "Free run" : ScenarioName!;
}
