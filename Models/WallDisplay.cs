using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Boards;
using Olympus_2.Models.Testing;

namespace Olympus_2.Models;

/// <summary>One line of the wall display: what, and a short detail. Never a patient, a dose or a client contact.</summary>
public sealed record WallLine(string Text, string Detail);

/// <summary>The four lists of the wall display (Q84), already cut to what fits a screen.</summary>
public sealed record WallDisplayData(DateTime At, IReadOnlyList<WallLine> Overdue, IReadOnlyList<WallLine> DueThisWeek, IReadOnlyList<WallLine> TodaysVisits,
    IReadOnlyList<WallLine> Whereabouts, int OverdueTotal, int DueTotal)
{
    /// <summary>Lines each list shows; the title carries the full count.</summary>
    public const int MaxLines = 8;

    /// <summary>"Overdue (12)".</summary>
    public string OverdueTitle => $"Overdue ({OverdueTotal})";

    public string DueTitle => $"Due this week ({DueTotal})";

    public string VisitsTitle => $"Today's visits ({TodaysVisits.Count})";

    /// <summary>"Updated 09:41".</summary>
    public string UpdatedText => "Updated " + At.ToString("HH:mm", CultureInfo.CurrentCulture);

    /// <summary>
    /// Builds the lists from the test schedule, the planned visits of the week and the staff names. Units are named by make and model
    /// with their site and room; people only by name. Nothing from a test result, a patient, a dose study or a contact card.
    /// </summary>
    public static WallDisplayData Build(DateTime now, IReadOnlyList<DueItem> schedule, IReadOnlyList<CalendarTask> visits, IReadOnlyList<string> staff)
    {
        var today = now.Date;
        var overdue = schedule.Where(i => i.IsOverdue).OrderBy(i => i.NextDue ?? DateTime.MinValue).ToList();
        var week = schedule.Where(i => i.IsDueSoon && i.NextDue is { } d && d.Date <= today.AddDays(7)).OrderBy(i => i.NextDue).ToList();
        var line = (DueItem i) => new WallLine(i.UnitLabel, string.Join(" · ", new[] { i.SiteName, i.StateText }.Where(s => !string.IsNullOrWhiteSpace(s))));
        var todays = visits.Where(v => v.Kind == TaskKind.Visit && v.IsScheduled && !v.IsCompleted && v.StartAt.Date == today).OrderBy(v => v.StartAt).ToList();
        var whereabouts = staff.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(s => s, StringComparer.CurrentCultureIgnoreCase).Select(person =>
        {
            var at = todays.FirstOrDefault(v => string.Equals(v.AssignedUserName, person, StringComparison.OrdinalIgnoreCase));
            return at is null ? new WallLine(person, "No visit today") : new WallLine(person, $"{at.SiteName ?? at.Name} · {at.StartAt.ToString("HH:mm", CultureInfo.CurrentCulture)}");
        }).ToList();
        return new WallDisplayData(now, overdue.Take(MaxLines).Select(line).ToList(), week.Take(MaxLines).Select(line).ToList(),
            todays.Take(MaxLines).Select(v => new WallLine($"{v.StartAt.ToString("HH:mm", CultureInfo.CurrentCulture)} {v.SiteName ?? v.Name}",
                string.IsNullOrWhiteSpace(v.AssignedUserName) ? "Nobody assigned" : v.AssignedUserName)).ToList(),
            whereabouts.Take(MaxLines * 2).ToList(), overdue.Count, week.Count);
    }

    /// <summary>Reads the lists now, for the signed-in account's view of the visits (empty lists when a read fails).</summary>
    public static WallDisplayData Read(DateTime now)
    {
        var viewer = GlobalConfig.currentUser;
        try
        {
            var schedule = TestSchedule.GetSchedule(EquipmentManager.GetUnits(), EquipmentManager.GetSites(), now.Date);
            var visits = viewer is null ? [] : CalendarTaskRepository.GetTasksInRange(now.Date, now.Date.AddDays(7), viewer);
            var staff = UserManager.GetUsers().Where(u => u.CanUsePhysicistApplications && !ClientAccess.IsClient(u)).Select(u => u.DisplayName).ToList();
            return Build(now, schedule, visits, staff);
        }
        catch (Microsoft.Data.Sqlite.SqliteException)
        {
            return new WallDisplayData(now, [], [], [], [], 0, 0);
        }
    }
}
