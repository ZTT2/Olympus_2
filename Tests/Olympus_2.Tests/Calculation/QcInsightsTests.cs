using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Qc;

namespace Olympus_2.Tests.Calculation;

/// <summary>QC.01 drift, QC.02 baseline limits, QC.07 repeats, QC.09 limit history and QC.04 outliers (pure).</summary>
public class QcInsightsTests
{
    private static readonly DateTime Day0 = new(2026, 11, 2);

    private static List<QcRecord> Values(params double[] values) =>
        values.Select((v, i) => new QcRecord(i + 1, 1, 1, Day0.AddDays(i), null, v, QualityControl.Pass, null)).ToList();

    private static QcCheck Check(double? low = -4, double? high = 4) => new() { Id = 1, UnitId = 1, Name = "Water CT number", LowLimit = low, HighLimit = high, Units = "HU" };

    [Fact]
    public void Five_rising_values_above_the_mean_are_flagged_before_they_fail()
    {
        var warning = QcDrift.Detect(Check(), Values(0, 0.2, -0.1, 0.1, 0, 1.0, 1.5, 2.0, 2.6, 3.1));
        Assert.NotNull(warning);
        Assert.True(warning.Up);
        Assert.Equal("Drifting up", warning.Title);
        Assert.Contains("5 values rising, all above the mean", warning.Text);
        Assert.Equal(10, warning.LastRecordId);
    }

    [Fact]
    public void Steady_values_and_a_failed_latest_value_are_not_drift()
    {
        Assert.Null(QcDrift.Detect(Check(), Values(0, 0.2, -0.1, 0.1, 0, 0.3, -0.2, 0.1, -0.1, 0.2)));
        var failing = Values(0, 0.2, -0.1, 0.1, 0, 1.0, 1.5, 2.0, 2.6, 5);
        failing[^1] = failing[^1] with { Status = QualityControl.Fail };
        Assert.Null(QcDrift.Detect(Check(), failing));
    }

    [Fact]
    public void A_climb_toward_the_limit_is_flagged_without_a_baseline()
    {
        var warning = QcDrift.Detect(Check(), Values(0.5, 1.0, 1.6, 2.2, 3.0));
        Assert.NotNull(warning);
        Assert.Contains("toward the upper limit", warning.Text);
        Assert.Null(QcDrift.Detect(Check(null, null), Values(0.5, 1.0, 1.6, 2.2, 3.0)));
    }

    [Fact]
    public void Baseline_limits_are_mean_plus_or_minus_two_sd_of_the_last_twenty_values()
    {
        var values = Enumerable.Range(0, 25).Select(i => i % 2 == 0 ? 1.0 : -1.0).ToArray();
        Assert.Null(QcBaseline.Suggest(Check(null, null), Values(values.Take(19).ToArray())));
        Assert.Null(QcBaseline.Suggest(Check(), Values(values)));   // the check already has limits
        var s = QcBaseline.Suggest(Check(null, null), Values(values));
        Assert.NotNull(s);
        Assert.Equal(20, s.Count);
        Assert.Equal(0, s.Mean, 6);
        Assert.Equal(Math.Round(Math.Sqrt(20.0 / 19), 2), s.Sd, 6);
        Assert.Equal(-s.High, s.Low, 6);
    }

    [Fact]
    public void A_passing_repeat_the_same_day_makes_the_fail_a_recovered_failure()
    {
        var records = new List<QcRecord>
        {
            new(1, 1, 1, Day0, null, 7.2, QualityControl.Fail, null),
            new(2, 1, 1, Day0, null, 1.1, QualityControl.Pass, "Repeat: phantom repositioned"),
            new(3, 1, 1, Day0.AddDays(1), null, 6, QualityControl.Fail, null),
            new(4, 1, 1, Day0.AddDays(1), null, 6.5, QualityControl.Fail, null),
            new(5, 1, 1, Day0.AddDays(2), null, 6, QualityControl.Fail, null),
        };
        var kinds = QcRepeats.Classify(records);
        Assert.Equal(QcRepeatKind.Repeated, kinds[1]);
        Assert.Equal(QcRepeatKind.Recovered, kinds[2]);
        Assert.Equal(QcRepeatKind.Repeated, kinds[3]);
        Assert.Equal(QcRepeatKind.FailedAgain, kinds[4]);
        Assert.False(kinds.ContainsKey(5));
        Assert.Equal("Repeat: phantom repositioned", QcRepeats.Note(" phantom repositioned "));
        Assert.Equal("Repeat", QcRepeats.Note(""));
    }

    [Fact]
    public void Limit_history_is_rebuilt_from_the_audit_trail()
    {
        var check = Check(-5, 5);
        var changed = new DateTime(2026, 11, 10, 9, 0, 0);
        var audit = new List<AuditEntry>
        {
            new(2, changed, "phys", "QcCheck", "1", AuditTrail.Changed, "HighLimit", "7", "5"),
            new(1, changed, "phys", "QcCheck", "1", AuditTrail.Changed, "LowLimit", "-7", "-5"),
            new(0, Day0, "phys", "QcCheck", "1", AuditTrail.Created, "Name", null, "Water CT number"),
        };
        var periods = QcLimitHistory.Periods(check, audit);
        Assert.Equal(2, periods.Count);
        Assert.Equal((-7.0, 7.0), (periods[0].Low!.Value, periods[0].High!.Value));
        Assert.Null(periods[0].From);
        Assert.Equal(changed, periods[0].Until);
        Assert.Equal((-5.0, 5.0), (periods[1].Low!.Value, periods[1].High!.Value));
        Assert.Equal(-7, QcLimitHistory.At(periods, Day0)!.Low);
        Assert.Equal(-5, QcLimitHistory.At(periods, changed.AddDays(1))!.Low);
        Assert.Equal("Limits changed 2026-11-10: -7 to 7 → -5 to 5", QcLimitHistory.ChangeTexts(periods).Single());

        // The trend draws the earlier limits as a step that ends at the change.
        var points = Values(0, 1, 2, 1, 0, 1, 2, 1, 0, 1, 2, 1);
        var steps = QcTrend.Steps(periods, points[0].Performed, points[^1].Performed, d => (d - Day0).TotalDays, v => v);
        var step = Assert.Single(steps);
        Assert.Equal(0, step.X1);
        Assert.Equal(8, step.X2);
        Assert.Equal(-7, step.LowY);
        Assert.Contains(7.0, QcTrend.StepValues(periods, points));
    }

    [Fact]
    public void A_unit_far_from_the_family_is_its_outlier()
    {
        var values = new Dictionary<string, IReadOnlyList<double>>
        {
            ["CT 1"] = new[] { 0.1, 0.2, -0.1, 0.0 },
            ["CT 2"] = new[] { -0.2, 0.1, 0.0, 0.2 },
            ["CT 3"] = new[] { 3.0, 3.2, 2.9, 3.1 },
        };
        Assert.Equal(new[] { "CT 3" }, QcFleet.Outliers(values));
    }
}
