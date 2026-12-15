using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Models.Planning;

namespace Olympus_2.Models.Dashboard;

/// <summary>A unit to test on a planned visit.</summary>
public sealed record VisitUnit(int UnitId, string Label, string? Modality, string? Room);

/// <summary>A planned site visit (a Visit task on the calendar): its task, site, time and the units to test.</summary>
public sealed record UpcomingVisit(int TaskId, string TaskName, int SiteId, string SiteName, DateTime StartAt, DateTime EndAt,
    IReadOnlyList<VisitUnit> Units)
{
    /// <summary>"Cover for Dana Reyes" for a covered colleague's visit (Q16), else null.</summary>
    public string? CoverMark { get; init; }

    /// <summary>The account the visit's task is assigned to.</summary>
    public int AssignedUserId { get; init; }

    /// <summary>The site's name, with the cover mark.</summary>
    public string SiteText => CoverMark is null ? SiteName : $"{SiteName} · {CoverMark}";

    /// <summary>A task dated without a time of day (all day).</summary>
    public bool IsAllDay => StartAt.TimeOfDay == TimeSpan.Zero && (EndAt - StartAt).TotalHours >= 23;

    /// <summary>"Today 09:00", "Tomorrow", "Fri 20 Nov 09:00".</summary>
    public string WhenText(DateTime today)
    {
        var day = StartAt.Date == today.Date ? "Today"
            : StartAt.Date == today.Date.AddDays(1) ? "Tomorrow"
            : StartAt.ToString("ddd d MMM", CultureInfo.CurrentCulture);
        return IsAllDay ? day : $"{day} {StartAt.ToString("t", CultureInfo.CurrentCulture)}";
    }

    /// <summary>"3 units: CT 2, MR 1, MG 1"; "No units chosen yet".</summary>
    public string UnitsText => Units.Count == 0 ? "No units chosen yet"
        : $"{Units.Count.Plural("unit")}: {string.Join(", ", Units.Take(4).Select(u => u.Label))}" + (Units.Count > 4 ? ", …" : "");

    /// <summary>The modalities of the units (the kit is chosen by them).</summary>
    public IEnumerable<string?> UnitModalities => Units.Select(u => u.Modality);
}

/// <summary>One line of a visit's readiness check (DSH.02): what was checked and how it stands (Ok, Warn or Bad).</summary>
public sealed record ReadinessLine(string Text, string Tone)
{
    public bool IsProblem => Tone is "Bad" or "Warn";

    /// <summary>The pill's word: Missing, Check or Ready (S5: never colour alone).</summary>
    public string Word => VisitReadiness.WordOf(Tone);
}

/// <summary>What the readiness check reads about one visit (filled by <see cref="DashboardVisits"/>; built by hand in tests).</summary>
/// <param name="Kit">The visit packing list on the visit day (<see cref="VisitPackingList"/>).</param>
/// <param name="NoSuite">The units with no released test suite, by id, with the reason; empty when every unit has one.</param>
/// <param name="SuitesNotSetUp">The test suites are not set up on this installation yet (nothing to check).</param>
/// <param name="HasFloorMap">The site has at least one floor map.</param>
/// <param name="OnFloorMap">The units marked on the site's floor maps.</param>
/// <param name="LastReportUnsigned">The units whose last completed test is not signed.</param>
public sealed record VisitReadinessInput(UpcomingVisit Visit, IReadOnlyList<PackingLine> Kit, IReadOnlyDictionary<int, string> NoSuite,
    bool SuitesNotSetUp, bool HasFloorMap, IReadOnlySet<int> OnFloorMap, IReadOnlySet<int> LastReportUnsigned);

/// <summary>
/// The pre-visit readiness check (DSH.02): before each planned visit, the pieces that would be missed on site. Instruments whose
/// calibration has expired by the visit day or that someone else holds, units with no test suite, no floor map (or units not marked on
/// it) and a previous report not signed. Pure.
/// </summary>
public static class VisitReadiness
{
    /// <summary>Visits this many days ahead are checked.</summary>
    public const int DaysAhead = 14;

    /// <summary>At most this many units are named in one line.</summary>
    private const int Named = 3;

    public static IReadOnlyList<ReadinessLine> Check(VisitReadinessInput input)
    {
        var lines = new List<ReadinessLine>();
        var units = input.Visit.Units;
        string Names(IEnumerable<int> ids)
        {
            var labels = units.Where(u => ids.Contains(u.UnitId)).Select(u => u.Label).ToList();
            return string.Join(", ", labels.Take(Named)) + (labels.Count > Named ? $" and {labels.Count - Named} more" : "");
        }

        // Test suites for every unit.
        if (units.Count == 0) lines.Add(new ReadinessLine("No units chosen for the visit", "Warn"));
        else if (input.SuitesNotSetUp) lines.Add(new ReadinessLine("Test suites are not set up yet", "Warn"));
        else if (input.NoSuite.Count > 0) lines.Add(new ReadinessLine("No test suite for " + Names(input.NoSuite.Keys), "Bad"));
        else lines.Add(new ReadinessLine($"Suites ready for {units.Count.Plural("unit")}", "Ok"));

        // The kit on the visit day.
        if (units.Count > 0)
        {
            if (input.Kit.Count == 0) lines.Add(new ReadinessLine("No kit is set up for these units' modalities", "Warn"));
            var problems = input.Kit.Where(l => l.IsProblem).GroupBy(l => l.InstrumentId).Select(g => g.First()).ToList();
            foreach (var line in problems) lines.Add(new ReadinessLine($"{line.InstrumentName}: {line.StateText}", line.Tone));
            if (input.Kit.Count > 0 && problems.Count == 0)
            {
                var soon = input.Kit.Where(l => l.Tone == "Warn").GroupBy(l => l.InstrumentId).Select(g => g.First()).ToList();
                lines.Add(soon.Count == 0
                    ? new ReadinessLine($"Kit ready: {input.Kit.Select(l => l.InstrumentId).Distinct().Count().Plural("instrument")}", "Ok")
                    : new ReadinessLine("Kit: " + string.Join(", ", soon.Take(Named).Select(l => $"{l.InstrumentName} ({l.StateText})")), "Warn"));
            }
        }

        // The floor map.
        if (!input.HasFloorMap) lines.Add(new ReadinessLine("No floor map for the site", "Warn"));
        else if (units.Where(u => !input.OnFloorMap.Contains(u.UnitId)).Select(u => u.UnitId).ToList() is { Count: > 0 } unmarked)
            lines.Add(new ReadinessLine("Not on the floor map: " + Names(unmarked), "Warn"));
        else if (units.Count > 0) lines.Add(new ReadinessLine("Floor map marks every unit", "Ok"));

        // The previous reports.
        var unsigned = units.Where(u => input.LastReportUnsigned.Contains(u.UnitId)).Select(u => u.UnitId).ToList();
        if (unsigned.Count > 0) lines.Add(new ReadinessLine("Last report not signed: " + Names(unsigned), "Bad"));
        else if (units.Count > 0) lines.Add(new ReadinessLine("Last reports signed", "Ok"));
        return lines;
    }

    /// <summary>"Missing" for Bad, "Check" for Warn, "Ready" for Ok.</summary>
    public static string WordOf(string tone) => tone switch { "Bad" => "Missing", "Warn" => "Check", _ => "Ready" };

    /// <summary>The worst tone of the lines: Bad, else Warn, else Ok.</summary>
    public static string Worst(IEnumerable<ReadinessLine> lines)
    {
        var list = lines.ToList();
        return list.Any(l => l.Tone == "Bad") ? "Bad" : list.Any(l => l.Tone == "Warn") ? "Warn" : "Ok";
    }
}
