using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.SimMed;

/// <summary>
/// An ABCDE finding: what the team finds when it examines one thing (Assess, ABCDE rail). The instructor sets the
/// value; <see cref="Options"/> lists the usual ones, the first being normal.
/// </summary>
public sealed record AbcdeFindingInfo(string Key, AbcdeLetter Letter, string Label, IReadOnlyList<string> Options)
{
    public string Normal => Options[0];
}

public static class AbcdeFindings
{
    public static readonly IReadOnlyList<AbcdeFindingInfo> All =
    [
        new("airway", AbcdeLetter.A, "Airway", ["Patent", "Snoring", "Gurgling", "Stridor", "Obstructed, stridor", "Secured (ETT)"]),
        new("breath", AbcdeLetter.B, "Breath sounds", ["Clear", "Wheeze", "Crackles", "Absent right", "Absent left", "Dull left base"]),
        new("work", AbcdeLetter.B, "Work of breathing", ["Normal", "Increased", "Agonal", "None"]),
        new("trachea", AbcdeLetter.B, "Trachea", ["Midline", "Deviated left", "Deviated right"]),
        new("cap", AbcdeLetter.C, "Capillary refill", ["Under 2 s", "3 s", "Over 4 s"]),
        new("pulses", AbcdeLetter.C, "Pulses", ["Strong, regular", "Weak, thready", "Irregular", "Absent"]),
        new("jvp", AbcdeLetter.C, "JVP", ["Normal", "Raised", "Flat"]),
        new("abdomen", AbcdeLetter.C, "Abdomen", ["Soft, non-tender", "Tender right upper quadrant", "Tender left upper quadrant", "Distended, tender", "Rigid, guarding"]),
        new("gcs", AbcdeLetter.D, "GCS", ["15", "14", "13", "11", "10", "9", "7", "3"]),
        new("pupils", AbcdeLetter.D, "Pupils", ["Equal, reactive", "Left blown", "Right blown", "Pinpoint", "Equal, sluggish"]),
        new("glucose", AbcdeLetter.D, "Glucose", ["5.6 mmol/L", "1.9 mmol/L", "24 mmol/L"]),
        new("motor", AbcdeLetter.D, "Motor", ["Moves all four", "Right weakness", "Left weakness", "None"]),
        new("skin", AbcdeLetter.E, "Skin", ["Normal", "Pale, cool", "Warm, flushed", "Urticaria", "Sweaty", "Cold, mottled", "Hot, dry", "Hot, rigid jaw"]),
        new("wounds", AbcdeLetter.E, "Wounds", ["None found", "Left thigh laceration", "Right forearm laceration", "Scalp laceration", "Pelvic instability", "Right groin wound"]),
    ];

    /// <summary>Findings the engine keeps in step with the physiology until the instructor sets them.</summary>
    public static readonly IReadOnlySet<string> Automatic = new HashSet<string> { "cap", "pulses" };

    private static readonly Dictionary<string, AbcdeFindingInfo> ByKey = All.ToDictionary(f => f.Key);

    public static AbcdeFindingInfo? Find(string key) => ByKey.GetValueOrDefault(key);
}

/// <summary>
/// The patient's ABCDE findings now: every finding's value, and which ones still follow the physiology. Values outside
/// a finding's options are allowed (the instructor's own words).
/// </summary>
public sealed class AbcdeFindingValues
{
    private readonly Dictionary<string, string> _values = AbcdeFindings.All.ToDictionary(f => f.Key, f => f.Normal);
    private readonly HashSet<string> _automatic = new(AbcdeFindings.Automatic);

    public string this[string key] => _values.TryGetValue(key, out var v) ? v : "";

    public IReadOnlyDictionary<string, string> All => _values;

    public bool IsAutomatic(string key) => _automatic.Contains(key);

    /// <summary>Sets a finding (instructor or complication); it stops following the physiology.</summary>
    public void Set(string key, string value)
    {
        if (AbcdeFindings.Find(key) is null) throw new ArgumentException($"Unknown ABCDE finding '{key}'.", nameof(key));
        _values[key] = value;
        _automatic.Remove(key);
    }

    /// <summary>Lets an automatic finding follow the physiology again.</summary>
    public void Follow(string key)
    {
        if (AbcdeFindings.Automatic.Contains(key)) _automatic.Add(key);
    }

    /// <summary>Updates the automatic findings from the vitals and rhythm.</summary>
    internal void Track(PatientVitals v, RhythmInfo rhythm)
    {
        if (_automatic.Contains("cap"))
            _values["cap"] = v.ArtSystolic < 80 ? "Over 4 s" : v.ArtSystolic < 95 ? "3 s" : "Under 2 s";
        if (_automatic.Contains("pulses"))
            _values["pulses"] = !rhythm.HasPulse ? "Absent"
                : rhythm.Rhythm == CardiacRhythm.AtrialFibrillation ? "Irregular"
                : v.ArtSystolic < 85 ? "Weak, thready" : "Strong, regular";
    }
}
