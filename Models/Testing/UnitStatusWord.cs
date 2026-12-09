using System;
using System.Collections.Generic;
using System.Globalization;

namespace Olympus_2.Models.Testing;

/// <summary>
/// A unit's status as one word and a tone (standard S5, EQM-09): the words the unit register's Status column and filter use, and
/// that the hub and Dashboard lists can share. The exact due text ("12 days overdue") stays in <see cref="DueItem.StateText"/> for
/// tooltips; the next due date has its own column.
/// </summary>
public static class UnitStatusWord
{
    public const string Overdue = "Overdue";
    public const string NeverTested = "Never tested";
    public const string Current = "Current";
    public const string NotScheduled = "Not scheduled";
    public const string OutOfService = "Out of service";
    public const string Retired = "Retired";

    /// <summary>Due within <see cref="TestSchedule.DueSoonDays"/> days: "Due in 30 days".</summary>
    public static string DueSoon { get; } =
        string.Create(CultureInfo.InvariantCulture, $"Due in {TestSchedule.DueSoonDays} days");

    /// <summary>Every word, most urgent first (the register's Status filter lists them in this order).</summary>
    public static IReadOnlyList<string> All { get; } = [Overdue, NeverTested, DueSoon, Current, NotScheduled, OutOfService, Retired];

    /// <summary>Where <paramref name="word"/> is in <see cref="All"/> (most urgent first); the last place for any other text.</summary>
    public static int Rank(string? word)
    {
        for (var i = 0; i < All.Count; i++)
            if (All[i] == word) return i;
        return All.Count;
    }

    /// <summary>The unit's word and tone (a StatusBadgeCell tone: Ok, Warn, Bad or Neutral).</summary>
    public static (string Word, string Tone) Of(Units unit, DueItem due)
    {
        ArgumentNullException.ThrowIfNull(unit);
        ArgumentNullException.ThrowIfNull(due);
        if (unit.IsRetired) return (Retired, Tone.Neutral);
        if (!unit.IsInService) return (OutOfService, Tone.Neutral);
        return due.State switch
        {
            DueState.Overdue => (Overdue, Tone.Bad),
            DueState.NeverTested => (NeverTested, Tone.Bad),
            DueState.DueSoon => (DueSoon, Tone.Warn),
            DueState.UpToDate => (Current, Tone.Ok),
            DueState.Retired => (Retired, Tone.Neutral),
            _ => (NotScheduled, Tone.Neutral)
        };
    }

    /// <summary>The status pill's tones (the names of StatusBadgeCell's S5 tones).</summary>
    public static class Tone
    {
        public const string Ok = "Ok", Warn = "Warn", Bad = "Bad", Info = "Info", Neutral = "Neutral";
    }
}
