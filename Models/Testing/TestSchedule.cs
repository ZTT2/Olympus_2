using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Testing;

/// <summary>Where a unit stands against its test interval.</summary>
public enum DueState
{
    /// <summary>The unit's interval is "not scheduled".</summary>
    NotScheduled,

    /// <summary>No completed test yet: due now.</summary>
    NeverTested,
    Overdue,

    /// <summary>Due within <see cref="TestSchedule.DueSoonDays"/> days.</summary>
    DueSoon,
    UpToDate,

    /// <summary>The unit is retired: never due, like Not scheduled, but shown as Retired.</summary>
    Retired,

    /// <summary>Staff set the unit Out of service: its due date waits until it is in service again (Q76).</summary>
    Paused
}

/// <summary>A unit's next test: when it was last tested, the interval that applies and when it is due.</summary>
public sealed record DueItem(Units Unit, string? SiteName, int? IntervalMonths, bool IsOverride, DateTime? LastTested,
    DateTime? NextDue, DueState State, DateTime Today)
{
    private static CultureInfo C => CultureInfo.CurrentCulture;

    public string UnitLabel => Units.MakeModelLabel(Unit);

    public string Detail => string.Join(" · ", new[]
    {
        SiteName, Modalities.Normalize(Unit.Modality),
        string.IsNullOrWhiteSpace(Unit.Room) ? null : $"Room {Unit.Room}",
        string.IsNullOrWhiteSpace(Unit.SerialNumber) ? null : $"S/N {Unit.SerialNumber}"
    }.Where(x => !string.IsNullOrWhiteSpace(x)));

    public string NextDueDisplay => NextDue?.ToString("d", C) ?? (State == DueState.NeverTested ? "Now" : "—");

    public int? DaysUntilDue => NextDue is { } d ? (int)(d.Date - Today.Date).TotalDays : null;

    public string StateText => State switch
    {
        DueState.NotScheduled => "Not scheduled",
        DueState.Retired => "Retired",
        DueState.Paused => PausedDue is { } was ? $"Paused, was due {was.ToString("d", C)}" : "Paused",
        DueState.NeverTested => "Never tested",
        DueState.Overdue => DaysUntilDue is { } d ? $"{(-d).Plural("day")} overdue" : "Overdue",
        DueState.DueSoon => DaysUntilDue switch { 0 => "Due today", { } d => $"Due in {d.Plural("day")}", _ => "Due soon" },
        _ => "Up to date"
    };

    public string IntervalText => TestSchedule.IntervalText(IntervalMonths) + (IsOverride ? " (this unit)" : SiteRule is { IntervalMonths: not null } ? " (site rule)" : "");

    /// <summary>The due date that waits while the unit is out of service (<see cref="DueState.Paused"/>): an overdue test stays readable.</summary>
    public DateTime? PausedDue { get; init; }

    /// <summary>The site's own test rule that applies to the unit (SWS.07; null when the unit's own interval or none applies).</summary>
    public SiteTestRule? SiteRule { get; init; }

    /// <summary>Why the unit is due when it is: the site rule's reason and required tests ("Why: State rule · Required: acceptance").</summary>
    public string? DueReason => SiteRule is null ? null
        : string.Join(" · ", new[]
        {
            string.IsNullOrWhiteSpace(SiteRule.Reason) ? "Site rule" : SiteRule.Reason.Trim(),
            string.IsNullOrWhiteSpace(SiteRule.RequiredTests) ? null : "Required: " + SiteRule.RequiredTests.Trim()
        }.Where(s => s is not null));

    /// <summary>The same unit with no due date: a unit of an archived site (Q75).</summary>
    public DueItem NotDue() => State == DueState.Retired ? this : this with { NextDue = null, State = DueState.NotScheduled };

    public bool IsOverdue => State is DueState.Overdue or DueState.NeverTested;
    public bool IsDueSoon => State == DueState.DueSoon;
    public bool NeedsAttention => State is DueState.Overdue or DueState.NeverTested or DueState.DueSoon;

    /// <summary>How the name of every "Test due" calendar task starts. The name is the only link between the task and the unit's test.</summary>
    public const string TaskNamePrefix = "Test due: ";

    /// <summary>The calendar task name used when the test is added to the schedule.</summary>
    public string TaskName => $"{TaskNamePrefix}{UnitLabel}" + (string.IsNullOrWhiteSpace(Unit.SerialNumber) ? "" : $" (S/N {Unit.SerialNumber})");
}

/// <summary>
/// An interval in a combo box (months; 0 = not scheduled; null = the modality's standard interval, units only;
/// <see cref="TestSchedule.CustomChoice"/> = "Custom…", which asks for a number of months and is never stored).
/// Choices are equal when their months are, so a rebuilt list keeps the selection.
/// </summary>
public sealed record IntervalChoice(int? Months, string Label)
{
    /// <summary>The "Custom…" entry: the months come from a field beside the combo box.</summary>
    public bool IsCustom => Months == TestSchedule.CustomChoice;

    public bool Equals(IntervalChoice? other) => other is not null && other.Months == Months;
    public override int GetHashCode() => Months.GetHashCode();
    public override string ToString() => Label;
}

/// <summary>
/// Test intervals and due dates. Each modality has a standard interval (Admin › Test Intervals, 12 months unless
/// changed) and any unit can override it with its own (unit editor › Test interval; 0 = not scheduled). A unit is
/// due its interval after its latest completed test; a unit never tested is due now.
/// </summary>
public static class TestSchedule
{
    public const int DefaultIntervalMonths = 12;

    /// <summary>"Due soon" means due within this many days.</summary>
    public const int DueSoonDays = 30;

    /// <summary>Interval choices offered in the editors (months; 0 = not scheduled).</summary>
    public static readonly IReadOnlyList<int> StandardIntervals = new[] { 1, 3, 6, 12, 24, 36, 0 };

    /// <summary>The months value of the "Custom…" choice (a marker for the editors; never stored).</summary>
    public const int CustomChoice = -1;

    /// <summary>The longest custom interval (10 years).</summary>
    public const int MaxCustomMonths = 120;

    public const string CustomLabel = "Custom…";

    public static readonly string CustomProblem =
        $"Enter a whole number of months from 1 to {MaxCustomMonths}.";

    /// <summary>A custom interval typed by the user: a whole number of months from 1 to <see cref="MaxCustomMonths"/>.</summary>
    public static bool TryParseCustom(string? text, out int months) =>
        int.TryParse(text?.Trim(), NumberStyles.None, CultureInfo.CurrentCulture, out months)
        && months >= 1 && months <= MaxCustomMonths;

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS TestIntervals (
                                   Modality  TEXT NOT NULL PRIMARY KEY COLLATE NOCASE,
                                   IntervalMonths  INTEGER NOT NULL);
                               """);
        // Added with due dates: a unit's own interval (null = its modality's standard interval).
        Db.EnsureColumns(connection, "Units", ("TestIntervalMonths", "INTEGER"));
    }

    public static string IntervalText(int? months) => months switch
    {
        null or 0 => "Not scheduled",
        1 => "Every month",
        12 => "Every 12 months",
        { } m => $"Every {m.ToString(CultureInfo.CurrentCulture)} months"
    };

    /// <summary>Choices for a modality's standard interval: the standard ones, a stored custom one, then "Custom…".</summary>
    public static List<IntervalChoice> ModalityChoices(int current)
    {
        var months = current < 0 || StandardIntervals.Contains(current) ? StandardIntervals : StandardIntervals.Append(current);
        var choices = months.Distinct().OrderBy(m => m == 0 ? int.MaxValue : m)
            .Select(m => new IntervalChoice(m, IntervalText(m))).ToList();
        choices.Add(new IntervalChoice(CustomChoice, CustomLabel));
        return choices;
    }

    /// <summary>Choices for a unit: its modality's standard interval first, then the overrides.</summary>
    public static List<IntervalChoice> UnitChoices(int? standardMonths, int? current)
    {
        var choices = new List<IntervalChoice>
        {
            new(null, $"Standard ({IntervalText(standardMonths).ToLower(CultureInfo.CurrentCulture)})")
        };
        var months = current is >= 0 and var c && !StandardIntervals.Contains(c) ? StandardIntervals.Append(c) : StandardIntervals;
        choices.AddRange(months.Distinct().OrderBy(m => m == 0 ? int.MaxValue : m)
            .Select(m => new IntervalChoice(m, m == 0 ? "Not scheduled (this unit)" : IntervalText(m) + " (this unit)")));
        choices.Add(new IntervalChoice(CustomChoice, CustomLabel));
        return choices;
    }

    /// <summary>
    /// The standard interval of every modality (stored, or <see cref="DefaultIntervalMonths"/>), with every site's own test rules
    /// beside them (<see cref="IntervalTable"/>, SWS.07).
    /// </summary>
    public static IntervalTable GetIntervals()
    {
        var result = new IntervalTable();
        foreach (var m in Modalities.All) result[m] = DefaultIntervalMonths;
        foreach (var (modality, months) in Db.Query("SELECT Modality, IntervalMonths FROM TestIntervals",
                     r => (r.Str(0) ?? string.Empty, r.Int(1) ?? DefaultIntervalMonths)))
        {
            var key = Modalities.Normalize(modality) ?? modality;
            if (key.Length > 0) result[key] = Math.Max(0, months);
        }

        foreach (var rule in SiteTestRules.All()) result.AddRule(rule);
        return result;
    }

    /// <summary>
    /// Sets a modality's standard interval (months; 0 = not scheduled). A change is audited like a unit's own interval:
    /// entity <c>TestInterval</c> keyed by the modality, field <c>TestIntervalMonths</c> (WP-03d, M03-6).
    /// </summary>
    public static void SetInterval(string modality, int months) => SetIntervals(new[] { (modality, months) });

    /// <summary>
    /// Sets several modalities' standard intervals in one transaction (an interval preset, ADM.08); each change is audited
    /// as <see cref="SetInterval"/> audits one. Nothing is saved when any interval is negative.
    /// </summary>
    public static void SetIntervals(IEnumerable<(string Modality, int Months)> intervals)
    {
        ArgumentNullException.ThrowIfNull(intervals);
        ClientAccess.EnsureCanEdit();
        var list = intervals.ToList();
        if (list.Any(i => i.Months < 0)) throw new ArgumentOutOfRangeException(nameof(intervals), "The interval can't be negative.");
        if (list.Count == 0) return;
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        foreach (var (modality, months) in list) SetInterval(transaction, modality, months);
        transaction.Commit();
    }

    private static void SetInterval(SqliteTransaction transaction, string modality, int months)
    {
        var key = Modalities.Normalize(modality) ?? modality;
        var before = Db.Query(transaction, "SELECT IntervalMonths FROM TestIntervals WHERE Modality = $m", r => r.Int(0), ("$m", key))
            .FirstOrDefault() ?? DefaultIntervalMonths;
        Db.Execute(transaction, """
                                INSERT INTO TestIntervals (Modality, IntervalMonths, Uid) VALUES ($m, $i, $uid)
                                ON CONFLICT(Modality) DO UPDATE SET IntervalMonths = excluded.IntervalMonths
                                """, ("$m", key), ("$i", months), ("$uid", SyncStore.IntervalUid(key)));
        AuditTrail.RecordChanges(transaction, AuditEntity, key, new (string, string?, string?)[]
        {
            ("TestIntervalMonths", before.ToString(CultureInfo.InvariantCulture), months.ToString(CultureInfo.InvariantCulture))
        });
    }

    /// <summary>The audit entity of a modality's standard interval (the entity ID is the modality).</summary>
    public const string AuditEntity = "TestInterval";

    /// <summary>The interval that applies to the unit (null = not scheduled) and whether it is the unit's own.</summary>
    public static (int? Months, bool IsOverride) IntervalFor(Units unit, IReadOnlyDictionary<string, int> intervals)
    {
        if (unit.TestIntervalMonths is { } own) return (own > 0 ? own : null, true);
        // A site's own rule replaces the standard interval at that site (SWS.07); a rule with only required tests keeps it.
        if ((intervals as IntervalTable)?.RuleFor(unit) is { IntervalMonths: { } ruled }) return (ruled > 0 ? ruled : null, false);
        var key = Modalities.Normalize(unit.Modality) ?? string.Empty;
        var standard = intervals.TryGetValue(key, out var m) ? m : DefaultIntervalMonths;
        return (standard > 0 ? standard : null, false);
    }

    public static DateTime? NextDue(DateTime? lastTested, int? months) =>
        lastTested is { } last && months is > 0 ? last.Date.AddMonths(months.Value) : null;

    public static DueState StateOf(DateTime? lastTested, int? months, DateTime today)
    {
        if (months is not > 0) return DueState.NotScheduled;
        if (lastTested is null) return DueState.NeverTested;
        var due = NextDue(lastTested, months)!.Value;
        if (due < today.Date) return DueState.Overdue;
        return due <= today.Date.AddDays(DueSoonDays) ? DueState.DueSoon : DueState.UpToDate;
    }

    /// <summary>
    /// The unit's due item; a retired unit is never due (<see cref="DueState.Retired"/>, no next due date), and the date of a unit that staff set
    /// Out of service waits (<see cref="DueState.Paused"/>, Q76). A site's own mark that a unit is down changes nothing here.
    /// </summary>
    public static DueItem Evaluate(Units unit, IReadOnlyDictionary<string, int> intervals, DateTime today, string? siteName = null)
    {
        var (months, isOverride) = IntervalFor(unit, intervals);
        var rule = isOverride ? null : (intervals as IntervalTable)?.RuleFor(unit);
        if (unit.IsRetired) return new DueItem(unit, siteName, months, isOverride, unit.LastTested, null, DueState.Retired, today.Date) { SiteRule = rule };
        if (!unit.IsInService && months is > 0)
            return new DueItem(unit, siteName, months, isOverride, unit.LastTested, null, DueState.Paused, today.Date)
                { SiteRule = rule, PausedDue = NextDue(unit.LastTested, months) };
        return new DueItem(unit, siteName, months, isOverride, unit.LastTested, NextDue(unit.LastTested, months),
            StateOf(unit.LastTested, months, today), today.Date) { SiteRule = rule };
    }

    /// <summary>Every unit's due item, most urgent first (never tested, overdue, then by due date).</summary>
    public static List<DueItem> GetSchedule(IEnumerable<Units> units, IEnumerable<Sites> sites, DateTime today)
    {
        var names = sites.Where(s => s.SiteID is not null).GroupBy(s => s.SiteID!.Value)
            .ToDictionary(g => g.Key, g => g.First().Name);
        var intervals = GetIntervals();
        return units
            .Select(u => Evaluate(u, intervals, today, u.SiteID is { } id && names.TryGetValue(id, out var n) ? n : null))
            .OrderBy(i => i.State switch
            {
                DueState.NeverTested => 0, DueState.Overdue => 1, DueState.DueSoon => 2, DueState.UpToDate => 3, DueState.NotScheduled => 4, _ => 5
            })
            .ThenBy(i => i.NextDue ?? DateTime.MaxValue)
            .ThenBy(i => i.UnitLabel, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// True when the unit's test is already on the calendar: an open task linked to the unit, or one with the unit's task
    /// name. The same rule as the work state's "Scheduled" (<see cref="UnitWork.For"/>).
    /// </summary>
    public static bool HasOpenTask(DueItem item) =>
        item.Unit.id is { } id && CalendarTaskRepository.OpenTaskUnitIds().Contains(id) || HasOpenTask(item.TaskName);

    /// <summary>True when the calendar already has an open (not completed) task with this name.</summary>
    public static bool HasOpenTask(string taskName)
    {
        try
        {
            using var connection = Db.Open();
            return Db.ScalarLong(connection, "SELECT COUNT(*) FROM CalendarTasks WHERE Name = $n AND IsCompleted = 0",
                ("$n", taskName)) > 0;
        }
        catch (SqliteException)
        {
            return false;   // no calendar tables in this database yet
        }
    }
}
