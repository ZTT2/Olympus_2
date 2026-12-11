using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;

namespace Olympus_2.Models.Messages;

/// <summary>A record a message can carry as its card (option 9), as the composer lists it: "Unit · GE Optima CT660 (SN-1)".</summary>
public sealed record CardChoice(MessageCardKind Kind, int RecordId, string Text)
{
    public MessageCard Card => new(Kind, RecordId);

    public override string ToString() => Text;
}

public static partial class Conversations
{
    /// <summary>
    /// The records of a site a message can carry (option 9): its units, signed tests and sent reports, and its told follow-ups;
    /// a client account gets only units and sent reports of a signed test (what <c>CheckCard</c> and the service allow).
    /// <paramref name="unitNames"/> names the units. Empty when the tables do not exist yet.
    /// </summary>
    public static IReadOnlyList<CardChoice> CardChoices(int siteId, IReadOnlyDictionary<int, string> unitNames, bool client)
    {
        var result = unitNames.OrderBy(u => u.Value, StringComparer.CurrentCultureIgnoreCase)
            .Select(u => new CardChoice(MessageCardKind.Unit, u.Key, "Unit · " + u.Value)).ToList();
        string Unit(int? id) => id is { } u && unitNames.TryGetValue(u, out var name) ? name : "unit";
        try
        {
            using var connection = Db.Open();
            if (!client)
                result.AddRange(Db.Query(connection, """
                                                     SELECT s.ID, s.UnitID, s.TestDate FROM TestSessions s JOIN Units u ON u.ID = s.UnitID
                                                     WHERE u.SiteID = $s AND s.SignedDate IS NOT NULL ORDER BY s.TestDate DESC, s.ID DESC LIMIT 30
                                                     """, r => new CardChoice(MessageCardKind.TestSession, r.Int(0) ?? 0,
                    $"Test · {Unit(r.Int(1))} · {Day(r.Date(2))}"), ("$s", siteId)));
            if (Db.TableExists(connection, "ReportDeliveries"))
                result.AddRange(Db.Query(connection, """
                                                     SELECT d.ID, s.UnitID, s.TestDate FROM ReportDeliveries d JOIN TestSessions s ON s.ID = d.SessionID
                                                     JOIN Units u ON u.ID = s.UnitID
                                                     WHERE u.SiteID = $s AND s.SignedDate IS NOT NULL ORDER BY d.SentDate DESC, d.ID DESC LIMIT 30
                                                     """, r => new CardChoice(MessageCardKind.Report, r.Int(0) ?? 0,
                    $"Report · {Unit(r.Int(1))} · {Day(r.Date(2))}"), ("$s", siteId)));
            if (!client)
                result.AddRange(Db.Query(connection, """
                                                     SELECT i.ID, s.UnitID, i.TestName FROM TestIssues i
                                                     JOIN TestSessions s ON s.ID = i.SessionID AND i.VerificationID IS NULL JOIN Units u ON u.ID = s.UnitID
                                                     WHERE u.SiteID = $s AND i.NotifiedDate IS NOT NULL AND i.ResolvedDate IS NULL ORDER BY i.ID DESC LIMIT 30
                                                     """, r => new CardChoice(MessageCardKind.FollowUp, r.Int(0) ?? 0,
                    $"Follow-up · {Unit(r.Int(1))} · {r.Str(2)}"), ("$s", siteId)));
        }
        catch (Microsoft.Data.Sqlite.SqliteException e) when (DatabaseSchema.IsMissingTable(e))
        {
            // A database from before these tables: units only.
        }
        return result;
    }

    /// <summary>What a card shows in a message: "Unit · CT 1", "Report · CT 1 · 2026-11-21" (the record's text when it is listed).</summary>
    public static string CardText(MessageCard card, IReadOnlyList<CardChoice> choices) =>
        choices.FirstOrDefault(c => c.Kind == card.Kind && c.RecordId == card.RecordId)?.Text ?? card.KindText;

    private static string Day(DateTime? day) => day?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "no date";
}
