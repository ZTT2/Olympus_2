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
    }

    /// <summary>A site's documents, newest first.</summary>
    public static List<SiteDocument> ForSite(int siteId) =>
        Db.Query("""
                 SELECT ID, SiteID, Title, DocumentType, DocumentDate, FilePath, Notes, AddedBy, AddedDate
                 FROM SiteDocuments WHERE SiteID = $site
                 ORDER BY COALESCE(DocumentDate, AddedDate) DESC, ID DESC
                 """, Read, ("$site", siteId));

    public static SiteDocument? Get(int id) =>
        Db.Query("""
                 SELECT ID, SiteID, Title, DocumentType, DocumentDate, FilePath, Notes, AddedBy, AddedDate
                 FROM SiteDocuments WHERE ID = $id
                 """, Read, ("$id", id)).FirstOrDefault();

    private static SiteDocument Read(SqliteDataReader r) => new()
    {
        Id = r.GetInt32(0), SiteId = r.GetInt32(1), Title = r.GetString(2), DocumentType = r.GetString(3), DocumentDate = r.Date(4),
        FilePath = r.GetString(5), Notes = r.Str(6), AddedBy = r.Str(7), AddedDate = r.Date(8)
    };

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
                                    INSERT INTO SiteDocuments (SiteID, Title, DocumentType, DocumentDate, FilePath, Notes, AddedBy, AddedDate)
                                    VALUES ($site, $title, $type, $date, $path, $notes, $by, $added)
                                    """,
                ("$site", document.SiteId), ("$title", document.Title!.Trim()), ("$type", document.DocumentType),
                ("$date", document.DocumentDate?.ToIsoDay()), ("$path", document.FilePath),
                ("$notes", document.Notes.NullIfBlank()), ("$by", document.AddedBy),
                ("$added", added.ToString("O", CultureInfo.InvariantCulture)));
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

    /// <summary>Saves the title, type, date and notes (the file stays). Each changed field gets an audit row.</summary>
    public static void Update(SiteDocument document)
    {
        ClientAccess.EnsureCanEdit();
        if (document.Id is not { } id) throw new ArgumentException("The document has not been added yet.");
        if (Problem(document) is { } problem) throw new ArgumentException(problem);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var before = Db.Query(transaction, "SELECT Title, DocumentType, DocumentDate, Notes FROM SiteDocuments WHERE ID = $id",
            r => (Title: r.Str(0), Type: r.Str(1), Date: r.Str(2), Notes: r.Str(3)), ("$id", id)).FirstOrDefault();
        if (before.Title is null) throw new InvalidOperationException("The document no longer exists.");
        var after = (Title: document.Title!.Trim(), Type: document.DocumentType, Date: document.DocumentDate?.ToIsoDay(), Notes: document.Notes.NullIfBlank());
        Db.Execute(transaction, """
                                UPDATE SiteDocuments SET Title = $title, DocumentType = $type, DocumentDate = $date, Notes = $notes
                                WHERE ID = $id
                                """,
            ("$id", id), ("$title", after.Title), ("$type", after.Type), ("$date", after.Date), ("$notes", after.Notes));
        AuditTrail.RecordChanges(transaction, Entity, Text(id), new (string, string?, string?)[]
        {
            ("Title", before.Title, after.Title), ("DocumentType", before.Type, after.Type),
            ("DocumentDate", before.Date, after.Date), ("Notes", before.Notes, after.Notes)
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
            stored = Db.Query(transaction, "SELECT ID, SiteID, Title, DocumentType, DocumentDate, FilePath, Notes, AddedBy, AddedDate FROM SiteDocuments WHERE ID = $id",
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
