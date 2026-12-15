using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Boards;
using Olympus_2.Models.Records;
using Olympus_2.Models.Testing;
using Olympus_2.Services;

namespace Olympus_2.Models.Planning;

/// <summary>One task of the day in the preview: where it goes, and what is wrong with that (holiday, time off, hours, another task at the same time).</summary>
public sealed record DayMove(CalendarTask Task, TaskPlace From, TaskPlace To, IReadOnlyList<string> Clashes)
{
    public string Name => Task.Name;
    public bool HasClashes => Clashes.Count > 0;
    public string ClashText => string.Join("\n", Clashes);

    /// <summary>"09:00–12:00 · Cedar Ridge", or "All day · …".</summary>
    public string Detail => string.Join(" · ", new[] { DayReschedule.TimeText(From.StartAt, From.EndAt), Task.SiteName }.Where(t => !string.IsNullOrWhiteSpace(t)));
}

/// <summary>What Reschedule Day will do: the tasks that move, with their clashes, and the tasks that stay and why.</summary>
public sealed record DayReschedulePlan(DateTime FromDay, DateTime ToDay, string FromPerson, string ToPerson, bool ChangesPerson, IReadOnlyList<DayMove> Moves,
    IReadOnlyList<string> Staying)
{
    /// <summary>The comment that told a colleague about the day, once it is moved; Undo takes it back.</summary>
    public long? NoticeId { get; init; }

    public int Clashes => Moves.Count(m => m.HasClashes);
    public bool ChangesDay => FromDay.Date != ToDay.Date;

    /// <summary>The sites the moved tasks are at, one draft message each.</summary>
    public IReadOnlyList<(int SiteId, string Name)> Sites => Moves.Where(m => m.Task.WorkSiteId is not null)
        .GroupBy(m => m.Task.WorkSiteId!.Value).Select(g => (g.Key, g.First().Task.SiteName.TextOr("Site"))).ToList();
}

/// <summary>
/// Reschedule Day (Q15): one person's visits and tasks of a day move together to another day, to a colleague, or both. Each keeps its time
/// of day and length. The preview names what clashes; nothing is refused for a clash. Tasks that began on an earlier day, wait on another
/// task or are time away stay. The sites get draft messages, which Olympus never sends.
/// </summary>
public static class DayReschedule
{
    public static DayReschedulePlan Preview(User from, DateTime day, DateTime newDay, User to)
    {
        day = day.Date;
        newDay = newDay.Date;
        var staying = new List<string>();
        var moving = new List<CalendarTask>();
        foreach (var task in CalendarTaskRepository.OpenTasksOn(from.UserId ?? 0, day))
        {
            if (task.Kind == TaskKind.Away) staying.Add($"{task.Name}: time away does not move.");
            else if (task.StartAt.Date < day) staying.Add($"{task.Name}: began on {PlanningText.Day(task.StartAt)}. Move it from its own day.");
            else if (task.WaitingText is { } waiting) staying.Add($"{task.Name}: {waiting}");
            else moving.Add(task);
        }

        var shift = newDay - day;
        var changesPerson = to.UserId != from.UserId;
        var bookings = moving.Select(t => Booking.Of(t, t.StartAt + shift, t.EndAt + shift) with { UserId = to.UserId, UserName = to.DisplayName }).ToList();
        var warnings = BookingWarnings.For(bookings);
        var ids = moving.Select(t => t.Id).ToHashSet();
        var there = CalendarTaskRepository.OpenTasksOn(to.UserId ?? 0, newDay).Where(t => !ids.Contains(t.Id) && t.Kind != TaskKind.Away).ToList();
        var moves = moving.Select((t, i) => new DayMove(t, new TaskPlace(t.Id, from.UserId ?? 0, t.StartAt, t.EndAt),
            new TaskPlace(t.Id, to.UserId ?? 0, t.StartAt + shift, t.EndAt + shift),
            warnings[i].Select(w => w.Text).Concat(there.Where(o => Overlap(bookings[i], o)).Select(o => $"{to.DisplayName} has {o.Name} then ({TimeText(o.StartAt, o.EndAt)})."))
                .ToList())).ToList();
        return new DayReschedulePlan(day, newDay, from.DisplayName, to.DisplayName, changesPerson, moves, staying);
    }

    /// <summary>Two timed tasks that share time, or two all-day visits; an all-day task beside a timed one is no clash.</summary>
    private static bool Overlap(Booking booking, CalendarTask other)
    {
        var otherAllDay = Booking.IsWholeDays(other.StartAt, other.EndAt);
        if (booking.IsAllDay != otherAllDay) return false;
        if (booking.IsAllDay && !(booking.IsSiteWork && Booking.IsSiteWorkTask(other.Kind, other.Name) && booking.SiteId != other.WorkSiteId)) return false;
        return other.StartAt < booking.End && other.EndAt > booking.Start;
    }

    public static string TimeText(DateTime start, DateTime end) => Booking.IsWholeDays(start, end) ? "All day"
        : $"{start.ToString("HH:mm", CultureInfo.CurrentCulture)}–{end.ToString("HH:mm", CultureInfo.CurrentCulture)}";

    /// <summary>
    /// Moves the day. A colleague who gets it is told in the notification centre, by one comment on the day's first task that names them
    /// and every task. Returns the plan as Undo needs it.
    /// </summary>
    public static DayReschedulePlan Apply(DayReschedulePlan plan, User actor)
    {
        long? notice = null;
        CalendarTaskRepository.MovePlaces(plan.Moves.Select(m => (m.From, m.To)).ToList(), actor, also: transaction =>
        {
            if (!plan.ChangesPerson || plan.Moves[0].To.UserId == actor.UserId) return;
            var whose = plan.FromPerson == actor.DisplayName ? "" : $" They were {plan.FromPerson}'s.";
            notice = RecordComments.Add(transaction, CalendarTaskRepository.Entity, plan.Moves[0].Task.Id, CommentKind.Comment,
                $"@{plan.ToPerson} You have {plan.Moves.Count.Plural("new task")} on {PlanningText.Day(plan.ToDay)}: {string.Join(", ", plan.Moves.Select(m => m.Name))}.{whose}", actor).Id;
        });
        return plan with { NoticeId = notice };
    }

    /// <summary>One undo for the whole day, the colleague's notice included; refused when any of the tasks changed since.</summary>
    public static void Undo(DayReschedulePlan plan, User actor) =>
        CalendarTaskRepository.MovePlaces(plan.Moves.Select(m => (m.To, m.From)).ToList(), actor, undo: true, also: transaction =>
        {
            if (plan.NoticeId is { } id) Db.Execute(transaction, "DELETE FROM RecordComments WHERE ID = $id AND UserID = $u", ("$id", id), ("$u", actor.UserId));
        });

    /// <summary>The draft message to a site about its moved visits. Names only the site's own work and the people by display name.</summary>
    public static LetterDraft Draft(DayReschedulePlan plan, int siteId, string siteName, SiteContact? contact)
    {
        var mine = plan.Moves.Where(m => m.Task.WorkSiteId == siteId).ToList();
        var oldDay = plan.FromDay.ToString("dddd d MMMM yyyy", CultureInfo.CurrentCulture);
        var newDay = plan.ToDay.ToString("dddd d MMMM yyyy", CultureInfo.CurrentCulture);
        var times = mine.Where(m => !Booking.IsWholeDays(m.To.StartAt, m.To.EndAt)).Select(m => TimeText(m.To.StartAt, m.To.EndAt)).Distinct().ToList();
        var when = times.Count == 0 ? newDay : $"{newDay}, {string.Join(" and ", times)}";
        var what = plan.ChangesDay
            ? $"We need to move our visit to {siteName} from {oldDay}.\n\nThe new time is {when}." + (plan.ChangesPerson ? $" {plan.ToPerson} will come in place of {plan.FromPerson}." : string.Empty)
            : $"{plan.ToPerson} will come to {siteName} on {when} in place of {plan.FromPerson}. The time does not change.";
        var body = $"Dear {(contact?.Name).TextOr("colleagues")},\n\n{what}\n\nPlease tell us if this does not suit you.\n\nKind regards,\n{plan.FromPerson}";
        var recipient = contact?.Email is { Length: > 0 } email ? new EmailAddress(email, contact.Name) : null;
        return new LetterDraft((contact?.Name).TextOr(siteName), recipient, plan.ChangesDay ? $"Visit to {siteName}: new date" : $"Visit to {siteName}: {plan.ToPerson} will come", body);
    }

    /// <summary>One draft for each affected site, to its contact for messages, else its main contact.</summary>
    public static IReadOnlyList<LetterDraft> Drafts(DayReschedulePlan plan) => plan.Sites
        .Select(s => Draft(plan, s.SiteId, s.Name, ContactNotices.RecipientsFor(SiteContacts.ForSite(s.SiteId), ContactNotices.Messages).FirstOrDefault())).ToList();
}
