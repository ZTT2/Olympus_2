using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Reporting;
using Olympus_2.Services;

namespace Olympus_2.Models.Testing.Suites;

/// <summary>One practice suite file that ships with Olympus and the report template files that go with it.</summary>
/// <param name="Modality">The canonical modality of the suite.</param>
/// <param name="SuiteFile">The suite file name (<c>PracticeSuites/&lt;group&gt;/&lt;file&gt;</c>, embedded as <c>PracticeSuites.&lt;file&gt;</c>).</param>
/// <param name="TemplateFiles">Its report template files. The first that fits the base suite is the release template; the others are published for the user to choose.</param>
public sealed record PracticeSuiteFile(string Modality, string SuiteFile, IReadOnlyList<string> TemplateFiles);

/// <summary>
/// The practice defaults: the practice suites and their report templates (<c>PracticeSuites/</c>) are built into Olympus. Once per
/// database, after the suite seed, this step adds each practice suite as a new published version of its modality's suite (every
/// earlier version is kept), publishes the report templates, and creates the published release "Practice defaults" and makes it the
/// practice default. Release pins are not touched. It runs in one transaction behind the marker <c>PracticeDefaultsCompleted</c>, is
/// idempotent (a suite or template version with the same content hash is reused, not duplicated) and never throws: a failure rolls
/// back, is stored in <c>PracticeDefaultsLastError</c> for the suite seed banner, and the next start (or Try Again) retries.
/// An existing database is backed up first (<see cref="TryBackupBeforeUpgrade"/>).
/// </summary>
public static class PracticeDefaults
{
    public const string ReleaseName = "Practice defaults";

    /// <summary>The created / published date of the rows this step writes (fixed, so two installations write the same payload).</summary>
    public static readonly DateTime SeedDate = new(2026, 11, 30, 0, 0, 0, DateTimeKind.Utc);

    private const string ResourcePrefix = "PracticeSuites.";

    /// <summary>False in the test run, where hundreds of seeded test databases would each import about 20 MB of templates; the practice defaults tests turn it on.</summary>
    internal static bool Enabled { get; set; } = true;

    /// <summary>Every practice suite, one per modality, in <see cref="Modalities.All"/> order.</summary>
    public static readonly IReadOnlyList<PracticeSuiteFile> Files = new[]
    {
        new PracticeSuiteFile(Modalities.XRayRoom, "xray-room.olympus-suite.json", new[] { "radiographic.olympus-template.json" }),
        new PracticeSuiteFile(Modalities.XRayPortable, "xray-portable.olympus-suite.json", new[] { "radiographic-portable.olympus-template.json" }),
        new PracticeSuiteFile(Modalities.FluoroRoom, "fluoro-room.olympus-suite.json", new[] { "fluoro-room.olympus-template.json" }),
        new PracticeSuiteFile(Modalities.FluoroCArm, "fluoro-c-arm.olympus-suite.json", new[] { "fluoro-c-arm.olympus-template.json" }),
        new PracticeSuiteFile(Modalities.FluoroMiniCArm, "fluoro-mini-c-arm.olympus-suite.json", new[] { "fluoro-mini-c-arm.olympus-template.json" }),
        new PracticeSuiteFile(Modalities.FluoroCathLab, "fluoro-cath-lab.olympus-suite.json", new[] { "fluoro-cath-lab.olympus-template.json" }),
        new PracticeSuiteFile(Modalities.CT, "ct.olympus-suite.json", new[] { "ct.olympus-template.json" }),
        new PracticeSuiteFile(Modalities.MRI, "mri.olympus-suite.json", new[] { "mri.olympus-template.json" }),
        new PracticeSuiteFile(Modalities.Ultrasound, "ultrasound.olympus-suite.json", new[] { "ultrasound.olympus-template.json" }),
        new PracticeSuiteFile(Modalities.MammoRoom, "mammo-room.olympus-suite.json",
            new[] { "mammography.olympus-template.json", "mammography-siemens.olympus-template.json", "mammography-ge.olympus-template.json" }),
        new PracticeSuiteFile(Modalities.MammoStereotactic, "stereo.olympus-suite.json", new[] { "stereo.olympus-template.json" }),
        new PracticeSuiteFile(Modalities.MammoMonitor, "mammography-monitor.olympus-suite.json",
            new[] { "mammography-monitor.olympus-template.json", "mammography-monitor-oversight.olympus-template.json" }),
        new PracticeSuiteFile(Modalities.NMGammaCamera, "nm-gamma-camera.olympus-suite.json", new[] { "nm-gamma-camera.olympus-template.json" }),
        new PracticeSuiteFile(Modalities.NMPET, "nm-pet.olympus-suite.json", new[] { "nm-pet.olympus-template.json" }),
        new PracticeSuiteFile(Modalities.XRayCabinet, "xray-cabinet.olympus-suite.json", new[] { "xray-cabinet.olympus-template.json" }),
        new PracticeSuiteFile(Modalities.DentalIntraoral, "dental-intraoral.olympus-suite.json", new[] { "dental-intraoral.olympus-template.json" }),
        new PracticeSuiteFile(Modalities.DentalPanoramic, "dental-panoramic.olympus-suite.json", new[] { "dental-panoramic.olympus-template.json" }),
        new PracticeSuiteFile(Modalities.DentalCBCT, "dental-cbct.olympus-suite.json", new[] { "dental-cbct.olympus-template.json" }),
        new PracticeSuiteFile(Modalities.DEXA, "dexa.olympus-suite.json", new[] { "dexa-ge.olympus-template.json", "dexa-hologic.olympus-template.json" })
    };

    /// <summary>The result of the latest <see cref="Run"/>, or null when it hasn't run in this process.</summary>
    public static SeedResult? LastResult { get; private set; }

    /// <summary>The backup error while the step is postponed for this run (the backup before it failed), or null.</summary>
    public static string? PostponedReason { get; private set; }

    /// <summary>The message of the last failure (kept in the database), or null.</summary>
    public static string? LastError => AppSettings.Get(AppSettings.PracticeDefaultsLastError);

    /// <summary>Forgets the in-memory state (tests; a new start-up).</summary>
    internal static void ResetState()
    {
        LastResult = null;
        PostponedReason = null;
    }

    /// <summary>Reads an embedded practice file (suite or template), or throws when it is missing.</summary>
    internal static byte[] ReadResource(string file)
    {
        using var stream = typeof(PracticeDefaults).Assembly.GetManifestResourceStream(ResourcePrefix + file)
                           ?? throw new FileNotFoundException($"The built-in practice file {file} is missing.", file);
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }

    // ------------------------------------------------------------------ start-up and backup

    /// <summary>
    /// True when this database already went through the suite seed and the practice defaults haven't been written yet: an existing
    /// installation that is about to be upgraded (a new database gets them in the same start as its seed, with nothing to protect).
    /// </summary>
    public static bool Pending()
    {
        if (!Enabled || !File.Exists(GlobalConfig.currentDBPath)) return false;
        using var connection = Db.Open();
        return AppSettings.Get(connection, AppSettings.SuiteSeedCompleted) is not null
               && AppSettings.Get(connection, AppSettings.PracticeDefaultsCompleted) is null;
    }

    /// <summary>
    /// Takes the copy that protects an existing database before the practice defaults change it, or reuses the one already taken for this
    /// pending step (a before-upgrade copy that has the suite seed but not the practice defaults). Returns false (logged as <c>[ERROR]</c>)
    /// when the backup fails: the step is then postponed for this run (<see cref="PostponedReason"/>) and testing goes on with the
    /// current release.
    /// </summary>
    public static bool TryBackupBeforeUpgrade(DateTime now)
    {
        try
        {
            if (SuiteSeeder.FindBeforeUpgradeCopy(IsCopyBeforePracticeDefaults) is { } existing)
                LogService.Info($"Reusing {existing.FileName}, the backup taken before the practice defaults");
            else
                BackupService.CreateBackup(SuiteSeeder.UpgradePrefix(), now);
            PostponedReason = null;
            return true;
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            LogService.Error("Backup before the practice defaults failed; they are postponed", e);
            PostponedReason = e.Message;
            return false;
        }
    }

    private static bool IsCopyBeforePracticeDefaults(SqliteConnection copy) =>
        AppSettings.Get(copy, AppSettings.SuiteSeedCompleted) is not null && AppSettings.Get(copy, AppSettings.PracticeDefaultsCompleted) is null;

    // ------------------------------------------------------------------ the step

    /// <summary>
    /// Writes the practice defaults once (see the class summary). Called by <see cref="SuiteSeeder.Run"/> after the suite seed, with the
    /// suite tables in place. Never throws.
    /// </summary>
    internal static SeedResult Run(SqliteConnection connection)
    {
        if (!Enabled) return LastResult = new SeedResult(SeedOutcome.AlreadySeeded);
        if (PostponedReason is not null) return LastResult = new SeedResult(SeedOutcome.Postponed, PostponedReason);
        try
        {
            if (AppSettings.Get(connection, AppSettings.PracticeDefaultsCompleted) is not null)
                return LastResult = new SeedResult(SeedOutcome.AlreadySeeded);

            var plan = Plan.Build();   // reads and checks every file and stores the template pictures, before the transaction opens
            using (var transaction = connection.BeginTransaction())
            {
                Apply(transaction, plan, DateTime.UtcNow);
                transaction.Commit();
            }

            LogService.Info($"Practice defaults set up: {plan.Suites.Count.ToString(CultureInfo.InvariantCulture)} practice suites, " +
                            $"{plan.Suites.Sum(s => s.Templates.Count).ToString(CultureInfo.InvariantCulture)} report templates, release '{ReleaseName}'");
            return LastResult = new SeedResult(SeedOutcome.Seeded);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            LogService.Error("The practice defaults could not be set up", e);
            RememberError(e.Message);
            return LastResult = new SeedResult(SeedOutcome.Failed, e.Message);
        }
    }

    private static void RememberError(string message)
    {
        try
        {
            using var connection = Db.Open();
            AppSettings.Set(connection, AppSettings.PracticeDefaultsLastError, message);
        }
        catch (Exception e) when (e is SqliteException or IOException)
        {
            LogService.Warn("Could not store the practice defaults error", e);
        }
    }

    private static void Apply(SqliteTransaction t, Plan plan, DateTime now)
    {
        var items = new List<ReleaseItem>();
        foreach (var suite in plan.Suites)
        {
            var versionId = SuiteVersionFor(t, suite, now);
            int? releaseTemplate = null;
            foreach (var template in suite.Templates)
            {
                var templateVersionId = TemplateVersionFor(t, template, now);
                if (template.FitsRelease && releaseTemplate is null) releaseTemplate = templateVersionId;
            }

            items.Add(new ReleaseItem { Modality = suite.File.Modality, SuiteVersionId = versionId, TemplateVersionID = releaseTemplate });
        }

        // A modality with no practice suite keeps the item it has in the current practice default, so nothing loses its suite.
        var before = AppSettings.Get(t, AppSettings.DefaultReleaseId);
        if (int.TryParse(before, NumberStyles.Integer, CultureInfo.InvariantCulture, out var previousDefault))
            foreach (var old in Db.Query(t, "SELECT Modality, SuiteVersionID, TemplateVersionID FROM ReleaseItems WHERE ReleaseID = $r",
                         r => new ReleaseItem { Modality = r.GetString(0), SuiteVersionId = r.GetInt32(1), TemplateVersionID = r.Int(2) }, ("$r", previousDefault)))
                if (items.All(i => i.Modality != old.Modality))
                    items.Add(old);

        var releaseId = ReleaseFor(t, items, now);
        if (before != Id(releaseId))
        {
            AppSettings.Set(t, AppSettings.DefaultReleaseId, Id(releaseId));
            AuditTrail.Record(t, "PracticeDefaultRelease", "default", AuditTrail.Changed, "ReleaseID", before, Id(releaseId), now, SuiteSeeder.SystemUser);
        }

        AppSettings.Remove(t, AppSettings.PracticeDefaultsLastError);
        AppSettings.Set(t, AppSettings.PracticeDefaultsCompleted, now.ToString("O", CultureInfo.InvariantCulture));
    }

    /// <summary>The published version of the modality's suite with the practice suite's content: an existing one, or a new version after the last.</summary>
    private static int SuiteVersionFor(SqliteTransaction t, PlannedSuite suite, DateTime now)
    {
        var modality = suite.File.Modality;
        var suiteId = Db.Query(t, "SELECT ID FROM TestSuites WHERE Modality = $m", r => r.GetInt32(0), ("$m", modality)).Select(i => (int?)i).FirstOrDefault()
                      ?? SuiteManager.InsertSuite(t, new TestSuite
                      {
                          Modality = modality, Name = suite.Name, Description = suite.Description, CreatedDate = SeedDate, CreatedBy = SuiteSeeder.SystemUser
                      }, FreeUid(t, "TestSuites", SyncStore.SuiteUid(modality)));

        // Already there (an earlier hand import that was published): reuse it.
        var existing = Db.Query(t, "SELECT ID FROM TestSuiteVersions WHERE SuiteID = $s AND State = $st AND ContentHash = $h COLLATE NOCASE ORDER BY VersionNumber DESC",
            r => r.GetInt32(0), ("$s", suiteId), ("$st", SuiteStates.Published), ("$h", suite.ContentHash)).Select(i => (int?)i).FirstOrDefault();
        if (existing is { } found) return found;

        var number = (int)Db.ScalarLong(t, "SELECT COALESCE(MAX(VersionNumber), 0) + 1 FROM TestSuiteVersions WHERE SuiteID = $s", ("$s", suiteId));
        var versionId = SuiteManager.InsertVersion(t, new SuiteVersion
        {
            SuiteId = suiteId, VersionNumber = number, State = SuiteStates.Published, SchemaVersion = SuiteDefinition.CurrentSchemaVersion,
            Definition = suite.Json, ContentHash = suite.ContentHash, ChangeNote = suite.ChangeNote, Source = suite.Source,
            CreatedDate = SeedDate, CreatedBy = SuiteSeeder.SystemUser, ModifiedDate = SeedDate, PublishedDate = SeedDate, PublishedBy = SuiteSeeder.SystemUser
        }, FreeUid(t, "TestSuiteVersions", SyncStore.Seeded("TestSuiteVersions", $"practice:{modality}:{suite.ContentHash}")));
        AuditTrail.Record(t, "TestSuiteVersion", Id(versionId), "Published", "Source", null, suite.ChangeNote, now, SuiteSeeder.SystemUser);
        return versionId;
    }

    /// <summary>The published template version with the practice template's layout: an existing one, or a new version of the template (created when missing).</summary>
    private static int TemplateVersionFor(SqliteTransaction t, PlannedTemplate template, DateTime now)
    {
        var templateId = TemplateIdFor(t, template);
        var existing = Db.Query(t, "SELECT ID FROM ReportTemplateVersions WHERE TemplateID = $t AND State = $st AND ContentHash = $h COLLATE NOCASE ORDER BY VersionNumber DESC",
            r => r.GetInt32(0), ("$t", templateId), ("$st", SuiteStates.Published), ("$h", template.ContentHash)).Select(i => (int?)i).FirstOrDefault();
        if (existing is { } found) return found;

        var number = (int)Db.ScalarLong(t, "SELECT COALESCE(MAX(VersionNumber), 0) + 1 FROM ReportTemplateVersions WHERE TemplateID = $t", ("$t", templateId));
        var versionId = ReportTemplateManager.InsertVersion(t, new ReportTemplateVersion
        {
            TemplateId = templateId, VersionNumber = number, State = SuiteStates.Published, SchemaVersion = LayoutJson.SchemaVersion,
            Layout = template.Json, ContentHash = template.ContentHash, ChangeNote = template.ChangeNote, Source = template.Source,
            CreatedDate = SeedDate, CreatedBy = SuiteSeeder.SystemUser, ModifiedDate = SeedDate, PublishedDate = SeedDate, PublishedBy = SuiteSeeder.SystemUser
        }, FreeUid(t, "ReportTemplateVersions", SyncStore.Seeded("ReportTemplateVersions", $"practice:{template.Name}:{template.ContentHash}")));
        AuditTrail.Record(t, "ReportTemplateVersion", Id(versionId), "Published", "Source", null, template.ChangeNote, now, SuiteSeeder.SystemUser);
        return versionId;
    }

    /// <summary>
    /// The template the practice template goes in: the one with its name and scope, or a new one. A template of that name for another scope
    /// (one an administrator made) is left alone and the practice template is named "&lt;name&gt; (practice)".
    /// </summary>
    private static int TemplateIdFor(SqliteTransaction t, PlannedTemplate template)
    {
        foreach (var name in new[] { template.Name, template.Name + " (practice)" })
        {
            var row = Db.Query(t, "SELECT ID, Scope FROM ReportTemplates WHERE Name = $n COLLATE NOCASE", r => (Id: r.GetInt32(0), Scope: r.GetString(1)), ("$n", name)).FirstOrDefault();
            if (row.Scope is null)
                return ReportTemplateManager.InsertTemplate(t, new ReportTemplate
                {
                    Name = name, Scope = template.Scope, Description = template.Description, CreatedDate = SeedDate, CreatedBy = SuiteSeeder.SystemUser
                }, FreeUid(t, "ReportTemplates", SyncStore.Seeded("ReportTemplates", name)));
            if (string.Equals(row.Scope, template.Scope, StringComparison.Ordinal)) return row.Id;
        }

        throw new InvalidOperationException($"The test report templates '{template.Name}' and '{template.Name} (practice)' both exist for other modalities.");
    }

    /// <summary>The published release with exactly these items (one an administrator already made), or a new "Practice defaults" release.</summary>
    private static int ReleaseFor(SqliteTransaction t, List<ReleaseItem> items, DateTime now)
    {
        static string Key(IEnumerable<ReleaseItem> list) => string.Join("|", list.OrderBy(i => i.Modality, StringComparer.Ordinal)
            .Select(i => $"{i.Modality}={i.SuiteVersionId.ToString(CultureInfo.InvariantCulture)}/{i.TemplateVersionID?.ToString(CultureInfo.InvariantCulture)}"));
        var wanted = Key(items);
        foreach (var releaseId in Db.Query(t, "SELECT ID FROM Releases WHERE State = $s ORDER BY ID", r => r.GetInt32(0), ("$s", SuiteStates.Published)))
        {
            var have = Db.Query(t, "SELECT Modality, SuiteVersionID, TemplateVersionID FROM ReleaseItems WHERE ReleaseID = $r",
                r => new ReleaseItem { Modality = r.GetString(0), SuiteVersionId = r.GetInt32(1), TemplateVersionID = r.Int(2) }, ("$r", releaseId));
            if (Key(have) == wanted) return releaseId;
        }

        var name = ReleaseName;
        for (var n = 2; Db.ScalarLong(t, "SELECT COUNT(*) FROM Releases WHERE Name = $n COLLATE NOCASE", ("$n", name)) > 0; n++)
            name = $"{ReleaseName} {n.ToString(CultureInfo.InvariantCulture)}";
        var id = ReleaseManager.InsertRelease(t, new Release
        {
            Name = name, State = SuiteStates.Published, ReportTemplate = Release.StandardTemplate,
            Notes = "The practice's own test suites and test report templates, built into Olympus.",
            CreatedDate = SeedDate, CreatedBy = SuiteSeeder.SystemUser, PublishedDate = SeedDate, PublishedBy = SuiteSeeder.SystemUser
        }, FreeUid(t, "Releases", SyncStore.Seeded("Releases", name)));
        foreach (var item in items)
            ReleaseManager.InsertItem(t, new ReleaseItem { ReleaseId = id, Modality = item.Modality, SuiteVersionId = item.SuiteVersionId, TemplateVersionID = item.TemplateVersionID });
        var withTemplates = items.Count(i => i.TemplateVersionID is not null);
        AuditTrail.Record(t, "Release", Id(id), "Published", null, null,
            $"{name}: {items.Count.ToString(CultureInfo.InvariantCulture)} suite versions, {withTemplates.ToString(CultureInfo.InvariantCulture)} with a practice report template",
            now, SuiteSeeder.SystemUser);
        return id;
    }

    /// <summary>The computed Uid, or null (the trigger then gives the row a random one) when another row already has it.</summary>
    private static string? FreeUid(SqliteTransaction t, string table, string uid) =>
        Db.ScalarLong(t, $"SELECT COUNT(*) FROM {table} WHERE Uid = $u", ("$u", uid)) == 0 ? uid : null;

    private static string Id(int id) => id.ToString(CultureInfo.InvariantCulture);

    // ------------------------------------------------------------------ what to write

    private sealed record PlannedTemplate(string File, string Name, string Scope, string? Description, string Json, string ContentHash,
        string ChangeNote, string Source, bool FitsRelease);

    private sealed record PlannedSuite(PracticeSuiteFile File, string Name, string? Description, string Json, string ContentHash, string ChangeNote,
        string Source, List<PlannedTemplate> Templates);

    /// <summary>Every practice file read and checked, and the template pictures stored, before the transaction opens.</summary>
    private sealed class Plan
    {
        public List<PlannedSuite> Suites { get; } = new();

        public static Plan Build()
        {
            var plan = new Plan();
            foreach (var file in Files)
            {
                var read = SuiteJson.ReadFile(ReadResource(file.SuiteFile));
                if (!read.Result.Ok)
                    throw new InvalidOperationException($"The built-in practice suite {file.SuiteFile} can't be read: " +
                                                        string.Join("; ", read.Result.Errors.Select(e => $"{e.Path} {e.Message}")));
                if (Modalities.Normalize(read.Result.Modality) != file.Modality)
                    throw new InvalidOperationException($"The built-in practice suite {file.SuiteFile} is for {read.Result.Modality}, not {file.Modality}.");
                var definition = read.Result.Definition!;
                if (read.Images.Count > 0)
                {
                    var images = SuiteJson.PrepareImages(definition, read.Images, bytes => StepImages.AddStoredAsync(bytes, System.Threading.CancellationToken.None).GetAwaiter().GetResult());
                    if (!images.Ok) throw new InvalidOperationException($"{file.SuiteFile}: {string.Join("; ", images.Errors)}");
                }

                var problems = SuiteValidator.Validate(definition, null, null, file.Modality, null, StepImages.Exists, forPublish: true);
                if (problems.FirstOrDefault(p => p.IsError) is { } error)
                    throw new InvalidOperationException($"The built-in practice suite {file.SuiteFile} has a problem: {error.Code} {error.Message}");

                var json = definition.ToJson();
                var source = $"Built-in practice suite ({file.SuiteFile})";
                var suite = new PlannedSuite(file, string.IsNullOrWhiteSpace(read.Result.SuiteName) ? file.Modality : read.Result.SuiteName!.Trim(),
                    read.Result.SuiteDescription, json, SuiteJson.ComputeHash(SuiteJson.CanonicalOfStored(json)),
                    ChangeNoteFrom(read.Result.ChangeNote, "suite", file.SuiteFile), source, new List<PlannedTemplate>());
                foreach (var templateFile in file.TemplateFiles) suite.Templates.Add(ReadTemplate(templateFile, file, definition));
                plan.Suites.Add(suite);
            }

            return plan;
        }

        private static PlannedTemplate ReadTemplate(string templateFile, PracticeSuiteFile suiteFile, SuiteDefinition definition)
        {
            var read = TemplateExchange.Read(ReadResource(templateFile));
            if (!read.Ok)
                throw new InvalidOperationException($"The built-in practice template {templateFile} can't be read: " +
                                                    string.Join("; ", read.Errors.Select(e => $"{e.Path} {e.Message}")));
            var layout = read.Layout!;
            var images = TemplateExchange.PrepareImages(layout, read.Images, ReportTemplateManager.StoreTemplateImage);
            if (!images.Ok) throw new InvalidOperationException($"{templateFile}: {string.Join("; ", images.Errors)}");
            var problems = TemplateValidator.Validate(layout, read.Scope, null, new TemplateChecks(ImageExists: ReportTemplateManager.TemplateImageExists));
            if (problems.FirstOrDefault(p => p.Severity == ProblemSeverity.Error) is { } error)
                throw new InvalidOperationException($"The built-in practice template {templateFile} has a problem: {error.Text}");

            var fits = ReleaseManager.TemplateFitProblems(suiteFile.Modality, definition, $"the {suiteFile.Modality} practice suite", read.Name, read.Scope, layout);
            if (fits.Count > 0)
                LogService.Info($"{templateFile} is published but not put in the release: {fits[0]}");
            return new PlannedTemplate(templateFile, read.Name, read.Scope, read.Description, LayoutJson.Write(layout),
                LayoutJson.ComputeHash(LayoutJson.Canonical(layout)), ChangeNoteFrom(read.ChangeNote, "report template", templateFile),
                $"Built-in practice report template ({templateFile})", fits.Count == 0);
        }

        /// <summary>"Practice suite from the practice's CT templates (…)." from the file's own "From the practice's CT templates (…).".</summary>
        private static string ChangeNoteFrom(string? fileNote, string kind, string file)
        {
            var note = fileNote?.Trim();
            if (string.IsNullOrEmpty(note)) return $"Practice {kind} from {file}.";
            return note.StartsWith("From ", StringComparison.Ordinal) ? $"Practice {kind} from {note[5..]}" : $"Practice {kind}: {note}";
        }
    }

    private static readonly ContentImageStore StepImages = new("TestSuites/images");
}
