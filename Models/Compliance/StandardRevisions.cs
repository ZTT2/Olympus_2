using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Documents;

namespace Olympus_2.Models.Compliance;

/// <summary>A cited standard marked as revised (Q95), with how many of its places are still to review.</summary>
public sealed record StandardRevision(int Id, int ResourceId, string Title, string Revision, string? Note, DateTime MarkedDate, string? MarkedBy, int Open, int Total)
{
    public bool IsDone => Open == 0;
}

/// <summary>One place that cites a revised standard: a suite test, a limit, a report block, a QC procedure or a CBT text, with its review state.</summary>
public sealed record ReviewItem(int Id, int RevisionId, string OwnerKind, string OwnerKey, string OwnerLabel, int? Page, string State, string? ReviewedBy, DateTime? ReviewedDate, string? Note)
{
    public bool IsOpen => State == StandardRevisions.Open;

    public string KindText => OwnerKind switch
    {
        CitationOwnerKinds.SuiteTest => "Suite test",
        CitationOwnerKinds.TestLimit => "Limit",
        CitationOwnerKinds.ReportBlock => "Report block",
        CitationOwnerKinds.QcProcedure => "QC procedure",
        CitationOwnerKinds.Cbt => "CBT text",
        _ => OwnerKind
    };

    public string StateText => State switch { StandardRevisions.Reviewed => "Reviewed, changed", StandardRevisions.NoChange => "Reviewed, no change", _ => "To review" };

    public string PageText => Page is { } p ? $"p. {p.ToString(CultureInfo.InvariantCulture)}" : "";
}

/// <summary>A superseded document that is cited but not yet marked as revised: Olympus suggests marking it.</summary>
public sealed record RevisionSuggestion(int ResourceId, string Title, string ReplacedBy, int Uses);

/// <summary>
/// Standard revision alerts (Q95; tables <c>StandardRevisions</c> and <c>StandardReviewItems</c>, synced, staff only). A person marks a cited standard (a Resources document) as
/// revised; every place that cites it (<see cref="DocumentCitations.UsedBy"/>: stored citations and the tests whose Reference text names it) becomes a review item. The items are only flags.
/// Marking, reviewing and clearing never change a suite, a limit, a signed test or a stored citation. The review state of an item is kept by the sync service
/// when an edit comes from an older version. A document the library already marks as replaced (<c>SupersededByID</c>, RES.04) is suggested here.
/// </summary>
public static class StandardRevisions
{
    public const string Open = "Open", Reviewed = "Reviewed", NoChange = "NoChange";

    public const string Entity = "StandardRevision", ItemEntity = "StandardReviewItem";

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS StandardRevisions (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   ResourceID  INTEGER NOT NULL,
                                   Revision  TEXT NOT NULL,
                                   Note  TEXT,
                                   MarkedDate  TEXT NOT NULL,
                                   MarkedBy  TEXT);
                               CREATE INDEX IF NOT EXISTS IX_StandardRevisions_Resource ON StandardRevisions(ResourceID);
                               CREATE TABLE IF NOT EXISTS StandardReviewItems (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   RevisionID  INTEGER NOT NULL,
                                   OwnerKind  TEXT NOT NULL,
                                   OwnerKey  TEXT NOT NULL,
                                   OwnerLabel  TEXT,
                                   Page  INTEGER,
                                   State  TEXT NOT NULL DEFAULT 'Open',
                                   ReviewedBy  TEXT,
                                   ReviewedDate  TEXT,
                                   ReviewNote  TEXT);
                               CREATE UNIQUE INDEX IF NOT EXISTS UX_StandardReviewItems ON StandardReviewItems(RevisionID, OwnerKind, OwnerKey);
                               """);
    }

    public static List<StandardRevision> All()
    {
        ClientAccess.EnsureCanEdit();
        return Db.Query("""
                        SELECT v.ID, v.ResourceID, r.Title, v.Revision, v.Note, v.MarkedDate, v.MarkedBy,
                               (SELECT COUNT(*) FROM StandardReviewItems i WHERE i.RevisionID = v.ID AND i.State = 'Open'),
                               (SELECT COUNT(*) FROM StandardReviewItems i WHERE i.RevisionID = v.ID)
                        FROM StandardRevisions v LEFT JOIN Resources r ON r.ID = v.ResourceID
                        ORDER BY v.MarkedDate DESC, v.ID DESC
                        """,
            r => new StandardRevision(r.Int(0) ?? 0, r.Int(1) ?? 0, r.Str(2) ?? "(document removed)", r.Str(3) ?? "", r.Str(4), r.Date(5) ?? DateTime.MinValue, r.Str(6), r.Int(7) ?? 0, r.Int(8) ?? 0))
            .OrderBy(v => v.IsDone).ThenByDescending(v => v.MarkedDate).ToList();
    }

    public static List<ReviewItem> Items(int revisionId)
    {
        ClientAccess.EnsureCanEdit();
        return Db.Query("""
                        SELECT ID, RevisionID, OwnerKind, OwnerKey, OwnerLabel, Page, State, ReviewedBy, ReviewedDate, ReviewNote
                        FROM StandardReviewItems WHERE RevisionID = $r ORDER BY (State <> 'Open'), OwnerKind, OwnerLabel COLLATE NOCASE
                        """,
            r => new ReviewItem(r.Int(0) ?? 0, r.Int(1) ?? 0, r.Str(2) ?? "", r.Str(3) ?? "", r.Str(4) ?? r.Str(3) ?? "", r.Int(5), r.Str(6) ?? Open, r.Str(7), r.Date(8), r.Str(9)), ("$r", revisionId));
    }

    /// <summary>
    /// The flag a suite test or limit shows while a standard it cites is marked as revised and its place is still to review (Q95), or null. It only says so: the test and its limits are not changed.
    /// The place is matched by the test's id at the end of its key ("suiteId/testId"), because the viewer has the resolved test, not the suite's number.
    /// </summary>
    public static string? FlagFor(string ownerKind, string? testId)
    {
        if (string.IsNullOrWhiteSpace(testId) || GlobalConfig.currentUser is not { } viewer || !(viewer.IsAdministrator || viewer.AccessLevel == AccessLevels.Physicist)) return null;   // staff only
        List<(string Title, string Revision)> open;
        try
        {
            open = Db.Query("""
                            SELECT COALESCE(r.Title, 'A standard'), v.Revision FROM StandardReviewItems i
                            JOIN StandardRevisions v ON v.ID = i.RevisionID LEFT JOIN Resources r ON r.ID = v.ResourceID
                            WHERE i.State = 'Open' AND i.OwnerKind = $k AND (i.OwnerKey = $t OR i.OwnerKey LIKE '%/' || $t)
                            ORDER BY v.MarkedDate DESC
                            """, r => (r.Str(0) ?? "A standard", r.Str(1) ?? ""), ("$k", ownerKind), ("$t", testId.Trim()));
        }
        catch (SqliteException) { return null; }   // a database from before the tables
        return open.Count == 0 ? null : $"Standard revised: {open[0].Title} ({open[0].Revision}). Check this {(ownerKind == CitationOwnerKinds.TestLimit ? "limit" : "test")} against the new edition.";
    }

    /// <summary>Documents the library replaced (RES.04) that something cites and nobody marked as revised yet.</summary>
    public static List<RevisionSuggestion> Suggestions(IReadOnlyList<ResourceItem> documents)
    {
        var marked = Db.Query("SELECT DISTINCT ResourceID FROM StandardRevisions", r => r.Int(0) ?? 0).ToHashSet();
        var byId = documents.Where(d => d.Id is not null).ToDictionary(d => d.Id!.Value);
        var counts = DocumentCitations.CountsByDocument(documents);
        return documents.Where(d => d is { IsSuperseded: true, Id: not null } && !marked.Contains(d.Id!.Value) && counts.GetValueOrDefault(d.Id.Value) > 0)
            .Select(d => new RevisionSuggestion(d.Id!.Value, d.Title ?? "", d.SupersededById is { } by && byId.TryGetValue(by, out var newer) ? newer.Title ?? "" : "a newer document", counts[d.Id!.Value]))
            .OrderBy(s => s.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public static string? Problem(string? revision) =>
        string.IsNullOrWhiteSpace(revision) ? "Say which revision it is (for example \"2026 edition\")." : revision.Trim().Length > 200 ? "Keep it to 200 characters." : null;

    /// <summary>Marks <paramref name="document"/> as revised and flags every place that cites it. Nothing that cites it is changed. Returns the revision's id.</summary>
    public static int Mark(ResourceItem document, string? revision, string? note)
    {
        ClientAccess.EnsureCanEdit();
        if (document.Id is not { } resourceId) throw new ArgumentException("Save the document first.");
        if (Problem(revision) is { } problem) throw new ArgumentException(problem);
        var uses = DocumentCitations.UsedBy(document);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var id = (int)Db.Insert(transaction, "INSERT INTO StandardRevisions (ResourceID, Revision, Note, MarkedDate, MarkedBy) VALUES ($r, $v, $n, $d, $by)",
            ("$r", resourceId), ("$v", revision!.Trim()), ("$n", note.NullIfBlank()), ("$d", DateTime.Today.ToIsoDay()), ("$by", AuditTrail.CurrentUserName));
        var added = AddItems(transaction, id, uses);
        AuditTrail.Record(transaction, Entity, Key(id), AuditTrail.Created, "Revision", null, $"{document.Title}: {revision.Trim()} ({added} place{(added == 1 ? "" : "s")} to review)");
        transaction.Commit();
        return id;
    }

    /// <summary>Adds the places that cite the document now and are not listed yet; reviewed ones stay as they are. Returns how many were added.</summary>
    public static int Refresh(int revisionId, ResourceItem document)
    {
        ClientAccess.EnsureCanEdit();
        var uses = DocumentCitations.UsedBy(document);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var added = AddItems(transaction, revisionId, uses);
        if (added > 0) AuditTrail.Record(transaction, Entity, Key(revisionId), AuditTrail.Changed, "Places", null, $"{added} more to review");
        transaction.Commit();
        return added;
    }

    private static int AddItems(SqliteTransaction transaction, int revisionId, IEnumerable<DocumentUse> uses)
    {
        var added = 0;
        foreach (var use in uses)
            added += Db.Execute(transaction, """
                                             INSERT OR IGNORE INTO StandardReviewItems (RevisionID, OwnerKind, OwnerKey, OwnerLabel, Page, State) VALUES ($r, $k, $o, $l, $p, 'Open')
                                             """, ("$r", revisionId), ("$k", use.OwnerKind), ("$o", use.OwnerKey), ("$l", use.OwnerLabel), ("$p", use.Page));
        return added;
    }

    /// <summary>Sets the state of one place (Open, Reviewed, NoChange) with a note. Only the review columns are written; whatever cites the standard is never touched.</summary>
    public static void SetState(int itemId, string state, string? note)
    {
        ClientAccess.EnsureCanEdit();
        if (state is not (Open or Reviewed or NoChange)) throw new ArgumentException("Choose To review, Reviewed or Reviewed, no change.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var before = Db.QueryFirst(transaction, "SELECT RevisionID, State, OwnerLabel FROM StandardReviewItems WHERE ID = $id", r => (Revision: r.Int(0) ?? 0, State: r.Str(1) ?? Open, Label: r.Str(2) ?? ""), ("$id", itemId));
        if (before.State is null) throw new InvalidOperationException("That place is no longer on the list.");
        var open = state == Open;
        Db.Execute(transaction, "UPDATE StandardReviewItems SET State = $s, ReviewedBy = $by, ReviewedDate = $d, ReviewNote = $n WHERE ID = $id",
            ("$s", state), ("$by", open ? null : AuditTrail.CurrentUserName), ("$d", open ? null : DateTime.Today.ToIsoDay()), ("$n", note.NullIfBlank()), ("$id", itemId));
        AuditTrail.Record(transaction, ItemEntity, Key(itemId), AuditTrail.Changed, "Review", before.State, state);
        transaction.Commit();
    }

    public static void Delete(int revisionId)
    {
        ClientAccess.EnsureCanEdit();
        ClientAccess.EnsureAdministrator("Only an administrator deletes a standard revision with its reviewed places.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        Db.Execute(transaction, "DELETE FROM StandardReviewItems WHERE RevisionID = $r", ("$r", revisionId));
        Db.Execute(transaction, "DELETE FROM StandardRevisions WHERE ID = $r", ("$r", revisionId));
        AuditTrail.Record(transaction, Entity, Key(revisionId), AuditTrail.Deleted, "Revision", null, null);
        transaction.Commit();
    }

    /// <summary>Places still to review, and the standards they belong to, for Needs attention.</summary>
    public static (int Standards, int Places) OpenCounts()
    {
        var all = All().Where(v => v.Open > 0).ToList();
        return (all.Count, all.Sum(v => v.Open));
    }

    private static string Key(int id) => id.ToString(CultureInfo.InvariantCulture);
}
