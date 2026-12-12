using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Cbt;

/// <summary>
/// Storage of the CBT page (glossary: CBT library): the Medical and Physics libraries, each a tree of sections and content blocks
/// in table <c>CbtNodes</c>, with no depth limit. Files (videos, pictures, documents) are copied into <c>Assets/Cbt</c> and stored
/// by their portable path, so they sync with their item. Administrators and physicists write; trainees read
/// (<see cref="ClientAccess.EnsureCanEdit()"/>). Every write is audited under the entity <c>CbtNode</c>.
/// </summary>
public static class CbtLibrary
{
    /// <summary>The audit entity of a CBT item (and its sync record table, <c>CbtNodes</c>).</summary>
    public const string Entity = "CbtNode";

    /// <summary>The largest file the library takes: the sync service's file limit (<c>SyncOptions.MaxBlobBytes</c>, 512 MB).</summary>
    public const long MaxFileBytes = 512L * 1024 * 1024;

    /// <summary>The deepest a tree is walked (a guard against a loop in synced data, not a limit users meet).</summary>
    internal const int MaxDepth = 1000;

    /// <summary>The folder that holds the library's files: <c>Assets/Cbt</c>.</summary>
    public static string Folder => Path.Combine(GlobalConfig.assetsRoot, "Cbt");

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS CbtNodes (
                                   ID  INTEGER UNIQUE NOT NULL PRIMARY KEY AUTOINCREMENT,
                                   Library  TEXT NOT NULL,
                                   ParentID  INTEGER,
                                   Kind  TEXT NOT NULL,
                                   Title  TEXT NOT NULL,
                                   Body  TEXT,
                                   FilePath  TEXT,
                                   Url  TEXT,
                                   SortOrder  INTEGER NOT NULL DEFAULT 0,
                                   CreatedBy  TEXT,
                                   CreatedDate  TEXT,
                                   ModifiedDate  TEXT,
                                   Icon  TEXT,
                                   Color  TEXT,
                                   Format  TEXT,
                                   Chapters  TEXT);
                               CREATE INDEX IF NOT EXISTS IX_CbtNodes_Parent ON CbtNodes(Library, ParentID, SortOrder);
                               """);
        Db.EnsureColumns(connection, "CbtNodes", ("Icon", "TEXT"), ("Color", "TEXT"), ("Format", "TEXT"));   // 2.49.0: a section's icon and colour, a text's format (D288)
        Db.EnsureColumns(connection, "CbtNodes", ("Chapters", "TEXT"));   // CBT.06: a video's chapters
        CbtProgress.CreateTables(connection);   // CBT-09: Done marks per account (SyncSchema 32)
        CbtSaved.CreateTables(connection);   // CBT.08: My Saved
        CbtTextVersions.CreateTables(connection);   // CBT.10: a text's earlier versions
        CbtRelated.CreateTables(connection);   // CBT.14: pinned and hidden related items
        CbtTestLinks.CreateTables(connection);   // CBT.12: Read first before a test
        Records.RecordComments.CreateTables();   // CBT.07, CBT.11: personal notes and questions (shared block #2)
        Records.RecordTags.CreateTables();   // CBT.15: tags (shared block #3)
    }

    // ------------------------------------------------------------------ reads

    private const string Columns = "ID, Library, ParentID, Kind, Title, Body, FilePath, Url, SortOrder, CreatedBy, CreatedDate, ModifiedDate, Icon, Color, Format, Chapters";

    private static CbtNode Map(SqliteDataReader r) => new(
        r.GetInt32(0), r.Str(1) ?? CbtLibraries.Medical, r.Int(2), r.Str(3) ?? CbtKinds.Text, r.Str(4) ?? string.Empty, r.Str(5), r.Str(6),
        r.Str(7), r.Int(8) ?? 0, r.Str(9), r.Date(10), r.Date(11), r.Str(12), r.Str(13), r.Str(14), r.Str(15));

    /// <summary>Every item of a library (or of both), in sibling order: the outline is built from this one read.</summary>
    public static List<CbtNode> GetAll(string? library = null) =>
        Db.Query($"SELECT {Columns} FROM CbtNodes" + (library is null ? "" : " WHERE Library = $library") + " ORDER BY SortOrder, ID",
            Map, ("$library", library));

    /// <summary>The items directly in a section (or at the top of the library when <paramref name="parentId"/> is null), in order.</summary>
    public static List<CbtNode> GetChildren(string library, int? parentId) =>
        Db.Query($"SELECT {Columns} FROM CbtNodes WHERE Library = $library AND " +
                 (parentId is null ? "ParentID IS NULL" : "ParentID = $parent") + " ORDER BY SortOrder, ID",
            Map, ("$library", library), ("$parent", parentId));

    public static CbtNode? Get(int id) => Db.QueryFirst($"SELECT {Columns} FROM CbtNodes WHERE ID = $id", Map, ("$id", id));

    /// <summary>
    /// The sections from the top of the library down to <paramref name="id"/> (itself last): the breadcrumb. Empty for an unknown id.
    /// A parent that is not here (not pulled yet) ends the path there.
    /// </summary>
    public static List<CbtNode> PathTo(int id)
    {
        var path = new List<CbtNode>();
        var seen = new HashSet<int>();
        for (int? next = id; next is { } current && path.Count < MaxDepth && seen.Add(current);)
        {
            if (Get(current) is not { } node) break;
            path.Insert(0, node);
            next = node.ParentId;
        }
        return path;
    }

    // ------------------------------------------------------------------ writes

    /// <summary>
    /// Adds an item at the end of its section (or of the top of its library) and returns its ID. A section's parent must be a section
    /// of the same library.
    /// </summary>
    public static int Add(CbtNode node)
    {
        ClientAccess.EnsureCanEdit();
        var clean = Validate(node);
        var now = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        CheckParent(transaction, clean.Library, clean.ParentId, clean.Kind);
        var order = (int)Db.ScalarLong(transaction,
            "SELECT COALESCE(MAX(SortOrder), -1) + 1 FROM CbtNodes WHERE Library = $library AND " +
            (clean.ParentId is null ? "ParentID IS NULL" : "ParentID = $parent"),
            ("$library", clean.Library), ("$parent", clean.ParentId));
        var id = (int)Db.Insert(transaction, """
                                             INSERT INTO CbtNodes (Library, ParentID, Kind, Title, Body, FilePath, Url, SortOrder, CreatedBy, CreatedDate, ModifiedDate, Icon, Color, Format, Chapters)
                                             VALUES ($library, $parent, $kind, $title, $body, $path, $url, $order, $by, $now, $now, $icon, $color, $format, $chapters)
                                             """,
            ("$library", clean.Library), ("$parent", clean.ParentId), ("$kind", clean.Kind), ("$title", clean.Title), ("$body", clean.Body),
            ("$path", clean.FilePath), ("$url", clean.Url), ("$order", order), ("$by", AuditTrail.CurrentUserName), ("$now", now), ("$icon", clean.Icon), ("$color", clean.Color), ("$format", clean.Format), ("$chapters", clean.Chapters));
        AuditTrail.Record(transaction, Entity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Created, null, null,
            $"{clean.Kind} \"{clean.Title}\" in {clean.Library}");
        transaction.Commit();
        return id;
    }

    /// <summary>Saves an item's title, text, file and web address. Its kind, library and place do not change here.</summary>
    public static void Update(CbtNode node)
    {
        ClientAccess.EnsureCanEdit();
        var before = Get(node.Id) ?? throw new ArgumentException("This item no longer exists. Another computer may have deleted it.");
        var clean = Validate(node with { Kind = before.Kind, Library = before.Library, ParentId = before.ParentId }, before);
        using (var connection = Db.Open())
        using (var transaction = Db.BeginWrite(connection))
        {
            Db.Execute(transaction, """
                                    UPDATE CbtNodes SET Title = $title, Body = $body, FilePath = $path, Url = $url, Icon = $icon, Color = $color, Format = $format, Chapters = $chapters, ModifiedDate = $now
                                    WHERE ID = $id
                                    """,
                ("$title", clean.Title), ("$body", clean.Body), ("$path", clean.FilePath), ("$url", clean.Url), ("$icon", clean.Icon), ("$color", clean.Color), ("$format", clean.Format),
                ("$chapters", clean.Chapters), ("$now", DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture)), ("$id", node.Id));
            // CBT.10: a text whose words or format change keeps the old text as a version.
            if (before.Kind == CbtKinds.Text && (!string.Equals(before.Body, clean.Body, StringComparison.Ordinal) || before.Format != clean.Format)
                && Db.TableExists(connection, "CbtTextVersions"))
                CbtTextVersions.Keep(transaction, before, AuditTrail.CurrentUserName);
            AuditTrail.RecordChanges(transaction, Entity, node.Id.ToString(CultureInfo.InvariantCulture), new (string, string?, string?)[]
            {
                ("Title", before.Title, clean.Title),
                ("Body", before.Body, clean.Body),
                ("FilePath", before.FilePath, clean.FilePath),
                ("Url", before.Url, clean.Url),
                ("Icon", before.Icon, clean.Icon),
                ("Color", before.Color, clean.Color),
                ("Format", before.Format, clean.Format),
                ("Chapters", before.Chapters, clean.Chapters),
            });
            transaction.Commit();
        }
        if (!string.Equals(before.FilePath, clean.FilePath, StringComparison.Ordinal)) RemoveUnusedFiles([before.FilePath]);
    }

    /// <summary>
    /// Moves an item one place up (<paramref name="offset"/> −1) or down (+1) among its siblings. Returns false when it is already
    /// first or last. The siblings are renumbered 0, 1, 2 … so the order is the same on every computer after sync.
    /// </summary>
    public static bool Move(int id, int offset)
    {
        ClientAccess.EnsureCanEdit();
        var node = Get(id) ?? throw new ArgumentException("This item no longer exists. Another computer may have deleted it.");
        var siblings = GetChildren(node.Library, node.ParentId);
        var index = siblings.FindIndex(s => s.Id == id);
        var target = index + offset;
        if (index < 0 || target < 0 || target >= siblings.Count) return false;
        (siblings[index], siblings[target]) = (siblings[target], siblings[index]);
        Renumber(siblings, $"Moved \"{node.Title}\" {(offset < 0 ? "up" : "down")}", id);
        return true;
    }

    /// <summary>
    /// Moves an item to a place among its siblings (0 first; a place past the end is last), as a drag on the page drops it. Returns
    /// false when it is already there.
    /// </summary>
    public static bool MoveToPlace(int id, int place)
    {
        ClientAccess.EnsureCanEdit();
        var node = Get(id) ?? throw new ArgumentException("This item no longer exists. Another computer may have deleted it.");
        var siblings = GetChildren(node.Library, node.ParentId);
        var index = siblings.FindIndex(s => s.Id == id);
        var target = Math.Clamp(place, 0, siblings.Count - 1);
        if (index < 0 || index == target) return false;
        var moved = siblings[index];
        siblings.RemoveAt(index);
        siblings.Insert(target, moved);
        Renumber(siblings, $"Moved \"{node.Title}\" to place {target + 1}", id);
        return true;
    }

    /// <summary>
    /// Moves an item into another section of the same library (or to the top with null), at the end. A section cannot move into
    /// itself or one of its own sections.
    /// </summary>
    public static void MoveTo(int id, int? newParentId)
    {
        ClientAccess.EnsureCanEdit();
        var node = Get(id) ?? throw new ArgumentException("This item no longer exists. Another computer may have deleted it.");
        if (node.ParentId == newParentId) return;
        if (newParentId is { } target && PathTo(target).Any(p => p.Id == id))
            throw new ArgumentException("A section cannot move into itself or into one of its own sections.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        CheckParent(transaction, node.Library, newParentId, node.Kind);
        if (newParentId is { } into && Db.Scalar<string>(transaction, "SELECT Kind FROM CbtNodes WHERE ID = $id", ("$id", into)) != CbtKinds.Section &&
            Db.ScalarLong(transaction, "SELECT COUNT(*) FROM CbtNodes WHERE ParentID = $id AND Kind <> $attachment", ("$id", id), ("$attachment", CbtKinds.Attachment)) > 0)
            throw new ArgumentException("An item with addenda cannot become an addendum itself.");
        var order = (int)Db.ScalarLong(transaction,
            "SELECT COALESCE(MAX(SortOrder), -1) + 1 FROM CbtNodes WHERE Library = $library AND " +
            (newParentId is null ? "ParentID IS NULL" : "ParentID = $parent"),
            ("$library", node.Library), ("$parent", newParentId));
        Db.Execute(transaction, "UPDATE CbtNodes SET ParentID = $parent, SortOrder = $order, ModifiedDate = $now WHERE ID = $id",
            ("$parent", newParentId), ("$order", order), ("$now", DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture)), ("$id", id));
        AuditTrail.Record(transaction, Entity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed, "ParentID",
            ParentTitle(transaction, node.ParentId), ParentTitle(transaction, newParentId));
        transaction.Commit();
    }

    /// <summary>
    /// Deletes an item; a section is deleted with everything in it. Files in the CBT folder that no remaining item names are deleted
    /// after the write. Returns how many items were deleted.
    /// </summary>
    public static int Delete(int id)
    {
        ClientAccess.EnsureCanEdit();
        var all = GetAll();
        if (all.FirstOrDefault(n => n.Id == id) is not { } node) return 0;
        var doomed = Subtree(all, id);
        using (var connection = Db.Open())
        using (var transaction = Db.BeginWrite(connection))
        {
            var readings = Db.TableExists(connection, "SimMedRunReadings");
            var progress = Db.TableExists(connection, "CbtProgress");
            var extras = new[] { "CbtSaved", "CbtTextVersions", "CbtRelatedLinks", "CbtTestLinks" }.All(t => Db.TableExists(connection, t));
            var comments = Db.TableExists(connection, Records.RecordComments.Table);
            var tags = Db.TableExists(connection, Records.RecordTags.Table);
            foreach (var n in doomed)
            {
                if (progress) Db.Execute(transaction, "DELETE FROM CbtProgress WHERE NodeID = $id", ("$id", n.Id));
                if (extras)
                {
                    Db.Execute(transaction, "DELETE FROM CbtSaved WHERE NodeID = $id", ("$id", n.Id));
                    CbtTextVersions.DeleteFor(transaction, n.Id);
                    CbtRelated.DeleteFor(transaction, n.Id);
                    CbtTestLinks.DeleteFor(transaction, n.Id);
                }
                if (comments) Records.RecordComments.DeleteAll(transaction, Entity, n.Id);
                if (tags) Records.RecordTags.DeleteAll(transaction, Entity, n.Id);
                // a Sim Med run's reading of this item stays, with no item (SMD-09)
                if (readings) Db.Execute(transaction, "UPDATE SimMedRunReadings SET NodeID = NULL WHERE NodeID = $id", ("$id", n.Id));
                Db.Execute(transaction, "DELETE FROM CbtNodes WHERE ID = $id", ("$id", n.Id));
                AuditTrail.Record(transaction, Entity, n.Id.ToString(CultureInfo.InvariantCulture), AuditTrail.Deleted, "Title", n.Title, null);
            }
            transaction.Commit();
        }
        Services.LogService.Info($"Deleted CBT {node.Kind.ToLowerInvariant()} \"{node.Title}\" ({doomed.Count} item(s))");
        RemoveUnusedFiles(doomed.Select(n => n.FilePath));
        return doomed.Count;
    }

    /// <summary>The item and everything under it, children before their parent.</summary>
    internal static List<CbtNode> Subtree(IReadOnlyList<CbtNode> all, int id)
    {
        var byParent = all.Where(n => n.ParentId is not null).ToLookup(n => n.ParentId!.Value);
        var result = new List<CbtNode>();
        var seen = new HashSet<int>();
        void Walk(CbtNode n, int depth)
        {
            if (depth > MaxDepth || !seen.Add(n.Id)) return;
            foreach (var child in byParent[n.Id]) Walk(child, depth + 1);
            result.Add(n);
        }
        if (all.FirstOrDefault(n => n.Id == id) is { } root) Walk(root, 0);
        return result;
    }

    /// <summary>
    /// Copies a file the user chose into the CBT folder (adding " (2)", " (3)" … when the name is taken) and returns its portable
    /// stored path. Refuses a file over <see cref="MaxFileBytes"/>, a file whose type does not fit <paramref name="kind"/> (no programs
    /// or shortcuts sync to every computer), and DICOM files, which can hold patient details (D28).
    /// </summary>
    public static string CopyIntoLibrary(string sourceFile, string kind)
    {
        ClientAccess.EnsureCanEdit();
        var ext = Path.GetExtension(sourceFile);
        var bare = ext.TrimStart('.');
        if (bare.Equals("dcm", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("The CBT library does not take DICOM files: they can hold patient details. " +
                                        "Save the image as a picture with no patient details, then add the picture.");
        var allowed = AllowedExtensions(kind);
        if (!allowed.Contains(bare, StringComparer.OrdinalIgnoreCase))
            throw new ArgumentException($"A {CbtKindName(kind)} takes these file types: {string.Join(", ", allowed.Select(e => e.ToUpperInvariant()))}.");
        var size = new FileInfo(sourceFile).Length;
        if (size > MaxFileBytes)
            throw new ArgumentException($"This file is {size / (1024 * 1024):N0} MB. The CBT library takes files up to {MaxFileBytes / (1024 * 1024):N0} MB, " +
                                        "so that it can sync. Shorten or compress the video, or add it as a web link.");
        Directory.CreateDirectory(Folder);
        var name = GlobalConfig.SafeFileName(Path.GetFileNameWithoutExtension(sourceFile), "file");
        // A name is taken by a file on disk, and also by a row whose file has not arrived yet (pulled, still downloading):
        // otherwise the download would later overwrite the new item's file (as in SiteDocuments).
        var named = Db.Query("SELECT FilePath FROM CbtNodes WHERE FilePath IS NOT NULL", r => r.Str(0))
            .Where(p => p is not null).Select(p => p!.Replace('\\', '/')).ToHashSet(StringComparer.OrdinalIgnoreCase);
        bool Taken(string path) => File.Exists(path) || named.Contains(GlobalConfig.ToStoredAssetPath(path).Replace('\\', '/'));
        var target = Path.Combine(Folder, name + ext);
        for (var i = 2; Taken(target); i++)
            target = Path.Combine(Folder, $"{name} ({i}){ext}");
        File.Copy(sourceFile, target);
        return GlobalConfig.ToStoredAssetPath(target);
    }

    /// <summary>The file types an item of <paramref name="kind"/> takes, without the dot (DICOM never: D28).</summary>
    public static IReadOnlyList<string> AllowedExtensions(string kind) => kind switch
    {
        CbtKinds.Video => Services.AttachableFileTypes.Videos,
        CbtKinds.Picture or CbtKinds.Section => Services.AttachableFileTypes.Images,
        CbtKinds.Audio => Services.AttachableFileTypes.Audio,
        CbtKinds.Attachment => SafeDocuments.Concat(Services.AttachableFileTypes.Images).Concat(Services.AttachableFileTypes.Videos)
            .Concat(Services.AttachableFileTypes.Audio).Concat(CbtCaptions.FileTypes).ToArray(),
        _ => SafeDocuments
    };

    private static string[] SafeDocuments => Services.AttachableFileTypes.Documents.Where(e => e != "dcm").ToArray();

    private static string CbtKindName(string kind) => kind switch
    {
        CbtKinds.Video => "video",
        CbtKinds.Audio => "sound recording",
        CbtKinds.Picture => "picture",
        CbtKinds.Section => "section picture",
        _ => "file"
    };

    /// <summary>Deletes a copied file that no item names any more (best effort, after the write that let it go).</summary>
    public static void RemoveUnusedFiles(IEnumerable<string?> storedPaths)
    {
        var candidates = storedPaths.Where(p => !string.IsNullOrWhiteSpace(p)).Distinct(StringComparer.Ordinal).ToList();
        if (candidates.Count == 0) return;
        var used = GetAll().Select(n => n.ResolvedFile).Where(f => f is not null).Select(f => Path.GetFullPath(f!))
            .ToHashSet(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        foreach (var stored in candidates)
        {
            if (GlobalConfig.ResolveAssetFileIn(stored, Folder) is not { } file || used.Contains(Path.GetFullPath(file))) continue;
            Services.Cleanup.TryDeleteFile(file, "an unused CBT file");
        }
    }

    // ------------------------------------------------------------------ helpers

    private static void Renumber(IReadOnlyList<CbtNode> ordered, string note, int movedId)
    {
        var now = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        for (var i = 0; i < ordered.Count; i++)
        {
            if (ordered[i].SortOrder == i) continue;
            Db.Execute(transaction, "UPDATE CbtNodes SET SortOrder = $order, ModifiedDate = $now WHERE ID = $id",
                ("$order", i), ("$now", now), ("$id", ordered[i].Id));
        }
        AuditTrail.Record(transaction, Entity, movedId.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed, "SortOrder", null, note);
        transaction.Commit();
    }

    /// <summary>
    /// An attachment's parent is a text block of the same library. A section's parent is a section of the same library (or none, the
    /// top of the library). A content block's parent is a section, none, or a content block on a page that it is an addendum of
    /// (glossary: CBT addendum; one level: an addendum has no addenda).
    /// </summary>
    private static void CheckParent(SqliteTransaction transaction, string library, int? parentId, string kind)
    {
        var attachment = kind == CbtKinds.Attachment;
        if (parentId is null)
        {
            if (attachment) throw new ArgumentException("A file is attached to a text item.");
            return;
        }
        var parent = Db.QueryFirst(transaction,
            "SELECT p.Library, p.Kind, g.Kind FROM CbtNodes p LEFT JOIN CbtNodes g ON g.ID = p.ParentID WHERE p.ID = $id",
            r => (Library: r.Str(0), Kind: r.Str(1), ParentKind: r.Str(2)), ("$id", parentId));
        if (parent.Library is null)
            throw new ArgumentException(attachment
                ? "The text item no longer exists. Another computer may have deleted it."
                : "The section no longer exists. Another computer may have deleted it.");
        if (attachment && (parent.Kind is not (CbtKinds.Text or CbtKinds.Video or CbtKinds.Audio) || parent.Library != library))
            throw new ArgumentException("A file can only be attached to a text item, or captions to a video or sound, of the same library.");
        if (attachment) return;
        if (parent.Library != library) throw new ArgumentException("Items can only go inside a section of the same library.");
        if (parent.Kind == CbtKinds.Section) return;
        // An addendum: a content block under a content block that sits on a page (its own parent a section, or the top of the library).
        var onPage = CbtKinds.IsBlock(parent.Kind) && (parent.ParentKind is null or CbtKinds.Section);
        if (kind == CbtKinds.Section || !onPage)
            throw new ArgumentException(kind == CbtKinds.Section
                ? "A section can only go inside another section."
                : "An addendum goes under a text, video, picture, file or link on a page, not under another addendum.");
    }

    private static string? ParentTitle(SqliteTransaction transaction, int? parentId) =>
        parentId is null ? "(top of the library)" : Db.Scalar<string>(transaction, "SELECT Title FROM CbtNodes WHERE ID = $id", ("$id", parentId));

    /// <summary>
    /// Checks an item and returns it trimmed, with blank text as null. An icon or colour this build does not list is refused, unless
    /// the item already had it (<paramref name="before"/>: it came from a newer computer and is kept).
    /// </summary>
    internal static CbtNode Validate(CbtNode node, CbtNode? before = null)
    {
        if (!CbtLibraries.IsKnown(node.Library)) throw new ArgumentException($"Unknown CBT library \"{node.Library}\".");
        if (!CbtKinds.IsKnown(node.Kind)) throw new ArgumentException($"Unknown kind of CBT item \"{node.Kind}\".");
        var clean = node with
        {
            Title = node.Title?.Trim() ?? string.Empty,
            Body = node.Body.NullIfBlank(),
            FilePath = node.FilePath.NullIfBlank(),
            Url = node.Url.NullIfBlank(),
            Icon = node.Kind == CbtKinds.Section ? CbtIcons.Current(node.Icon.NullIfBlank()) : null,
            Color = node.Kind == CbtKinds.Section ? node.Color.NullIfBlank() : null,
            Format = node.Kind == CbtKinds.Text && CbtFormats.IsTypst(node.Format?.Trim()) ? CbtFormats.Typst : null,
            Chapters = CbtKinds.Plays(node.Kind) ? CbtChapters.Format(CbtChapters.Parse(node.Chapters)) : null
        };
        if (clean.Title.Length == 0) throw new ArgumentException("Give the item a title.");
        if (clean.Icon is { } icon && !CbtIcons.IsKnown(icon) && icon != before?.Icon) throw new ArgumentException($"Unknown section icon \"{icon}\".");
        if (clean.Color is { } color && !CbtColors.IsKnown(color) && color != before?.Color) throw new ArgumentException($"Unknown section colour \"{color}\".");
        switch (clean.Kind)
        {
            case CbtKinds.Link when clean.Url is null:
                throw new ArgumentException("A link needs a web address.");
            case CbtKinds.Exercise when !CbtExercise.IsValid(clean.Url):
                throw new ArgumentException("An exercise needs a Sim Rad study or a Sim Med scenario.");
            case CbtKinds.Video when clean.FilePath is null && clean.Url is null:
                throw new ArgumentException("A video needs a file or a web address.");
            case CbtKinds.Audio or CbtKinds.Picture or CbtKinds.File or CbtKinds.Attachment when clean.FilePath is null:
                throw new ArgumentException($"A {clean.Kind.ToLowerInvariant()} needs a file.");
        }
        if (clean.Url is { } url && clean.Kind != CbtKinds.Exercise && !IsWebAddress(url))
            throw new ArgumentException("A web address starts with https:// or http://.");
        return clean;
    }

    /// <summary>True for an absolute http or https address (the only kind a link opens).</summary>
    public static bool IsWebAddress(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp);
}
