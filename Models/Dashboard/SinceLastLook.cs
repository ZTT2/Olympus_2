using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Testing;

namespace Olympus_2.Models.Dashboard;

/// <summary>What a line of the What changed feed is about (DSH.03); it decides what the line opens.</summary>
public enum SinceKind { FailedResult, ClientRequest, ClientAnswer, Calibration, TaskReassigned, TasksApproved }

/// <summary>One line of the What changed feed: when, a short pill ("New", "Msg", "Cal", "Task", "Done"), its tone and its text.</summary>
public sealed record SinceItem(DateTime At, SinceKind Kind, string Pill, string Tone, string Text, int? SiteId = null, int? UnitId = null,
    int? RecordId = null)
{
    public string AccessibleName => $"{Pill}: {Text}";
}

/// <summary>A unit as the feed names it: its label and site.</summary>
public sealed record SinceUnit(string Label, int? SiteId, string? SiteName);

/// <summary>The What changed feed: the lines since a time, newest first, and how many more there were.</summary>
public sealed record SinceFeed(DateTime Since, IReadOnlyList<SinceItem> Items, int More)
{
    public static SinceFeed Empty(DateTime since) => new(since, Array.Empty<SinceItem>(), 0);

    public bool HasItems => Items.Count > 0;

    /// <summary>"Since Tue 16:10".</summary>
    public string Title => "Since " + Since.ToString("ddd HH:mm", CultureInfo.CurrentCulture);

    /// <summary>"and 4 more".</summary>
    public string MoreText => More > 0 ? $"and {More} more" : string.Empty;
}

/// <summary>
/// What changed since you last looked (DSH.03): new failed results, client requests and answers, calibrations that expired and your
/// tasks reassigned or approved, since the time kept by Mark All Seen (else <see cref="DefaultDays"/> days back). Task changes come
/// from the audit trail through <see cref="ChangeFeed"/> (block #26). Pure apart from what the caller reads.
/// </summary>
public static class SinceLastLook
{
    public const int DefaultDays = 7;

    /// <summary>Never further back than this, however long ago Mark All Seen was.</summary>
    public const int MaxDays = 30;

    public const int MaxItems = 8;

    /// <summary>The start of the feed: the kept time, else a week ago; never more than <see cref="MaxDays"/> days ago.</summary>
    public static DateTime From(DateTime? seenUntil, DateTime now)
    {
        var earliest = now.AddDays(-MaxDays);
        var from = seenUntil ?? now.AddDays(-DefaultDays);
        return from < earliest ? earliest : from > now ? now : from;
    }

    /// <summary>The feed since <paramref name="since"/> (local time), newest first.</summary>
    /// <param name="units">Unit labels and sites by unit id.</param>
    /// <param name="taskChanges">The audit lines of the account's tasks since then (<see cref="ChangeFeed.Read"/>).</param>
    public static SinceFeed Build(DateTime since, DateTime now, IEnumerable<TestIssue> issues, IReadOnlyDictionary<int, SinceUnit> units,
        IEnumerable<ClientRequest> requests, IReadOnlyDictionary<int, string> siteNames, IEnumerable<TestInstrument> instruments,
        IEnumerable<ChangeFeedLine> taskChanges)
    {
        var items = new List<SinceItem>();
        SinceUnit UnitOf(int id) => units.TryGetValue(id, out var u) ? u : new SinceUnit("A unit", null, null);
        string Site(string? name) => string.IsNullOrWhiteSpace(name) ? "" : $" ({name})";

        foreach (var issue in issues)
        {
            var unit = UnitOf(issue.UnitId);
            var opened = Local(issue.OpenedDate);
            if (opened >= since)
                items.Add(new SinceItem(opened, SinceKind.FailedResult, "New", "Bad", $"{unit.Label} · {issue.TestName} failed{Site(unit.SiteName)}",
                    unit.SiteId, issue.UnitId, issue.Id));
            if (issue.Response is { } answer && answer.Date.Date >= since.Date && answer.Date.Date <= now.Date)
                items.Add(new SinceItem(answer.Date.Date, SinceKind.ClientAnswer, "Msg", "Info",
                    $"{(string.IsNullOrWhiteSpace(unit.SiteName) ? "The site" : unit.SiteName)}: {answer.Kind} for {unit.Label} · {issue.TestName}",
                    unit.SiteId, issue.UnitId, issue.Id));
        }

        foreach (var request in requests)
        {
            var created = Local(request.CreatedDate);
            if (created < since || !request.IsOpen) continue;
            var site = siteNames.GetValueOrDefault(request.SiteId) ?? "A site";
            var unit = request.UnitId is { } u && units.TryGetValue(u, out var known) ? $" for {known.Label}" : "";
            items.Add(new SinceItem(created, SinceKind.ClientRequest, "Msg", "Info", $"{site}: {request.Title.ToLowerInvariant()}{unit}", request.SiteId,
                request.UnitId, request.Id));
        }

        foreach (var instrument in instruments)
        {
            if (instrument.IsRetired || instrument.CalibrationDue is not { } due) continue;
            // Valid through the due day: it expired the day after.
            var expired = due.Date.AddDays(1);
            if (expired >= since.Date && expired <= now.Date)
                items.Add(new SinceItem(expired, SinceKind.Calibration, "Cal", "Warn", $"{instrument.Label} calibration expired", RecordId: instrument.Id));
        }

        var changes = taskChanges.ToList();
        foreach (var line in changes.Where(l => l.What.StartsWith("AssignedTo:", StringComparison.Ordinal)))
            items.Add(new SinceItem(Local(line.At), SinceKind.TaskReassigned, "Task", "Info",
                $"{line.Record}: reassigned, {line.What["AssignedTo:".Length..].Trim()} ({line.UserName})"));
        foreach (var group in changes.Where(l => l.What.StartsWith("Approved: No", StringComparison.Ordinal)).GroupBy(l => l.UserName))
            items.Add(new SinceItem(Local(group.Max(l => l.At)), SinceKind.TasksApproved, "Done", "Ok",
                group.Count() == 1 ? $"{group.Key} approved {group.First().Record}" : $"{group.Key} approved {group.Count().Plural("task")}"));

        var ordered = items.OrderByDescending(i => i.At).ThenBy(i => i.Kind).ToList();
        return new SinceFeed(since, ordered.Take(MaxItems).ToList(), Math.Max(0, ordered.Count - MaxItems));
    }

    /// <summary>A stored time in local time: a UTC one converted, one stored without a zone taken as local.</summary>
    private static DateTime Local(DateTime at) => at.Kind == DateTimeKind.Utc ? at.ToLocalTime() : at;
}
