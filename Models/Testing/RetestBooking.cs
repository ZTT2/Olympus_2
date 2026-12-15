using System;
using System.Globalization;
using System.Linq;

namespace Olympus_2.Models.Testing;

/// <summary>
/// *Book retest* (the corrective action loop): once a service call that fixes follow-ups is closed, the unit's retest goes on
/// the calendar as an all-day task named like the Schedule's "Test due" task (<see cref="DueItem.TaskName"/>) and linked to
/// the unit, so the unit's work state shows Scheduled.
/// </summary>
public static class RetestBooking
{
    /// <summary>Whether to offer Book retest after a save: the call is closed and fixes at least one follow-up.</summary>
    public static bool ShouldOffer(DateTime? closedDate, int linkedFollowUps) => closedDate is not null && linkedFollowUps > 0;

    /// <summary>The name of the unit's retest task: the unit's "Test due" task name.</summary>
    public static string TaskName(Units unit) =>
        TestSchedule.Evaluate(unit, TestSchedule.GetIntervals(), DateTime.Today).TaskName;

    /// <summary>True when the unit already has an open calendar task (linked to it, or with its task name).</summary>
    public static bool IsBooked(Units unit) =>
        TestSchedule.HasOpenTask(TestSchedule.Evaluate(unit, TestSchedule.GetIntervals(), DateTime.Today));

    /// <summary>
    /// Adds the retest task on <paramref name="day"/>, assigned to <paramref name="actor"/>, and returns its ID; null (nothing
    /// added) when the unit's test is already on the calendar. <paramref name="call"/> names the fix in the description, or <paramref name="reason"/> when given.
    /// </summary>
    public static int? Book(Units unit, ServiceCall? call, DateTime day, User actor, string? reason = null)
    {
        if (unit.id is not { } unitId) throw new ArgumentException("The unit is not saved.", nameof(unit));
        if (IsBooked(unit)) return null;
        var task = new CalendarTask
        {
            Name = TaskName(unit),
            Description = reason ?? (call is null
                ? "Retest after service"
                : $"Retest after service: {call.Vendor}, closed {call.ClosedDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}"),
            StartAt = day.Date,
            EndAt = day.Date.AddDays(1),
            AssignedUserId = actor.UserId ?? 0,
            AssignedUserName = actor.DisplayName,
            UnitId = unitId,
            SiteId = unit.SiteID,
        };
        return CalendarTaskRepository.SaveTask(task, Enumerable.Empty<TaskAttachment>(), Enumerable.Empty<int>(), actor);
    }
}
