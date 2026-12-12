using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Olympus_2.Data;

namespace Olympus_2.Models.SimMed;

/// <summary>
/// The review of a saved sim run (D152): its expected actions scored from the stored events (phase entries and the
/// action keys of what the team did), the team's events, the range of its vitals, and the rows of its CSV. Pure.
/// </summary>
public static partial class SimRunReview
{
    [GeneratedRegex(@"^Phase (\d+): ")]
    private static partial Regex PhaseEntry();

    /// <summary>
    /// The expected actions of every phase the run visited, as the console scored them: met in time, late, or missed when
    /// the phase (or the run) ended first. Empty for a run without a scenario.
    /// </summary>
    public static IReadOnlyList<ExpectationResult> Expectations(SimRunRecord run) =>
        [.. ScenarioExpectations(run), .. ImagingSafety.Expectations(run.Events, run.Patient)];

    /// <summary>The scenario's expected actions alone (no imaging screening, SMD.11).</summary>
    public static IReadOnlyList<ExpectationResult> ScenarioExpectations(SimRunRecord run)
    {
        if (run.Scenario is not { } scenario) return [];
        var entries = run.Events.Where(e => e.Lane == SimEventLane.Phase)
            .Select(e => (Match: PhaseEntry().Match(e.Text), e.Seconds))
            .Where(x => x.Match.Success && int.TryParse(x.Match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var n)
                        && n >= 1 && n <= scenario.Phases.Count)
            .Select(x => (Phase: int.Parse(x.Match.Groups[1].Value, CultureInfo.InvariantCulture) - 1, Start: x.Seconds))
            .ToList();
        double? FirstDone(string key) => run.Events.FirstOrDefault(e => e.ActionKey == key)?.Seconds;

        var results = new List<ExpectationResult>();
        for (var i = 0; i < entries.Count; i++)
        {
            var (phase, start) = entries[i];
            var end = i + 1 < entries.Count ? entries[i + 1].Start : run.DurationSeconds;
            var p = scenario.Phases[phase];
            foreach (var e in p.Expected)
            {
                var done = FirstDone(e.ActionKey);
                var deadline = start + e.BySeconds;
                var state = done is { } d ? d <= deadline ? ExpectationState.Met : ExpectationState.Late
                    : end >= deadline || i + 1 < entries.Count ? ExpectationState.Missed : ExpectationState.Due;
                results.Add(new ExpectationResult(phase, p.Name, e.ActionKey, SimActions.Name(e.ActionKey), e.BySeconds, state, done));
            }
        }

        return results;
    }

    /// <summary>Phase entries, assessments and team decisions: what the debrief walks through.</summary>
    public static IReadOnlyList<SimEvent> TeamEvents(SimRunRecord run) =>
        run.Events.Where(e => e.Kind is SimEventKind.Assessed or SimEventKind.TeamDecision || e.Lane == SimEventLane.Phase).ToList();

    /// <summary>The lowest and highest of each vital over the run, as text lines ("SpO2 88–99 %"); empty without a trend.</summary>
    public static IReadOnlyList<string> VitalsRange(SimRunRecord run)
    {
        var t = run.Trend;
        if (t.Count == 0) return [];
        static string R(IEnumerable<int> v) => $"{v.Min()}–{v.Max()}";
        var rhythms = t.Rhythm.Distinct().Select(r => Enum.TryParse<CardiacRhythm>(r, out var k) ? CardiacRhythms.Info(k).Name : r);
        return
        [
            $"Heart rate {R(t.Hr)} /min",
            $"Arterial pressure {R(t.Sys)} systolic, {R(t.Dia)} diastolic mmHg",
            $"SpO2 {R(t.SpO2)} %",
            $"Respiratory rate {R(t.Rr)} /min",
            $"EtCO2 {R(t.EtCo2)} mmHg",
            $"Temperature {t.Temp.Min().ToString("0.0", CultureInfo.CurrentCulture)}–{t.Temp.Max().ToString("0.0", CultureInfo.CurrentCulture)} °C",
            "Rhythms: " + string.Join(", ", rhythms),
        ];
    }

    public static string Clock(double seconds)
    {
        var s = (int)Math.Max(0, Math.Round(seconds));
        return $"{s / 60:00}:{s % 60:00}";
    }

    /// <summary>"Motorcycle crash thigh bleed_Sim run_2026-12-02_1015.pdf" (safe on every system).</summary>
    public static string FileName(SimRunRecord run, string extension) =>
        string.Join("_", GlobalConfig.SafeFileName(run.Title, "Sim run"), "Sim run",
            run.StartedAt.ToLocalTime().ToString("yyyy-MM-dd_HHmm", CultureInfo.InvariantCulture)) + "." + extension;

    /// <summary>The CSV columns: one row per event and one per trend sample, in time order.</summary>
    public static readonly IReadOnlyList<string> CsvHeaders =
        ["Row", "Seconds", "Time", "Text", "Kind", "Lane", "Action key", "HR", "Systolic", "Diastolic", "SpO2", "RR", "EtCO2", "Temp", "Rhythm"];

    /// <summary>The rows of the CSV: events (their vitals) and trend samples (every vital and the rhythm), by time.</summary>
    public static IEnumerable<IReadOnlyList<string?>> CsvRows(SimRunRecord run)
    {
        static string N(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
        var events = run.Events.Select(e => (e.Seconds, Order: 1, Row: (IReadOnlyList<string?>)
        [
            "Event", N(e.Seconds), Clock(e.Seconds), e.Text, e.Kind.ToString(), e.Lane.ToString(), e.ActionKey,
            N(e.Vitals.HeartRate), N(e.Vitals.Systolic), N(e.Vitals.Diastolic), N(e.Vitals.SpO2), N(e.Vitals.RespiratoryRate), null, null, null
        ]));
        var t = run.Trend;
        var trend = Enumerable.Range(0, t.Count).Select(i => (Seconds: t.T[i], Order: 0, Row: (IReadOnlyList<string?>)
        [
            "Trend", N(t.T[i]), Clock(t.T[i]), null, null, null, null,
            N(t.Hr[i]), N(t.Sys[i]), N(t.Dia[i]), N(t.SpO2[i]), N(t.Rr[i]), N(t.EtCo2[i]), N(t.Temp[i]), t.Rhythm[i]
        ]));
        return events.Concat(trend).OrderBy(x => x.Seconds).ThenBy(x => x.Order).Select(x => x.Row);
    }
}
