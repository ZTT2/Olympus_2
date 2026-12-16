using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Services;

namespace Olympus_2.Models.Testing;

/// <summary>What happened to one test session in a bulk action: done, or the error that stopped it (nothing written for it).</summary>
/// <param name="SessionId">The test session.</param>
/// <param name="Error">Null when it worked; otherwise why it did not (already signed, signed elsewhere, not signed yet …).</param>
public sealed record BulkOutcome(int SessionId, Exception? Error)
{
    public bool Succeeded => Error is null;
}

/// <summary>
/// Sign all and Mark reports sent for several test sessions at once (the site visit plan). Each session goes through the single
/// action (<see cref="TestManager.Sign"/>, <see cref="ReportDeliveries.MarkSent"/>): its own write transaction and its own audit
/// entry, exactly as when it is done one at a time. One that fails is reported and the others go on.
/// </summary>
public static class BulkSign
{
    /// <summary>
    /// Signs every listed test session with one name and credentials. Refuses before signing anything when the account can't
    /// edit (clients, trainees) or the name or credentials are empty; otherwise one outcome per session, in the order given.
    /// </summary>
    public static IReadOnlyList<BulkOutcome> SignAll(IEnumerable<int> sessionIds, string signedBy, string credentials, DateTime? at = null,
        string? confirmedWith = null)
    {
        ClientAccess.EnsureCanEdit();
        if (string.IsNullOrWhiteSpace(signedBy)) throw new ArgumentException("Enter the name of the physicist signing the test.", nameof(signedBy));
        if (string.IsNullOrWhiteSpace(credentials)) throw new ArgumentException("Enter the physicist's credentials.", nameof(credentials));
        return Each(sessionIds, id => TestManager.Sign(id, signedBy, credentials, at, confirmedWith), "sign");
    }

    /// <summary>
    /// Records <paramref name="date"/> as the sent date of every listed signed test session's report. Refuses before writing
    /// anything when the account can't edit; otherwise one outcome per session (an unsigned one fails), in the order given.
    /// </summary>
    public static IReadOnlyList<BulkOutcome> MarkSentAll(IEnumerable<int> sessionIds, DateTime date)
    {
        ClientAccess.EnsureCanEdit();
        return Each(sessionIds, id => ReportDeliveries.MarkSent(id, date), "mark the report sent for");
    }

    private static List<BulkOutcome> Each(IEnumerable<int> sessionIds, Action<int> action, string verb)
    {
        var outcomes = new List<BulkOutcome>();
        foreach (var id in sessionIds.Distinct())
        {
            try
            {
                action(id);
                outcomes.Add(new BulkOutcome(id, null));
            }
            catch (Exception e)
            {
                LogService.Error($"Could not {verb} test session {id}", e);
                outcomes.Add(new BulkOutcome(id, e));
            }
        }

        return outcomes;
    }
}
