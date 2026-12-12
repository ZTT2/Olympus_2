using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Olympus_2.Data;
using Olympus_2.Models;

namespace Olympus_2.Services.Calendar;

/// <summary>One task of the account as calendar sync pushes it: its times (local clock), name and site.</summary>
public sealed record CalendarTaskSnapshot(int TaskId, string Name, DateTime Start, DateTime End, bool AllDay, string? Location);

/// <summary>An Olympus task and the event it was pushed as, with what was pushed last (so a move in the calendar shows).</summary>
public sealed class CalendarLink
{
    public CalendarProviderKind Provider { get; set; }
    public int TaskId { get; set; }
    public string EventId { get; set; } = "";
    public DateTime Start { get; set; }
    public DateTime End { get; set; }
    public bool AllDay { get; set; }
    public string Title { get; set; } = "";
    public string? Location { get; set; }
}

/// <summary>What a calendar change proposes for a task: a new time, or to take it off the calendar.</summary>
public enum CalendarProposalKind
{
    Move,
    Cancel
}

/// <summary>
/// A calendar change waiting for the user (BRD.19): an event Olympus pushed was moved or cancelled in Outlook or Google Calendar.
/// Nothing changes in Olympus until the user accepts it; dismissing it puts the task's own time back on the calendar.
/// </summary>
public sealed class CalendarProposal
{
    public CalendarProviderKind Provider { get; set; }
    public CalendarProposalKind Kind { get; set; }
    public int TaskId { get; set; }
    public string TaskName { get; set; } = "";
    public string EventId { get; set; } = "";
    public DateTime FromStart { get; set; }
    public DateTime FromEnd { get; set; }
    public DateTime ToStart { get; set; }
    public DateTime ToEnd { get; set; }
    public bool AllDay { get; set; }
}

/// <summary>One account's calendar sync on this computer: the links and the proposals waiting (<c>calendar-sync.json</c>).</summary>
public sealed class CalendarSyncState
{
    public List<CalendarLink> Links { get; set; } = new();
    public List<CalendarProposal> Proposals { get; set; } = new();
    public DateTimeOffset? LastRun { get; set; }
}

/// <summary>Keeps each account's <see cref="CalendarSyncState"/> in <c>calendar-sync.json</c> in the data folder (local, never synced).</summary>
public sealed class CalendarSyncStore(Func<string> path) : AccountStateStore<CalendarSyncState>(path, FileName)
{
    public const string FileName = "calendar-sync.json";

    public static CalendarSyncStore Default { get; } = new(() => Path.Combine(GlobalConfig.appFolder, FileName));
}

/// <summary>What one run did.</summary>
public sealed record CalendarSyncResult(int Added, int Updated, int Removed, int NewProposals);

/// <summary>
/// Two-way calendar sync (BRD.19, D-NEW-W6CAL). Push: the account's open dated tasks (planned visits and its other tasks) go to the
/// calendar as events, and a change made in Olympus updates its event. Pull: an event moved or cancelled in the calendar becomes a
/// <see cref="CalendarProposal"/>; the task never changes until the user accepts it. A task that leaves the calendar in Olympus (done,
/// undated, deleted) loses its future event. Works on any <see cref="ICalendarProvider"/>; tests use an in-memory one.
/// </summary>
public static class CalendarSync
{
    /// <summary>How far ahead tasks are pushed.</summary>
    public const int DaysAhead = 365;

    /// <summary>The account's tasks to push: open, dated, from yesterday to a year ahead.</summary>
    public static List<CalendarTaskSnapshot> Snapshots(IEnumerable<CalendarTask> tasks, DateTime today) =>
        tasks.Where(t => !t.IsCompleted && t.IsScheduled && t.EndAt >= today.AddDays(-1) && t.StartAt <= today.AddDays(DaysAhead))
            .Select(t => new CalendarTaskSnapshot(t.Id, t.Name, t.StartAt, t.EndAt, IsAllDay(t.StartAt, t.EndAt), t.SiteName))
            .ToList();

    public static bool IsAllDay(DateTime start, DateTime end) => start.TimeOfDay == TimeSpan.Zero && end.TimeOfDay == TimeSpan.Zero && end > start;

    public static async Task<CalendarSyncResult> RunAsync(ICalendarProvider provider, IReadOnlyList<CalendarTaskSnapshot> tasks, CalendarSyncState state,
        DateTime now, CancellationToken cancel)
    {
        int added = 0, updated = 0, removed = 0, proposed = 0;
        var byId = tasks.ToDictionary(t => t.TaskId);
        foreach (var link in state.Links.Where(l => l.Provider == provider.Kind).ToList())
        {
            if (state.Proposals.Any(p => p.Provider == provider.Kind && p.TaskId == link.TaskId)) continue;   // waits for the user
            var remote = await provider.GetAsync(link.EventId, cancel).ConfigureAwait(false);
            byId.TryGetValue(link.TaskId, out var task);
            if (task is null)
            {
                // Done, undated or deleted in Olympus: a future event goes; a past one stays as a record.
                if (!remote.Cancelled && remote.Start > now) await provider.DeleteAsync(link.EventId, cancel).ConfigureAwait(false);
                state.Links.Remove(link);
                removed++;
                continue;
            }

            if (remote.Cancelled)
            {
                state.Proposals.Add(Proposal(provider.Kind, CalendarProposalKind.Cancel, task, link.EventId, task.Start, task.End, task.AllDay));
                proposed++;
                continue;
            }

            var moved = remote.Start != link.Start || remote.End != link.End || remote.AllDay != link.AllDay;
            if (moved)
            {
                if (remote.Start == task.Start && remote.End == task.End) Remember(link, task);   // both sides agree already
                else
                {
                    state.Proposals.Add(Proposal(provider.Kind, CalendarProposalKind.Move, task, link.EventId, remote.Start, remote.End, remote.AllDay));
                    proposed++;
                }

                continue;
            }

            if (task.Start != link.Start || task.End != link.End || task.AllDay != link.AllDay || task.Name != link.Title || task.Location != link.Location)
            {
                await provider.UpdateAsync(link.EventId, Draft(task), cancel).ConfigureAwait(false);
                Remember(link, task);
                updated++;
            }
        }

        var linked = state.Links.Where(l => l.Provider == provider.Kind).Select(l => l.TaskId).ToHashSet();
        foreach (var task in tasks.Where(t => !linked.Contains(t.TaskId)))
        {
            var id = await provider.CreateAsync(Draft(task), cancel).ConfigureAwait(false);
            var link = new CalendarLink { Provider = provider.Kind, TaskId = task.TaskId, EventId = id };
            Remember(link, task);
            state.Links.Add(link);
            added++;
        }

        return new CalendarSyncResult(added, updated, removed, proposed);
    }

    /// <summary>
    /// Settles a proposal. Accepted: returns the task's new times (a move) or (null, null) to take it off the calendar (a cancel), for
    /// the caller to save with the task rules; the link follows. Dismissed: returns null and the next run puts the task's own time back
    /// (a move) or adds a new event (a cancel).
    /// </summary>
    public static (DateTime? Start, DateTime? End)? Settle(CalendarSyncState state, CalendarProposal proposal, bool accept)
    {
        state.Proposals.Remove(proposal);
        var link = state.Links.FirstOrDefault(l => l.Provider == proposal.Provider && l.TaskId == proposal.TaskId);
        if (proposal.Kind == CalendarProposalKind.Cancel)
        {
            if (link is not null) state.Links.Remove(link);
            return accept ? (null, null) : null;
        }

        if (link is not null)
        {
            // The calendar's time is now what the event shows: accepted, both agree; dismissed, the task's time differs and is pushed.
            link.Start = proposal.ToStart;
            link.End = proposal.ToEnd;
            link.AllDay = proposal.AllDay;
        }

        return accept ? (proposal.ToStart, proposal.ToEnd) : null;
    }

    /// <summary>Forgets a service's links and proposals (Disconnect). The events stay in the calendar.</summary>
    public static void Forget(CalendarSyncState state, CalendarProviderKind kind)
    {
        state.Links.RemoveAll(l => l.Provider == kind);
        state.Proposals.RemoveAll(p => p.Provider == kind);
    }

    public static CalendarEventDraft Draft(CalendarTaskSnapshot task) =>
        new("olympus-task-" + task.TaskId.ToString(System.Globalization.CultureInfo.InvariantCulture), task.Name, task.Start, task.End, task.AllDay, task.Location);

    private static void Remember(CalendarLink link, CalendarTaskSnapshot task)
    {
        link.Start = task.Start;
        link.End = task.End;
        link.AllDay = task.AllDay;
        link.Title = task.Name;
        link.Location = task.Location;
    }

    private static CalendarProposal Proposal(CalendarProviderKind kind, CalendarProposalKind what, CalendarTaskSnapshot task, string eventId,
        DateTime toStart, DateTime toEnd, bool allDay) => new()
    {
        Provider = kind, Kind = what, TaskId = task.TaskId, TaskName = task.Name, EventId = eventId,
        FromStart = task.Start, FromEnd = task.End, ToStart = toStart, ToEnd = toEnd, AllDay = allDay
    };
}

/// <summary>
/// Connect: the PKCE sign-in in the system browser with a loopback redirect (BRD.19). The state value must come back unchanged, the code
/// is traded for tokens, and the tokens go to this computer's secret store. Gives up after <see cref="Timeout"/>.
/// </summary>
public static class CalendarConnect
{
    public static readonly TimeSpan Timeout = TimeSpan.FromMinutes(5);

    public static async Task ConnectAsync(CalendarProviderKind kind, CalendarRegistration registration, CalendarTokens tokens, ICalendarHttp http,
        ISystemBrowser browser, Func<Uri, ILoopbackRedirect> listen, TimeProvider time, CancellationToken cancel)
    {
        if (!registration.IsSetUp(kind)) throw new CalendarException("An administrator has not added the calendar app registration yet.");
        var verifier = CalendarOAuth.NewVerifier();
        var state = CalendarOAuth.NewState();
        using var loopback = listen(registration.RedirectBase);
        browser.Open(CalendarOAuth.AuthorizeUri(kind, registration, loopback.RedirectUri, CalendarOAuth.Challenge(verifier), state));
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(Timeout);
        string answer;
        try
        {
            answer = await loopback.WaitAsync(limit.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
        {
            throw new CalendarException("The sign-in took too long. Try Connect again.");
        }

        var query = CalendarOAuth.Query(answer);
        if (!query.TryGetValue("state", out var returned) || returned != state)
            throw new CalendarException("The sign-in answer did not match this sign-in. Try Connect again.");
        if (query.TryGetValue("error", out var error))
            throw new CalendarException(error == "access_denied" ? "The sign-in was cancelled." : "The calendar service refused the sign-in.");
        if (!query.TryGetValue("code", out var code) || code.Length == 0) throw new CalendarException("The sign-in sent no code.");

        using var response = await http.SendAsync(CalendarOAuth.CodeRequest(kind, registration, code, verifier, loopback.RedirectUri), cancel)
            .ConfigureAwait(false);
        tokens.Save(kind, CalendarOAuth.ReadTokens(await response.Content.ReadAsStringAsync(cancel).ConfigureAwait(false), time.GetUtcNow()));
    }
}
