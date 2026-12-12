using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;
using Olympus_2.Services;

namespace Olympus_2.Models.Testing.Suites;

/// <summary>
/// Storage of test suites and their versions (<c>TestSuites</c>, <c>TestSuiteVersions</c>): the
/// tables, the reads, the low-level inserts the seeder uses, and the lifecycle (draft, publish, retire,
/// import and export). Every read treats a missing table as "not set up yet" and answers empty
/// (spec §2.3, "Postponed state"), so nothing throws before the suite steps have run.
/// </summary>
public static class SuiteManager
{
    internal static void CreateTables(SqliteConnection connection)
    {
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS TestSuites (
                                   ID  INTEGER UNIQUE NOT NULL PRIMARY KEY AUTOINCREMENT,
                                   Modality  TEXT NOT NULL UNIQUE,
                                   Name  TEXT NOT NULL,
                                   Description  TEXT,
                                   CreatedDate  TEXT,
                                   CreatedBy  TEXT);
                               """);
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS TestSuiteVersions (
                                   ID  INTEGER UNIQUE NOT NULL PRIMARY KEY AUTOINCREMENT,
                                   SuiteID  INTEGER NOT NULL,
                                   VersionNumber  INTEGER,
                                   State  TEXT NOT NULL,
                                   SchemaVersion  INTEGER NOT NULL,
                                   Definition  TEXT NOT NULL,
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
        Db.Execute(connection, """
                               CREATE UNIQUE INDEX IF NOT EXISTS UX_TestSuiteVersions_Number ON TestSuiteVersions(SuiteID, VersionNumber);
                               CREATE UNIQUE INDEX IF NOT EXISTS UX_TestSuiteVersions_OneDraft ON TestSuiteVersions(SuiteID) WHERE State = 'Draft';
                               """);
        SuiteApprovals.EnsureColumns(connection);   // Second-admin approval (SUI.13)
    }

    private const string SuiteColumns = "ID, Modality, Name, Description, CreatedDate, CreatedBy";

    private const string VersionColumns =
        "ID, SuiteID, VersionNumber, State, SchemaVersion, Definition, ContentHash, BasedOnVersionID, ChangeNote, Source, " +
        "CreatedDate, CreatedBy, ModifiedDate, PublishedDate, PublishedBy, RetiredDate, RetiredBy";

    private static TestSuite ReadSuite(SqliteDataReader r) => new()
    {
        Id = r.GetInt32(0), Modality = r.GetString(1), Name = r.GetString(2), Description = r.Str(3),
        CreatedDate = r.Date(4), CreatedBy = r.Str(5)
    };

    private static SuiteVersion ReadVersion(SqliteDataReader r) => new()
    {
        Id = r.GetInt32(0), SuiteId = r.GetInt32(1), VersionNumber = r.Int(2), State = r.GetString(3),
        SchemaVersion = r.GetInt32(4), Definition = r.GetString(5), ContentHash = r.Str(6), BasedOnVersionId = r.Int(7),
        ChangeNote = r.Str(8), Source = r.Str(9), CreatedDate = r.Date(10), CreatedBy = r.Str(11), ModifiedDate = r.Date(12),
        PublishedDate = r.Date(13), PublishedBy = r.Str(14), RetiredDate = r.Date(15), RetiredBy = r.Str(16)
    };

    /// <summary>Every suite, by modality name; empty when the suite tables don't exist yet.</summary>
    public static List<TestSuite> GetSuites() =>
        Read($"SELECT {SuiteColumns} FROM TestSuites ORDER BY Modality", ReadSuite);

    /// <summary>The suite for a modality (any spelling), or null.</summary>
    public static TestSuite? GetSuiteByModality(string? modality)
    {
        var canonical = Modalities.Normalize(modality);
        return canonical is null
            ? null
            : Read($"SELECT {SuiteColumns} FROM TestSuites WHERE Modality = $m", ReadSuite, ("$m", canonical)).FirstOrDefault();
    }

    /// <summary>All versions of a suite, newest first (a draft, which has no number yet, comes first).</summary>
    public static List<SuiteVersion> GetVersions(int suiteId) =>
        Read($"SELECT {VersionColumns} FROM TestSuiteVersions WHERE SuiteID = $s ORDER BY VersionNumber IS NOT NULL, VersionNumber DESC, ID DESC",
            ReadVersion, ("$s", suiteId));

    public static SuiteVersion? GetVersion(int? id) =>
        id is null ? null : Read($"SELECT {VersionColumns} FROM TestSuiteVersions WHERE ID = $id", ReadVersion, ("$id", id)).FirstOrDefault();

    /// <summary>The highest-numbered published version of a suite, or null.</summary>
    public static SuiteVersion? GetLatestPublished(int suiteId) =>
        Read($"SELECT {VersionColumns} FROM TestSuiteVersions WHERE SuiteID = $s AND State = 'Published' ORDER BY VersionNumber DESC LIMIT 1",
            ReadVersion, ("$s", suiteId)).FirstOrDefault();

    /// <summary>The suite's draft, or null (the database allows at most one).</summary>
    public static SuiteVersion? GetDraft(int suiteId) =>
        Read($"SELECT {VersionColumns} FROM TestSuiteVersions WHERE SuiteID = $s AND State = 'Draft'", ReadVersion, ("$s", suiteId)).FirstOrDefault();

    internal static int InsertSuite(SqliteTransaction transaction, TestSuite suite, string? uid = null)
    {
        return (int)Db.Insert(transaction, """
                                INSERT INTO TestSuites (Modality, Name, Description, CreatedDate, CreatedBy, Uid)
                                VALUES ($m, $n, $d, $cd, $cb, $uid)
                                """,
            ("$m", suite.Modality), ("$n", suite.Name), ("$d", suite.Description), ("$cd", suite.CreatedDate), ("$cb", suite.CreatedBy),
            ("$uid", uid));
    }

    internal static int InsertVersion(SqliteTransaction transaction, SuiteVersion v, string? uid = null)
    {
        return (int)Db.Insert(transaction, """
                                INSERT INTO TestSuiteVersions (SuiteID, VersionNumber, State, SchemaVersion, Definition, ContentHash,
                                    BasedOnVersionID, ChangeNote, Source, CreatedDate, CreatedBy, ModifiedDate, PublishedDate, PublishedBy,
                                    RetiredDate, RetiredBy, Uid, CreatedByUserID)
                                VALUES ($s, $vn, $st, $sv, $def, $h, $b, $cn, $src, $cd, $cb, $md, $pd, $pb, $rd, $rb, $uid, $cbu)
                                """,
            ("$s", v.SuiteId), ("$vn", v.VersionNumber), ("$st", v.State), ("$sv", v.SchemaVersion), ("$def", v.Definition),
            ("$h", v.ContentHash), ("$b", v.BasedOnVersionId), ("$cn", v.ChangeNote), ("$src", v.Source),
            ("$cd", v.CreatedDate), ("$cb", v.CreatedBy), ("$md", v.ModifiedDate), ("$pd", v.PublishedDate),
            ("$pb", v.PublishedBy), ("$rd", v.RetiredDate), ("$rb", v.RetiredBy), ("$uid", uid),
            ("$cbu", v.State == SuiteStates.Draft ? GlobalConfig.currentUser?.UserId : null));   // the draft's author (SUI.13)
    }

    private static readonly VersionedStore Store = new("TestSuiteVersions", "SuiteID");

    /// <summary>Creates the suite for a modality (administrators only); the modality is normalised and has one suite.</summary>
    public static TestSuite CreateSuite(string modality, string name, string? description)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can create a test suite.");
        var canonical = Modalities.Normalize(modality) is { } m && Array.IndexOf(Modalities.All, m) >= 0 ? m : throw new ArgumentException("Unknown modality.", nameof(modality));
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("A test suite needs a name.", nameof(name));
        if (GetSuiteByModality(canonical) is not null) throw new SuiteLifecycleException($"There is already a test suite for {canonical}.");
        var suite = new TestSuite { Modality = canonical, Name = name.Trim(), Description = description, CreatedDate = DateTime.UtcNow, CreatedBy = AuditTrail.CurrentUserName };
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM TestSuites WHERE Modality = $m", ("$m", canonical)) > 0)
            throw new SuiteLifecycleException($"There is already a test suite for {canonical}.");
        suite.Id = InsertSuite(transaction, suite);
        transaction.Commit();
        return suite;
    }

    /// <summary>
    /// Creates the suite's draft, optionally copied from a published or retired version. An existing draft refuses it, unless
    /// <paramref name="replaceExistingDraft"/>: then the old draft is deleted and the new one inserted in one transaction, so a
    /// failure keeps the old draft.
    /// </summary>
    public static SuiteVersion CreateDraft(int suiteId, int? copyFromVersionId, bool replaceExistingDraft = false)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can create a draft suite version.");
        if (!replaceExistingDraft && GetDraft(suiteId) is not null) throw new SuiteLifecycleException("This test suite already has a draft.");
        var draft = new SuiteVersion
        {
            SuiteId = suiteId, State = SuiteStates.Draft, SchemaVersion = SuiteDefinition.CurrentSchemaVersion,
            Definition = new SuiteDefinition().ToJson(), CreatedDate = DateTime.UtcNow, CreatedBy = AuditTrail.CurrentUserName
        };
        draft.ModifiedDate = draft.CreatedDate;
        if (copyFromVersionId is { } sourceId)
        {
            var source = GetVersion(sourceId);
            if (source is null || source.SuiteId != suiteId) throw new SuiteLifecycleException("That suite version does not belong to this test suite.");
            if (source.State == SuiteStates.Draft) throw new SuiteLifecycleException("A draft cannot be copied; copy a published or retired suite version.");
            draft.Definition = source.Definition;
            draft.BasedOnVersionId = source.Id;
        }
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        // The authoritative checks, under the write lock (the early ones above can be stale by now).
        if (!replaceExistingDraft
            && Db.ScalarLong(transaction, "SELECT COUNT(*) FROM TestSuiteVersions WHERE SuiteID = $s AND State = 'Draft'", ("$s", suiteId)) > 0)
            throw new SuiteLifecycleException("This test suite already has a draft.");
        if (copyFromVersionId is { } copyId)
        {
            var source = Db.Query(transaction, $"SELECT {VersionColumns} FROM TestSuiteVersions WHERE ID = $id", ReadVersion, ("$id", copyId)).FirstOrDefault();
            if (source is null || source.SuiteId != suiteId) throw new SuiteLifecycleException("That suite version does not belong to this test suite.");
            if (source.State == SuiteStates.Draft) throw new SuiteLifecycleException("A draft cannot be copied; copy a published or retired suite version.");
            draft.Definition = source.Definition;
            draft.BasedOnVersionId = source.Id;
        }
        if (replaceExistingDraft)
            foreach (var id in Db.Query(transaction, "SELECT ID FROM TestSuiteVersions WHERE SuiteID = $s AND State = 'Draft'", r => r.GetInt32(0), ("$s", suiteId)))
                Store.DeleteDraft(transaction, id);
        draft.Id = InsertVersion(transaction, draft);
        transaction.Commit();
        return draft;
    }

    /// <summary>Saves a draft's definition (not audited); refused for a published or retired suite version, which is immutable.</summary>
    public static void SaveDraft(int versionId, SuiteDefinition definition)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can edit a draft suite version.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        RequireDraft(transaction, versionId, "A published or retired suite version cannot be changed.");
        Db.Execute(transaction, "UPDATE TestSuiteVersions SET Definition = $d, ModifiedDate = $m WHERE ID = $id AND State = 'Draft'",
            ("$d", definition.ToJson()), ("$m", DateTime.UtcNow), ("$id", versionId));
        transaction.Commit();
    }

    /// <summary>Deletes a draft; refused for a published or retired suite version.</summary>
    public static void DeleteDraft(int versionId)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can delete a draft suite version.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        RequireDraft(transaction, versionId, "Only a draft can be deleted; a published or retired suite version is kept.");
        Store.DeleteDraft(transaction, versionId);
        transaction.Commit();
    }

    /// <summary>Deletes a suite and its drafts; refused once it has a published or retired suite version.</summary>
    public static void DeleteSuite(int suiteId)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can delete a test suite.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM TestSuiteVersions WHERE SuiteID = $s AND State <> 'Draft'", ("$s", suiteId)) > 0)
            throw new SuiteLifecycleException("A test suite with a published or retired version cannot be deleted.");
        Db.Execute(transaction, "DELETE FROM TestSuiteVersions WHERE SuiteID = $s AND State = 'Draft'", ("$s", suiteId));
        Db.Execute(transaction, "DELETE FROM TestSuites WHERE ID = $s", ("$s", suiteId));
        transaction.Commit();
    }

    /// <summary>Retires a published suite version (audited, no way back); refused while a published release includes it.</summary>
    public static void Retire(int versionId)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can retire a suite version.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        if (Store.StateOf(transaction, versionId) != SuiteStates.Published)
            throw new SuiteLifecycleException("Only a published suite version can be retired.");
        if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM ReleaseItems i JOIN Releases r ON r.ID = i.ReleaseID WHERE i.SuiteVersionID = $v AND r.State = 'Published'",
                ("$v", versionId)) > 0)
            throw new SuiteLifecycleException("A published release includes this suite version, so it cannot be retired.");
        Store.MarkRetired(transaction, versionId, AuditTrail.CurrentUserName, DateTime.UtcNow);
        AuditTrail.Record(transaction, "TestSuiteVersion", versionId.ToString(CultureInfo.InvariantCulture), "Retired");
        transaction.Commit();
    }

    private static void RequireDraft(SqliteTransaction transaction, int versionId, string refusal)
    {
        var state = Store.StateOf(transaction, versionId) ?? throw new SuiteLifecycleException("There is no such suite version.");
        if (state != SuiteStates.Draft) throw new SuiteLifecycleException(refusal);
    }

    /// <summary>
    /// Validates and publishes a draft in one transaction (administrators only). Any error, or a warning that is
    /// not in <paramref name="acknowledgedWarningCodes"/>, stops it with nothing written and the problems returned.
    /// The audit entry holds the change summary against the previous published version.
    /// </summary>
    public static PublishResult Publish(int versionId, string changeNote, IReadOnlyCollection<string> acknowledgedWarningCodes)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can publish a suite version.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        RequireDraft(transaction, versionId, "Only a draft can be published.");
        SuiteApprovals.CheckPublish(connection, transaction, versionId);   // SUI.13: another administrator's approval when the practice asks for one
        if (string.IsNullOrWhiteSpace(changeNote)) throw new SuiteLifecycleException("A change note is required");

        var draft = Db.Query(transaction, $"SELECT {VersionColumns} FROM TestSuiteVersions WHERE ID = $id", ReadVersion, ("$id", versionId)).First();
        var definition = SuiteDefinition.FromJson(draft.Definition);
        SuiteDefinition? basedOn = null;
        if (draft.BasedOnVersionId is { } basedOnId)
            basedOn = Db.Query(transaction, "SELECT Definition FROM TestSuiteVersions WHERE ID = $id", r => r.GetString(0), ("$id", basedOnId))
                .Select(SuiteDefinition.FromJson).FirstOrDefault();

        var history = Db.Query(transaction, "SELECT Definition FROM TestSuiteVersions WHERE SuiteID = $s AND State <> 'Draft'",
                r => r.GetString(0), ("$s", draft.SuiteId))
            .Select(SuiteDefinition.FromJson).ToList();
        var modality = Db.Query(transaction, "SELECT Modality FROM TestSuites WHERE ID = $s", r => r.GetString(0), ("$s", draft.SuiteId)).FirstOrDefault();
        var previous = Db.Query(transaction,
                "SELECT Definition FROM TestSuiteVersions WHERE SuiteID = $s AND State = 'Published' ORDER BY VersionNumber DESC LIMIT 1",
                r => r.GetString(0), ("$s", draft.SuiteId))
            .Select(SuiteDefinition.FromJson).FirstOrDefault();
        var problems = SuiteValidator.Validate(definition, basedOn, history, modality, previous, StepImageExists, forPublish: true);
        var acknowledged = new HashSet<string>(acknowledgedWarningCodes ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
        var warningCodes = problems.Where(p => p.Severity == ProblemSeverity.Warning).Select(p => p.Code).Distinct().OrderBy(c => c, StringComparer.Ordinal).ToList();
        if (problems.Any(p => p.IsError) || warningCodes.Any(c => !acknowledged.Contains(c)))
            return new PublishResult(false, problems, null, null);

        var summary = SuiteDiff.Compare(previous ?? new SuiteDefinition(), definition).Summary();
        if (warningCodes.Count > 0) summary += "; acknowledged: " + string.Join(", ", warningCodes);

        var number = Store.NextVersionNumber(transaction, draft.SuiteId) ?? 1;
        var hash = ComputeStoredHash(draft.Definition);
        Store.MarkPublished(transaction, versionId, number, hash, changeNote.Trim(), AuditTrail.CurrentUserName, DateTime.UtcNow);
        AuditTrail.Record(transaction, "TestSuiteVersion", versionId.ToString(CultureInfo.InvariantCulture), "Published", newValue: summary);
        transaction.Commit();
        return new PublishResult(true, problems, summary, number);
    }

    /// <summary>
    /// True when a published or retired suite version's stored definition still matches its content hash; a
    /// mismatch is logged as [ERROR]. A draft has no hash and counts as valid.
    /// </summary>
    public static bool VerifyHash(SuiteVersion v)
    {
        if (v.State == SuiteStates.Draft) return true;
        var ok = v.ContentHash is not null && string.Equals(ComputeStoredHash(v.Definition), v.ContentHash, StringComparison.OrdinalIgnoreCase);
        if (!ok) LogService.Error($"Suite version {v.Id} (suite {v.SuiteId}, number {v.VersionNumber}) does not match its content hash.");
        return ok;
    }

    /// <summary>True when the suite version with this id exists and its stored definition matches its content hash.</summary>
    public static bool IsHashValid(int versionId) => GetVersion(versionId) is { } v && VerifyHash(v);

    internal static string ComputeStoredHash(string stored) => SuiteJson.ComputeHash(SuiteJson.CanonicalOfStored(stored));

    /// <summary>
    /// Creates (or replaces) the suite's draft from an imported file (administrators only); the suite is created when
    /// its modality has none. Refused over an existing draft unless <paramref name="replaceExistingDraft"/>.
    /// </summary>
    public static SuiteVersion ImportDraft(SuiteJsonReadResult read, string? sourceNote, bool replaceExistingDraft)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can import a suite version.");
        if (!read.Ok) throw new SuiteLifecycleException("The file could not be read, so it cannot be imported.");
        var modality = Modalities.Normalize(read.Modality) is { } m && Array.IndexOf(Modalities.All, m) >= 0
            ? m : throw new SuiteLifecycleException("The file names an unknown modality.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var suiteId = Db.Query(transaction, "SELECT ID FROM TestSuites WHERE Modality = $m", r => r.GetInt32(0), ("$m", modality)).Select(i => (int?)i).FirstOrDefault();
        suiteId ??= InsertSuite(transaction, new TestSuite
        {
            Modality = modality, Name = string.IsNullOrWhiteSpace(read.SuiteName) ? modality : read.SuiteName.Trim(),
            Description = read.SuiteDescription, CreatedDate = DateTime.UtcNow, CreatedBy = AuditTrail.CurrentUserName
        });
        var existing = Db.Query(transaction, "SELECT ID FROM TestSuiteVersions WHERE SuiteID = $s AND State = 'Draft'", r => r.GetInt32(0), ("$s", suiteId)).ToList();
        if (existing.Count > 0)
        {
            if (!replaceExistingDraft) throw new SuiteLifecycleException("This test suite already has a draft.");
            foreach (var id in existing) Store.DeleteDraft(transaction, id);
        }
        var now = DateTime.UtcNow;
        var draft = new SuiteVersion
        {
            SuiteId = suiteId.Value, State = SuiteStates.Draft, SchemaVersion = SuiteDefinition.CurrentSchemaVersion,
            Definition = read.Definition!.ToJson(), CreatedDate = now, ModifiedDate = now, CreatedBy = AuditTrail.CurrentUserName,
            Source = sourceNote ?? (read.IsLegacyProtocol ? "Imported legacy protocol" : "Imported from file")
        };
        draft.Id = InsertVersion(transaction, draft);
        AuditTrail.Record(transaction, "TestSuiteVersion", draft.Id.ToString(CultureInfo.InvariantCulture), "Imported", newValue: draft.Source);
        transaction.Commit();
        return draft;
    }

    /// <summary>The file text for a suite version, exported under the signed-in user's name.</summary>
    public static string ExportVersion(int versionId)
    {
        var version = GetVersion(versionId) ?? throw new SuiteLifecycleException("There is no such suite version.");
        var suite = GetSuites().FirstOrDefault(s => s.Id == version.SuiteId) ?? throw new SuiteLifecycleException("There is no such test suite.");
        return SuiteJson.Export(suite, version, AuditTrail.CurrentUserName);
    }

    /// <summary>
    /// The file bytes for a suite version with its step images embedded (JSON, or a ZIP when the JSON would pass 20 MB),
    /// exported under the signed-in user's name. A picture that is missing from the Assets folder is left out and listed.
    /// </summary>
    public static byte[] ExportVersionFile(int versionId, out bool isZip, out IReadOnlyList<string> missingImages)
    {
        var version = GetVersion(versionId) ?? throw new SuiteLifecycleException("There is no such suite version.");
        var suite = GetSuites().FirstOrDefault(s => s.Id == version.SuiteId) ?? throw new SuiteLifecycleException("There is no such test suite.");
        return SuiteJson.ExportFile(suite, version, AuditTrail.CurrentUserName, StepImages.ReadBytes, out isZip, out missingImages);
    }

    /// <summary>
    /// Stores the step images of an imported suite file (administrators only) and points the definition's steps at the stored names,
    /// before the draft that names them is saved. Steps whose picture is not in the file lose it and are listed as warnings; a
    /// picture that cannot be stored is an error (the import must be refused).
    /// </summary>
    public static ImageImportResult StoreImportedImages(SuiteDefinition definition, IReadOnlyDictionary<string, byte[]> imagesInFile)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can import a suite version.");
        return SuiteJson.PrepareImages(definition, imagesInFile, bytes => StepImages.AddStoredAsync(bytes, CancellationToken.None).GetAwaiter().GetResult());
    }

    private static readonly Services.ContentImageStore StepImages = new("TestSuites/images");

    /// <summary>Whether a step image's stored path names a file in the step image folder (what S410 checks at publish).</summary>
    public static bool StepImageExists(string storedPath) => StepImages.Exists(storedPath);

    /// <summary>The bytes of a stored step picture, or null when it is missing (the procedure book, SUI.17).</summary>
    public static byte[]? ReadStepImage(string storedPath) => StepImages.ReadBytes(storedPath);

    /// <summary>
    /// The stored paths of every step image that a suite version (draft, published or retired) or a test library
    /// entry names, including the tests inside override ops and the steps of a patch op. Read from the database
    /// only. Paths use forward slashes and are compared without regard to case. <b>It throws when anything cannot be
    /// read</b> (a missing table, an unreadable definition or library entry): a picture that looks unused only because its
    /// reference could not be read must never be deleted, so the caller (the sweep) then deletes nothing.
    /// </summary>
    public static IReadOnlySet<string> ReferencedImages()
    {
        var images = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var stored in Db.Query("SELECT Definition FROM TestSuiteVersions", r => r.GetString(0)))
            AddDefinitionImages(images, stored);
        foreach (var stored in Db.Query("SELECT Definition FROM TestLibrary", r => r.GetString(0)))
            AddTestImages(images, TestLibrary.ParseDefinition(stored).Test);   // throws when unreadable: see ReferencedImages
        return images;
    }

    private static void AddDefinitionImages(HashSet<string> images, string stored)
    {
        var definition = SuiteDefinition.FromJson(stored);   // throws when unreadable: see ReferencedImages
        foreach (var test in definition.Tests) AddTestImages(images, test);
        foreach (var layer in definition.Overrides)
            foreach (var op in layer.Ops)
            {
                if (op.Test is { } opTest) AddTestImages(images, opTest);
                if (op.Set is { } patch) AddPatchImages(images, patch);
            }
    }

    private static void AddTestImages(HashSet<string> images, SuiteTest test)
    {
        foreach (var step in test.Walkthrough?.Steps ?? new List<WalkthroughStep>()) AddImage(images, step?.Image);
    }

    /// <summary>The step images in a patch op's <c>walkthrough.steps</c> array (object steps only; a text-only step has no picture).</summary>
    private static void AddPatchImages(HashSet<string> images, JsonObject patch)
    {
        var walkthrough = patch.FirstOrDefault(p => string.Equals(p.Key, "walkthrough", StringComparison.OrdinalIgnoreCase)).Value as JsonObject;
        var steps = walkthrough?.FirstOrDefault(p => string.Equals(p.Key, "steps", StringComparison.OrdinalIgnoreCase)).Value as JsonArray;
        if (steps is null) return;
        foreach (var step in steps)
        {
            if (step is not JsonObject stepObject) continue;
            var image = stepObject.FirstOrDefault(p => string.Equals(p.Key, "image", StringComparison.OrdinalIgnoreCase)).Value;
            if (image is JsonValue value && value.TryGetValue<string>(out var path)) AddImage(images, path);
        }
    }

    private static void AddImage(HashSet<string> images, string? path)
    {
        if (!string.IsNullOrWhiteSpace(path)) images.Add(path.Trim().Replace('\\', '/'));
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

/// <summary>
/// The orphan sweep of step images (spec §2): deletes pictures in the test suite image folder that no suite version
/// (any state) or test library entry names and that are older than 30 days. The age limit keeps pictures that Undo,
/// an open draft on another computer or a just-restored backup may still need.
/// </summary>
public static class SuiteImageSweep
{
    /// <summary>A picture must be at least this many days old before the sweep may delete it.</summary>
    public const int MinimumAgeDays = 30;

    /// <summary>
    /// Deletes the unreferenced, old pictures in <paramref name="store"/>, logs how many, and returns the count.
    /// Never throws: a failure is logged and counts as zero deleted.
    /// </summary>
    /// <param name="store">The image folder to sweep (for example <c>TestSuites/images</c>).</param>
    /// <param name="now">The current time; pictures last written before <c>now</c> minus 30 days are candidates.</param>
    public static int SweepImages(ContentImageStore store, DateTime now)
    {
        try
        {
            var deleted = store.Sweep(SuiteManager.ReferencedImages(), now.AddDays(-MinimumAgeDays));
            LogService.Info($"Test suite images: swept {deleted} unused picture(s)");
            return deleted;
        }
        catch (Exception e)
        {
            LogService.Error("Could not sweep unused test suite images", e);
            return 0;
        }
    }
}

/// <summary>The outcome of publishing a draft: whether it was published, the errors and warnings found, a one-line summary of changes since the previous suite version, and the assigned number.</summary>
public sealed record PublishResult(bool Published, IReadOnlyList<SuiteProblem> Problems, string? DiffSummary, int? VersionNumber);

/// <summary>A suite lifecycle step was refused (for example retiring a suite version a published release includes).</summary>
public sealed class SuiteLifecycleException : InvalidOperationException
{
    /// <summary>Creates the exception with the refusal text.</summary>
    public SuiteLifecycleException(string message) : base(message) { }
}
