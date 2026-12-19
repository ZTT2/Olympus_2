using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models;
using Olympus_2.Models.Testing;

namespace Olympus_2.Tests.Calculation;

/// <summary>B3.22: the physicist consistency check (Welch's t-test, Holm's adjustment, the flag rule).</summary>
public class PhysicistConsistencyTests
{
    [Fact]
    public void Welch_matches_the_textbook_example()
    {
        // R: t.test(c(1,2,3,4,5), c(2,4,6,8,10)) gives t = -1.8974, df = 5.8824, p-value = 0.1075.
        Assert.Equal(0.1075, PhysicistConsistency.Welch([1, 2, 3, 4, 5], [2, 4, 6, 8, 10]), 3);
        Assert.Equal(1, PhysicistConsistency.Welch([3, 3], [3, 3]));
    }

    [Fact]
    public void Holm_steps_down_and_stays_monotone() =>
        Assert.Equal(new[] { 0.03, 0.06, 0.06 }, PhysicistConsistency.Holm([0.01, 0.04, 0.03]).Select(p => Math.Round(p, 10)));

    private static IEnumerable<PhysicistResult> Results(string who, int firstUnit, params double[] values) =>
        values.Select((v, i) => new PhysicistResult(firstUnit + i % 3, 100 * firstUnit + i, new DateTime(2026, 1, 1).AddDays(i), who, "snr", "MR SNR", v, null));

    [Fact]
    public void A_physicist_reading_twelve_percent_high_is_flagged_and_the_others_are_not()
    {
        var results = Results("Zack", 1, 180, 195, 188, 201, 192, 186)
            .Concat(Results("Dana", 4, 184, 190, 197, 185, 193))
            .Concat(Results("Riley", 7, 205, 214, 210, 221, 208, 212, 217))
            .Concat(Results("Sam", 10, 183, 191, 189)).ToList();
        var test = Assert.Single(PhysicistConsistency.Analyse(results));
        Assert.True(test.HasFlag);
        var riley = test.Physicists.Single(p => p.Physicist == "Riley");
        Assert.True(riley.Flagged);
        Assert.InRange(riley.DiffPercent!.Value, 9, 14);
        Assert.All(test.Physicists.Where(p => p.Physicist != "Riley"), p => Assert.False(p.Flagged));
        Assert.StartsWith("Riley reads 12 % higher than the others on MR SNR", PhysicistConsistency.Finding(test, riley));
    }

    [Fact]
    public void Too_few_results_or_one_unit_never_flag_and_one_physicist_is_no_comparison()
    {
        var oneUnit = Enumerable.Range(0, 5).Select(i => new PhysicistResult(1, i, DateTime.Today, "Riley", "snr", "SNR", 300, null));
        var results = oneUnit.Concat(Results("Zack", 4, 180, 195, 188, 201)).ToList();
        var riley = PhysicistConsistency.Analyse(results).Single().Physicists.Single(p => p.Physicist == "Riley");
        Assert.Null(riley.P);
        Assert.False(riley.Flagged);
        Assert.Empty(PhysicistConsistency.Analyse(Results("Zack", 1, 1, 2, 3).ToList()));
    }

    [Fact]
    public void Only_administrators_and_senior_reviewers_may_compare()
    {
        Assert.True(PhysicistConsistency.MaySee(new User { AccessLevel = AccessLevels.Administrator }));
        Assert.False(PhysicistConsistency.MaySee(new User { AccessLevel = AccessLevels.Physicist }));
        Assert.False(PhysicistConsistency.MaySee(null));
    }
}
