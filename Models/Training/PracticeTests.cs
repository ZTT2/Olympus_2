using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Models.Testing;

namespace Olympus_2.Models.Training;

/// <summary>
/// The known truth of one suite test in a practice test (SPH.02): the test it scores, the true result (null: only the verdict is
/// scored), its unit, whether the truth passes and how far a reading may be from it.
/// </summary>
public sealed record PracticeTruth(string TestId, string Name, double? Value, string Unit, bool Passes, double Tolerance);

/// <summary>How one test of a practice test was scored. A test the suite does not hold is listed, not counted.</summary>
public sealed record PracticeScore(PracticeTruth Truth, bool InSession, double? Reading, string? Status, bool? ValueRight, bool VerdictRight)
{
    public string Tone => !InSession ? "Neutral" : ValueRight != false && VerdictRight ? "Ok" : ValueRight == true || VerdictRight ? "Warn" : "Bad";

    public string Text
    {
        get
        {
            if (!InSession) return $"{Truth.Name}: not in this suite, not scored.";
            var truth = Truth.Value is { } v ? string.Create(CultureInfo.CurrentCulture, $"truth {v:0.0} {Truth.Unit} ") : "truth ";
            var reading = Truth.Value is null ? ""
                : Reading is { } r ? string.Create(CultureInfo.CurrentCulture, $"you got {r:0.0} {Truth.Unit}{(ValueRight == true ? " ✓" : " ✗")}, ")
                : "you got no result ✗, ";
            return $"{Truth.Name}: {truth}({(Truth.Passes ? "pass" : "fail")}); {reading}result {StatusWord(Status)}{(VerdictRight ? " ✓" : " ✗")}.";
        }
    }

    private static string StatusWord(string? status) => status switch
    {
        TestStatus.Pass => "pass",
        TestStatus.Fail => "fail",
        null or "" => "none",
        _ => status.ToLowerInvariant()
    };
}

/// <summary>
/// A practice test (SPH.02): the real testing dialog on a simulated unit, in a trial run (nothing is saved: no test session, result,
/// report or audit entry), with the simulation's known truth. Score Me in the dialog scores its results against the truth.
/// </summary>
public sealed class PracticeCheck
{
    /// <summary>"Practice test · simulated CT": the dialog's banner.</summary>
    public required string Title { get; init; }

    public required IReadOnlyList<PracticeTruth> Truths { get; init; }

    /// <summary>What the simulated unit really had, shown once scored.</summary>
    public required string Reveal { get; init; }

    /// <summary>The trainee's own measurements taken before the dialog opened (bench ROIs), shown in the banner.</summary>
    public IReadOnlyList<string> Notes { get; init; } = [];

    /// <summary>Called once with the total (0–100) when the trainee scores the test (Sim Physics records the drill).</summary>
    public Action<double>? Scored { get; init; }
}

/// <summary>Builds and scores practice tests (pure, except <see cref="SimulatedCt"/> making new objects).</summary>
public static class PracticeTests
{
    /// <summary>A passed practice test scores at least this.</summary>
    public const double PassMark = 80;

    /// <summary>The CT practice suite's tests the QC bench's truth scores (the practice defaults' CT suite).</summary>
    public const string UniformityTestId = "uniformity";

    public const string WaterTestId = "qcWater";

    /// <summary>The simulated CT a practice test runs on: never stored (no id), clearly named.</summary>
    public static Units SimulatedCt() => new()
    {
        Modality = Data.Modalities.CT, Make = "Simulated", Model = "Training CT", SerialNumber = "SIM-1", Room = "Simulated"
    };

    /// <summary>The site line of a practice test: clearly not a client site.</summary>
    public static Sites PracticeSite() => new() { Name = "Practice (simulated)" };

    /// <summary>The truth a QC bench gives the CT suite: uniformity (the value and verdict) and the daily water number and noise (the verdict).</summary>
    public static IReadOnlyList<PracticeTruth> TruthsFor(QcBench bench)
    {
        ArgumentNullException.ThrowIfNull(bench);
        var water = bench.Items[0];
        var noise = bench.Items[1];
        var uniformity = bench.Items[2];
        return
        [
            new PracticeTruth(UniformityTestId, "CT number uniformity", uniformity.Truth, uniformity.Unit, uniformity.TruthPasses, uniformity.Tolerance),
            new PracticeTruth(WaterTestId, "Water CT number and noise", null, water.Unit, water.TruthPasses && noise.TruthPasses, 0)
        ];
    }

    /// <summary>Scores the dialog's results against the truths, one score per truth in order.</summary>
    public static IReadOnlyList<PracticeScore> Score(IReadOnlyList<PracticeTruth> truths, IEnumerable<TestResult> results)
    {
        ArgumentNullException.ThrowIfNull(truths);
        var byId = results.GroupBy(r => r.TestId, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        return truths.Select(t =>
        {
            if (!byId.TryGetValue(t.TestId, out var result)) return new PracticeScore(t, false, null, null, null, false);
            bool? valueRight = t.Value is { } truth ? result.ResultValue is { } r && Math.Abs(r - truth) <= t.Tolerance : null;
            var verdictRight = result.Status == (t.Passes ? TestStatus.Pass : TestStatus.Fail);
            return new PracticeScore(t, true, result.ResultValue, result.Status, valueRight, verdictRight);
        }).ToList();
    }

    /// <summary>The share of scored values and verdicts that were right, 0–100 (tests not in the suite left out).</summary>
    public static double Total(IReadOnlyList<PracticeScore> scores)
    {
        var counted = scores.Where(s => s.InSession).ToList();
        var points = counted.Sum(s => (s.VerdictRight ? 1 : 0) + (s.ValueRight == true ? 1 : 0));
        var possible = counted.Sum(s => 1 + (s.ValueRight is null ? 0 : 1));
        return possible == 0 ? 0 : 100.0 * points / possible;
    }
}
