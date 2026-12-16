using System;
using System.Globalization;
using Olympus.Sync.Contracts;

namespace Olympus.Browser.ViewModels;

/// <summary>What a status pill says, its colour and a sentence beside it: a unit's due state (glossary.md: Unit status word) or a test's result.</summary>
public sealed record UnitStatusWord(string Word, string Detail, bool IsBad = false, bool IsWarn = false, bool IsOk = false)
{
    public static UnitStatusWord Of(string state, DateOnly? nextDue, DateOnly today)
    {
        var days = nextDue is { } due ? due.DayNumber - today.DayNumber : 0;
        return state switch
        {
            UnitDueState.NeverTested => new("Never tested", "No completed test on record", IsBad: true),
            UnitDueState.Overdue => new("Overdue", $"{Days(-days)} overdue, since {PageFormat.Date(nextDue)}", IsBad: true),
            UnitDueState.DueSoon => new("Due in 30 days", days == 0 ? "Due today" : $"Due in {Days(days)}, on {PageFormat.Date(nextDue)}", IsWarn: true),
            UnitDueState.UpToDate => new("Current", $"Next due {PageFormat.Date(nextDue)}", IsOk: true),
            UnitDueState.NotScheduled => new("Not scheduled", "No test interval is set"),
            UnitDueState.Retired => new("Retired", "No more tests are due"),
            _ => new(state, "")
        };
    }

    private static string Days(int days) => PageFormat.Count(days, "day", "days");
}

/// <summary>Dates, counts and joined details as the pages write them.</summary>
public static class PageFormat
{
    public const string None = "—";

    public static string Date(DateOnly? date) => date?.ToString("d MMM yyyy", CultureInfo.InvariantCulture) ?? None;

    public static string OrNone(string? text) => string.IsNullOrWhiteSpace(text) ? None : text.Trim();

    /// <summary>The parts that hold something, with a dot between them.</summary>
    public static string Join(params string?[] parts) => string.Join(" · ", Array.FindAll(parts, p => !string.IsNullOrWhiteSpace(p)));

    public static string Count(int count, string one, string many) => $"{count.ToString(CultureInfo.InvariantCulture)} {(count == 1 ? one : many)}";

    /// <summary>A stored time stamp (<see cref="ClientTime.Format"/>) as "14:05" today, else "8 Nov, 14:05", with the year when it is not this year's.</summary>
    public static string Time(string? stamp, DateTime now)
    {
        if (!DateTime.TryParse(stamp, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)) return stamp ?? "";
        return time.ToString(time.Date == now.Date ? "HH:mm" : time.Year == now.Year ? "d MMM, HH:mm" : "d MMM yyyy, HH:mm", CultureInfo.InvariantCulture);
    }
}
