using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Dosimetry;

namespace Olympus_2.Models;

/// <summary>What a site writes when it asks for a fetal dose estimate (B3.08).</summary>
public sealed record FetalDoseAsk(
    int SiteId,
    int? UnitId,
    string? PatientMrn,
    string? PatientName,
    DateTime? PatientBirthDate,
    DateTime ExamDate,
    string Exams,
    double? GestationalWeeks,
    string Urgency,
    string? Note,
    string? Reference = null);

/// <summary>The patient, the exams and the answer of a fetal dose request (table <c>FetalDoseRequests</c>, B3.08).</summary>
public sealed record FetalDoseRequest(
    int Id,
    int RequestId,
    string? PatientMrn,
    string? PatientName,
    DateTime? PatientBirthDate,
    DateTime? ExamDate,
    string Exams,
    double? GestationalWeeks,
    string Urgency,
    string? Note,
    int? CreatedByUserId,
    string? CreatedByName,
    int? DoseReportId,
    string? LetterFileName,
    bool HasLetter,
    string? AnsweredBy,
    DateTime? AnsweredDate,
    string? Reference = null)
{
    public bool IsUrgent => Urgency == FetalDoseWrites.Urgent;

    /// <summary>"MRN 12345 · Jane Doe · CT abdomen and pelvis on 2026-12-01 · 14 weeks", or "Ref. A-17 · …" without patient details.</summary>
    public string Detail => string.Join(" · ", new[]
    {
        PatientMrn is { Length: > 0 } ? $"MRN {PatientMrn}" : null, Reference is { Length: > 0 } ? $"Ref. {Reference}" : null, PatientName, ExamDate is { } on ? $"{Exams} on {on.ToIsoDay()}" : Exams,
        GestationalWeeks is { } w ? $"{w.ToString("0.#", CultureInfo.CurrentCulture)} weeks" : null
    }.Where(t => !string.IsNullOrWhiteSpace(t)));
}

/// <summary>
/// Fetal dose requests (B3.08). A client account of a site asks for a fetal dose estimate: a <c>ClientRequests</c> row of kind Fetal dose that
/// names no patient (every client account of the site sees it, with its answer-by day), and a <c>FetalDoseRequests</c> row with the patient and the
/// exams that only that account and staff get. Staff open it as a Fetal dose report (prefilled) and send the letter back into the row; the
/// request becomes Answered. Patient values are never written to the audit trail.
/// </summary>
public static class FetalDoseRequests
{
    private const string Entity = "FetalDoseRequest";
    private const string RequestEntity = "ClientRequest";

    public static IReadOnlyList<string> Urgencies { get; } = [FetalDoseWrites.Routine, FetalDoseWrites.Urgent];

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS FetalDoseRequests (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   RequestID  INTEGER NOT NULL,
                                   PatientMrn  TEXT,
                                   PatientName  TEXT,
                                   PatientBirthDate  TEXT,
                                   ExamDate  TEXT NOT NULL,
                                   Exams  TEXT NOT NULL,
                                   GestationalWeeks  REAL,
                                   Urgency  TEXT NOT NULL,
                                   Note  TEXT,
                                   CreatedByUserID  INTEGER,
                                   CreatedByName  TEXT,
                                   CreatedDate  TEXT NOT NULL,
                                   DoseReportID  INTEGER,
                                   LetterFileName  TEXT,
                                   Letter  BLOB,
                                   AnsweredBy  TEXT,
                                   AnsweredDate  TEXT);
                               CREATE UNIQUE INDEX IF NOT EXISTS IX_FetalDoseRequests_Request ON FetalDoseRequests(RequestID);
                               """);
        Db.EnsureColumns(connection, FetalDoseWrites.Table, (FetalDoseWrites.ReferenceColumn, "TEXT"));
    }

    /// <summary>
    /// True when the practice lets a site send the patient's MRN, name and birth date (D-NEW-B3G2a). On by default; an administrator may turn it
    /// off, and the site then sends only its own reference. The sync service enforces the same setting.
    /// </summary>
    public static bool PatientDetailsOn => FetalDoseWrites.IsPatientDetailsOnValue(AppSettings.Get(FetalDoseWrites.PatientDetailsSettingKey));

    /// <summary>Administration › Practice › Fetal Dose Requests: administrators only, audited.</summary>
    public static void SetPatientDetails(bool on)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can change what a fetal dose request carries.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var before = FetalDoseWrites.IsPatientDetailsOnValue(AppSettings.Get(transaction, FetalDoseWrites.PatientDetailsSettingKey));
        AppSettings.Set(transaction, FetalDoseWrites.PatientDetailsSettingKey, on ? "1" : FetalDoseWrites.Off);
        AuditTrail.Record(transaction, "AppSetting", FetalDoseWrites.PatientDetailsSettingKey, AuditTrail.Changed, "Patient details", before ? "On" : "Off", on ? "On" : "Off");
        transaction.Commit();
    }

    private const string Columns =
        "ID, RequestID, PatientMrn, PatientName, PatientBirthDate, ExamDate, Exams, GestationalWeeks, Urgency, Note, CreatedByUserID, CreatedByName, " +
        "DoseReportID, LetterFileName, Letter IS NOT NULL, AnsweredBy, AnsweredDate, Reference";

    private static FetalDoseRequest Read(SqliteDataReader r) => new(
        r.Int(0) ?? 0, r.Int(1) ?? 0, r.Str(2), r.Str(3), r.Date(4), r.Date(5), r.Str(6) ?? string.Empty, r.Real(7),
        r.Str(8) ?? FetalDoseWrites.Routine, r.Str(9), r.Int(10), r.Str(11), r.Int(12), r.Str(13), r.Bool(14) == true, r.Str(15), r.Date(16), r.Str(17));

    /// <summary>Why the request can't be sent, or null. <paramref name="detailsOn"/>: the practice's <see cref="PatientDetailsOn"/>.</summary>
    public static string? Problem(FetalDoseAsk ask, DateTime today, bool detailsOn)
    {
        if (detailsOn)
        {
            if (string.IsNullOrWhiteSpace(ask.PatientMrn)) return "Enter the patient's MRN.";
            if (ask.PatientMrn.Trim().Length > FetalDoseWrites.MaxMrnLength) return $"The MRN is too long ({FetalDoseWrites.MaxMrnLength} characters at most).";
            if (ask.PatientName?.Trim().Length > FetalDoseWrites.MaxNameLength) return "The patient's name is too long.";
        }
        else
        {
            if (!string.IsNullOrWhiteSpace(ask.PatientMrn) || !string.IsNullOrWhiteSpace(ask.PatientName) || ask.PatientBirthDate is not null)
                return "Your practice does not take patient details with a request. Give your own reference instead.";
            if (string.IsNullOrWhiteSpace(ask.Reference)) return "Enter your reference for this patient.";
        }
        if (ask.Reference?.Trim().Length > FetalDoseWrites.MaxReferenceLength) return $"Keep your reference to {FetalDoseWrites.MaxReferenceLength} characters.";
        if (string.IsNullOrWhiteSpace(ask.Exams)) return "Say which exams the patient had.";
        if (ask.Exams.Trim().Length > FetalDoseWrites.MaxExamsLength) return $"Keep the exams under {FetalDoseWrites.MaxExamsLength} characters.";
        if (ask.ExamDate.Date > today.Date) return "The exam date is in the future.";
        if (ask.PatientBirthDate is { } born && born.Date > ask.ExamDate.Date) return "The date of birth is after the exam date.";
        if (ask.GestationalWeeks is { } weeks && (weeks < 0 || weeks > FetalDoseWrites.MaxWeeks)) return $"Gestational age is 0 to {FetalDoseWrites.MaxWeeks} weeks.";
        if (!Urgencies.Contains(ask.Urgency)) return "Choose how soon you need the answer.";
        if (ask.Note?.Trim().Length > ClientWrites.MaxNoteLength) return "The note is too long.";
        return null;
    }

    /// <summary>The day the site needs the answer by: tomorrow for an urgent request, else five days on.</summary>
    public static DateTime DueDay(string urgency, DateTime today) => today.Date.AddDays(FetalDoseWrites.DaysFor(urgency));

    /// <summary>
    /// A client account of the site asks for a fetal dose estimate: the request (no patient in it) and its patient row, in one transaction.
    /// Returns the request's ID.
    /// </summary>
    public static int Ask(FetalDoseAsk ask, DateTime now)
    {
        var detailsOn = PatientDetailsOn;
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var user = ClientAccess.EnsureClientOfSite(transaction, ask.SiteId);
        if (Problem(ask, now, detailsOn) is { } problem)
            throw new ArgumentException(problem, nameof(ask));
        if (ask.UnitId is not null && ClientAccess.SiteOfUnit(transaction, ask.UnitId) != ask.SiteId)
            throw new UnauthorizedAccessException(ClientAccess.OtherSiteMessage);
        ClientAccess.EnsureInArea(transaction, user, ask.UnitId);
        var stamp = now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        var requestId = (int)Db.Insert(transaction, """
                                                    INSERT INTO ClientRequests (SiteID, UnitID, Kind, PreferredTo, Status, CreatedByUserID, CreatedByName, CreatedDate)
                                                    VALUES ($site, $unit, $kind, $due, $status, $user, $name, $now)
                                                    """,
            ("$site", ask.SiteId), ("$unit", ask.UnitId), ("$kind", FetalDoseWrites.Kind), ("$due", Day(DueDay(ask.Urgency, now))),
            ("$status", ClientWrites.Open), ("$user", user.UserId), ("$name", user.DisplayName), ("$now", stamp));
        var id = (int)Db.Insert(transaction, """
                                             INSERT INTO FetalDoseRequests (RequestID, PatientMrn, PatientName, PatientBirthDate, Reference, ExamDate, Exams,
                                                                            GestationalWeeks, Urgency, Note, CreatedByUserID, CreatedByName, CreatedDate)
                                             VALUES ($request, $mrn, $name, $born, $ref, $exam, $exams, $weeks, $urgency, $note, $user, $by, $now)
                                             """,
            ("$request", requestId), ("$mrn", ask.PatientMrn.NullIfBlank()), ("$ref", ask.Reference.NullIfBlank()), ("$name", ask.PatientName.NullIfBlank()), ("$born", Day(ask.PatientBirthDate)),
            ("$exam", Day(ask.ExamDate)), ("$exams", ask.Exams.Trim()), ("$weeks", ask.GestationalWeeks), ("$urgency", ask.Urgency),
            ("$note", ask.Note.NullIfBlank()), ("$user", user.UserId), ("$by", user.DisplayName), ("$now", stamp));
        AuditTrail.Record(transaction, RequestEntity, Key(requestId), AuditTrail.Created, "Kind", null, FetalDoseWrites.Kind);
        AuditTrail.Record(transaction, Entity, Key(id), AuditTrail.Created, "Urgency", null, ask.Urgency);
        transaction.Commit();
        return requestId;
    }

    /// <summary>
    /// The patient row of a request, for staff (administrators and physicists) and the client account that asked; null for anyone else, or when
    /// there is none.
    /// </summary>
    public static FetalDoseRequest? For(int requestId, User? viewer = null)
    {
        viewer ??= GlobalConfig.currentUser;
        using var connection = Db.Open();
        if (!Db.TableExists(connection, FetalDoseWrites.Table)) return null;
        var row = Db.Query(connection, $"SELECT {Columns} FROM FetalDoseRequests WHERE RequestID = $id", Read, ("$id", requestId)).FirstOrDefault();
        return row is not null && MaySee(row, viewer) ? row : null;
    }

    /// <summary>The patient rows of many requests (the Dashboard, the Client Dashboard), those the viewer may see.</summary>
    public static IReadOnlyDictionary<int, FetalDoseRequest> ForRequests(IEnumerable<int> requestIds, User? viewer = null)
    {
        viewer ??= GlobalConfig.currentUser;
        var wanted = requestIds.ToHashSet();
        using var connection = Db.Open();
        if (wanted.Count == 0 || !Db.TableExists(connection, FetalDoseWrites.Table)) return new Dictionary<int, FetalDoseRequest>();
        return Db.Query(connection, $"SELECT {Columns} FROM FetalDoseRequests", Read)
            .Where(r => wanted.Contains(r.RequestId) && MaySee(r, viewer)).GroupBy(r => r.RequestId).ToDictionary(g => g.Key, g => g.First());
    }

    /// <summary>The open fetal dose request a dose report was opened from (staff), or null.</summary>
    public static int? RequestOfReport(int reportId)
    {
        if (!ClientAccess.CanEdit(GlobalConfig.currentUser)) return null;
        using var connection = Db.Open();
        if (!Db.TableExists(connection, FetalDoseWrites.Table)) return null;
        return Db.Query(connection, """
                                    SELECT f.RequestID FROM FetalDoseRequests f JOIN ClientRequests c ON c.ID = f.RequestID
                                    WHERE f.DoseReportID = $r AND c.Status IN ($open, $ack) ORDER BY f.ID LIMIT 1
                                    """, r => r.Int(0), ("$r", reportId), ("$open", ClientWrites.Open), ("$ack", ClientWrites.Acknowledged)).FirstOrDefault();
    }

    private static bool MaySee(FetalDoseRequest row, User? viewer) =>
        ClientAccess.CanEdit(viewer) || (ClientAccess.IsClient(viewer) && viewer!.UserId is { } me && row.CreatedByUserId == me);

    /// <summary>
    /// Staff open a fetal dose request as a Fetal dose report: the report is added with the patient, the exam date, the unit and the exams in its
    /// notes (or the one opened before is returned), linked to the request, and an open request is acknowledged. Returns the report's ID.
    /// </summary>
    public static int OpenAsDoseReport(int requestId, User actor, DateTime today)
    {
        ClientAccess.EnsureCanEdit(actor);
        var request = ClientRequests.Get(requestId) ?? throw new InvalidOperationException("That request no longer exists.");
        if (!FetalDoseWrites.IsFetalDose(request.Kind)) throw new InvalidOperationException("That request is not a fetal dose request.");
        var details = For(requestId, actor) ?? throw new InvalidOperationException("The patient details of this request have not arrived yet. Sync, then try again.");
        if (details.DoseReportId is { } existing && DoseReports.Get(existing) is not null) return existing;

        var report = new DoseReport
        {
            SiteId = request.SiteId,
            // Without patient details the site's reference stands in until staff enter the patient from the site's answer.
            PatientMrn = details.PatientMrn is { Length: > 0 } mrn ? mrn : Shorten(details.Reference ?? "-", FetalDoseWrites.MaxMrnLength),
            PatientName = details.PatientName,
            PatientDob = details.PatientBirthDate,
            ExamType = DoseReport.Fetal,
            ExamDate = details.ExamDate ?? today,
            Physicist = actor.DisplayName,
            Notes = string.Join(Environment.NewLine, new[]
            {
                $"Asked by {request.CreatedByName ?? "the site"} on {request.CreatedDate.ToIsoDay()} ({details.Urgency}, answer by {request.PreferredTo?.ToIsoDay() ?? "-"}).",
                details.PatientMrn is { Length: > 0 } ? null : $"Site reference: {details.Reference}. Ask the site for the patient's MRN and name, then enter them here.",
                $"Exams: {details.Exams}",
                details.GestationalWeeks is { } w ? $"Gestational age: {w.ToString("0.#", CultureInfo.InvariantCulture)} weeks" : null,
                details.Note
            }.Where(t => !string.IsNullOrWhiteSpace(t))),
            UnitIds = request.UnitId is { } unit ? [unit] : [],
        };
        var reportId = DoseReports.Save(report);

        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        Db.Execute(transaction, "UPDATE FetalDoseRequests SET DoseReportID = $r WHERE ID = $id", ("$r", reportId), ("$id", details.Id));
        AuditTrail.Record(transaction, Entity, Key(details.Id), AuditTrail.Changed, "DoseReportID", details.DoseReportId?.ToString(CultureInfo.InvariantCulture),
            reportId.ToString(CultureInfo.InvariantCulture));
        transaction.Commit();
        if (request.Status == ClientWrites.Open) ClientRequests.Acknowledge(requestId, actor, today);
        return reportId;
    }

    /// <summary>
    /// Staff send the letter back: the PDF goes into the request's patient row (only the client account that asked and staff get it) and the
    /// request becomes Answered.
    /// </summary>
    public static void Answer(int requestId, string fileName, byte[] pdf, User actor, DateTime now)
    {
        ClientAccess.EnsureCanEdit(actor);
        if (!ClientWrites.IsAllowedAttachment(fileName)) throw new ArgumentException("The letter needs a plain file name.", nameof(fileName));
        if (pdf.Length == 0 || pdf.Length > SyncPayload.MaxBlobColumnBytes) throw new ArgumentException("The letter is empty or too large.", nameof(pdf));
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var row = Db.Query(transaction, "SELECT f.ID, c.Status FROM FetalDoseRequests f JOIN ClientRequests c ON c.ID = f.RequestID WHERE f.RequestID = $id",
            r => (Id: r.Int(0) ?? 0, Status: r.Str(1)), ("$id", requestId)).FirstOrDefault();
        if (row.Id == 0) throw new InvalidOperationException("That fetal dose request no longer exists.");
        if (row.Status is not (ClientWrites.Open or ClientWrites.Acknowledged)) throw new InvalidOperationException("Only an open request can be answered.");
        var day = Day(now);
        Db.Execute(transaction, "UPDATE FetalDoseRequests SET LetterFileName = $f, Letter = $pdf, AnsweredBy = $by, AnsweredDate = $d WHERE ID = $id",
            ("$f", fileName), ("$pdf", pdf), ("$by", actor.DisplayName), ("$d", day), ("$id", row.Id));
        Db.Execute(transaction, "UPDATE ClientRequests SET Status = $s, DecidedBy = $by, DecidedDate = $d WHERE ID = $id",
            ("$s", FetalDoseWrites.Answered), ("$by", actor.DisplayName), ("$d", day), ("$id", requestId));
        AuditTrail.Record(transaction, Entity, Key(row.Id), AuditTrail.Changed, "LetterFileName", null, fileName);
        AuditTrail.Record(transaction, RequestEntity, Key(requestId), AuditTrail.Changed, "Status", row.Status, FetalDoseWrites.Answered);
        transaction.Commit();
    }

    /// <summary>The letter of an answered request, for staff and the client account that asked; null otherwise.</summary>
    public static (string FileName, byte[] Pdf)? Letter(int requestId)
    {
        if (For(requestId) is not { HasLetter: true } row) return null;
        using var connection = Db.Open();
        var data = Db.Query(connection, "SELECT Letter FROM FetalDoseRequests WHERE ID = $id", r => r.IsDBNull(0) ? null : (byte[])r.GetValue(0), ("$id", row.Id))
            .FirstOrDefault();
        return data is null ? null : (row.LetterFileName ?? "Fetal dose letter.pdf", data);
    }

    private static string Shorten(string text, int max) => text.Length <= max ? text : text[..max];

    private static string Key(int id) => id.ToString(CultureInfo.InvariantCulture);

    private static string? Day(DateTime? date) => date?.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
