using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models;

namespace Olympus_2.Services;

/// <summary>A document whose text the global search finds: a site document, a unit report or a resource document.</summary>
/// <param name="Key">"site:12", "report:7", "resource:3": the kind and the row's ID.</param>
/// <param name="Owner">Who it belongs to, as the search shows it ("Mercy Hospital", "Mercy Hospital · GE Revolution (S/N 123)", "Resources · CT").</param>
/// <param name="SiteId">The site it belongs to; null for a resource document (seen by every account that may open Resources).</param>
/// <param name="File">The file on this machine.</param>
public sealed record IndexedDocument(string Key, string Title, string Owner, int? SiteId, int? UnitId, string File);

/// <summary>A document whose text matches a search: what the search box shows and opens.</summary>
public sealed record DocumentMatch(IndexedDocument Document, string Snippet);

/// <summary>
/// Search inside documents (Ctrl+K's Documents group): the text of every attached PDF (site documents, unit reports, resource
/// documents) kept in a local index file beside the database (<c>&lt;database&gt;.DocumentIndex.db</c>, encrypted with the same
/// key, never synced or backed up: it is rebuilt from the files). <see cref="Refresh"/> reads only files that are new or whose
/// size or time changed since the last pass and forgets documents that are gone; it runs in the background at start-up and
/// whenever the search box gets focus (<see cref="RefreshInBackground"/>). The text table is SQLite FTS5 when this build has
/// it, else a plain table searched with <c>instr</c>. <see cref="Search"/> keeps to what the account may see: clients only
/// their own sites' documents, resource documents only for accounts that may open Resources.
/// </summary>
public static class DocumentIndex
{
    /// <summary>The most text kept per document (a few hundred pages).</summary>
    public const int MaxTextLength = 1_000_000;

    /// <summary>The characters shown each side of the first match in a snippet.</summary>
    public const int SnippetContext = 60;

    public const string SiteDocumentPrefix = "site:";
    public const string UnitReportPrefix = "report:";
    public const string ResourcePrefix = "resource:";

    private static int _running;

    /// <summary>False stops <see cref="RefreshInBackground"/> (the test run: a pass must not outlive its test database).</summary>
    public static bool BackgroundEnabled { get; set; } = true;

    /// <summary>The index file of the installation's database.</summary>
    public static string IndexPath => Path.ChangeExtension(GlobalConfig.currentDBPath, null) + ".DocumentIndex.db";

    /// <summary>Reads a document's text (PDF and plain text); tests replace it. Null when the file has no text Olympus can read.</summary>
    public static Func<string, string?> ReadText { get; set; } = ReadFileText;

    /// <summary>
    /// Starts a <see cref="Refresh"/> on the thread pool unless one is running. Never throws: a failed pass is logged and the
    /// next one tries again. Nothing runs while the database is locked.
    /// </summary>
    public static Task RefreshInBackground()
    {
        if (!BackgroundEnabled || DatabaseEncryption.IsLocked || Interlocked.Exchange(ref _running, 1) == 1) return Task.CompletedTask;
        return Task.Run(() =>
        {
            try { Refresh(); }
            catch (Exception e) when (e is not OutOfMemoryException) { LogService.Warn("The document search index was not refreshed", e); }
            finally { Volatile.Write(ref _running, 0); }
        });
    }

    /// <summary>Brings the index up to date with the documents in the database; returns how many files were read.</summary>
    public static int Refresh() => Refresh(Sources());

    /// <summary>Brings the index up to date with <paramref name="documents"/> (tests pass their own).</summary>
    public static int Refresh(IReadOnlyList<IndexedDocument> documents)
    {
        using var connection = OpenIndex();
        var stored = Db.Query(connection, "SELECT Key, File, Stamp FROM Documents", r => (Key: r.GetString(0), File: r.Str(1), Stamp: r.Str(2)))
            .ToDictionary(r => r.Key, StringComparer.Ordinal);
        var read = 0;
        foreach (var document in documents)
        {
            var stamp = StampOf(document.File);
            if (stamp is null) continue;   // the file is missing: keep nothing for it (removed below)
            if (stored.TryGetValue(document.Key, out var known) && known.File == document.File && known.Stamp == stamp)
            {
                // The same file: only the title, owner or site may have changed.
                Db.Execute(connection, "UPDATE Documents SET Title = $t, Owner = $o, SiteID = $s, UnitID = $u WHERE Key = $k",
                    ("$t", document.Title), ("$o", document.Owner), ("$s", document.SiteId), ("$u", document.UnitId), ("$k", document.Key));
                continue;
            }

            string text;
            try { text = Normalise(ReadText(document.File)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException
                                          or FormatException or NotSupportedException)
            {
                LogService.Warn($"Could not read the text of a document for search ({Path.GetExtension(document.File)})", e);
                text = string.Empty;
            }
            Write(connection, document, stamp, text);
            read++;
        }

        var current = documents.Where(d => StampOf(d.File) is not null).Select(d => d.Key).ToHashSet(StringComparer.Ordinal);
        foreach (var gone in stored.Keys.Where(k => !current.Contains(k)))
            Remove(connection, gone);
        return read;
    }

    /// <summary>
    /// The documents whose text has every word of <paramref name="query"/> (word starts, any case), for <paramref name="user"/>,
    /// each with a snippet around the first match. Nothing for nobody signed in or a trainee.
    /// </summary>
    public static List<DocumentMatch> Search(string? query, User? user, int limit = 8)
    {
        var words = GlobalSearch.Words(query).Select(w => new string(w.Where(c => c != '"').ToArray())).Where(w => w.Length > 0).ToArray();
        if (words.Length == 0 || user is null || user.IsTrainee || !File.Exists(IndexPath)) return new List<DocumentMatch>();
        var visible = ClientAccess.VisibleSiteIds(user);
        var resources = user.CanUseEducationApplications;

        List<(IndexedDocument Document, string Body)> rows;
        try { rows = Find(words); }
        catch (Exception e) when (e is SqliteException or IOException or UnauthorizedAccessException)
        {
            // A query FTS5 can't parse (punctuation only) finds nothing rather than failing the search box.
            LogService.Warn("Document search failed", e);
            return new List<DocumentMatch>();
        }

        // Q77: a limited client finds only what is about its own units; a document of the whole site may be about any.
        var units = ClientAccess.AreaOf(user) is { } area
            ? EquipmentManager.GetUnits().Where(u => u.id is not null && area.Includes(u.Modality)).Select(u => u.id!.Value).ToHashSet()
            : null;
        return rows
            .Where(r => r.Document.SiteId is { } site ? visible is null || visible.Contains(site) : resources)
            .Where(r => units is null || (r.Document.UnitId is { } unit && units.Contains(unit)))
            .Take(Math.Max(1, limit))
            .Select(r => new DocumentMatch(r.Document, Snippet(r.Body, words)))
            .ToList();
    }

    private static List<(IndexedDocument Document, string Body)> Find(string[] words)
    {
        using var connection = OpenIndex();
        const string columns = "d.Key, d.Title, d.Owner, d.SiteID, d.UnitID, d.File, d.Body";
        if (HasFullText(connection))
        {
            var match = string.Join(" ", words.Select(w => "\"" + w + "\"*"));
            return Db.Query(connection, $"""
                                         SELECT {columns} FROM DocumentText t JOIN Documents d ON d.Key = t.Key
                                         WHERE DocumentText MATCH $q ORDER BY rank LIMIT 500
                                         """, Read, ("$q", match));
        }

        var where = string.Join(" AND ", words.Select((_, i) => $"instr(lower(d.Body || ' ' || d.Title), $w{i}) > 0"));
        return Db.Query(connection, $"SELECT {columns} FROM Documents d WHERE {where} LIMIT 500", Read,
            words.Select((w, i) => ($"$w{i}", (object?)w)).ToArray());
    }

    /// <summary>The search box's Documents group: one hit per matching document, the first with the group caption.</summary>
    public static List<SearchHit> Hits(string? query, User? user, int limit = 8)
    {
        var hits = Search(query, user, limit)
            .Select(m => new SearchHit(SearchHit.Document, m.Document.Title, m.Document.Owner, 0, m.Document.SiteId, m.Document.UnitId)
            {
                FilePath = m.Document.File,
                Snippet = m.Snippet.NullIfBlank()
            })
            .ToList();
        if (hits.Count > 0) hits[0] = hits[0] with { GroupHeader = SearchHit.DocumentsCaption };
        return hits;
    }

    /// <summary>
    /// About <see cref="SnippetContext"/> characters each side of the first word found, with "…" where the text is cut; the
    /// start of the text when no word is in it (a match in the title only).
    /// </summary>
    public static string Snippet(string body, IReadOnlyList<string> words)
    {
        if (body.Length == 0) return string.Empty;
        var at = words.Select(w => body.IndexOf(w, StringComparison.OrdinalIgnoreCase)).Where(i => i >= 0).DefaultIfEmpty(0).Min();
        var start = Math.Max(0, at - SnippetContext);
        var end = Math.Min(body.Length, at + SnippetContext + (words.Count > 0 ? words[0].Length : 0));
        // Whole words only: move the cut to the nearest space.
        if (start > 0 && body.IndexOf(' ', start) is var space and >= 0 && space < at) start = space + 1;
        if (end < body.Length && body.LastIndexOf(' ', end - 1) is var last and > 0 && last > at) end = last;
        return (start > 0 ? "…" : "") + body[start..end].Trim() + (end < body.Length ? "…" : "");
    }

    // ------------------------------------------------------------------ the documents in the database

    /// <summary>Every site document, unit report and resource document with a file on this machine (network links left out).</summary>
    public static List<IndexedDocument> Sources()
    {
        var list = new List<IndexedDocument>();
        foreach (var d in Db.Query("""
                                   SELECT d.ID, d.SiteID, d.Title, d.FilePath, s.SiteName
                                   FROM SiteDocuments d LEFT JOIN Sites s ON s.ID = d.SiteID
                                   """,
                     r => (Doc: new SiteDocument { Id = r.Int(0), SiteId = r.Int(1) ?? 0, Title = r.Str(2), FilePath = r.Str(3) }, Site: r.Str(4))))
            if (d.Doc.ResolvedFile is { } file)
                list.Add(new IndexedDocument(SiteDocumentPrefix + d.Doc.Id, d.Doc.Title ?? Path.GetFileName(file), d.Site ?? "Site",
                    d.Doc.SiteId, null, file));

        foreach (var r in Db.Query("""
                                   SELECT r.ID, r.UnitID, r.Title, r.FilePath, u.SiteID, u.Make, u.Model, u.SerialNumber, s.SiteName
                                   FROM UnitReports r JOIN Units u ON u.ID = r.UnitID LEFT JOIN Sites s ON s.ID = u.SiteID
                                   """,
                     r => (Report: new UnitReport { Id = r.Int(0), UnitID = r.Int(1), Title = r.Str(2), FilePath = r.Str(3) },
                         Site: r.Int(4), Make: r.Str(5), Model: r.Str(6), Serial: r.Str(7), SiteName: r.Str(8))))
            if (r.Report.ResolvedFile is { } file)
            {
                var device = string.Join(" ", new[] { r.Make, r.Model }.Where(t => !string.IsNullOrWhiteSpace(t)));
                if (!string.IsNullOrWhiteSpace(r.Serial)) device += $" (S/N {r.Serial})";
                list.Add(new IndexedDocument(UnitReportPrefix + r.Report.Id, r.Report.Title ?? Path.GetFileName(file),
                    string.Join(" · ", new[] { r.SiteName, device.NullIfBlank() }.Where(t => t is not null)), r.Site, r.Report.UnitID, file));
            }

        foreach (var item in ReferenceDataManager.GetResources())
            if (!item.IsNetworkLink && item.ResolvedFile is { } file)
                list.Add(new IndexedDocument(ResourcePrefix + item.Id, item.Title ?? Path.GetFileName(file), $"Resources · {item.Modality}",
                    null, null, file));
        return list;
    }

    // ------------------------------------------------------------------ the index file

    private static (IndexedDocument, string) Read(SqliteDataReader r) =>
        (new IndexedDocument(r.GetString(0), r.Str(1) ?? "", r.Str(2) ?? "", r.Int(3), r.Int(4), r.Str(5) ?? ""), r.Str(6) ?? "");

    /// <summary>Opens (and makes) the index file. One that can't be opened (another key, damaged) is deleted and made again.</summary>
    private static SqliteConnection OpenIndex()
    {
        var path = IndexPath;
        try { return Prepare(Db.Open(Db.ConnectionStringFor(path, GlobalConfig.databaseKey))); }
        catch (SqliteException e)
        {
            LogService.Warn("The document search index could not be opened; it is made again", e);
            SqliteConnection.ClearAllPools();
            foreach (var file in new[] { path, path + "-wal", path + "-shm" }) Cleanup.TryDeleteFile(file, "the document search index");
            return Prepare(Db.Open(Db.ConnectionStringFor(path, GlobalConfig.databaseKey)));
        }
    }

    private static SqliteConnection Prepare(SqliteConnection connection)
    {
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS Documents (
                                   Key  TEXT NOT NULL PRIMARY KEY,
                                   Title  TEXT,
                                   Owner  TEXT,
                                   SiteID  INTEGER,
                                   UnitID  INTEGER,
                                   File  TEXT NOT NULL,
                                   Stamp  TEXT NOT NULL,
                                   Body  TEXT NOT NULL,
                                   IndexedAt  TEXT);
                               """);
        if (!HasFullText(connection) && SupportsFullText(connection))
            Db.Execute(connection, """
                                   CREATE VIRTUAL TABLE DocumentText USING fts5(Key UNINDEXED, Title, Body, tokenize = 'unicode61 remove_diacritics 2');
                                   INSERT INTO DocumentText (Key, Title, Body) SELECT Key, Title, Body FROM Documents;
                                   """);
        return connection;
    }

    private static bool? _fts5;

    /// <summary>True when this SQLite build has FTS5 (asked once).</summary>
    private static bool SupportsFullText(SqliteConnection connection) =>
        _fts5 ??= Db.Query(connection, "SELECT sqlite_compileoption_used('ENABLE_FTS5')", r => r.Int(0)).FirstOrDefault() == 1;

    internal static bool HasFullText(SqliteConnection connection) =>
        Db.Query(connection, "SELECT 1 FROM sqlite_master WHERE name = 'DocumentText'", r => r.Int(0)).Count > 0;

    /// <summary>True when the index uses FTS5 (for the tests and the log).</summary>
    public static bool UsesFullText()
    {
        using var connection = OpenIndex();
        return HasFullText(connection);
    }

    private static void Write(SqliteConnection connection, IndexedDocument document, string stamp, string text)
    {
        using var transaction = Db.BeginWrite(connection);
        Remove(transaction, document.Key);
        Db.Execute(transaction, """
                                INSERT INTO Documents (Key, Title, Owner, SiteID, UnitID, File, Stamp, Body, IndexedAt)
                                VALUES ($k, $t, $o, $s, $u, $f, $st, $b, $at)
                                """,
            ("$k", document.Key), ("$t", document.Title), ("$o", document.Owner), ("$s", document.SiteId), ("$u", document.UnitId),
            ("$f", document.File), ("$st", stamp), ("$b", text), ("$at", DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture)));
        if (HasFullText(connection))
            Db.Execute(transaction, "INSERT INTO DocumentText (Key, Title, Body) VALUES ($k, $t, $b)",
                ("$k", document.Key), ("$t", document.Title), ("$b", text));
        transaction.Commit();
    }

    private static void Remove(SqliteConnection connection, string key)
    {
        using var transaction = Db.BeginWrite(connection);
        Remove(transaction, key);
        transaction.Commit();
    }

    private static void Remove(SqliteTransaction transaction, string key)
    {
        Db.Execute(transaction, "DELETE FROM Documents WHERE Key = $k", ("$k", key));
        if (HasFullText(transaction.Connection!)) Db.Execute(transaction, "DELETE FROM DocumentText WHERE Key = $k", ("$k", key));
    }

    /// <summary>The file's size and last write time, or null when it is missing.</summary>
    private static string? StampOf(string file)
    {
        var info = new FileInfo(file);
        return info.Exists
            ? string.Create(CultureInfo.InvariantCulture, $"{info.Length}:{info.LastWriteTimeUtc.Ticks}")
            : null;
    }

    /// <summary>One space between words, at most <see cref="MaxTextLength"/> characters.</summary>
    private static string Normalise(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return string.Empty;
        var flat = Regex.Replace(text, @"\s+", " ").Trim();
        return flat.Length > MaxTextLength ? flat[..MaxTextLength] : flat;
    }

    /// <summary>The text of a PDF (every page) or a plain text file; null for any other kind.</summary>
    private static string? ReadFileText(string file)
    {
        switch (Path.GetExtension(file).ToLowerInvariant())
        {
            case ".pdf":
                return string.Join("\n", PdfText.PageTexts(File.ReadAllBytes(file)));
            case ".txt":
            case ".md":
            case ".csv":
                using (var reader = new StreamReader(file, Encoding.UTF8, detectEncodingFromByteOrderMarks: true))
                {
                    var buffer = new char[MaxTextLength];
                    var count = reader.ReadBlock(buffer, 0, buffer.Length);
                    return new string(buffer, 0, count);
                }
            default:
                return null;
        }
    }
}
