using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models;

/// <summary>A visit or retest a client account asked for (#41, D305), and what the practice did with it.</summary>
public sealed record ClientRequest(
    int Id,
    int SiteId,
    int? UnitId,
    string Kind,
    DateTime? PreferredFrom,
    DateTime? PreferredTo,
    string? Note,
    string Status,
    int? CreatedByUserId,
    string? CreatedByName,
    DateTime CreatedDate,
    string? DecisionNote,
    string? DecidedBy,
    DateTime? DecidedDate,
    int? TaskId,
    string? AcknowledgedBy = null,
    DateTime? AcknowledgedDate = null,
    int? TestIssueId = null,
    ReportedUnit? NewUnit = null,
    DateTime? EventDate = null)
{
    /// <summary>The site tells the practice that a unit was added, removed or replaced (Q29); no visit is asked for.</summary>
    public bool IsUnitChange => SiteReportWrites.IsUnitChange(Kind);

    /// <summary>Open or Acknowledged: waiting for the practice to schedule or decline it (D309).</summary>
    public bool IsOpen => Status is ClientWrites.Open or ClientWrites.Acknowledged;

    /// <summary>The practice saw it and will plan it (D309).</summary>
    public bool IsAcknowledged => Status == ClientWrites.Acknowledged;
    public bool IsRetest => Kind == ClientRequests.Retest;

    /// <summary>The site asks for a fetal dose estimate (B3.08): the patient is in its <see cref="FetalDoseRequests"/> row, not here.</summary>
    public bool IsFetalDose => FetalDoseWrites.IsFetalDose(Kind);

    /// <summary>A fetal dose request's answer-by day (its PreferredTo).</summary>
    public DateTime? DueDate => IsFetalDose ? PreferredTo : null;

    /// <summary>The turnaround clock of an open fetal dose request: "Due today", "Due in 3 days", "1 day overdue"; null otherwise.</summary>
    public string? DueText(DateTime today) => IsFetalDose && IsOpen && DueDate is { } due
        ? (due.Date - today.Date).Days switch
        {
            0 => "Due today",
            1 => "Due tomorrow",
            > 1 and var days => $"Due in {days} days",
            var late => late == -1 ? "1 day overdue" : $"{-late} days overdue"
        }
        : null;

    public bool IsOverdue(DateTime today) => IsFetalDose && IsOpen && DueDate is { } due && due.Date < today.Date;

    /// <summary>"Visit requested", "Retest requested", "Unit added: GE Optima (CT)", "Unit removed".</summary>
    public string Title => IsFetalDose ? "Fetal dose estimate requested" : IsUnitChange ? NewUnit is { } unit ? $"{Kind}: {unit.Label}" : Kind : IsRetest ? "Retest requested" : "Visit requested";

    /// <summary>"Preferred 2026-12-14 to 2026-12-18", "No preferred dates".</summary>
    public string PreferredText => IsFetalDose ? DueDate is { } by ? $"Answer by {by.ToIsoDay()}" : "No answer-by day" : IsUnitChange ? EventDate is { } on ? $"On {on.ToIsoDay()}" : "No date" : (PreferredFrom, PreferredTo) switch
    {
        ({ } from, { } to) when to.Date != from.Date => $"Preferred {from.ToIsoDay()} to {to.ToIsoDay()}",
        ({ } from, _) => $"Preferred {from.ToIsoDay()}",
        (null, { } to) => $"Preferred by {to.ToIsoDay()}",
        _ => "No preferred dates"
    };

    /// <summary>What happened to it: "Open", "Acknowledged", "Scheduled", "Declined: reason", "Withdrawn".</summary>
    public string StatusText => Status == ClientWrites.Declined && !string.IsNullOrWhiteSpace(DecisionNote) ? $"Declined: {DecisionNote}" : Status;
}

/// <summary>
/// Visit and retest requests from client accounts (#41, D305; table <c>ClientRequests</c>, synced). A client account adds a
/// request for one of its own sites (a retest names one of the site's units) and may withdraw its own open request; nothing
/// else. Administrators and physicists see the open requests in the Dashboard's Needs attention list and Schedule them (a
/// calendar task is added and linked) or Decline them with a note. Every change is in the audit trail (entity ClientRequest).
/// </summary>
public static partial class ClientRequests
{
    public const string Visit = "Visit";
    public const string Retest = "Retest";

    private const string Entity = "ClientRequest";

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS ClientRequests (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   SiteID  INTEGER NOT NULL,
                                   UnitID  INTEGER,
                                   Kind  TEXT NOT NULL,
                                   PreferredFrom  TEXT,
                                   PreferredTo  TEXT,
                                   Note  TEXT,
                                   Status  TEXT NOT NULL,
                                   CreatedByUserID  INTEGER,
                                   CreatedByName  TEXT,
                                   CreatedDate  TEXT NOT NULL,
                                   DecisionNote  TEXT,
                                   DecidedBy  TEXT,
                                   DecidedDate  TEXT,
                                   TaskID  INTEGER);
                               CREATE INDEX IF NOT EXISTS IX_ClientRequests_Site ON ClientRequests(SiteID);
                               """);
        // Acknowledged (D309): the practice saw the request. A retest asked from a follow-up's conversation names it (option 12).
        Db.EnsureColumns(connection, "ClientRequests", ("AcknowledgedBy", "TEXT"), ("AcknowledgedDate", "TEXT"), ("TestIssueID", "INTEGER"));
        // Q29: the unit the site reports as added (or as the replacement), and the day it happened.
        Db.EnsureColumns(connection, "ClientRequests", ("Modality", "TEXT"), ("Make", "TEXT"), ("Model", "TEXT"), ("SerialNumber", "TEXT"), ("Room", "TEXT"),
            ("EventDate", "TEXT"));
    }

    private const string Columns =
        "ID, SiteID, UnitID, Kind, PreferredFrom, PreferredTo, Note, Status, CreatedByUserID, CreatedByName, CreatedDate, DecisionNote, " +
        "DecidedBy, DecidedDate, TaskID, AcknowledgedBy, AcknowledgedDate, TestIssueID, Modality, Make, Model, SerialNumber, Room, EventDate";

    private static ClientRequest Read(SqliteDataReader r) => new(
        r.Int(0) ?? 0, r.Int(1) ?? 0, r.Int(2), r.Str(3) ?? Visit, r.Date(4), r.Date(5), r.Str(6), r.Str(7) ?? ClientWrites.Open, r.Int(8),
        r.Str(9), r.Date(10) ?? DateTime.MinValue, r.Str(11), r.Str(12), r.Date(13), r.Int(14), r.Str(15), r.Date(16), r.Int(17),
        r.Str(18) is { } modality ? new ReportedUnit(modality, r.Str(19) ?? string.Empty, r.Str(20) ?? string.Empty, r.Str(21), r.Str(22)) : null, r.Date(23));

    /// <summary>
    /// The requests of the given sites (every site when null), newest first; none when the table does not exist yet. A
    /// <paramref name="viewer"/> limited to some modalities (Q77) gets those of its area.
    /// </summary>
    public static List<ClientRequest> ForSites(IReadOnlySet<int>? siteIds, User? viewer = null)
    {
        using var connection = Db.Open();
        if (!Db.TableExists(connection, "ClientRequests")) return new List<ClientRequest>();
        var area = ClientAccess.AreaRowsOf(viewer ?? GlobalConfig.currentUser);
        return Db.Query(connection, $"SELECT {Columns} FROM ClientRequests WHERE {LiveRecords.SiteId("SiteID")} ORDER BY CreatedDate DESC, ID DESC", Read)
            .Where(r => (siteIds is null || siteIds.Contains(r.SiteId)) && (area is null || area.Shows(connection, "ClientRequests", r.Id))).ToList();
    }

    /// <summary>Every open or acknowledged request, oldest first (the Dashboard's Needs attention list).</summary>
    public static List<ClientRequest> Open()
    {
        using var connection = Db.Open();
        if (!Db.TableExists(connection, "ClientRequests")) return new List<ClientRequest>();
        return Db.Query(connection, $"SELECT {Columns} FROM ClientRequests WHERE Status IN ($s, $a) AND {LiveRecords.SiteId("SiteID")} ORDER BY CreatedDate, ID", Read,
            ("$s", ClientWrites.Open), ("$a", ClientWrites.Acknowledged));
    }

    /// <summary>
    /// A client account asks for a visit to one of its sites, or a retest of one of its units (#41). Preferred dates are optional
    /// (from today on, the second not before the first). A retest may name the told follow-up of that unit it is for
    /// (<paramref name="testIssueId"/>, option 12). Returns the new request's ID.
    /// </summary>
    public static int Add(int siteId, int? unitId, string kind, DateTime? preferredFrom, DateTime? preferredTo, string? note, DateTime now,
        int? testIssueId = null)
    {
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var user = ClientAccess.EnsureClientOfSite(transaction, siteId);
        if (kind is not (Visit or Retest)) throw new ArgumentException("Choose a visit or a retest.", nameof(kind));
        if (kind == Retest && unitId is null) throw new ArgumentException("Choose the unit to retest.", nameof(unitId));
        if (unitId is not null && ClientAccess.SiteOfUnit(transaction, unitId) != siteId)
            throw new UnauthorizedAccessException(ClientAccess.OtherSiteMessage);
        ClientAccess.EnsureInArea(transaction, user, unitId);
        if (testIssueId is { } issue)
        {
            if (kind != Retest) throw new ArgumentException("Only a retest is asked for a follow-up.", nameof(testIssueId));
            var told = Db.Query(transaction, """
                                             SELECT s.UnitID FROM TestIssues i JOIN TestSessions s ON s.ID = i.SessionID AND i.VerificationID IS NULL
                                             WHERE i.ID = $id AND i.NotifiedDate IS NOT NULL
                                             """, r => r.Int(0), ("$id", issue)).FirstOrDefault();
            if (told is null || told != unitId) throw new UnauthorizedAccessException("That follow-up is not one of this unit your site was told about.");
        }
        if (preferredFrom is { } from && from.Date < now.Date) throw new ArgumentException("The preferred dates can't be in the past.", nameof(preferredFrom));
        if (preferredFrom is { } a && preferredTo is { } b && b.Date < a.Date)
            throw new ArgumentException("The last preferred date can't be before the first.", nameof(preferredTo));

        var id = (int)Db.Insert(transaction, """
                                         INSERT INTO ClientRequests (SiteID, UnitID, Kind, PreferredFrom, PreferredTo, Note, Status, CreatedByUserID,
                                                                     CreatedByName, CreatedDate, TestIssueID)
                                         VALUES ($site, $unit, $kind, $from, $to, $note, $status, $user, $name, $now, $issue)
                                         """,
            ("$site", siteId), ("$unit", unitId), ("$kind", kind), ("$from", Day(preferredFrom)), ("$to", Day(preferredTo)), ("$issue", testIssueId),
            ("$note", note.NullIfBlank()), ("$status", ClientWrites.Open), ("$user", user.UserId), ("$name", user.DisplayName),
            ("$now", now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)));
        AuditTrail.Record(transaction, Entity, Key(id), AuditTrail.Created, "Kind", null, kind);
        transaction.Commit();
        return id;
    }

    /// <summary>A client account withdraws its own open or acknowledged request (only the status changes).</summary>
    public static void Withdraw(int requestId)
    {
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var request = Db.Query(transaction, $"SELECT {Columns} FROM ClientRequests WHERE ID = $id", Read, ("$id", requestId)).FirstOrDefault();
        var user = ClientAccess.EnsureClientOfSite(transaction, request?.SiteId);
        if (request!.CreatedByUserId != user.UserId) throw new UnauthorizedAccessException("You can withdraw only your own requests.");
        if (!request.IsOpen) throw new InvalidOperationException("Only an open request can be withdrawn.");
        SetStatus(transaction, requestId, ClientWrites.Withdrawn);
        transaction.Commit();
    }

    /// <summary>
    /// Schedules an open request (administrators and physicists): adds an all-day calendar task on the first preferred day (today
    /// when that has passed or none was given), assigned to <paramref name="actor"/> and linked to the unit or site, and marks the
    /// request Scheduled with the task. Returns the task's ID.
    /// </summary>
    public static int Schedule(int requestId, User actor, DateTime today) => ScheduleOn(requestId, actor, today);

    /// <summary>The day Schedule books: the first preferred day, or today when that has passed.</summary>
    public static DateTime VisitDay(ClientRequest request, DateTime today) =>
        request.PreferredFrom is { } from && from.Date >= today.Date ? from.Date : today.Date;

    /// <summary>The booking Schedule makes, for the warnings shown first (Q14, Q35).</summary>
    public static Planning.Booking BookingOf(ClientRequest request, User actor, DateTime today) =>
        Planning.Booking.Visit(actor, request.SiteId, request.UnitId is { } unit ? new[] { unit } : Array.Empty<int>(), VisitDay(request, today));

    private static int ScheduleOn(int requestId, User actor, DateTime today)
    {
        ClientAccess.EnsureCanEdit(actor);
        var request = Get(requestId) ?? throw new InvalidOperationException("That request no longer exists.");
        if (!request.IsOpen) throw new InvalidOperationException("Only an open request can be scheduled.");
        if (request.IsUnitChange) throw new InvalidOperationException("A reported unit change is accepted, not scheduled.");
        if (request.IsFetalDose) throw new InvalidOperationException("A fetal dose request is answered with a letter, not scheduled.");
        var day = VisitDay(request, today);
        var unit = request.UnitId is { } unitId ? EquipmentManager.GetUnit(unitId) : null;
        var site = EquipmentManager.GetSites().FirstOrDefault(s => s.SiteID == request.SiteId);
        var task = new CalendarTask
        {
            Name = unit is not null ? $"Retest {Units.MakeModelLabel(unit)}" : $"Visit {site?.Name ?? "site"}",
            Description = string.Join(Environment.NewLine, new[]
            {
                $"{request.Title} by {request.CreatedByName ?? "the site"} on {request.CreatedDate.ToIsoDay()}. {request.PreferredText}.", request.Note
            }.Where(s => !string.IsNullOrWhiteSpace(s))),
            StartAt = day,
            EndAt = day.AddDays(1),
            AssignedUserId = actor.UserId ?? 0,
            AssignedUserName = actor.DisplayName,
            UnitId = request.UnitId,
            SiteId = request.SiteId,
        };
        var taskId = CalendarTaskRepository.SaveTask(task, Enumerable.Empty<TaskAttachment>(), Enumerable.Empty<int>(), actor);

        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        if (Db.Execute(transaction, """
                                    UPDATE ClientRequests SET Status = $s, TaskID = $task, DecidedBy = $by, DecidedDate = $d
                                    WHERE ID = $id AND Status IN ($open, $ack)
                                    """, ("$s", ClientWrites.Scheduled), ("$task", taskId), ("$by", actor.DisplayName),
                ("$d", Day(today)), ("$id", requestId), ("$open", ClientWrites.Open), ("$ack", ClientWrites.Acknowledged)) == 0)
            throw new InvalidOperationException("The request was withdrawn or decided meanwhile; the calendar task was added.");
        AuditTrail.Record(transaction, Entity, Key(requestId), AuditTrail.Changed, "Status", request.Status, ClientWrites.Scheduled);
        transaction.Commit();
        return taskId;
    }

    /// <summary>Declines an open or acknowledged request with a note the site sees (administrators and physicists).</summary>
    public static void Decline(int requestId, string note, User actor, DateTime today)
    {
        ClientAccess.EnsureCanEdit(actor);
        if (string.IsNullOrWhiteSpace(note)) throw new ArgumentException("Give the site a reason.", nameof(note));
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var before = Db.Query(transaction, "SELECT Status FROM ClientRequests WHERE ID = $id", r => r.Str(0), ("$id", requestId)).FirstOrDefault();
        if (Db.Execute(transaction, """
                                    UPDATE ClientRequests SET Status = $s, DecisionNote = $n, DecidedBy = $by, DecidedDate = $d
                                    WHERE ID = $id AND Status IN ($open, $ack)
                                    """, ("$s", ClientWrites.Declined), ("$n", note.Trim()), ("$by", actor.DisplayName), ("$d", Day(today)),
                ("$id", requestId), ("$open", ClientWrites.Open), ("$ack", ClientWrites.Acknowledged)) == 0)
            throw new InvalidOperationException("Only an open request can be declined.");
        AuditTrail.Record(transaction, Entity, Key(requestId), AuditTrail.Changed, "Status", before, $"{ClientWrites.Declined}: {note.Trim()}");
        transaction.Commit();
    }

    /// <summary>
    /// Acknowledges an open request (administrators and physicists, D309): the site sees that the practice saw it and will plan it.
    /// The request stays open until it is scheduled or declined.
    /// </summary>
    public static void Acknowledge(int requestId, User actor, DateTime today)
    {
        ClientAccess.EnsureCanEdit(actor);
        if (actor is null) throw new UnauthorizedAccessException(ClientAccess.ClientMessage);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        if (Db.Execute(transaction, """
                                    UPDATE ClientRequests SET Status = $s, AcknowledgedBy = $by, AcknowledgedDate = $d
                                    WHERE ID = $id AND Status = $open
                                    """, ("$s", ClientWrites.Acknowledged), ("$by", actor.DisplayName), ("$d", Day(today)),
                ("$id", requestId), ("$open", ClientWrites.Open)) == 0)
            throw new InvalidOperationException("Only an open request that is not yet acknowledged can be acknowledged.");
        AuditTrail.Record(transaction, Entity, Key(requestId), AuditTrail.Changed, "Status", ClientWrites.Open, ClientWrites.Acknowledged);
        transaction.Commit();
    }

    public static ClientRequest? Get(int requestId) =>
        Db.QueryFirst($"SELECT {Columns} FROM ClientRequests WHERE ID = $id", Read, ("$id", requestId));

    private static void SetStatus(SqliteTransaction transaction, int requestId, string status)
    {
        var before = Db.Query(transaction, "SELECT Status FROM ClientRequests WHERE ID = $id", r => r.Str(0), ("$id", requestId)).FirstOrDefault();
        Db.Execute(transaction, "UPDATE ClientRequests SET Status = $s WHERE ID = $id", ("$s", status), ("$id", requestId));
        AuditTrail.Record(transaction, Entity, Key(requestId), AuditTrail.Changed, "Status", before, status);
    }

    private static string Key(int id) => id.ToString(CultureInfo.InvariantCulture);

    private static string? Day(DateTime? date) => date?.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
