using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.SimMed;

/// <summary>How urgent a patient monitor alarm is (SMD.01), as the tiers of a real monitor: none, warning (yellow), crisis (red).</summary>
public enum AlarmTier { None, Warning, Crisis }

/// <summary>The vitals a Sim Med alarm limit watches (SMD.01).</summary>
public enum AlarmVital { HeartRate, SpO2, ArtSystolic, RespiratoryRate, EtCo2 }

/// <summary>The low and high limit of one vital (SMD.01); a value outside them alarms.</summary>
public sealed record AlarmLimit(AlarmVital Vital, int Low, int High);

/// <summary>An alarm going off now: a stable key (one per vital and side, or the rhythm), the monitor's text and its tier.</summary>
public sealed record ActiveAlarm(string Key, string Text, AlarmTier Tier);

/// <summary>
/// The patient monitor's alarms (SMD.01, pure): each vital against its limits, and a rhythm without a pulse. A value far
/// outside its limit (<see cref="CrisisMargin"/>) or a pulseless rhythm is a crisis; any other value outside is a warning.
/// </summary>
public static class MonitorAlarms
{
    /// <summary>The limits a new console starts with: adult defaults of a bedside monitor.</summary>
    public static readonly IReadOnlyList<AlarmLimit> Defaults =
    [
        new(AlarmVital.HeartRate, 50, 120),
        new(AlarmVital.SpO2, 90, 100),
        new(AlarmVital.ArtSystolic, 90, 180),
        new(AlarmVital.RespiratoryRate, 8, 30),
        new(AlarmVital.EtCo2, 25, 50),
    ];

    public static string Name(AlarmVital vital) => vital switch
    {
        AlarmVital.HeartRate => "HR",
        AlarmVital.SpO2 => "SpO2",
        AlarmVital.ArtSystolic => "Art sys",
        AlarmVital.RespiratoryRate => "RR",
        _ => "EtCO2",
    };

    public static int Value(AlarmVital vital, PatientVitals v) => vital switch
    {
        AlarmVital.HeartRate => v.HeartRate,
        AlarmVital.SpO2 => v.SpO2,
        AlarmVital.ArtSystolic => v.ArtSystolic,
        AlarmVital.RespiratoryRate => v.RespiratoryRate,
        _ => v.EtCo2,
    };

    /// <summary>How far past a limit a value must be to be a crisis: 5 points of SpO2, else a fifth of the limit (at least 1).</summary>
    public static double CrisisMargin(AlarmVital vital, int limit) => vital == AlarmVital.SpO2 ? 5 : Math.Max(1, Math.Abs(limit) * 0.2);

    /// <summary>Every alarm going off for these vitals and rhythm, crisis first.</summary>
    public static IReadOnlyList<ActiveAlarm> Check(PatientVitals v, RhythmInfo rhythm, IEnumerable<AlarmLimit> limits)
    {
        var alarms = new List<ActiveAlarm>();
        if (!rhythm.HasPulse) alarms.Add(new ActiveAlarm("rhythm", rhythm.Name.ToUpperInvariant(), AlarmTier.Crisis));
        foreach (var limit in limits)
        {
            // A pulseless rhythm already alarms: its zero pressure and rate don't add more.
            if (!rhythm.HasPulse && limit.Vital is AlarmVital.HeartRate or AlarmVital.ArtSystolic) continue;
            var value = Value(limit.Vital, v);
            var name = Name(limit.Vital);
            if (value < limit.Low)
                alarms.Add(new ActiveAlarm(name + " low", $"{name} LOW {value}",
                    limit.Low - value >= CrisisMargin(limit.Vital, limit.Low) ? AlarmTier.Crisis : AlarmTier.Warning));
            else if (value > limit.High)
                alarms.Add(new ActiveAlarm(name + " high", $"{name} HIGH {value}",
                    value - limit.High >= CrisisMargin(limit.Vital, limit.High) ? AlarmTier.Crisis : AlarmTier.Warning));
        }
        return alarms.OrderByDescending(a => a.Tier).ToList();
    }

    /// <summary>The problems of a set of limits (a low at or above its high); empty when they are fine.</summary>
    public static IReadOnlyList<string> Problems(IEnumerable<AlarmLimit> limits) =>
        limits.Where(l => l.Low >= l.High).Select(l => $"{Name(l.Vital)}: the low limit must be below the high limit.").ToList();
}
