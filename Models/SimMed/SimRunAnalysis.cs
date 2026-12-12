using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models.Comparison;

namespace Olympus_2.Models.SimMed;

/// <summary>What one trainee did across saved runs (SMD.06).</summary>
public sealed record TraineeProfile(
    string Name,
    int RunCount,
    IReadOnlyList<(string Role, int Runs)> Roles,
    IReadOnlyList<(string Action, double AverageSeconds, int Runs)> TimeToActions,
    IReadOnlyList<(string Expectation, int Missed)> RecurringMissed,
    IReadOnlyList<string> RunTitles);

/// <summary>
/// Across saved runs (SMD.05, SMD.06, pure): two runs side by side by expectation, and one trainee's runs, roles, time to the
/// key actions and the expectations missed more than once. The runs are full records (events and scenario snapshot).
/// </summary>
public static class SimRunAnalysis
{
    /// <summary>The compare table of two or more runs: duration, team, the counts, then one row per expectation with its state and time.</summary>
    public static (IReadOnlyList<CompareItem> Items, IReadOnlyList<CompareField> Fields) Compare(IReadOnlyList<SimRunRecord> runs)
    {
        var fields = new List<CompareField>
        {
            new("duration", "Duration", "Run"),
            new("team", "Team", "Run"),
            new("met", "Met", "Run"),
            new("late", "Late", "Run"),
            new("missed", "Missed", "Run"),
        };
        var perRun = runs.Select(r => SimRunReview.Expectations(r)).ToList();
        foreach (var e in perRun.SelectMany(x => x).DistinctBy(ExpectationKey))
            fields.Add(new CompareField(ExpectationKey(e), $"{e.PhaseName}: {e.ActionName}", "Expectations"));

        var items = runs.Select((run, i) =>
        {
            var values = new Dictionary<string, string?>
            {
                ["duration"] = SimRunReview.Clock(run.DurationSeconds),
                ["team"] = TeamText(run),
                ["met"] = perRun[i].Count(e => e.State == ExpectationState.Met).ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["late"] = perRun[i].Count(e => e.State == ExpectationState.Late).ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["missed"] = perRun[i].Count(e => e.State == ExpectationState.Missed).ToString(System.Globalization.CultureInfo.InvariantCulture),
            };
            foreach (var e in perRun[i]) values[ExpectationKey(e)] = StateText(e);
            return new CompareItem($"{run.Title} · {run.StartedAt.ToLocalTime():d MMM HH:mm}", values);
        }).ToList();
        return (items, fields);
    }

    /// <summary>"Met at 01:20", "Late at 03:10", "Missed".</summary>
    public static string StateText(ExpectationResult e) => e.State switch
    {
        ExpectationState.Met => "Met at " + SimRunReview.Clock(e.DoneAt ?? 0),
        ExpectationState.Late => "Late at " + SimRunReview.Clock(e.DoneAt ?? 0),
        ExpectationState.Missed => "Missed",
        _ => "Due",
    };

    private static string ExpectationKey(ExpectationResult e) => $"{e.Phase}:{e.ActionKey}";

    private static string TeamText(SimRunRecord run) =>
        string.Join(", ", new[] { run.TeamLabel }.Concat(run.Trainees.Select(t => t.DisplayName)).Where(s => !string.IsNullOrWhiteSpace(s)));

    /// <summary>The trainee's identity in a run: the linked account, else the typed name (case-insensitive).</summary>
    public static string TraineeKey(SimRunTrainee t) => t.UserId is { } id ? "user:" + id : "name:" + t.DisplayName.Trim().ToLowerInvariant();

    /// <summary>The trainees of these runs, one entry each, by name.</summary>
    public static IReadOnlyList<(string Key, string Name)> Trainees(IEnumerable<SimRunRecord> runs) =>
        runs.SelectMany(r => r.Trainees).Where(t => !string.IsNullOrWhiteSpace(t.DisplayName))
            .GroupBy(TraineeKey).Select(g => (g.Key, g.First().DisplayName)).OrderBy(t => t.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToList();

    /// <summary>The profile of the trainee with <paramref name="key"/> over the runs they were in.</summary>
    public static TraineeProfile Profile(string key, IReadOnlyList<SimRunRecord> runs)
    {
        var theirs = runs.Where(r => r.Trainees.Any(t => TraineeKey(t) == key)).ToList();
        var name = theirs.SelectMany(r => r.Trainees).FirstOrDefault(t => TraineeKey(t) == key)?.DisplayName ?? string.Empty;
        var roles = theirs.Select(r => r.Trainees.First(t => TraineeKey(t) == key).Role ?? "No role")
            .GroupBy(r => r).Select(g => (g.Key, g.Count())).OrderByDescending(x => x.Item2).ToList();
        var results = theirs.SelectMany(r => SimRunReview.Expectations(r)).ToList();
        var times = results.Where(e => e.DoneAt is not null).GroupBy(e => e.ActionName)
            .Select(g => (g.Key, g.Average(e => e.DoneAt!.Value), g.Count())).OrderBy(x => x.Item2).ToList();
        var missed = results.Where(e => e.State == ExpectationState.Missed).GroupBy(e => e.ActionName)
            .Where(g => g.Count() >= 2).Select(g => (g.Key, g.Count())).OrderByDescending(x => x.Item2).ToList();
        return new TraineeProfile(name, theirs.Count, roles, times, missed,
            theirs.Select(r => $"{r.Title} · {r.StartedAt.ToLocalTime():d MMM yyyy}").ToList());
    }
}
