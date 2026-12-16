using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;

namespace Olympus_2.Models.Reporting;

/// <summary>A test report template: a named family of template versions for one scope.</summary>
public sealed class ReportTemplate
{
    /// <summary>The row id.</summary>
    public int Id { get; set; }

    /// <summary>The unique template name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>A canonical unit modality, or "Any".</summary>
    public string Scope { get; set; } = "Any";

    /// <summary>What the template is for.</summary>
    public string? Description { get; set; }

    /// <summary>When it was created.</summary>
    public DateTime? CreatedDate { get; set; }

    /// <summary>Who created it.</summary>
    public string? CreatedBy { get; set; }
}

/// <summary>One template version: draft, published (immutable) or retired, holding a complete layout.</summary>
public sealed class ReportTemplateVersion
{
    /// <summary>The row id.</summary>
    public int Id { get; set; }

    /// <summary>The template it belongs to.</summary>
    public int TemplateId { get; set; }

    /// <summary>Assigned at publish; null while a draft.</summary>
    public int? VersionNumber { get; set; }

    /// <summary>One of the suite version states (Draft, Published, Retired).</summary>
    public string State { get; set; } = Testing.Suites.SuiteStates.Draft;

    /// <summary>The layout schema version.</summary>
    public int SchemaVersion { get; set; } = 1;

    /// <summary>The stored layout JSON.</summary>
    public string Layout { get; set; } = "{}";

    /// <summary>SHA-256 over the canonical layout, set at publish.</summary>
    public string? ContentHash { get; set; }

    /// <summary>The template version this draft started from.</summary>
    public int? BasedOnVersionId { get; set; }

    /// <summary>The change note given at publish.</summary>
    public string? ChangeNote { get; set; }

    /// <summary>Where it came from, such as an import.</summary>
    public string? Source { get; set; }

    /// <summary>When it was created.</summary>
    public DateTime? CreatedDate { get; set; }

    /// <summary>Who created it.</summary>
    public string? CreatedBy { get; set; }

    /// <summary>When the draft was last saved.</summary>
    public DateTime? ModifiedDate { get; set; }

    /// <summary>When it was published.</summary>
    public DateTime? PublishedDate { get; set; }

    /// <summary>Who published it.</summary>
    public string? PublishedBy { get; set; }

    /// <summary>When it was retired.</summary>
    public DateTime? RetiredDate { get; set; }

    /// <summary>Who retired it.</summary>
    public string? RetiredBy { get; set; }
}

/// <summary>The outcome of publishing a template version: whether it was published, and the problems found.</summary>
public sealed record TemplatePublishResult(bool Published, IReadOnlyList<TemplateProblem> Problems);

/// <summary>A template lifecycle step was refused (for example publishing without a change note, or retiring a template version a published release includes).</summary>
public sealed class TemplateLifecycleException : InvalidOperationException
{
    /// <summary>Creates the exception with the refusal text.</summary>
    public TemplateLifecycleException(string message) : base(message) { }
}

/// <summary>Storage and lifecycle of test report templates and their template versions (ReportTemplates, ReportTemplateVersions).</summary>
public static class ReportTemplateManager
{
    /// <summary>The name of the seeded template.</summary>
    public const string StandardName = "Standard";

    /// <summary>The <c>AppSettings</c> key that marks the Standard template as seeded.</summary>
    public const string SeedCompletedKey = "ReportTemplateSeedCompleted";

    private const string ResourceName = "ReportTemplates.standard.json";

    private static readonly ContentImageStore TemplateImages = new("ReportTemplates/images");

    /// <summary>Stores the PNG bytes of a template picture (stored-format, from a template file) and returns its stored path, or null when they are not a PNG.</summary>
    internal static string? StoreTemplateImage(byte[] png) => TemplateImages.AddStoredAsync(png, System.Threading.CancellationToken.None).GetAwaiter().GetResult();

    /// <summary>Whether a template picture's stored path names a stored file (what R606 checks at publish).</summary>
    internal static bool TemplateImageExists(string storedPath) => TemplateImages.Exists(storedPath);

    internal static void CreateTables(SqliteConnection connection)
    {
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS ReportTemplates (
                                   ID  INTEGER UNIQUE NOT NULL PRIMARY KEY AUTOINCREMENT,
                                   Name  TEXT NOT NULL UNIQUE,
                                   Scope  TEXT NOT NULL,
                                   Description  TEXT,
                                   CreatedDate  TEXT,
                                   CreatedBy  TEXT);
                               """);
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS ReportTemplateVersions (
                                   ID  INTEGER UNIQUE NOT NULL PRIMARY KEY AUTOINCREMENT,
                                   TemplateID  INTEGER NOT NULL,
                                   VersionNumber  INTEGER,
                                   State  TEXT NOT NULL,
                                   SchemaVersion  INTEGER NOT NULL,
                                   Layout  TEXT NOT NULL,
                                   ContentHash  TEXT,
                                   BasedOnVersionID  INTEGER,
                                   ChangeNote  TEXT,
                                   Source  TEXT,
                                   CreatedDate  TEXT,
                                   CreatedBy  TEXT,
                                   ModifiedDate  TEXT,
                                   PublishedDate  TEXT,
                                   PublishedBy  TEXT,
                                   RetiredDate  TEXT,
                                   RetiredBy  TEXT);
                               """);
        ReportSnippets.CreateTables(connection);
        Db.Execute(connection, """
                               CREATE UNIQUE INDEX IF NOT EXISTS UX_ReportTemplateVersions_Number ON ReportTemplateVersions(TemplateID, VersionNumber);
                               CREATE UNIQUE INDEX IF NOT EXISTS UX_ReportTemplateVersions_OneDraft ON ReportTemplateVersions(TemplateID) WHERE State = 'Draft';
                               """);
    }

    private const string TemplateColumns = "ID, Name, Scope, Description, CreatedDate, CreatedBy";

    private const string VersionColumns =
        "ID, TemplateID, VersionNumber, State, SchemaVersion, Layout, ContentHash, BasedOnVersionID, ChangeNote, Source, " +
        "CreatedDate, CreatedBy, ModifiedDate, PublishedDate, PublishedBy, RetiredDate, RetiredBy";

    private static ReportTemplate ReadTemplate(SqliteDataReader r) => new()
    {
        Id = r.GetInt32(0), Name = r.GetString(1), Scope = r.GetString(2), Description = r.Str(3),
        CreatedDate = r.Date(4), CreatedBy = r.Str(5)
    };

    private static ReportTemplateVersion ReadVersion(SqliteDataReader r) => new()
    {
        Id = r.GetInt32(0), TemplateId = r.GetInt32(1), VersionNumber = r.Int(2), State = r.GetString(3),
        SchemaVersion = r.GetInt32(4), Layout = r.GetString(5), ContentHash = r.Str(6), BasedOnVersionId = r.Int(7),
        ChangeNote = r.Str(8), Source = r.Str(9), CreatedDate = r.Date(10), CreatedBy = r.Str(11), ModifiedDate = r.Date(12),
        PublishedDate = r.Date(13), PublishedBy = r.Str(14), RetiredDate = r.Date(15), RetiredBy = r.Str(16)
    };

    /// <summary>Every template, by name; empty when the tables don't exist yet.</summary>
    public static List<ReportTemplate> GetTemplates() =>
        Read($"SELECT {TemplateColumns} FROM ReportTemplates ORDER BY Name", ReadTemplate);

    /// <summary>One template, or null.</summary>
    public static ReportTemplate? GetTemplate(int id) =>
        Read($"SELECT {TemplateColumns} FROM ReportTemplates WHERE ID = $id", ReadTemplate, ("$id", id)).FirstOrDefault();

    /// <summary>The template versions of a template, newest first (a draft, which has no number yet, comes first).</summary>
    public static List<ReportTemplateVersion> GetVersions(int templateId) =>
        Read($"SELECT {VersionColumns} FROM ReportTemplateVersions WHERE TemplateID = $t ORDER BY VersionNumber IS NOT NULL, VersionNumber DESC, ID DESC",
            ReadVersion, ("$t", templateId));

    /// <summary>One template version, or null.</summary>
    public static ReportTemplateVersion? GetVersion(int id) =>
        Read($"SELECT {VersionColumns} FROM ReportTemplateVersions WHERE ID = $id", ReadVersion, ("$id", id)).FirstOrDefault();

    /// <summary>Standard version 1, the template version a null TemplateVersionID means; null when not seeded (a new database, D380).</summary>
    public static ReportTemplateVersion? GetStandardVersion1() =>
        Read($"""
              SELECT {string.Join(", ", VersionColumns.Split(", ").Select(c => "v." + c))} FROM ReportTemplateVersions v
              JOIN ReportTemplates t ON t.ID = v.TemplateID WHERE t.Name = $n AND v.VersionNumber = 1
              """, ReadVersion, ("$n", StandardName)).FirstOrDefault();

    /// <summary>
    /// RPT.18: the layout JSON of the newest published version of any template with this scope (a template kind such as "Dose report");
    /// null when none is published.
    /// </summary>
    public static string? NewestPublishedLayout(string scope) =>
        Read("""
             SELECT v.Layout FROM ReportTemplateVersions v JOIN ReportTemplates t ON t.ID = v.TemplateID
             WHERE t.Scope = $s AND v.State = $p ORDER BY v.PublishedDate DESC, v.ID DESC LIMIT 1
             """, r => r.GetString(0), ("$s", scope), ("$p", SuiteStates.Published)).FirstOrDefault();

    private static ReportTemplateVersion? GetDraft(int templateId) =>
        Read($"SELECT {VersionColumns} FROM ReportTemplateVersions WHERE TemplateID = $t AND State = 'Draft'", ReadVersion, ("$t", templateId)).FirstOrDefault();

    internal static int InsertTemplate(SqliteTransaction t, ReportTemplate template, string? uid = null)
    {
        return (int)Db.Insert(t, """
                      INSERT INTO ReportTemplates (Name, Scope, Description, CreatedDate, CreatedBy, Uid)
                      VALUES ($n, $s, $d, $cd, $cb, $uid)
                      """,
            ("$n", template.Name), ("$s", template.Scope), ("$d", template.Description), ("$cd", template.CreatedDate),
            ("$cb", template.CreatedBy), ("$uid", uid));
    }

    internal static int InsertVersion(SqliteTransaction t, ReportTemplateVersion v, string? uid = null)
    {
        return (int)Db.Insert(t, """
                      INSERT INTO ReportTemplateVersions (TemplateID, VersionNumber, State, SchemaVersion, Layout, ContentHash,
                          BasedOnVersionID, ChangeNote, Source, CreatedDate, CreatedBy, ModifiedDate, PublishedDate, PublishedBy,
                          RetiredDate, RetiredBy, Uid)
                      VALUES ($t, $vn, $st, $sv, $l, $h, $b, $cn, $src, $cd, $cb, $md, $pd, $pb, $rd, $rb, $uid)
                      """,
            ("$t", v.TemplateId), ("$vn", v.VersionNumber), ("$st", v.State), ("$sv", v.SchemaVersion), ("$l", v.Layout),
            ("$h", v.ContentHash), ("$b", v.BasedOnVersionId), ("$cn", v.ChangeNote), ("$src", v.Source),
            ("$cd", v.CreatedDate), ("$cb", v.CreatedBy), ("$md", v.ModifiedDate), ("$pd", v.PublishedDate),
            ("$pb", v.PublishedBy), ("$rd", v.RetiredDate), ("$rb", v.RetiredBy), ("$uid", uid));
    }

    private static readonly VersionedStore Store = new("ReportTemplateVersions", "TemplateID");

    private static string? StateOf(SqliteTransaction t, int id) => Store.StateOf(t, id);

    private static void RequireDraft(SqliteTransaction t, int versionId, string refusal)
    {
        var state = StateOf(t, versionId) ?? throw new TemplateLifecycleException("There is no such template version.");
        if (state != SuiteStates.Draft) throw new TemplateLifecycleException(refusal);
    }

    /// <summary>Creates a template (administrator only); the name must be new and the scope "Any", a modality or a template kind (RPT.18).</summary>
    public static ReportTemplate CreateTemplate(string name, string scope, string? description)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can create a test report template.");
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("A test report template needs a name.", nameof(name));
        var canonical = ReportKinds.Canonical(scope) ?? throw new ArgumentException("Unknown scope.", nameof(scope));
        var template = new ReportTemplate
        {
            Name = name.Trim(), Scope = canonical, Description = description, CreatedDate = DateTime.UtcNow, CreatedBy = AuditTrail.CurrentUserName
        };
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM ReportTemplates WHERE Name = $n COLLATE NOCASE", ("$n", template.Name)) > 0)
            throw new TemplateLifecycleException($"There is already a test report template named {template.Name}.");
        template.Id = InsertTemplate(transaction, template);
        transaction.Commit();
        return template;
    }

    /// <summary>
    /// Creates the draft of a template, optionally from an existing template version. An existing draft refuses it, unless
    /// <paramref name="replaceExistingDraft"/>: then the old draft is deleted and the new one inserted in one transaction, so a
    /// failure keeps the old draft.
    /// </summary>
    public static ReportTemplateVersion CreateDraft(int templateId, int? basedOnVersionId, bool replaceExistingDraft = false)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can create a draft template version.");
        if (GetTemplate(templateId) is null) throw new TemplateLifecycleException("There is no such test report template.");
        if (!replaceExistingDraft && GetDraft(templateId) is not null) throw new TemplateLifecycleException("This test report template already has a draft.");
        var now = DateTime.UtcNow;
        var draft = new ReportTemplateVersion
        {
            TemplateId = templateId, State = SuiteStates.Draft, Layout = LayoutJson.Write(new ReportLayout()),
            CreatedDate = now, ModifiedDate = now, CreatedBy = AuditTrail.CurrentUserName
        };
        if (basedOnVersionId is { } sourceId)
        {
            var source = GetVersion(sourceId);
            if (source is null || source.TemplateId != templateId) throw new TemplateLifecycleException("That template version does not belong to this test report template.");
            if (source.State == SuiteStates.Draft) throw new TemplateLifecycleException("A draft cannot be copied; copy a published or retired template version.");
            // RPT.07: a new draft shows the shared texts as they are now, not the text frozen when the source was published.
            draft.Layout = ReportSnippets.NamesIn(LayoutJson.Read(source.Layout).Layout ?? new ReportLayout()).Any() && LayoutJson.Read(source.Layout).Layout is { } sourceLayout
                ? LayoutJson.Write(ReportSnippets.Thaw(sourceLayout))
                : source.Layout;
            draft.SchemaVersion = source.SchemaVersion;
            draft.BasedOnVersionId = source.Id;
        }
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        if (replaceExistingDraft)
            foreach (var id in Db.Query(transaction, "SELECT ID FROM ReportTemplateVersions WHERE TemplateID = $t AND State = 'Draft'", r => r.GetInt32(0), ("$t", templateId)))
                Store.DeleteDraft(transaction, id);
        draft.Id = InsertVersion(transaction, draft);
        transaction.Commit();
        return draft;
    }

    /// <summary>Saves the layout of a draft (not audited); refused for a published or retired template version, which is immutable.</summary>
    public static void SaveDraft(int versionId, ReportLayout layout)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can edit a draft template version.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        RequireDraft(transaction, versionId, "A published or retired template version cannot be changed.");
        Db.Execute(transaction, "UPDATE ReportTemplateVersions SET Layout = $l, ModifiedDate = $m WHERE ID = $id AND State = 'Draft'",
            ("$l", LayoutJson.Write(layout)), ("$m", DateTime.UtcNow), ("$id", versionId));
        transaction.Commit();
    }

    /// <summary>Deletes a draft; refused for a published or retired template version.</summary>
    public static void DeleteDraft(int versionId)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can delete a draft template version.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        RequireDraft(transaction, versionId, "Only a draft can be deleted; a published or retired template version is kept.");
        Store.DeleteDraft(transaction, versionId);
        transaction.Commit();
    }

    /// <summary>Deletes a template that has no published version; false when it cannot be deleted.</summary>
    public static bool DeleteTemplate(int templateId)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can delete a test report template.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM ReportTemplateVersions WHERE TemplateID = $t AND State <> 'Draft'", ("$t", templateId)) > 0)
            return false;
        Db.Execute(transaction, "DELETE FROM ReportTemplateVersions WHERE TemplateID = $t AND State = 'Draft'", ("$t", templateId));
        var deleted = Db.Execute(transaction, "DELETE FROM ReportTemplates WHERE ID = $t", ("$t", templateId)) > 0;
        transaction.Commit();
        return deleted;
    }

    /// <summary>Retires a published template version (audited, no way back); refused while a published release includes it.</summary>
    public static void Retire(int versionId)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can retire a template version.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        if (StateOf(transaction, versionId) != SuiteStates.Published)
            throw new TemplateLifecycleException("Only a published template version can be retired.");
        // A null TemplateVersionID means Standard version 1.
        var isStandardVersion1 = Db.ScalarLong(transaction,
            "SELECT COUNT(*) FROM ReportTemplateVersions v JOIN ReportTemplates t ON t.ID = v.TemplateID WHERE v.ID = $v AND t.Name = $n AND v.VersionNumber = 1",
            ("$v", versionId), ("$n", StandardName)) > 0;
        if (Db.ScalarLong(transaction,
                "SELECT COUNT(*) FROM ReleaseItems i JOIN Releases r ON r.ID = i.ReleaseID WHERE (i.TemplateVersionID = $v OR ($std = 1 AND i.TemplateVersionID IS NULL)) AND r.State = 'Published'",
                ("$v", versionId), ("$std", isStandardVersion1 ? 1 : 0)) > 0
            || Db.ScalarLong(transaction,
                "SELECT COUNT(*) FROM ReleaseItemTemplates i JOIN Releases r ON r.ID = i.ReleaseID WHERE i.TemplateVersionID = $v AND r.State = 'Published'",
                ("$v", versionId)) > 0)
            throw new TemplateLifecycleException("A published release includes this template version, so it cannot be retired.");
        var now = DateTime.UtcNow;
        Store.MarkRetired(transaction, versionId, AuditTrail.CurrentUserName, now);
        AuditTrail.Record(transaction, "ReportTemplateVersion", versionId.ToString(CultureInfo.InvariantCulture), "Retired");
        transaction.Commit();
    }

    /// <summary>
    /// Validates and publishes a draft with a change note in one transaction (administrators only). An error stops it
    /// with nothing written and the problems returned. The audit entry's summary is the change note.
    /// </summary>
    public static TemplatePublishResult Publish(int versionId, string changeNote)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can publish a template version.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        RequireDraft(transaction, versionId, "Only a draft can be published.");
        if (string.IsNullOrWhiteSpace(changeNote)) throw new TemplateLifecycleException("A change note is required");

        var draft = Db.Query(transaction, $"SELECT {VersionColumns} FROM ReportTemplateVersions WHERE ID = $id", ReadVersion, ("$id", versionId)).First();
        var scope = Db.Query(transaction, "SELECT Scope FROM ReportTemplates WHERE ID = $t", r => r.GetString(0), ("$t", draft.TemplateId)).FirstOrDefault() ?? "Any";
        var read = LayoutJson.Read(draft.Layout);
        if (read.Layout is null)
        {
            // Each problem keeps its own code (R601, R607, J001 ...); R600 only when the reader gave no reason.
            var unreadable = read.Errors.Select(e => new TemplateProblem(e.Code, ProblemSeverity.Error, null, $"{e.Path}: {e.Message}")).ToList();
            if (unreadable.Count == 0) unreadable.Add(new TemplateProblem("R600", ProblemSeverity.Error, null, "The layout could not be read."));
            return new TemplatePublishResult(false, unreadable);
        }

        var problems = TemplateValidator.Validate(read.Layout, scope, null, new TemplateChecks(ImageExists: TemplateImages.Exists));
        if (problems.Any(p => p.Severity == ProblemSeverity.Error)) return new TemplatePublishResult(false, problems);

        // RPT.07: a Shared Text block must name a shared text that exists, or the version would print whatever the text becomes later.
        var texts = ReportSnippets.TextsByName();
        var missing = ReportSnippets.NamesIn(read.Layout).Where(name => !texts.ContainsKey(name)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (missing.Count > 0)
            return new TemplatePublishResult(false, missing.Select(name => new TemplateProblem("R621", ProblemSeverity.Error, null, $"The shared text \"{name}\" does not exist. Create it or remove the block.")).ToList());

        var number = Store.NextVersionNumber(transaction, draft.TemplateId) ?? 1;
        // RPT.07: the published version keeps the shared texts it shows now, so a signed report never changes with them.
        var published = ReportSnippets.Freeze(read.Layout, texts);
        if (!ReferenceEquals(published, read.Layout) && ReportSnippets.NamesIn(published).Any())
            Db.Execute(transaction, "UPDATE ReportTemplateVersions SET Layout = $l WHERE ID = $id", ("$l", LayoutJson.Write(published)), ("$id", versionId));
        var hash = LayoutJson.ComputeHash(LayoutJson.Canonical(ReportSnippets.NamesIn(published).Any() ? published : read.Layout));
        var note = changeNote.Trim();
        var now = DateTime.UtcNow;
        Store.MarkPublished(transaction, versionId, number, hash, note, AuditTrail.CurrentUserName, now);
        AuditTrail.Record(transaction, "ReportTemplateVersion", versionId.ToString(CultureInfo.InvariantCulture), "Published", newValue: note);
        transaction.Commit();
        return new TemplatePublishResult(true, problems);
    }

    /// <summary>One template by name (compared without regard to case), or null.</summary>
    public static ReportTemplate? GetTemplateByName(string name) =>
        Read($"SELECT {TemplateColumns} FROM ReportTemplates WHERE Name = $n COLLATE NOCASE", ReadTemplate, ("$n", name.Trim())).FirstOrDefault();

    /// <summary>
    /// The file bytes for a template version with its pictures embedded (JSON, or a ZIP when over 20 MB), exported under the signed-in
    /// user's name. A picture missing from the Assets folder is left out and listed in <paramref name="missingImages"/>.
    /// </summary>
    public static byte[] ExportVersionFile(int versionId, out bool isZip, out IReadOnlyList<string> missingImages)
    {
        var version = GetVersion(versionId) ?? throw new TemplateLifecycleException("There is no such template version.");
        var template = GetTemplate(version.TemplateId) ?? throw new TemplateLifecycleException("There is no such test report template.");
        return TemplateExchange.Export(template, version, AuditTrail.CurrentUserName, TemplateImages.ReadBytes, out isZip, out missingImages);
    }

    /// <summary>
    /// Stores the pictures of an imported template file (administrators only) and points the layout's blocks at the stored names,
    /// before the draft that names them is saved. Blocks whose picture is not in the file lose it and are listed as warnings; a
    /// picture that cannot be stored is an error (the import must be refused).
    /// </summary>
    public static ImageImportResult StoreImportedImages(ReportLayout layout, IReadOnlyDictionary<string, byte[]> imagesInFile)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can import a template version.");
        return TemplateExchange.PrepareImages(layout, imagesInFile,
            bytes => TemplateImages.AddStoredAsync(bytes, System.Threading.CancellationToken.None).GetAwaiter().GetResult());
    }

    /// <summary>
    /// Creates (or replaces) a draft from an imported template file (administrators only, audited). The template is created when the
    /// name is new; an existing template must have the file's scope. Refused over an existing draft unless
    /// <paramref name="replaceExistingDraft"/>. Nothing is stored when the file was refused.
    /// </summary>
    public static ReportTemplateVersion ImportDraft(TemplateFileRead read, string? sourceNote, bool replaceExistingDraft)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can import a template version.");
        if (!read.Ok) throw new TemplateLifecycleException("The file could not be read, so it cannot be imported.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var existing = Db.Query(transaction, $"SELECT {TemplateColumns} FROM ReportTemplates WHERE Name = $n COLLATE NOCASE", ReadTemplate, ("$n", read.Name)).FirstOrDefault();
        if (existing is not null && !string.Equals(existing.Scope, read.Scope, StringComparison.Ordinal))
            throw new TemplateLifecycleException($"The test report template {existing.Name} is for {existing.Scope} units, but the file is for {read.Scope}.");
        var templateId = existing?.Id ?? InsertTemplate(transaction, new ReportTemplate
        {
            Name = read.Name, Scope = read.Scope, Description = read.Description, CreatedDate = DateTime.UtcNow, CreatedBy = AuditTrail.CurrentUserName
        });
        var drafts = Db.Query(transaction, "SELECT ID FROM ReportTemplateVersions WHERE TemplateID = $t AND State = 'Draft'", r => r.GetInt32(0), ("$t", templateId)).ToList();
        if (drafts.Count > 0)
        {
            if (!replaceExistingDraft) throw new TemplateLifecycleException("This test report template already has a draft.");
            foreach (var id in drafts) Store.DeleteDraft(transaction, id);
        }

        var now = DateTime.UtcNow;
        var draft = new ReportTemplateVersion
        {
            TemplateId = templateId, State = SuiteStates.Draft, SchemaVersion = LayoutJson.SchemaVersion, Layout = LayoutJson.Write(read.Layout!),
            CreatedDate = now, ModifiedDate = now, CreatedBy = AuditTrail.CurrentUserName, Source = sourceNote ?? "Imported from file"
        };
        draft.Id = InsertVersion(transaction, draft);
        AuditTrail.Record(transaction, "ReportTemplateVersion", draft.Id.ToString(CultureInfo.InvariantCulture), "Imported", newValue: draft.Source);
        transaction.Commit();
        return draft;
    }

    /// <summary>The embedded Standard layout that reproduces today's PDF; an empty layout if it cannot be read, so a layout is always returned.</summary>
    public static ReportLayout StandardLayout() => TryReadStandardLayout() ?? new ReportLayout();

    /// <summary>The embedded Standard layout, or null (logged) when it cannot be read; the seed uses this so it never publishes an empty Standard.</summary>
    internal static ReportLayout? TryReadStandardLayout()
    {
        try
        {
            if (StandardJsonForTests is { } source) return ReadStandard(source());
            using var stream = typeof(ReportTemplateManager).Assembly.GetManifestResourceStream(ResourceName)
                               ?? throw new FileNotFoundException("The embedded Standard template is missing.", ResourceName);
            using var reader = new StreamReader(stream);
            return ReadStandard(reader.ReadToEnd());
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            LogService.Warn("The embedded Standard template could not be read", e);
        }
        return null;
    }

    /// <summary>Replaces the embedded Standard JSON on the calling thread; set only by tests, to check the seed when the layout cannot be read.</summary>
    [ThreadStatic] internal static Func<string>? StandardJsonForTests;

    private static ReportLayout? ReadStandard(string json)
    {
        var read = LayoutJson.Read(json);
        if (read.Layout is not null) return read.Layout;
        LogService.Warn("The embedded Standard template could not be read: " + string.Join("; ", read.Errors.Select(e => $"{e.Path} {e.Message}")));
        return null;
    }

    /// <summary>The layout of a template version; null means Standard version 1. Never throws: falls back to <see cref="StandardLayout"/>.</summary>
    public static ReportLayout LayoutFor(int? templateVersionId)
    {
        try
        {
            var version = templateVersionId is { } id ? GetVersion(id) : GetStandardVersion1();
            if (version is null)
            {
                // No Standard template is normal: a new database has none (D380).
                if (templateVersionId is not null)
                    LogService.Warn($"Template version {templateVersionId} was not found; the embedded Standard layout is used");
            }
            else
            {
                var read = LayoutJson.Read(version.Layout);
                if (read.Layout is not null) return read.Layout;
                LogService.Warn($"Template version {version.Id} could not be read; the embedded Standard layout is used");
            }
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            LogService.Warn("A template layout could not be loaded; the embedded Standard layout is used", e);
        }
        return StandardLayout();
    }

    /// <summary>
    /// Corrects the stored built-in Standard version 1 when it still holds an earlier shipped layout. This is the one
    /// exception to "published is immutable": the report text is unchanged, only the style of the built-in header was fixed,
    /// and the seed runs once, so a database seeded by 2.0.13 would otherwise keep printing the old header. Only the untouched
    /// built-in row qualifies (named Standard, version 1, published by the system, source "Embedded Standard layout", stored
    /// hash and the hash of the stored layout both in the earlier set); a user's edited or copied layout is never touched.
    /// Runs at every start, in one transaction, with an audit entry. Never throws.
    /// </summary>
    internal static void RefreshBuiltInStandard(SqliteConnection connection)
    {
        try
        {
            var row = Db.Query(connection, """
                SELECT v.ID, v.Layout, v.ContentHash FROM ReportTemplateVersions v
                JOIN ReportTemplates t ON t.ID = v.TemplateID
                WHERE t.Name = $n AND v.VersionNumber = 1 AND v.State = $s AND v.PublishedBy = $pb AND v.Source = $src
                """, r => (Id: r.GetInt32(0), Layout: r.GetString(1), Hash: r.Str(2)),
                ("$n", StandardName), ("$s", SuiteStates.Published), ("$pb", SuiteSeeder.SystemUser), ("$src", "Embedded Standard layout")).FirstOrDefault();
            if (row.Hash is null || !EarlierBuiltInStandardHashes.Contains(row.Hash)) return;
            var stored = LayoutJson.Read(row.Layout).Layout;
            if (stored is null || !EarlierBuiltInStandardHashes.Contains(LayoutJson.ComputeHash(LayoutJson.Canonical(stored)))) return;
            var current = TryReadStandardLayout();
            if (current is null) return;
            var newHash = LayoutJson.ComputeHash(LayoutJson.Canonical(current));
            if (newHash == row.Hash) return;
            using var transaction = Db.BeginWrite(connection);
            Db.Execute(transaction, "UPDATE ReportTemplateVersions SET Layout = $l, ContentHash = $h WHERE ID = $id",
                ("$l", LayoutJson.Write(current)), ("$h", newHash), ("$id", row.Id));
            AuditTrail.Record(transaction, "ReportTemplateVersion", row.Id.ToString(CultureInfo.InvariantCulture), "Corrected",
                "ContentHash", row.Hash, newHash, DateTime.UtcNow, SuiteSeeder.SystemUser);
            transaction.Commit();
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            LogService.Error("The built-in Standard test report template could not be refreshed", e);
        }
    }

    /// <summary>Canonical hashes of earlier shipped Standard layouts whose stored copy is corrected (2.0.13).</summary>
    private static readonly HashSet<string> EarlierBuiltInStandardHashes = new(StringComparer.Ordinal)
    {
        "adaeacfc5c3c314ac8c4c82ae535329c521752de550da742e429744a85bd3722"
    };

    /// <summary>
    /// Creates the Standard template with published version 1 once (marker <c>ReportTemplateSeedCompleted</c>, which a new database gets without the template, D380), by the
    /// system and with deterministic Uids. Never throws: a failure is logged and the next start retries.
    /// </summary>
    internal static void SeedStandard(SqliteConnection connection)
    {
        try
        {
            RefreshBuiltInStandard(connection);
            if (AppSettings.Get(connection, SeedCompletedKey) is not null) return;
            var layout = TryReadStandardLayout();
            if (layout is null)
            {
                LogService.Error("The Standard test report template could not be set up: the embedded layout cannot be read; the next start retries.");
                return;
            }
            var json = LayoutJson.Write(layout);
            var hash = LayoutJson.ComputeHash(LayoutJson.Canonical(layout));
            var seedDate = SuiteSeeder.SeedDate;
            using var transaction = Db.BeginWrite(connection);
            var templateId = Db.Query(transaction, "SELECT ID FROM ReportTemplates WHERE Name = $n", r => r.GetInt32(0), ("$n", StandardName))
                .Select(i => (int?)i).FirstOrDefault()
                ?? InsertTemplate(transaction, new ReportTemplate
                {
                    Name = StandardName, Scope = "Any", Description = "The layout of the test report as it was before report templates.",
                    CreatedDate = seedDate, CreatedBy = SuiteSeeder.SystemUser
                }, SyncStore.Seeded("ReportTemplates", StandardName));
            if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM ReportTemplateVersions WHERE TemplateID = $t AND VersionNumber = 1", ("$t", templateId)) == 0)
            {
                var versionId = InsertVersion(transaction, new ReportTemplateVersion
                {
                    TemplateId = templateId, VersionNumber = 1, State = SuiteStates.Published, SchemaVersion = 1, Layout = json, ContentHash = hash,
                    ChangeNote = "Standard layout", Source = "Embedded Standard layout", CreatedDate = seedDate, CreatedBy = SuiteSeeder.SystemUser,
                    ModifiedDate = seedDate, PublishedDate = seedDate, PublishedBy = SuiteSeeder.SystemUser
                }, SyncStore.Seeded("ReportTemplateVersions", StandardName + ":1"));
                AuditTrail.Record(transaction, "ReportTemplateVersion", versionId.ToString(CultureInfo.InvariantCulture), "Published", "Source", null,
                    "Embedded Standard layout", DateTime.UtcNow, SuiteSeeder.SystemUser);
            }
            AppSettings.Set(transaction, SeedCompletedKey, DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture));
            transaction.Commit();
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            LogService.Error("The Standard test report template could not be set up", e);
        }
    }

    private static List<T> Read<T>(string sql, Func<SqliteDataReader, T> map, params (string Name, object? Value)[] parameters)
    {
        try
        {
            return Db.Query(sql, map, parameters);
        }
        catch (Exception e) when (DatabaseSchema.IsMissingTable(e))
        {
            return new List<T>();
        }
    }
}
