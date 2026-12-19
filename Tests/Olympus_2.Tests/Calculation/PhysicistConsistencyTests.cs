using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models;
using Olympus_2.Models.Testing;

namespace Olympus_2.Tests.Calculation;

/// <summary>B3.22: the physicist consistency check (paired t-test on shared units, Welch, Holm's adjustment, the flag rule).</summary>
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

    private static readonly double[] Baseline = [185, 192, 188, 195];

    /// <summary>One result per unit 1–4: the unit's own level (units of one model differ) times <paramref name="scale"/>, plus noise.</summary>
    private static IEnumerable<PhysicistResult> Results(string who, double scale, double[] noise, string test = "snr", string? unit = null) =>
        noise.Select((n, i) => new PhysicistResult(i + 1, who.GetHashCode() + i, new DateTime(2026, 1, 1).AddDays(i), who, test, "MR SNR",
            Baseline[i] * scale + n, unit));

    [Fact]
    public void Paired_t_test_matches_the_textbook()
    {
        // t = 1.15 / (0.2887 / 2) = 7.967 on 3 df; the closed form of the t distribution for 3 df gives p = 0.004125.
        Assert.Equal(0.004125, PhysicistConsistency.Paired([1.2, 0.8, 1.5, 1.1]), 5);
        Assert.Equal(1, PhysicistConsistency.Paired([0, 0, 0]));
    }

    [Fact]
    public void A_physicist_reading_twelve_percent_high_on_the_same_units_is_flagged_and_the_others_are_not()
    {
        var results = Results("Zack", 1, [-2, 1, 3, -1])
            .Concat(Results("Dana", 1, [2, -3, 0, 1]))
            .Concat(Results("Riley", 1.12, [1, -1, 2, 0]))
            .Concat(Results("Sam", 1, [-1, 2, -2, 0])).ToList();
        var test = Assert.Single(PhysicistConsistency.Analyse(results));
        Assert.True(test.HasFlag);
        var riley = test.Physicists.Single(p => p.Physicist == "Riley");
        Assert.True(riley.Flagged);
        Assert.Equal(4, riley.SharedUnits);
        Assert.InRange(riley.DiffPercent!.Value, 11, 13);
        Assert.All(test.Physicists.Where(p => p.Physicist != "Riley"), p => Assert.False(p.Flagged));
        Assert.StartsWith("Riley reads 12 % higher than the others on MR SNR, on the 4 units both measured", PhysicistConsistency.Finding(test, riley));
    }

    [Fact]
    public void Near_zero_a_difference_is_judged_in_standard_deviations_not_percent()
    {
        // CT number of water: the others scatter about 0 HU (SD about 1.6), one physicist reads 3 HU higher on every unit
        PhysicistResult R(string who, int unit, double v) => new(unit, who.GetHashCode() + unit, DateTime.Today, who, "water", "CT number of water", v, "HU");
        var results = new List<PhysicistResult>();
        double[][] others = [[-1, 2, 0, -2], [1, -1, 2, 0], [0, 1, -2, 1]];
        for (var who = 0; who < 3; who++)
            for (var unit = 1; unit <= 4; unit++) results.Add(R("P" + who, unit, others[who][unit - 1]));
        foreach (var (unit, v) in new[] { (1, 3.2), (2, 3.6), (3, 2.9), (4, 3.4) }) results.Add(R("Kim", unit, v));

        var kim = PhysicistConsistency.Analyse(results).Single().Physicists.Single(p => p.Physicist == "Kim");
        Assert.Null(kim.DiffPercent);
        Assert.True(kim.DiffSd > 1);
        Assert.True(kim.Flagged);
        Assert.StartsWith("+3.", kim.DiffText, StringComparison.Ordinal);
        Assert.EndsWith(" HU", kim.DiffText, StringComparison.Ordinal);
    }

    [Fact]
    public void A_test_kept_in_two_result_units_is_two_comparisons()
    {
        var results = Results("Zack", 1, [0, 0, 0, 0], unit: "mGy").Concat(Results("Dana", 1, [0, 0, 0, 0], unit: "mGy"))
            .Concat(Results("Zack", 100, [0, 0, 0, 0], unit: "µGy")).Concat(Results("Dana", 100, [0, 0, 0, 0], unit: "µGy")).ToList();

        Assert.Equal(2, PhysicistConsistency.Analyse(results).Count);
    }

    [Fact]
    public void Too_few_shared_units_never_flag_and_one_physicist_is_no_comparison()
    {
        var oneUnit = Enumerable.Range(0, 5).Select(i => new PhysicistResult(1, i, DateTime.Today, "Riley", "snr", "SNR", 300, null));
        var results = oneUnit.Concat(Results("Zack", 1, [0, 1, 2, 3])).ToList();
        var riley = PhysicistConsistency.Analyse(results).Single().Physicists.Single(p => p.Physicist == "Riley");
        Assert.Null(riley.P);
        Assert.False(riley.Flagged);
        Assert.Empty(PhysicistConsistency.Analyse(Results("Zack", 1, [1, 2, 3]).ToList()));
    }

    [Fact]
    public void Only_administrators_and_senior_reviewers_may_compare()
    {
        Assert.True(PhysicistConsistency.MaySee(new User { AccessLevel = AccessLevels.Administrator }));
        Assert.False(PhysicistConsistency.MaySee(new User { AccessLevel = AccessLevels.Physicist }));
        Assert.False(PhysicistConsistency.MaySee(null));
    }
}
