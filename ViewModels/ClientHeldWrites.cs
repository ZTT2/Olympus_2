using System;
using System.Linq;
using Olympus.Sync.Contracts;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// A client's Acknowledge and Withdraw held for the Undo time (CDB-09, Zack's choice "Hold the write 10 seconds"): the client
/// write rules refuse the inverse (un-acknowledge, re-open), so the write waits in <see cref="PendingDeletes"/> with an Undo
/// toast and is saved when the time passes, the page is left or the app closes. While it waits the pages show the row as done
/// (<see cref="Apply"/>).
/// </summary>
public static class ClientHeldWrites
{
    /// <summary>The held write of a report's acknowledgement: keyed by the report's session id.</summary>
    public const string Acknowledgements = "ReportDeliveries";

    /// <summary>The held write of a request's withdrawal: keyed by the request id.</summary>
    public const string Withdrawals = "ClientRequests";

    /// <summary>
    /// <paramref name="data"/> as it will be once the waiting writes are saved: a report whose acknowledgement waits shows as
    /// acknowledged today, a request whose withdrawal waits shows as withdrawn.
    /// </summary>
    public static ClientDashboardData Apply(ClientDashboardData data, DateTime today)
    {
        var pending = PendingDeletes.Current;
        if (pending.Count == 0) return data;
        return data with
        {
            Reports = data.Reports
                .Select(r => r.CanAcknowledge && pending.IsPending(Acknowledgements, r.SessionId) ? r with { AcknowledgedDate = today } : r)
                .ToList(),
            Requests = data.Requests?
                .Select(r => r.IsOpen && pending.IsPending(Withdrawals, r.Id) ? r with { Status = ClientWrites.Withdrawn } : r)
                .ToList()
        };
    }

    /// <summary>A report's delivery as it will be once a waiting acknowledgement is saved (the Test reports rows).</summary>
    public static ReportDelivery Apply(ReportDelivery delivery, int sessionId, DateTime today) =>
        delivery.AcknowledgedDate is null && PendingDeletes.Current.IsPending(Acknowledgements, sessionId)
            ? delivery with { AcknowledgedDate = today }
            : delivery;

    /// <summary>
    /// Holds <paramref name="write"/> for the Undo time. <paramref name="show"/> runs at once (the page shows the row as done,
    /// through <see cref="Apply"/>) and after an Undo; <paramref name="commit"/> runs the write when the time is up.
    /// </summary>
    public static void Hold(string table, int id, string name, string done, Action commit, Action show)
    {
        PendingDeletes.Current.Schedule(table, id, name, commit, restoreUi: show, done: done);
        show();
    }
}
