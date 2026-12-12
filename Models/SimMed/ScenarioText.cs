using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Olympus_2.Models.SimMed;

/// <summary>A scenario phase in words, for the console's phase cards and the printed cue sheet (SMD.19). Pure.</summary>
public static class ScenarioText
{
    /// <summary>"HR 118, BP 104/66 · Left thigh 180 mL/min", or "No changes".</summary>
    public static string Entry(PhaseEntry e)
    {
        var entry = new List<string>();
        if (e.Vitals is { } v)
            entry.Add(string.Join(", ", new[]
            {
                v.HeartRate is { } hr ? $"HR {hr}" : null,
                v.Systolic is { } s ? $"BP {s}/{v.Diastolic?.ToString(CultureInfo.CurrentCulture) ?? "–"}" : null,
                v.SpO2 is { } o ? $"SpO2 {o}" : null,
                v.RespiratoryRate is { } rr ? $"RR {rr}" : null,
            }.Where(x => x is not null)));
        if (e.Rhythm is { } r) entry.Add(CardiacRhythms.Info(r).Name);
        entry.AddRange((e.Complications ?? []).Select(c => Complications.Info(c).Name));
        entry.AddRange((e.Bleeds ?? []).Select(b => $"{BleedSites.Name(b.Site)} {b.RateMlPerMin:0} mL/min"));
        entry.AddRange((e.Injuries ?? []).Select(i => InternalInjuries.Name(i.Kind, i.Grade)
            + $" ({(i.RateMlPerMin ?? InternalInjuries.DefaultRate(i.Kind, i.Grade)).ToString("0.#", CultureInfo.CurrentCulture)} mL/min)"));
        return entry.Count == 0 ? "No changes" : string.Join(" · ", entry);
    }

    /// <summary>"after 02:00 → Class III shock; when tourniquet is done → Haemostasis", or "Ends the scenario".</summary>
    public static string Triggers(Scenario scenario, int index)
    {
        var triggers = scenario.Phases[index].Triggers.Select(t => (t.Kind == PhaseTriggerKind.AfterSeconds
            ? $"after {SimRunReview.Clock(t.Seconds)}" : $"when {SimActions.Name(t.ActionKey!).ToLowerInvariant()} is done") + " → " + scenario.Phases[t.GoTo].Name);
        return string.Join("; ", triggers) is { Length: > 0 } t1 ? t1 : "Ends the scenario";
    }
}
