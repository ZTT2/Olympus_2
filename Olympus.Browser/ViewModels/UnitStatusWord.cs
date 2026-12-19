using System;
using System.Globalization;
using Olympus.Look;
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
            UnitDueState.NeverTested => new(ClientText.Get("Status.NeverTested"), ClientText.Get("Status.NeverTestedTip"), IsBad: true),
            UnitDueState.Overdue => new(ClientText.Get("Status.Overdue"), ClientText.Format("Status.OverdueTip", Days(-days), PageFormat.Date(nextDue)), IsBad: true),
            UnitDueState.DueSoon => new(ClientText.Get("Status.DueSoon"),
                days == 0 ? ClientText.Get("Status.DueToday") : ClientText.Format("Status.DueSoonTip", Days(days), PageFormat.Date(nextDue)), IsWarn: true),
            UnitDueState.UpToDate => new(ClientText.Get("Status.Current"), ClientText.Format("Status.CurrentTip", PageFormat.Date(nextDue)), IsOk: true),
            UnitDueState.NotScheduled => new(ClientText.Get("Status.NotScheduled"), ClientText.Get("Status.NotScheduledTip")),
            UnitDueState.Retired => new(ClientText.Get("Status.Retired"), ClientText.Get("Status.RetiredTip")),
            _ => new(state, "")
        };
    }

    private static string Days(int days) => ClientText.Count(days, "Count.Day", "Count.Days");
}

/// <summary>Dates, counts and joined details as the pages write them.</summary>
public static class PageFormat
{
    public const string None = "—";

    public static string Date(DateOnly? date) => date is { } day ? ClientText.Date(day) : None;

    public static string OrNone(string? text) => string.IsNullOrWhiteSpace(text) ? None : text.Trim();

    /// <summary>The parts that hold something, with a dot between them.</summary>
    public static string Join(params string?[] parts) => string.Join(" · ", Array.FindAll(parts, p => !string.IsNullOrWhiteSpace(p)));

    public static string Count(int count, string one, string many) => $"{count.ToString(CultureInfo.InvariantCulture)} {(count == 1 ? one : many)}";

    /// <summary>A stored time stamp (<see cref="ClientTime.Format"/>) as "14:05" today, else "8 Nov, 14:05", with the year when it is not this year's.</summary>
    public static string Time(string? stamp, DateTime now)
    {
        if (!DateTime.TryParse(stamp, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)) return stamp ?? "";
        var clock = time.ToString("HH:mm", CultureInfo.InvariantCulture);
        return time.Date == now.Date ? clock
            : time.Year == now.Year ? $"{ClientText.DayMonth(time)}, {clock}"
            : $"{ClientText.Date(DateOnly.FromDateTime(time))}, {clock}";
    }
}
