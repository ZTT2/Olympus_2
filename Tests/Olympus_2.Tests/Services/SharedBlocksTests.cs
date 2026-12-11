using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Analytics;
using Olympus_2.Models.Comparison;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.ViewModels.Analytics;
using Xunit;

namespace Olympus_2.Tests.Services;

/// <summary>
/// The shared blocks built with the Equipment Manager ideas: the undo journal and bulk edit (#4), the compare table (#5), the due
/// forecast (#12) and the analytics workspace (#18); and the pure models behind the register's health strip, insights and Check Data.
/// </summary>
public class SharedBlocksTests
{
    private static readonly DateTime Today = new(2026, 6, 15);

    private static Units Unit(int id, string modality = Modalities.CT, DateTime? lastTested = null, Action<Units>? set = null)
    {
        var u = new Units { id = id, SiteID = 1, Modality = modality, Make = "GE", Model = "Revolution", SerialNumber = "SN" + id, LastTested = lastTested };
        set?.Invoke(u);
        return u;
    }

    private static readonly Dictionary<string, int> Intervals = new() { [Modalities.CT] = 12, [Modalities.MammoRoom] = 12 };

    // ------------------------------------------------------------------ block #4

    [Fact]
    public void The_undo_journal_keeps_the_newest_first_up_to_its_capacity_and_undoes_once()
    {
        var journal = new UndoJournal();
        var undone = new List<int>();
        for (var i = 0; i < UndoJournal.Capacity + 2; i++)
        {
            var n = i;
            journal.Record(new ReversibleAction($"Change {n}", () => undone.Add(n), "gone"));
        }

        Assert.Equal(UndoJournal.Capacity, journal.Entries.Count);
        Assert.Equal($"Change {UndoJournal.Capacity + 1}", journal.Last!.Message);
        Assert.True(journal.UndoLast());
        Assert.Equal([UndoJournal.Capacity + 1], undone);
        var first = journal.Entries[^1];
        Assert.True(journal.Undo(first));
        Assert.False(journal.Undo(first));   // already gone from the journal
        Assert.Equal([UndoJournal.Capacity + 1, 2], undone);
    }

    [Fact]
    public void A_bulk_edit_restores_the_earlier_values_it_recorded()
    {
        IReadOnlyDictionary<int, string?>? restored = null;
        var edit = new BulkEdit<int>("Set room", before =>
        {
            restored = before;
            return before.Count;
        });
        Assert.Equal(0, edit.Restore());   // nothing recorded: nothing to write
        edit.Before[1] = "CT 1";
        edit.Before[2] = null;
        Assert.Equal(2, edit.Restore());
        Assert.Equal("CT 1", restored![1]);
        Assert.Null(restored[2]);
    }

    // ------------------------------------------------------------------ block #5

    [Fact]
    public void The_compare_table_marks_the_cells_that_differ_from_the_first_item()
    {
        var items = new[]
        {
            new CompareItem("CT 1", new Dictionary<string, string?> { ["room"] = "Room 4", ["sw"] = "VA40" }),
            new CompareItem("CT 2", new Dictionary<string, string?> { ["room"] = "room 4", ["sw"] = "VA50" }),
            new CompareItem("CT 3", new Dictionary<string, string?> { ["room"] = " ", ["sw"] = "VA40" })
        };
        var fields = new[] { new CompareField("room", "Room"), new CompareField("sw", "Software"), new CompareField("none", "Notes") };

        var rows = CompareTable.Build(items, fields);
        Assert.Equal([false, false, true], rows[0].Cells.Select(c => c.Differs));   // letters compare without case; blank is a dash
        Assert.Equal(CompareTable.Missing, rows[0].Cells[2].Text);
        Assert.Equal([false, true, false], rows[1].Cells.Select(c => c.Differs));
        Assert.False(rows[2].IsDifferent);
        Assert.Equal("2 of 3 fields differ.", CompareTable.Summary(rows));
        Assert.Equal(["Room", "Software"], CompareTable.Build(items, fields, differentOnly: true).Select(r => r.Label));
        Assert.StartsWith("Field,CT 1,CT 2,CT 3\r\nRoom,Room 4,room 4,—", CompareTable.ToCsv(items, rows));
    }

    // ------------------------------------------------------------------ block #12

    [Fact]
    public void The_due_forecast_puts_each_due_test_in_its_month_and_overdue_ones_now()
    {
        var items = new[]
        {
            TestSchedule.Evaluate(Unit(1, lastTested: Today.AddMonths(-11), set: u => u.Owner = "Pat"), Intervals, Today),   // due next month
            TestSchedule.Evaluate(Unit(2, lastTested: Today.AddMonths(-14), set: u => u.Owner = "Sam"), Intervals, Today),   // overdue
            TestSchedule.Evaluate(Unit(3, set: u => u.Owner = "Pat"), Intervals, Today),                                       // never tested
            TestSchedule.Evaluate(Unit(4, set: u => u.ServiceStatus = UnitServiceStatus.OutOfService), Intervals, Today)       // left out
        };

        var months = DueForecast.Build(items, i => i.Unit.Owner ?? "-", Today, 12);
        Assert.Equal(12, months.Count);
        Assert.Equal(new DateTime(2026, 6, 1), months[0].Month);
        Assert.Equal(2, months[0].Units);   // the overdue and the never-tested unit
        Assert.Equal(["Pat", "Sam"], months[0].Shares.Select(s => s.Group).Order());
        Assert.Equal(1, months[1].Units);
        Assert.Equal(DueForecast.StandardHours(Modalities.CT), months[1].Hours);
        Assert.Equal(3, months.Sum(m => m.Units));   // each next due once: 12 months on falls after the forecast
    }

    [Fact]
    public void Test_hours_by_modality_count_only_same_day_sessions_of_a_sensible_length()
    {
        var day = Today.AddHours(9);
        var hours = DueForecast.HoursByModality(
        [
            (Modalities.CT, day, day.AddHours(3)),
            (Modalities.CT, day, day.AddHours(5)),
            (Modalities.CT, day, day.AddDays(2)),        // entered later
            (Modalities.MammoRoom, day, day.AddMinutes(5))   // too short
        ]);
        Assert.Equal(4, hours[Modalities.CT]);
        Assert.False(hours.ContainsKey(Modalities.MammoRoom));
    }

    // ------------------------------------------------------------------ block #18

    [Fact]
    public void The_analytics_workspace_builds_shown_panels_keeps_a_failing_one_apart_and_saves_its_choice()
    {
        var builds = 0;
        var workspace = new AnalyticsWorkspaceViewModel(
        [
            new AnalyticsPanel("a", "Alpha", () =>
            {
                builds++;
                return new AnalyticsCard("Alpha", "", [new AnalyticsBar("One", 2, "2"), new AnalyticsBar("Two", 4, "4")]);
            }),
            new AnalyticsPanel("b", "Broken", () => throw new InvalidOperationException("no"))
        ]);

        workspace.Refresh();
        Assert.Equal(1, builds);
        Assert.Equal(2, workspace.Slots[0].Rows.Count);
        Assert.Equal(4, workspace.Slots[0].Rows[0].Maximum);
        Assert.True(workspace.Slots[1].Card!.IsEmpty);
        Assert.Equal("a,b", workspace.Capture());

        workspace.Apply("b,unknown");
        Assert.False(workspace.Slots[0].IsShown);
        Assert.Equal("b", workspace.Capture());
        Assert.Equal(["Broken"], workspace.ShownSlots.Select(s => s.Title));
    }

    [Fact]
    public void Fleet_insights_count_failures_compliance_and_age()
    {
        var units = new[]
        {
            Unit(1, lastTested: Today.AddMonths(-2), set: u => u.InstallDate = Today.AddYears(-3)),
            Unit(2, Modalities.MammoRoom, lastTested: Today.AddMonths(-20), set: u => { u.Make = "Hologic"; u.Model = "Selenia"; u.InstallDate = Today.AddYears(-16); }),
            Unit(3, set: u => u.ServiceStatus = UnitServiceStatus.Retired)
        };
        var sessions = new[]
        {
            new FleetSession(1, Today.AddMonths(-2), "Pat", TestStatus.Pass),
            new FleetSession(1, Today.AddMonths(-14), "Pat", TestStatus.Fail),
            new FleetSession(2, Today.AddMonths(-20), "Sam", TestStatus.Fail),
            new FleetSession(3, Today.AddMonths(-3), "Sam", TestStatus.Fail)   // retired: left out of the failure rate
        };

        var failure = FleetAnalytics.FailureRate(units, sessions, Today);
        Assert.Equal(["Hologic Selenia", "GE Revolution"], failure.Bars.Select(b => b.Label));
        Assert.Equal("67%", failure.Headline);

        var physicists = FleetAnalytics.TestsPerPhysicist(units, sessions, Today);
        Assert.Equal(["Pat", "Sam"], physicists.Bars.Select(b => b.Label));   // last 12 months only

        var due = units.Select(u => (TestSchedule.Evaluate(u, Intervals, Today), u.id == 1 ? "Alpha" : "Beta")).ToList();
        var compliance = FleetAnalytics.ComplianceBySite(due);
        Assert.Equal(["Beta", "Alpha"], compliance.Bars.Select(b => b.Label));   // lowest first
        Assert.Equal("50%", compliance.Headline);

        var age = FleetAnalytics.FleetAge(units, Today);
        Assert.Equal(["Under 5 years", "15 years or more"], age.Bars.Select(b => b.Label));

        var calls = new[] { new ServiceCall(1, 1, Today.AddMonths(-6), Today.AddMonths(-6), "GE", null) };
        var mtbf = FleetAnalytics.TimeBetweenServiceCalls(units, calls, Today);
        Assert.Equal(["GE Revolution"], mtbf.Bars.Select(b => b.Label));
    }

    // ------------------------------------------------------------------ register health strip, Check Data

    [Fact]
    public void The_health_strip_counts_now_and_rebuilds_earlier_month_ends_from_test_dates()
    {
        var units = new[]
        {
            Unit(1, lastTested: Today.AddMonths(-13)),   // overdue now; tested 13 months ago, so not overdue 2 months ago
            Unit(2, lastTested: Today.AddMonths(-1)),
            Unit(3, set: u => u.ServiceStatus = UnitServiceStatus.OutOfService)
        };
        var tests = new Dictionary<int, IReadOnlyList<DateTime>>
        {
            [1] = [Today.AddMonths(-13)], [2] = [Today.AddMonths(-1), Today.AddMonths(-13)]
        };
        var followUps = new List<(DateTime, DateTime?)> { (Today.AddMonths(-3), null), (Today.AddMonths(-5), Today.AddMonths(-4)) };

        var measures = FleetHealth.Build(units, Intervals, tests, followUps, Today).ToDictionary(m => m.Name);
        Assert.Equal(1, measures[FleetHealth.Overdue].Now);
        Assert.Equal(6, measures[FleetHealth.Overdue].Trend.Count);
        Assert.Equal(0, measures[FleetHealth.Overdue].Trend[3]);   // two month ends ago both units were in date
        Assert.Equal(1, measures[FleetHealth.OutOfService].Now);
        Assert.Empty(measures[FleetHealth.OutOfService].Trend);
        Assert.Equal(1, measures[FleetHealth.OpenFollowUps].Now);
        Assert.Equal(1, measures[FleetHealth.OpenFollowUps].Trend[0]);   // the resolved one was open at the end of January
        Assert.Equal(0, measures[FleetHealth.OpenFollowUps].Trend[1]);
    }

    [Fact]
    public void Check_data_finds_missing_and_duplicate_serials_rooms_spelled_two_ways_and_missing_physicists()
    {
        var units = new[]
        {
            Unit(1, set: u => { u.SerialNumber = "AB-123"; u.Room = "Room 4"; u.Owner = "Pat"; u.ReferenceModelID = 1; }),
            Unit(2, set: u => { u.SerialNumber = "ab123"; u.Room = "Rm. 4"; u.Owner = "Pat"; u.ReferenceModelID = 1; }),
            Unit(3, set: u => { u.SerialNumber = null; u.Room = "room 4"; u.ReferenceModelID = 1; u.Owner = "Pat"; }),
            Unit(4, set: u => { u.InstallDate = Today.AddYears(-2); u.Owner = null; u.ReferenceModelID = 1; }),
            Unit(5, set: u => { u.SerialNumber = null; u.ServiceStatus = UnitServiceStatus.Retired; })   // retired: left out
        };

        var problems = UnitDataCheck.Find(units, new Dictionary<int, string> { [1] = "Alpha Clinic" }, Today);
        Assert.Equal(
        [
            UnitDataProblemKind.MissingSerial, UnitDataProblemKind.DuplicateSerial, UnitDataProblemKind.RoomSpelledTwoWays,
            UnitDataProblemKind.NeverTestedInstalledLong, UnitDataProblemKind.NoPhysicist
        ], problems.Select(p => p.Kind));
        Assert.Equal([3], problems[0].UnitIds);
        Assert.Equal([1, 2], problems[1].UnitIds);
        Assert.Equal([1, 2, 3], problems[2].UnitIds);
        Assert.Equal("Rm. 4", problems[2].MergeTo);   // three spellings once each: the first in order wins
        Assert.Equal(UnitDataCheck.RoomKey("Room 4"), UnitDataCheck.RoomKey("rm 4"));
        Assert.NotEqual(UnitDataCheck.RoomKey("Room 4"), UnitDataCheck.RoomKey("Room 40"));
    }

    [Fact]
    public void A_replacement_unit_keeps_the_site_room_physicist_and_interval_of_the_retired_one()
    {
        var old = Unit(1, set: u => { u.Room = "CT 2"; u.Owner = "Pat"; u.TestIntervalMonths = 6; u.Department = "Imaging"; });
        var replacement = Units.ReplacementOf(old);
        Assert.Equal((old.SiteID, "CT 2", "Pat", 6, "Imaging", Modalities.CT),
            (replacement.SiteID, replacement.Room, replacement.Owner, replacement.TestIntervalMonths, replacement.Department, replacement.Modality));
        Assert.Null(replacement.id);
        Assert.Null(replacement.SerialNumber);
    }
}
