using Olympus_2.Models;
using Olympus_2.Models.Qc;

namespace Olympus_2.Tests.Calculation;

/// <summary>B4.08 change-point detective: step changes in a series (two-segment mean shift) and the unit's events around them.</summary>
public class ChangePointTests
{
    private static readonly DateTime Start = new(2026, 2, 1);

    /// <summary>A series with a fixed small zig-zag (±0.3) around <paramref name="before"/>, then around <paramref name="after"/> from index <paramref name="at"/>.</summary>
    private static List<(DateTime, double)> Series(int count, int at, double before, double after) =>
        Enumerable.Range(0, count).Select(i => (Start.AddDays(i), (i < at ? before : after) + (i % 2 == 0 ? 0.3 : -0.3) + (i % 3 == 0 ? 0.1 : 0))).ToList();

    [Fact]
    public void Finds_a_known_step_with_its_date_and_size()
    {
        var point = Assert.Single(ChangePoints.Find(Series(30, 18, 0.4, 6.5)));
        Assert.Equal(18, point.Index);
        Assert.Equal(Start.AddDays(18), point.At);
        Assert.Equal(Start.AddDays(17), point.LastBefore);
        Assert.Equal(6.1, point.Shift, 1);
        Assert.Equal((18, 12), (point.CountBefore, point.CountAfter));
    }

    [Fact]
    public void Noise_a_short_run_and_a_small_step_are_not_steps()
    {
        Assert.Empty(ChangePoints.Find(Series(30, 99, 1, 1)));
        // Only 4 values at the new level: under the minimum run of 5 on each side.
        Assert.Empty(ChangePoints.Find(Series(9, 5, 0, 6)));
        Assert.Equal(5, Assert.Single(ChangePoints.Find(Series(10, 5, 0, 6))).Index);
        // A shift smaller than the noise (effect size under 1 SD).
        Assert.Empty(ChangePoints.Find(Series(40, 20, 0, 0.2)));
        // A flat series that steps is a step however small.
        var flat = Enumerable.Range(0, 12).Select(i => (Start.AddDays(i), i < 6 ? 1.0 : 1.5)).ToList();
        Assert.Equal(6, Assert.Single(ChangePoints.Find(flat)).Index);
    }

    [Fact]
    public void Finds_two_steps_by_binary_segmentation_and_takes_the_newest()
    {
        var series = Series(30, 10, 0, 5).Select((v, i) => i >= 20 ? (v.Item1, v.Item2 + 5) : v).ToList();
        var points = ChangePoints.Find(series);
        Assert.Equal(new[] { 10, 20 }, points.Select(p => p.Index));
        Assert.Equal(20, ChangePoints.Latest(series)!.Index);
        Assert.Empty(ChangePoints.Find(series, new ChangePointOptions(MinRun: 16)));
    }

    private static List<QcRecord> Records(IEnumerable<(DateTime At, double Value)> series) =>
        series.Select((v, i) => new QcRecord(i + 1, 7, 3, v.At, null, v.Value, QualityControl.Pass, null)).ToList();

    [Fact]
    public void Says_the_step_in_words_and_lists_the_units_events_in_the_window()
    {
        var check = new QcCheck { Id = 7, UnitId = 3, Name = "Water CT number", Units = "HU" };
        var step = QcChangePoints.Detect(check, Records(Series(30, 18, 0.4, 6.5)))!;
        Assert.Equal("Step up", step.Title);
        Assert.StartsWith("+6.1 HU from 2026-02-19: mean ", step.Text);
        Assert.EndsWith("(18 values before, 12 after).", step.Text);
        Assert.Equal("Looking for what happened on the unit around it…", step.NearbyText);

        var timeline = new[]
        {
            new TimelineEvent(new DateTime(2026, 2, 17), TimelineStep.ServiceClosed, "Service call closed · Siemens", "Tube calibration"),
            new TimelineEvent(new DateTime(2026, 2, 19), TimelineStep.Changed, "Software version changed", "VA40 → VA50"),
            new TimelineEvent(new DateTime(2025, 6, 1), TimelineStep.Tested, "Annual survey"),
            new TimelineEvent(new DateTime(2026, 2, 18), TimelineStep.Added, "Added to Olympus")
        };
        var marks = new[] { new UnitDownMark(1, 3, Olympus.Sync.Contracts.SiteReportWrites.Down, "no images", null, "Jo", new DateTime(2026, 3, 1), new DateTime(2026, 3, 1)) };
        var events = QcChangePoints.UnitEvents(timeline, marks, null);
        var found = step.WithEvents(events);

        Assert.Equal(new[] { "Software version changed", "Calibration · Service call closed · Siemens", "Reported down" }, found.Nearby!.Select(e => e.What));
        Assert.Equal("Near it: Software version changed (same day); Calibration · Service call closed · Siemens (2 days before); Reported down (10 days after).",
            found.NearbyText);
        Assert.Equal("Nothing recorded on the unit within 14 days of it.", step.WithEvents([]).NearbyText);
    }

    [Fact]
    public void Limit_changes_of_the_check_are_events_and_steps_become_timeline_events()
    {
        var periods = new[] { new LimitPeriod(null, new DateTime(2026, 2, 20), -7, 7), new LimitPeriod(new DateTime(2026, 2, 20), null, -5, 5) };
        var e = Assert.Single(QcChangePoints.UnitEvents([], [], periods));
        Assert.Equal("Check limits changed", e.What);

        var check = new QcCheck { Id = 7, Name = "Water CT number", Units = "HU" };
        var step = Assert.Single(QcChangePoints.TimelineSteps(check, Records(Series(30, 18, 0.4, 6.5))));
        Assert.Equal((TimelineStep.QcStepChange, TimelineKind.Qc, "QC step change · Water CT number"), (step.Step, step.Kind, step.What));
        Assert.Equal("QC", UnitTimeline.LabelOf(TimelineKind.Qc));
    }

    [Fact]
    public void The_trend_draws_the_step_between_the_last_old_and_first_new_value()
    {
        var records = Records(Series(21, 11, 0, 10));
        var point = ChangePoints.Latest(records.Select(r => (r.Performed, r.Value!.Value)).ToList())!;
        var scale = QcTrend.Scale(records, null, null)!;
        var area = new QcTrendArea(0, 0, 200, 100);
        var line = QcTrend.StepChange(point, records, scale, area)!;
        Assert.Equal(105, line.X, 6);
        Assert.True(line.AfterY < line.BeforeY);
        Assert.Null(QcTrend.StepChange(point, records.Skip(12).ToList(), scale, area));
    }
}
