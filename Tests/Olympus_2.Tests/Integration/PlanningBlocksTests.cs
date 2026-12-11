using System;
using System.Linq;
using Olympus_2.Models.Planning;
using Olympus_2.Models.Testing;
using Xunit;

namespace Olympus_2.Tests.Integration;

/// <summary>The shared planning blocks: the visit packing list (#14) and the route order (#15).</summary>
public sealed class PlanningBlocksTests
{
    [Fact]
    public void PackingList_shows_each_kit_instrument_with_its_state_on_the_visit_day()
    {
        var day = new DateTime(2026, 6, 10);
        var kits = new[]
        {
            new InstrumentKit { Name = "CT kit", Modality = "CT", InstrumentIds = { 1, 2, 3, 9 } },
            new InstrumentKit { Name = "MRI kit", Modality = "MRI", InstrumentIds = { 4 } }
        };
        var instruments = new[]
        {
            new TestInstrument { Id = 1, Name = "Ion chamber", CalibrationDue = day.AddMonths(6) },
            new TestInstrument { Id = 2, Name = "Meter", CalibrationDue = day.AddDays(-1) },
            new TestInstrument { Id = 3, Name = "Phantom", CalibrationDue = day.AddYears(1) },
            new TestInstrument { Id = 4, Name = "MR phantom", CalibrationDue = day.AddYears(1) }
        };
        var bookings = new[]
        {
            new InstrumentBooking { InstrumentId = 3, StartDate = day, EndDate = day, UserId = 99, HolderName = "Dana Smith" }
        };

        var lines = VisitPackingList.Build(kits, instruments, bookings, new[] { "CT" }, day, currentUserId: 1);

        Assert.Equal(4, lines.Count);
        Assert.All(lines, l => Assert.Equal("CT kit", l.KitName));
        Assert.True(lines.Take(3).All(l => l.IsProblem));
        Assert.Contains(lines, l => l.InstrumentName == "Meter" && l.Tone == "Bad");
        Assert.Contains(lines, l => l.InstrumentName == "Phantom" && l.Tone == "Warn");
        Assert.Contains(lines, l => l.StateText == "Missing");
        Assert.Contains(lines, l => l.InstrumentName == "Ion chamber" && !l.IsProblem && l.Tone == "Ok");
        Assert.Equal("4 instruments from 1 kit, 3 need attention", VisitPackingList.Summary(lines));
        Assert.Empty(VisitPackingList.Build(kits, instruments, bookings, new[] { "Mammography" }, day, 1));
    }

    [Fact]
    public void RouteOrder_finds_the_short_order_and_keeps_sites_without_a_location_last()
    {
        // Four sites on a line west to east, given out of order, and one without a location.
        var stops = new[]
        {
            new RouteStop(1, "A", 41.0, -71.0),
            new RouteStop(3, "C", 41.0, -70.8),
            new RouteStop(2, "B", 41.0, -70.9),
            new RouteStop(5, "No map", null, null),
            new RouteStop(4, "D", 41.0, -70.7),
            new RouteStop(3, "C again", 41.0, -70.8)
        };

        var plan = RouteOrder.Plan(stops, keepFirst: true);

        Assert.Equal(new[] { "A", "B", "C", "D", "No map" }, plan.Order.Select(s => s.Name));
        Assert.Equal(3, plan.Legs.Count);
        Assert.Single(plan.WithoutLocation);
        var direct = RouteOrder.Kilometres(41.0, -71.0, 41.0, -70.7);
        Assert.Equal(direct, plan.TotalKilometres, 3);
        Assert.InRange(direct, 30, 40); // about 25 km straight, times the road factor
        Assert.StartsWith("A → B → C → D → No map · ", plan.Text);
    }

    [Fact]
    public void BoardFlow_gives_cycle_time_throughput_columns_and_longest_open()
    {
        var now = new DateTime(2026, 12, 10, 12, 0, 0);   // a Thursday
        var columns = new[]
        {
            new Olympus_2.Models.Boards.TaskBoardColumn { Id = 1, Name = "To do", Type = Olympus_2.Models.Boards.BoardColumnType.ToDo },
            new Olympus_2.Models.Boards.TaskBoardColumn { Id = 2, Name = "Done", Type = Olympus_2.Models.Boards.BoardColumnType.Done }
        };
        Olympus_2.Models.CalendarTask Done(int id, int addedDaysAgo, int doneDaysAgo) => new()
        {
            Id = id, Name = $"T{id}", IsCompleted = true, ColumnId = 2, CreatedAt = now.AddDays(-addedDaysAgo), CompletedAt = now.AddDays(-doneDaysAgo)
        };
        var finished = new[] { Done(1, 10, 2), Done(2, 5, 1), Done(3, 20, 0), Done(4, 200, 100) };
        var open = new[]
        {
            new Olympus_2.Models.CalendarTask { Id = 5, Name = "Old", ColumnId = 1, ColumnName = "To do", CreatedAt = now.AddDays(-30), AssignedUserName = "Dana" },
            new Olympus_2.Models.CalendarTask { Id = 6, Name = "New", ColumnId = 1, ColumnName = "To do", CreatedAt = now.AddDays(-1) }
        };

        var flow = Olympus_2.Models.Boards.BoardFlow.Build(open, finished, columns, now);

        Assert.Equal(3, flow.CompletedCount);                 // the one finished 100 days ago is outside the 8 weeks
        Assert.Equal(8, flow.MedianCycleDays);                // 4, 8 and 20 days
        Assert.Equal(20, flow.Cycle85Days);
        Assert.Equal(8, flow.Weeks.Count);
        Assert.Equal(3, flow.Weeks.Sum(w => w.Completed));
        Assert.Equal(3, flow.Weeks[^1].Completed);            // this week (Monday 7 Dec): finished 2, 1 and 0 days ago
        var toDo = Assert.Single(flow.Columns);
        Assert.Equal(2, toDo.Cards);
        Assert.Equal("Old", flow.LongestOpen[0].Name);
        Assert.Equal(30, flow.LongestOpen[0].DaysOpen);
        Assert.StartsWith("Median 8 days", flow.CycleText);
    }

    [Fact]
    public void RouteOrder_with_one_located_stop_has_no_legs()
    {
        var plan = RouteOrder.Plan(new[] { new RouteStop(1, "A", 41, -71), new RouteStop(2, "B", null, null) });
        Assert.Empty(plan.Legs);
        Assert.Equal(2, plan.Order.Count);
        Assert.Equal(0, RouteOrder.Length(plan.Order));
    }
}
