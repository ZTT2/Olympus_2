using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Compliance;

public sealed record Inspection(int Id, int SiteId, string SiteName, DateTime Date, string? Agency, string? Inspector, string? Scope, string? Outcome, string? Notes, int Citations, int OpenCitations)
{
    public string Title => $"{Date:d MMM yyyy}, {SiteName}" + (string.IsNullOrWhiteSpace(Agency) ? "" : $" ({Agency})");
}

/// <summary>One citation of an inspection with the day the response is due, the proof sent and where it stands (Open, Responded, Closed).</summary>
public sealed record Citation(int Id, int InspectionId, string? Reference, string Description, DateTime? ResponseDue, DateTime? ResponseSent, string? ProofNote, string Status, DateTime? Closed)
{
    public bool IsOpen => Status != RegulatorInspections.ClosedStatus;

    /// <summary>Open or Responded, with a response due: the days left (negative when late); null when closed or without a due day.</summary>
    public int? DaysLeft(DateTime today) => IsOpen && Status == RegulatorInspections.OpenStatus && ResponseDue is { } due ? (due.Date - today.Date).Days : null;

    public string StatusText(DateTime today) => Status switch
    {
        RegulatorInspections.ClosedStatus => Closed is { } c ? $"Closed {c:d MMM yyyy}" : "Closed",
        RegulatorInspections.RespondedStatus => ResponseSent is { } s ? $"Response sent {s:d MMM yyyy}" : "Response sent",
        _ => DaysLeft(today) switch { null => "Open", < 0 and var d => $"Open, response {-d} days late", 0 => "Open, response due today", var d => $"Open, response due in {d} days" }
    };
}

/// <summary>
/// The regulator inspection log (Q96; tables <c>RegulatorInspections</c> and <c>InspectionCitations</c>, synced, staff only): each inspection with its date, agency, inspector and
/// outcome, and its citations with the day each response is due and the proof sent (a note, and files as <c>RecordAttachments</c> on the citation). An open citation with a response
/// day joins the Regulatory clock (<see cref="Dashboard.RegulatoryClock"/>) and so Do next on the Dashboard. A citation's status and its dates are kept by the sync service when an edit
/// comes from an older version. An archived site's citations drop out of the clock and the counts.
/// </summary>
public static class RegulatorInspections
{
    public const string OpenStatus = "Open", RespondedStatus = "Responded", ClosedStatus = "Closed";

    public const string Entity = "RegulatorInspection", CitationEntity = "InspectionCitation", CitationTable = "InspectionCitations";

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS RegulatorInspections (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   SiteID  INTEGER NOT NULL,
                                   InspectionDate  TEXT NOT NULL,
                                   Agency  TEXT,
                                   Inspector  TEXT,
                                   Scope  TEXT,
                                   Outcome  TEXT,
                                   Notes  TEXT);
                               CREATE INDEX IF NOT EXISTS IX_RegulatorInspections_Site ON RegulatorInspections(SiteID, InspectionDate);
                               CREATE TABLE IF NOT EXISTS InspectionCitations (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   InspectionID  INTEGER NOT NULL,
                                   Reference  TEXT,
                                   Description  TEXT NOT NULL DEFAULT '',
                                   ResponseDue  TEXT,
                                   ResponseSentDate  TEXT,
                                   ProofNote  TEXT,
                                   Status  TEXT NOT NULL DEFAULT 'Open',
                                   ClosedDate  TEXT);
                               CREATE INDEX IF NOT EXISTS IX_InspectionCitations_Inspection ON InspectionCitations(InspectionID);
                               """);
    }

    public static List<Inspection> All(IReadOnlySet<int>? siteFilter = null)
    {
        ClientAccess.EnsureCanEdit();
        return Db.Query($"""
                         SELECT i.ID, i.SiteID, IFNULL(s.SiteName, s.FacilityName), i.InspectionDate, i.Agency, i.Inspector, i.Scope, i.Outcome, i.Notes,
                                (SELECT COUNT(*) FROM InspectionCitations c WHERE c.InspectionID = i.ID),
                                (SELECT COUNT(*) FROM InspectionCitations c WHERE c.InspectionID = i.ID AND c.Status <> 'Closed')
                         FROM RegulatorInspections i JOIN Sites s ON s.ID = i.SiteID WHERE {LiveRecords.Site("s")}
                         ORDER BY i.InspectionDate DESC, i.ID DESC
                         """,
            r => new Inspection(r.Int(0) ?? 0, r.Int(1) ?? 0, r.Str(2) ?? "", r.Date(3) ?? DateTime.MinValue, r.Str(4), r.Str(5), r.Str(6), r.Str(7), r.Str(8), r.Int(9) ?? 0, r.Int(10) ?? 0))
            .Where(i => siteFilter is null || siteFilter.Contains(i.SiteId)).ToList();
    }

    public static List<Citation> CitationsOf(int inspectionId)
    {
        ClientAccess.EnsureCanEdit();
        return Db.Query("SELECT ID, InspectionID, Reference, Description, ResponseDue, ResponseSentDate, ProofNote, Status, ClosedDate FROM InspectionCitations WHERE InspectionID = $i ORDER BY (Status = 'Closed'), ResponseDue, ID",
            r => new Citation(r.Int(0) ?? 0, r.Int(1) ?? 0, r.Str(2), r.Str(3) ?? "", r.Date(4), r.Date(5), r.Str(6), r.Str(7) ?? OpenStatus, r.Date(8)), ("$i", inspectionId));
    }

    public static string? InspectionProblem(DateTime? date) =>
        date is null ? "Enter the day of the inspection." : date.Value.Date > DateTime.Today ? "An inspection can't be in the future." : null;

    public static int SaveInspection(int id, int siteId, DateTime? date, string? agency, string? inspector, string? scope, string? outcome, string? notes)
    {
        ClientAccess.EnsureCanEdit();
        if (InspectionProblem(date) is { } problem) throw new ArgumentException(problem);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var parameters = new (string, object?)[] { ("$s", siteId), ("$d", date!.Value.ToIsoDay()), ("$a", agency.NullIfBlank()), ("$i", inspector.NullIfBlank()), ("$sc", scope.NullIfBlank()), ("$o", outcome.NullIfBlank()), ("$n", notes.NullIfBlank()) };
        if (id == 0)
        {
            id = (int)Db.Insert(transaction, "INSERT INTO RegulatorInspections (SiteID, InspectionDate, Agency, Inspector, Scope, Outcome, Notes) VALUES ($s, $d, $a, $i, $sc, $o, $n)", parameters);
            AuditTrail.Record(transaction, Entity, Key(id), AuditTrail.Created, "Inspection", null, $"{date:yyyy-MM-dd} {agency.NullIfBlank()}".Trim());
        }
        else
        {
            Db.Execute(transaction, "UPDATE RegulatorInspections SET SiteID = $s, InspectionDate = $d, Agency = $a, Inspector = $i, Scope = $sc, Outcome = $o, Notes = $n WHERE ID = $id", [.. parameters, ("$id", id)]);
            AuditTrail.Record(transaction, Entity, Key(id), AuditTrail.Changed, "Inspection", null, $"{date:yyyy-MM-dd} {agency.NullIfBlank()}".Trim());
        }

        transaction.Commit();
        return id;
    }

    public static void DeleteInspection(int id)
    {
        ClientAccess.EnsureCanEdit();
        ClientAccess.EnsureAdministrator("Only an administrator deletes an inspection. It is evidence.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        RecordAttachments.DeleteFor(transaction, CitationTable, "InspectionID = $i", ("$i", id));
        Db.Execute(transaction, "DELETE FROM InspectionCitations WHERE InspectionID = $i", ("$i", id));
        Db.Execute(transaction, "DELETE FROM RegulatorInspections WHERE ID = $i", ("$i", id));
        AuditTrail.Record(transaction, Entity, Key(id), AuditTrail.Deleted, "Inspection", null, null);
        transaction.Commit();
    }

    public static string? CitationProblem(string? description, DateTime? due) =>
        string.IsNullOrWhiteSpace(description) ? "Enter what the citation says." : description.Trim().Length > 2000 ? "Keep the citation to 2000 characters." : null;

    /// <summary>Adds (<paramref name="id"/> 0) or changes a citation's text, reference, due day and proof note. A change never touches its status or its dates: <see cref="SetStatus"/> does that.</summary>
    public static int SaveCitation(int id, int inspectionId, string? reference, string? description, DateTime? responseDue, string? proofNote)
    {
        ClientAccess.EnsureCanEdit();
        if (CitationProblem(description, responseDue) is { } problem) throw new ArgumentException(problem);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        if (id == 0)
        {
            id = (int)Db.Insert(transaction, "INSERT INTO InspectionCitations (InspectionID, Reference, Description, ResponseDue, ProofNote, Status) VALUES ($i, $r, $d, $due, $p, 'Open')",
                ("$i", inspectionId), ("$r", reference.NullIfBlank()), ("$d", description!.Trim()), ("$due", responseDue?.ToIsoDay()), ("$p", proofNote.NullIfBlank()));
            AuditTrail.Record(transaction, CitationEntity, Key(id), AuditTrail.Created, "Citation", null, reference.NullIfBlank() ?? "citation");
        }
        else
        {
            Db.Execute(transaction, "UPDATE InspectionCitations SET Reference = $r, Description = $d, ResponseDue = $due, ProofNote = $p WHERE ID = $id",
                ("$r", reference.NullIfBlank()), ("$d", description!.Trim()), ("$due", responseDue?.ToIsoDay()), ("$p", proofNote.NullIfBlank()), ("$id", id));
            AuditTrail.Record(transaction, CitationEntity, Key(id), AuditTrail.Changed, "Citation", null, reference.NullIfBlank() ?? "citation");
        }

        transaction.Commit();
        return id;
    }

    /// <summary>Sets a citation's status: Responded (the day the response was sent) or Closed (the day), or Open again. Only the status columns are written.</summary>
    public static void SetStatus(int citationId, string status, DateTime? day)
    {
        ClientAccess.EnsureCanEdit();
        if (status is not (OpenStatus or RespondedStatus or ClosedStatus)) throw new ArgumentException("Choose Open, Response sent or Closed.");
        if (status != OpenStatus && day is null) throw new ArgumentException("Enter the day.");
        if (day?.Date > DateTime.Today) throw new ArgumentException("The day can't be in the future.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var before = Db.QueryFirst(transaction, "SELECT Status, ResponseSentDate FROM InspectionCitations WHERE ID = $id", r => (Status: r.Str(0) ?? OpenStatus, Sent: r.Str(1)), ("$id", citationId));
        if (before.Status is null) throw new InvalidOperationException("That citation no longer exists.");
        var sent = status switch { RespondedStatus => day?.ToIsoDay(), ClosedStatus => before.Sent ?? day?.ToIsoDay(), _ => (string?)null };
        Db.Execute(transaction, "UPDATE InspectionCitations SET Status = $s, ResponseSentDate = $sent, ClosedDate = $closed WHERE ID = $id",
            ("$s", status), ("$sent", sent), ("$closed", status == ClosedStatus ? day?.ToIsoDay() : null), ("$id", citationId));
        AuditTrail.Record(transaction, CitationEntity, Key(citationId), AuditTrail.Changed, "Status", before.Status, status);
        transaction.Commit();
    }

    public static void DeleteCitation(int id)
    {
        ClientAccess.EnsureCanEdit();
        ClientAccess.EnsureAdministrator("Only an administrator deletes a citation. It is evidence.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        RecordAttachments.DeleteFor(transaction, CitationTable, "ID = $id", ("$id", id));
        Db.Execute(transaction, "DELETE FROM InspectionCitations WHERE ID = $id", ("$id", id));
        AuditTrail.Record(transaction, CitationEntity, Key(id), AuditTrail.Deleted, "Citation", null, null);
        transaction.Commit();
    }

    /// <summary>The open citations (not Closed) at sites in use as deadlines for the Regulatory clock: those with a response day, still waiting for the response.</summary>
    public static List<Dashboard.RegulatoryDeadline> Deadlines(DateTime today, IReadOnlySet<int>? sites = null) =>
        GlobalConfig.currentUser is not { } viewer || !(viewer.IsAdministrator || viewer.AccessLevel == AccessLevels.Physicist) ? [] :   // staff only (a client or a trainee gets none)
        Db.Query($"""
                  SELECT c.ID, i.SiteID, IFNULL(s.SiteName, s.FacilityName), c.Reference, c.Description, c.ResponseDue
                  FROM InspectionCitations c JOIN RegulatorInspections i ON i.ID = c.InspectionID JOIN Sites s ON s.ID = i.SiteID
                  WHERE c.Status = 'Open' AND c.ResponseDue IS NOT NULL AND {LiveRecords.Site("s")}
                  """,
                r => (Id: r.Int(0) ?? 0, SiteId: r.Int(1) ?? 0, Site: r.Str(2) ?? "", Reference: r.Str(3), Text: r.Str(4) ?? "", Due: r.Date(5) ?? DateTime.MinValue))
            .Where(c => sites is null || sites.Contains(c.SiteId))
            .Select(c => new Dashboard.RegulatoryDeadline(Dashboard.RegulatorySource.Inspection, c.Site, "inspection response" + (string.IsNullOrWhiteSpace(c.Reference) ? "" : $" ({c.Reference.Trim()})"),
                c.Site, c.Due.Date, (c.Due.Date - today.Date).Days, c.SiteId, null, null)).ToList();

    /// <summary>Open citations at sites in use (archived ones drop out): how many, and how many are late.</summary>
    public static (int Open, int Late) OpenCounts(DateTime today, IReadOnlySet<int>? siteFilter = null)
    {
        var rows = Db.Query($"""
                             SELECT i.SiteID, c.ResponseDue, c.Status FROM InspectionCitations c JOIN RegulatorInspections i ON i.ID = c.InspectionID JOIN Sites s ON s.ID = i.SiteID
                             WHERE c.Status <> 'Closed' AND {LiveRecords.Site("s")}
                             """, r => (Site: r.Int(0) ?? 0, Due: r.Date(1), Status: r.Str(2) ?? OpenStatus))
            .Where(c => siteFilter is null || siteFilter.Contains(c.Site)).ToList();
        return (rows.Count, rows.Count(c => c.Status == OpenStatus && c.Due is { } d && d.Date < today.Date));
    }

    private static string Key(int id) => id.ToString(CultureInfo.InvariantCulture);
}
