using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models;

/// <summary>
/// A document kept for a whole site rather than one unit: a registration or accreditation certificate, a physics summary,
/// correspondence (the site documents decision). The file is copied into <c>Assets/SiteDocuments/&lt;site&gt;/</c>.
/// </summary>
public sealed class SiteDocument
{
    public int? Id { get; set; }
    public int SiteId { get; set; }
    public string? Title { get; set; }
    public string DocumentType { get; set; } = SiteDocumentTypes.All[0];

    /// <summary>The date on the document (issued, signed); null for none.</summary>
    public DateTime? DocumentDate { get; set; }

    /// <summary>The day the document stops being valid (a certificate's expiry date); null for none. Valid through that day.</summary>
    public DateTime? ExpiryDate { get; set; }

    /// <summary>The document's expiry state on <paramref name="today"/> (<see cref="SiteDocumentExpiry"/>).</summary>
    public DocumentExpiryState ExpiryStateOn(DateTime today) => SiteDocumentExpiry.StateOf(ExpiryDate, today);

    /// <summary>Portable path under the Assets folder ("SiteDocuments/4/Registration 2026.pdf").</summary>
    public string? FilePath { get; set; }

    public string? Notes { get; set; }
    public string? AddedBy { get; set; }
    public DateTime? AddedDate { get; set; }

    /// <summary>
    /// The document's file, only inside its own site's folder, Assets/SiteDocuments/&lt;site&gt; (the stored path is untrusted:
    /// nothing else is opened or deleted through it).
    /// </summary>
    public string? ResolvedFile => GlobalConfig.ResolveAssetFileIn(FilePath, SiteDocumentManager.SiteFolder(SiteId));

    public bool FileMissing => ResolvedFile is null;

    public string FileType
    {
        get
        {
            var ext = Path.GetExtension(FilePath ?? string.Empty).TrimStart('.').ToUpperInvariant();
            return ext.Length == 0 ? "File" : ext;
        }
    }
}

/// <summary>Where a site document stands against its expiry date (<see cref="SiteDocumentExpiry.StateOf"/>).</summary>
public enum DocumentExpiryState
{
    /// <summary>No expiry date recorded.</summary>
    None,

    /// <summary>Expires more than <see cref="SiteDocumentExpiry.ExpiresSoonDays"/> days from today.</summary>
    Current,

    /// <summary>Expires today or within <see cref="SiteDocumentExpiry.ExpiresSoonDays"/> days.</summary>
    ExpiresSoon,

    /// <summary>The expiry date has passed.</summary>
    Expired
}

/// <summary>The expiry state of a site document and the texts the Documents list and the Dashboard show for it.</summary>
public static class SiteDocumentExpiry
{
    /// <summary>A document expiring within this many days needs attention (the Dashboard's Site documents group).</summary>
    public const int ExpiresSoonDays = 60;

    public static DocumentExpiryState StateOf(DateTime? expiry, DateTime today)
    {
        if (expiry is not { } e) return DocumentExpiryState.None;
        if (e.Date < today.Date) return DocumentExpiryState.Expired;
        return e.Date <= today.Date.AddDays(ExpiresSoonDays) ? DocumentExpiryState.ExpiresSoon : DocumentExpiryState.Current;
    }

    /// <summary>Needs attention: expired or expiring within <see cref="ExpiresSoonDays"/> days.</summary>
    public static bool NeedsAttention(DateTime? expiry, DateTime today) =>
        StateOf(expiry, today) is DocumentExpiryState.Expired or DocumentExpiryState.ExpiresSoon;

    /// <summary>"Expired", "Expires today", "Expires tomorrow", "Expires in 12 days", else the date; "—" for none.</summary>
    public static string Text(DateTime? expiry, DateTime today) => StateOf(expiry, today) switch
    {
        DocumentExpiryState.None => "—",
        DocumentExpiryState.Expired => "Expired",
        DocumentExpiryState.ExpiresSoon => (expiry!.Value.Date - today.Date).Days switch
        {
            0 => "Expires today",
            1 => "Expires tomorrow",
            var n => $"Expires in {n.Plural("day")}"
        },
        _ => expiry!.Value.ToIsoDay()
    };
}

/// <summary>A site document that needs attention (expired or expiring soon), with its site's name, for the Dashboard.</summary>
public sealed record ExpiringSiteDocument(SiteDocument Document, string SiteName, DateTime Today)
{
    public DocumentExpiryState State => Document.ExpiryStateOn(Today);
    public bool IsExpired => State == DocumentExpiryState.Expired;
    public string StateText => SiteDocumentExpiry.Text(Document.ExpiryDate, Today);
}

public static class SiteDocumentTypes
{
    public static readonly IReadOnlyList<string> All = new[]
    {
        "Registration certificate", "Accreditation certificate", "Physics summary", "Shielding report", "Correspondence", "Other"
    };
}

/// <summary>Reads and changes the documents kept for sites (table SiteDocuments, files under Assets/SiteDocuments). Audited.</summary>
public static class SiteDocumentManager
{
    /// <summary>The folder under Assets (portable form) that holds the files, one subfolder per site.</summary>
    public const string AssetSubfolder = "SiteDocuments";

    private const string Entity = "SiteDocument";

    public static string Folder => Path.Combine(GlobalConfig.assetsRoot, AssetSubfolder);

    /// <summary>The folder of one site's documents.</summary>
    public static string SiteFolder(int siteId) => Path.Combine(Folder, siteId.ToString(CultureInfo.InvariantCulture));

    public static void CreateTables()
    {
        Db.Execute("""
                   CREATE TABLE IF NOT EXISTS SiteDocuments (
                       ID  INTEGER UNIQUE NOT NULL PRIMARY KEY AUTOINCREMENT,
                       SiteID  INTEGER NOT NULL,
                       Title  TEXT NOT NULL,
                       DocumentType  TEXT NOT NULL,
                       DocumentDate  TEXT,
                       FilePath  TEXT NOT NULL,
                       Notes  TEXT,
                       AddedBy  TEXT,
                       AddedDate  TEXT);
                   CREATE INDEX IF NOT EXISTS IX_SiteDocuments_Site ON SiteDocuments(SiteID);
                   """);
        using var connection = Db.Open();
        Db.EnsureColumns(connection, "SiteDocuments", ("ExpiryDate", "TEXT"));   // 2.57: a document's expiry date
    }

    /// <summary>A site's documents, newest first.</summary>
    public static List<SiteDocument> ForSite(int siteId) =>
        Db.Query("""
                 SELECT ID, SiteID, Title, DocumentType, DocumentDate, FilePath, Notes, AddedBy, AddedDate, ExpiryDate
                 FROM SiteDocuments WHERE SiteID = $site
                 ORDER BY COALESCE(DocumentDate, AddedDate) DESC, ID DESC
                 """, Read, ("$site", siteId));

    public static SiteDocument? Get(int id) =>
        Db.Query("""
                 SELECT ID, SiteID, Title, DocumentType, DocumentDate, FilePath, Notes, AddedBy, AddedDate, ExpiryDate
                 FROM SiteDocuments WHERE ID = $id
                 """, Read, ("$id", id)).FirstOrDefault();

    private static SiteDocument Read(SqliteDataReader r) => new()
    {
        Id = r.GetInt32(0), SiteId = r.GetInt32(1), Title = r.GetString(2), DocumentType = r.GetString(3), DocumentDate = r.Date(4),
        FilePath = r.GetString(5), Notes = r.Str(6), AddedBy = r.Str(7), AddedDate = r.Date(8), ExpiryDate = r.Date(9)
    };

    /// <summary>
    /// Documents of every site that are expired or expire within <see cref="SiteDocumentExpiry.ExpiresSoonDays"/> days of
    /// <paramref name="today"/>, soonest expiry first (the Dashboard's Needs attention).
    /// </summary>
    public static List<ExpiringSiteDocument> GetExpiring(DateTime today) =>
        Db.Query($"""
                 SELECT d.ID, d.SiteID, d.Title, d.DocumentType, d.DocumentDate, d.FilePath, d.Notes, d.AddedBy, d.AddedDate, d.ExpiryDate, s.SiteName
                 FROM SiteDocuments d JOIN Sites s ON s.ID = d.SiteID
                 WHERE d.ExpiryDate IS NOT NULL AND d.ExpiryDate <> '' AND {LiveRecords.Site("s")}
                 """, r => new ExpiringSiteDocument(Read(r), r.Str(10) ?? "Site", today.Date))
            .Where(d => SiteDocumentExpiry.NeedsAttention(d.Document.ExpiryDate, today))
            .OrderBy(d => d.Document.ExpiryDate)
            .ThenBy(d => d.SiteName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

    /// <summary>Why the document's details can't be saved, or null.</summary>
    public static string? Problem(SiteDocument document)
    {
        if (document.SiteId <= 0) return "Choose the site the document belongs to.";
        if (string.IsNullOrWhiteSpace(document.Title)) return "Enter a title for the document.";
        if (document.Title.Trim().Length > 200) return "The title is too long (200 characters at most).";
        if (string.IsNullOrWhiteSpace(document.DocumentType)) return "Choose the document type.";
        return null;
    }

    /// <summary>Copies the file into Assets/SiteDocuments/&lt;site&gt;/ and records the document; returns its ID.</summary>
    public static int Add(SiteDocument document, string sourceFile)
    {
        ClientAccess.EnsureCanEdit();
        if (Problem(document) is { } problem) throw new ArgumentException(problem);
        if (!File.Exists(sourceFile)) throw new ArgumentException("Choose the document file.");

        var folder = SiteFolder(document.SiteId);
        Directory.CreateDirectory(folder);
        var name = GlobalConfig.SafeFileName(Path.GetFileNameWithoutExtension(sourceFile), "document");
        var ext = Path.GetExtension(sourceFile);
        // A name is taken by a file on disk, and also by a row whose file has not arrived yet (pulled, still downloading):
        // otherwise the download would later overwrite the new document's file.
        var named = Db.Query("SELECT FilePath FROM SiteDocuments WHERE SiteID = $s", r => r.Str(0), ("$s", document.SiteId))
            .Where(p => p is not null).Select(p => p!.Replace('\\', '/')).ToHashSet(StringComparer.OrdinalIgnoreCase);
        bool Taken(string path) => File.Exists(path) || named.Contains(GlobalConfig.ToStoredAssetPath(path).Replace('\\', '/'));
        var target = Path.Combine(folder, name + ext);
        for (var i = 2; Taken(target); i++) target = Path.Combine(folder, $"{name} ({i}){ext}");
        File.Copy(sourceFile, target);
        document.FilePath = GlobalConfig.ToStoredAssetPath(target);
        var added = DateTime.UtcNow;
        document.AddedDate = added;
        document.AddedBy ??= GlobalConfig.currentUser?.DisplayName;

        try
        {
            using var connection = Db.Open();
            using var transaction = Db.BeginWrite(connection);
            // Checked inside the write, so a site deleted meanwhile (another page, a pull) leaves no document behind.
            if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM Sites WHERE ID = $s", ("$s", document.SiteId)) == 0)
                throw new ArgumentException("The site no longer exists.");
            var id = (int)Db.Insert(transaction, """
                                    INSERT INTO SiteDocuments (SiteID, Title, DocumentType, DocumentDate, FilePath, Notes, AddedBy, AddedDate, ExpiryDate)
                                    VALUES ($site, $title, $type, $date, $path, $notes, $by, $added, $expiry)
                                    """,
                ("$site", document.SiteId), ("$title", document.Title!.Trim()), ("$type", document.DocumentType),
                ("$date", document.DocumentDate?.ToIsoDay()), ("$path", document.FilePath),
                ("$notes", document.Notes.NullIfBlank()), ("$by", document.AddedBy),
                ("$added", added.ToString("O", CultureInfo.InvariantCulture)), ("$expiry", document.ExpiryDate?.ToIsoDay()));
            AuditTrail.Record(transaction, Entity, Text(id), AuditTrail.Created, "Title", null, document.Title.Trim());
            transaction.Commit();
            document.Id = id;
            return id;
        }
        catch
        {
            TryDelete(target);
            throw;
        }
    }

    /// <summary>Saves the title, type, date, expiry date and notes (the file stays). Each changed field gets an audit row.</summary>
    public static void Update(SiteDocument document)
    {
        ClientAccess.EnsureCanEdit();
        if (document.Id is not { } id) throw new ArgumentException("The document has not been added yet.");
        if (Problem(document) is { } problem) throw new ArgumentException(problem);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var before = Db.Query(transaction, "SELECT Title, DocumentType, DocumentDate, Notes, ExpiryDate FROM SiteDocuments WHERE ID = $id",
            r => (Title: r.Str(0), Type: r.Str(1), Date: r.Str(2), Notes: r.Str(3), Expiry: r.Str(4)), ("$id", id)).FirstOrDefault();
        if (before.Title is null) throw new InvalidOperationException("The document no longer exists.");
        var after = (Title: document.Title!.Trim(), Type: document.DocumentType, Date: document.DocumentDate?.ToIsoDay(), Notes: document.Notes.NullIfBlank(),
            Expiry: document.ExpiryDate?.ToIsoDay());
        Db.Execute(transaction, """
                                UPDATE SiteDocuments SET Title = $title, DocumentType = $type, DocumentDate = $date, Notes = $notes, ExpiryDate = $expiry
                                WHERE ID = $id
                                """,
            ("$id", id), ("$title", after.Title), ("$type", after.Type), ("$date", after.Date), ("$notes", after.Notes),
            ("$expiry", after.Expiry));
        AuditTrail.RecordChanges(transaction, Entity, Text(id), new (string, string?, string?)[]
        {
            ("Title", before.Title, after.Title), ("DocumentType", before.Type, after.Type),
            ("DocumentDate", before.Date, after.Date), ("ExpiryDate", before.Expiry, after.Expiry), ("Notes", before.Notes, after.Notes)
        });
        transaction.Commit();
    }

    /// <summary>
    /// Removes the document with a Deleted audit row, then its file, unless another document names the same file (two
    /// installations can add the same certificate, and a pull then gives both rows one path).
    /// </summary>
    public static void Delete(SiteDocument document)
    {
        ClientAccess.EnsureCanEdit();
        if (document.Id is not { } id) return;
        SiteDocument? stored;
        bool shared;
        using (var connection = Db.Open())
        using (var transaction = Db.BeginWrite(connection))
        {
            // The row's own path, not the caller's copy.
            stored = Db.Query(transaction, "SELECT ID, SiteID, Title, DocumentType, DocumentDate, FilePath, Notes, AddedBy, AddedDate, ExpiryDate FROM SiteDocuments WHERE ID = $id",
                Read, ("$id", id)).FirstOrDefault();
            if (stored is null) return;
            shared = Db.ScalarLong(transaction, "SELECT COUNT(*) FROM SiteDocuments WHERE ID <> $id AND FilePath = $p",
                ("$id", id), ("$p", stored.FilePath)) > 0;
            // Written first, so the row still names the document by Uid.
            AuditTrail.Record(transaction, Entity, Text(id), AuditTrail.Deleted, "Title", stored.Title, null);
            Db.Execute(transaction, "DELETE FROM SiteDocuments WHERE ID = $id", ("$id", id));
            transaction.Commit();
        }

        if (!shared && stored.ResolvedFile is { } file) TryDelete(file);
    }

    /// <summary>The number of documents of a site (a site with documents is not deleted, as with dose reports).</summary>
    internal static long CountForSite(SqliteTransaction transaction, int siteId) =>
        Db.ScalarLong(transaction, "SELECT COUNT(*) FROM SiteDocuments WHERE SiteID = $id", ("$id", siteId));

    private static string Text(int id) => id.ToString(CultureInfo.InvariantCulture);

    private static void TryDelete(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Services.LogService.Error($"Could not delete site document file '{file}'", e);
        }
    }
}
