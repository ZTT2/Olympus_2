using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models.Qc;

namespace Olympus_2.Tests.Calculation;

/// <summary>QC.03 missed-check streaks, QC.12 weekly digest and QC.16 quick fill's last value (pure).</summary>
public class QcStreakDigestTests
{
    // Thursday 2026-12-10; working days Monday to Friday.
    private static readonly DateTime Thursday = new(2026, 12, 10);

    private static QcCheck Daily(int id = 1) => new()
    {
        Id = id, UnitId = 1, Name = "Water CT number", Frequency = QcCheck.Daily, LowLimit = -4, HighLimit = 4, Units = "HU",
        CreatedDate = new DateTime(2026, 11, 1)
    };

    [Fact]
    public void Three_missed_working_days_make_a_streak_and_the_weekend_is_skipped()
    {
        // Recorded Thursday 3 Dec and Friday 4 Dec; nothing Monday to Wednesday.
        var recorded = new HashSet<DateTime> { new(2026, 12, 3), new(2026, 12, 4) };
        var (days, since) = QcMissedStreaks.StreakOf(Daily(), recorded, Thursday);
        Assert.Equal(3, days);
        Assert.Equal(new DateTime(2026, 12, 7), since);

        recorded.Add(new DateTime(2026, 12, 9));
        Assert.Equal(0, QcMissedStreaks.StreakOf(Daily(), recorded, Thursday).Days);

        var weekly = Daily();
        weekly.Frequency = QcCheck.Weekly;
        Assert.Equal(0, QcMissedStreaks.StreakOf(weekly, new HashSet<DateTime>(), Thursday).Days);
        Assert.Equal(QcMissedStreaks.MaxDays, QcMissedStreaks.StreakOf(Daily(), new HashSet<DateTime>(), Thursday).Days);
    }

    [Fact]
    public void The_digest_counts_working_days_done_and_missed_and_lists_values_out_of_range()
    {
        var week = new DateTime(2026, 11, 30);   // Monday
        var weekly = new QcCheck { Id = 2, UnitId = 1, Name = "Phantom score", Frequency = QcCheck.Weekly, CreatedDate = new DateTime(2026, 11, 1) };
        var records = new List<QcRecord>
        {
            new(1, 1, 1, week, null, 1, QualityControl.Pass, null),
            new(2, 1, 1, week.AddDays(1), null, 7.2, QualityControl.Fail, null),
            new(3, 1, 1, week.AddDays(2), null, 1, QualityControl.Pass, null),
            new(4, 2, 1, week.AddDays(3), null, 3, QualityControl.Recorded, null),
            new(5, 1, 1, week.AddDays(7), null, 1, QualityControl.Pass, null),   // next week: not counted
        };
        var unit = QcWeeklyDigest.BuildUnit(1, "CT 1", [Daily(), weekly], records, week, Thursday);
        Assert.Equal(4, unit.Done);    // three daily days + the weekly check
        Assert.Equal(2, unit.Missed);  // Thursday and Friday
        Assert.Equal("Water CT number 7.2 HU on 2026-12-01", Assert.Single(unit.OutOfRange).Replace("7,2", "7.2"));

        var digest = new QcWeeklyDigest(1, "North Clinic", week, [unit], ["CT 1: service call open"]);
        Assert.Equal("Week of 2026-11-30: 4 done · 2 missed · 1 out of range · 1 open item", digest.Summary);
        Assert.Equal(new DateTime(2026, 11, 30), QcWeeklyDigest.LastWeek(Thursday));
    }

    [Fact]
    public void Quick_fill_takes_the_newest_value_before_today_that_was_not_rejected()
    {
        var records = new List<QcRecord>
        {
            new(1, 1, 1, Thursday.AddDays(-2), null, 0.4, QualityControl.Pass, null),
            new(2, 1, 1, Thursday.AddDays(-1), null, 9, QualityControl.Fail, null, QualityControl.Rejected),
            new(3, 1, 1, Thursday, null, 0.6, QualityControl.Pass, null),
        };
        Assert.Equal(1, QcToday.Previous(Daily(), records, Thursday)!.Id);
        Assert.Null(QcToday.Previous(Daily(), records.Take(0).ToList(), Thursday));
    }
}

/// <summary>QC.17 fleet heat map and QC.05 copy plan (pure).</summary>
public class QcFleetTests
{
    [Fact]
    public void The_heat_map_has_checks_down_and_units_across_with_z_cells()
    {
        var data = QcFleetHeatmap.Build([
            new QcFleetHeatmap.Series("CT 1", "Water CT number", [0, 1, 0, 1, 0, 1, 5, 5, 5]),
            new QcFleetHeatmap.Series("CT 2", "water ct number", [0, 1, 0]),
            new QcFleetHeatmap.Series("CT 2", "Noise", [5, 5, 5, 5, 5, 6, 5, 5, 5]),
        ]);
        Assert.Equal(new[] { "Noise", "Water CT number" }, data.Rows);
        Assert.Equal(new[] { "CT 1", "CT 2" }, data.Columns);
        Assert.True(data.At(1, 0)!.Value > 2);
        Assert.Null(data.At(1, 1)!.Value);        // too few values
        Assert.Equal("—", data.At(1, 1)!.Text);
        Assert.Null(data.At(0, 0));                // CT 1 has no noise check
    }

    [Fact]
    public void The_copy_plan_adds_missing_checks_to_the_same_make_and_model_only()
    {
        Olympus_2.Models.Units U(int id, string model) => new() { id = id, Make = "GE", Model = model, Modality = "CT" };
        var source = U(1, "Revolution EVO");
        QcCheck C(string name) => new() { Id = 9, UnitId = 1, Name = name, Frequency = QcCheck.Daily, LowLimit = -4, HighLimit = 4 };
        var plan = QcFleet.CopyPlan(source, [C("Water CT number"), C("Noise")],
            [(U(2, "Revolution EVO"), "CT 2", ["noise"]), (U(3, "revolution evo "), "CT 3", []), (U(4, "Optima"), "CT 4", [])], new DateTime(2026, 12, 11));
        Assert.Equal(new[] { "CT 2", "CT 3", "CT 4" }, plan.Select(p => p.Label));
        Assert.Equal("1 added, 1 exist", plan[0].Text);
        Assert.Equal("Water CT number", Assert.Single(plan[0].ToAdd).Name);
        Assert.Equal(2, plan[0].ToAdd[0].UnitId);
        Assert.Null(plan[0].ToAdd[0].Id);
        Assert.Equal("2 checks added", plan[1].Text);
        Assert.Equal("Different model", plan[2].Text);
        Assert.Empty(plan[2].ToAdd);
    }
}

/// <summary>QC.11: review by exception puts failures, then notes first, and hides passing values with no note.</summary>
public class QcReviewByExceptionTests
{
    private static Olympus_2.ViewModels.QcReviewRow Row(int id, string status, string? notes) =>
        new(new QcReviewItem(new QcRecord(id, 1, 1, new DateTime(2026, 12, 1).AddDays(id), "Tech", 1, status, notes), "Check", "-4 to 4"), "CT 1", "North", 1);

    [Fact]
    public void Failures_then_notes_and_passing_values_hidden_by_default()
    {
        var rows = new[] { Row(1, QualityControl.Pass, null), Row(2, QualityControl.Pass, "Phantom cracked"), Row(3, QualityControl.Fail, null) };
        Assert.Equal(new[] { 3, 2 }, Olympus_2.ViewModels.QcLensViewModel.ReviewByException(rows, true).Select(r => r.RecordId));
        Assert.Equal(new[] { 3, 2, 1 }, Olympus_2.ViewModels.QcLensViewModel.ReviewByException(rows, false).Select(r => r.RecordId));
        Assert.False(rows[0].IsException);
    }
}
