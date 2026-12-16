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
/// <param name="TemplateFiles">
/// Its report template files. The first that fits the base suite is the release item's default template; a file named in
/// <paramref name="Makes"/> is also the item's make template for that make (it must fit the suite with that make's layer); the others are
/// published for the user to choose.
/// </param>
/// <param name="Makes">Template file → make, for the files that are a make's own template (matched by brand, as the suite's make layers).</param>
public sealed record PracticeSuiteFile(string Modality, string SuiteFile, IReadOnlyList<string> TemplateFiles, IReadOnlyDictionary<string, string>? Makes = null)
{
    /// <summary>The make whose template <paramref name="templateFile"/> is, or null.</summary>
    public string? MakeOf(string templateFile) => Makes is not null && Makes.TryGetValue(templateFile, out var make) ? make : null;
}

/// <summary>
/// The practice defaults: the practice suites and their report templates (<c>PracticeSuites/</c>) are built into Olympus. They belong to
/// one practice, so a new database does not get them (D380, <see cref="SuiteSeeder.GetsBuiltIns"/>). Once per other
/// database, after the suite seed, this step adds each practice suite as a new published version of its modality's suite (every
/// earlier version is kept), publishes the report templates, and creates the published release "Practice defaults" and makes it the
/// practice default; each release item names its default template and its make templates (D141). Release pins are not touched. It runs
/// in one transaction behind the marker <c>PracticeDefaultsCompleted</c>, is idempotent (a suite or template version with the same content
/// hash is reused, not duplicated) and never throws: a failure rolls back, is stored in <c>PracticeDefaultsLastError</c> for the suite seed
/// banner, and the next start (or Try Again) retries. An existing database is backed up first (<see cref="TryBackupBeforeUpgrade"/>).
/// <para>
/// A database that got the practice defaults before make templates existed (2.16.0) gets them once (marker
/// <c>PracticeMakeTemplatesCompleted</c>, same transaction, backup and retry rules). A published release never changes, so the step
/// publishes a new release with the same suite versions and default templates plus the make templates ("Practice defaults 2") and makes it the
/// practice default only when the default is still the built-in practice defaults release unchanged; when an administrator chose another
/// default, the new release is published for them to choose and the default is left alone.
/// </para>
/// <para>
/// A database that got the practice defaults before the X-ray suites' one shot table gets it once (marker
/// <c>PracticeShotTableCompleted</c>, same transaction, backup and retry rules). The step reads every practice file again; a suite or
/// template version with the same content hash is reused, so only the X-ray (Room and Portable) suites and their report templates become
/// new published versions (every earlier version is kept, and a test session keeps the suite and template version it was started on).
/// A published release never changes, so the step publishes a new release with the new versions ("Practice defaults 3") and makes it the
/// practice default only when the default is a release this step wrote (created by the system user as "Practice defaults…"); when an
/// administrator chose another default, the new release is published for them to choose and the default is left alone. The make
/// templates step uses the same check, since the files it reads are the current ones.
/// </para>
/// <para>
/// A database that got the practice defaults before the report layout fixes of 2.55.1 gets them once the same way (marker
/// <c>PracticeReportLayoutCompleted</c>): the changed suites (fluoroscopy) and report templates become new published versions in a new
/// release, which becomes the practice default under the same rule. The fifth step (marker <c>PracticeReportLeftoversCompleted</c>, 2.56.1:
/// stereotactic readings at their decimals, the fluoroscopy notification gauges and body outline, NM results by detector column) does the same.
/// </para>
/// </summary>
public static class PracticeDefaults
{
    public const string ReleaseName = "Practice defaults";

    /// <summary>The marker value of a database that started without the built-in suites and templates (D380): no step ever runs on it.</summary>
    internal const string NotShipped = "none";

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
            new[] { "mammography.olympus-template.json", "mammography-siemens.olympus-template.json", "mammography-ge.olympus-template.json" },
            new Dictionary<string, string> { ["mammography-siemens.olympus-template.json"] = "Siemens", ["mammography-ge.olympus-template.json"] = "GE" }),
        new PracticeSuiteFile(Modalities.MammoStereotactic, "stereo.olympus-suite.json", new[] { "stereo.olympus-template.json" }),
        new PracticeSuiteFile(Modalities.MammoMonitor, "mammography-monitor.olympus-suite.json",
            new[] { "mammography-monitor.olympus-template.json", "mammography-monitor-oversight.olympus-template.json" }),
        new PracticeSuiteFile(Modalities.NMGammaCamera, "nm-gamma-camera.olympus-suite.json", new[] { "nm-gamma-camera.olympus-template.json" }),
        new PracticeSuiteFile(Modalities.NMPET, "nm-pet.olympus-suite.json", new[] { "nm-pet.olympus-template.json" }),
        new PracticeSuiteFile(Modalities.XRayCabinet, "xray-cabinet.olympus-suite.json", new[] { "xray-cabinet.olympus-template.json" }),
        new PracticeSuiteFile(Modalities.DentalIntraoral, "dental-intraoral.olympus-suite.json", new[] { "dental-intraoral.olympus-template.json" }),
        new PracticeSuiteFile(Modalities.DentalPanoramic, "dental-panoramic.olympus-suite.json", new[] { "dental-panoramic.olympus-template.json" }),
        new PracticeSuiteFile(Modalities.DentalCBCT, "dental-cbct.olympus-suite.json", new[] { "dental-cbct.olympus-template.json" }),
        new PracticeSuiteFile(Modalities.DEXA, "dexa.olympus-suite.json", new[] { "dexa-ge.olympus-template.json", "dexa-hologic.olympus-template.json" },
            new Dictionary<string, string> { ["dexa-ge.olympus-template.json"] = "GE", ["dexa-hologic.olympus-template.json"] = "Hologic" })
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
    /// True when this database already went through the suite seed and the practice defaults, or their make templates, haven't been
    /// written yet: an existing installation that is about to be upgraded (a new database gets them in the same start as its seed, with
    /// nothing to protect).
    /// </summary>
    public static bool Pending()
    {
        if (!Enabled || !File.Exists(GlobalConfig.currentDBPath)) return false;
        using var connection = Db.Open();
        return AppSettings.Get(connection, AppSettings.SuiteSeedCompleted) is not null && Step(connection) is not null;
    }

    /// <summary>
    /// What is left to write on this database: "defaults" (everything), "make templates" (only the make templates), "shot table" (the
    /// X-ray suites' one shot table), "report layout" (the report layout fixes of 2.55.1), "report leftovers" (those of 2.56.1), or null. Every step publishes the current files, so a later marker is set with an earlier step.
    /// </summary>
    private static string? Step(SqliteConnection connection) =>
        AppSettings.Get(connection, AppSettings.PracticeDefaultsCompleted) == NotShipped ? null
        : AppSettings.Get(connection, AppSettings.PracticeDefaultsCompleted) is null ? "defaults"
        : AppSettings.Get(connection, AppSettings.PracticeMakeTemplatesCompleted) is null ? "make templates"
        : AppSettings.Get(connection, AppSettings.PracticeShotTableCompleted) is null ? "shot table"
        : AppSettings.Get(connection, AppSettings.PracticeReportLayoutCompleted) is null ? "report layout"
        : AppSettings.Get(connection, AppSettings.PracticeReportLeftoversCompleted) is null ? "report leftovers"
        : null;

    /// <summary>
    /// Takes the copy that protects an existing database before the practice defaults change it, or reuses the one already taken for this
    /// pending step (a before-upgrade copy that has the suite seed and is waiting for the same step as the live database). Returns false (logged as <c>[ERROR]</c>)
    /// when the backup fails: the step is then postponed for this run (<see cref="PostponedReason"/>) and testing goes on with the
    /// current release.
    /// </summary>
    public static bool TryBackupBeforeUpgrade(DateTime now)
    {
        try
        {
            string? pending;
            using (var live = Db.Open()) pending = Step(live);
            if (SuiteSeeder.FindBeforeUpgradeCopy(copy => IsCopyBefore(copy, pending)) is { } existing)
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

    /// <summary>
    /// True when the copy was taken before the step the live database is waiting for: it has the suite seed and is waiting for the same
    /// step (a copy from before the practice defaults does not protect a later make templates step: it lacks what was entered since).
    /// </summary>
    private static bool IsCopyBefore(SqliteConnection copy, string? pending) =>
        pending is not null && AppSettings.Get(copy, AppSettings.SuiteSeedCompleted) is not null && Step(copy) == pending;

    // ------------------------------------------------------------------ the step

    /// <summary>
    /// Writes the practice defaults once, or only their make templates on a database that already has the practice defaults (see the class
    /// summary). Called by <see cref="SuiteSeeder.Run"/> after the suite seed, with the suite tables in place. Never throws.
    /// </summary>
    internal static SeedResult Run(SqliteConnection connection)
    {
        if (!Enabled) return LastResult = new SeedResult(SeedOutcome.AlreadySeeded);
        if (PostponedReason is not null) return LastResult = new SeedResult(SeedOutcome.Postponed, PostponedReason);
        try
        {
            var step = Step(connection);
            if (step is null) return LastResult = new SeedResult(SeedOutcome.AlreadySeeded);

            var plan = Plan.Build();   // reads and checks every file and stores the template pictures, before the transaction opens
            string releaseName;
            using (var transaction = Db.BeginWrite(connection))
            {
                releaseName = step switch
                {
                    "defaults" => Apply(transaction, plan, DateTime.UtcNow),
                    "make templates" => Republish(transaction, plan, DateTime.UtcNow, MakeTemplatesNotes),
                    "shot table" => Republish(transaction, plan, DateTime.UtcNow, ShotTableNotes),
                    "report layout" => Republish(transaction, plan, DateTime.UtcNow, ReportLayoutNotes),
                    _ => Republish(transaction, plan, DateTime.UtcNow, ReportLeftoversNotes)
                };
                transaction.Commit();
            }

            var makeTemplates = plan.Suites.Sum(s => s.Templates.Count(t => t.FitsMake)).ToString(CultureInfo.InvariantCulture);
            LogService.Info(step switch
            {
                "defaults" => $"Practice defaults set up: {plan.Suites.Count.ToString(CultureInfo.InvariantCulture)} practice suites, " +
                              $"{plan.Suites.Sum(s => s.Templates.Count).ToString(CultureInfo.InvariantCulture)} report templates ({makeTemplates} for specific makes), release '{releaseName}'",
                "make templates" => $"Practice defaults' make templates added: {makeTemplates} templates for specific makes, release '{releaseName}'",
                "shot table" => $"Practice defaults' X-ray shot table added: the X-ray suites and report templates are published again, release '{releaseName}'",
                "report layout" => $"Practice defaults' report layout fixes added: the changed suites and report templates are published again, release '{releaseName}'",
                _ => $"Practice defaults' remaining report layout fixes added: the changed suites and report templates are published again, release '{releaseName}'"
            });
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

    /// <summary>The practice defaults on a database that has none: versions, templates, the release as practice default, both markers. Returns the release's name.</summary>
    private static string Apply(SqliteTransaction t, Plan plan, DateTime now)
    {
        var items = Items(t, plan, now);

        // A modality with no practice suite keeps the item it has in the current practice default, so nothing loses its suite.
        var before = AppSettings.Get(t, AppSettings.DefaultReleaseId);
        if (int.TryParse(before, NumberStyles.Integer, CultureInfo.InvariantCulture, out var previousDefault))
            foreach (var old in ReleaseManager.GetItems(t, previousDefault))
                if (items.All(i => i.Modality != old.Modality))
                    items.Add(old);

        var (releaseId, name) = ReleaseFor(t, items, now, Notes);
        SetDefault(t, before, releaseId, now);
        Complete(t, now, defaults: true);
        return name;
    }

    /// <summary>
    /// The current practice files on a database that already has the practice defaults (written before make templates, or before the
    /// X-ray shot table): a version with the same content hash is reused, a changed file becomes a new published version, and a published
    /// release is never changed, so a new release with the practice items is published (or an identical one reused). It becomes the practice
    /// default only when the default is a release the practice defaults wrote (<see cref="IsBuiltInDefault"/>). Returns the release's name.
    /// </summary>
    private static string Republish(SqliteTransaction t, Plan plan, DateTime now, string notes)
    {
        var items = Items(t, plan, now);
        var before = AppSettings.Get(t, AppSettings.DefaultReleaseId);
        var defaultIsBuiltIn = IsBuiltInDefault(t, before);
        var (releaseId, name) = ReleaseFor(t, items, now, notes);
        if (defaultIsBuiltIn) SetDefault(t, before, releaseId, now);
        else LogService.Info($"The practice default is not the built-in practice defaults release, so it was left alone; '{name}' is published for an administrator to choose");
        Complete(t, now, defaults: false);
        return name;
    }

    /// <summary>
    /// True when the release is one the practice defaults wrote (created by the system user, named "Practice defaults" and a number)
    /// and Olympus itself made it the default: the newest audit row of the practice default names this release and the system user.
    /// An administrator who chose a default, even the built-in release again, is never moved.
    /// </summary>
    private static bool IsBuiltInDefault(SqliteTransaction t, string? releaseId) =>
        int.TryParse(releaseId, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id)
        && Db.Query(t, "SELECT Name, CreatedBy FROM Releases WHERE ID = $i", r => (Name: r.GetString(0), CreatedBy: r.IsDBNull(1) ? null : r.GetString(1)), ("$i", id))
            .Any(r => r.CreatedBy == SuiteSeeder.SystemUser && r.Name.StartsWith(ReleaseName, StringComparison.Ordinal))
        && Db.Query(t, "SELECT UserName, NewValue FROM AuditLog WHERE Entity = 'PracticeDefaultRelease' AND Field = 'ReleaseID' ORDER BY ID DESC LIMIT 1",
                r => (User: r.GetString(0), Value: r.IsDBNull(1) ? null : r.GetString(1)))
            .Any(r => r.User == SuiteSeeder.SystemUser && r.Value == releaseId);

    private const string Notes = "The practice's own test suites and test report templates, built into Olympus.";

    private const string ShotTableNotes = "The practice's own test suites and test report templates, built into Olympus, with the templates for specific " +
                                           "makes. The X-ray (Room and Portable) data entry is one table of shots: the kVp, time, exposure and HVL of an exposure are entered on one row.";

    private const string ReportLayoutNotes = "The practice's own test suites and test report templates, built into Olympus, with the templates for " +
                                             "specific makes. The reports follow the practice's Excel pages more closely: Pass Criteria and per-row Pass / Fail " +
                                             "columns, one block per ultrasound transducer, merged cells, and N/A for a test not performed.";

    private const string ReportLeftoversNotes = "The practice's own test suites and test report templates, built into Olympus, with the templates for " +
                                                "specific makes. Stereotactic readings print at their decimals, the fluoroscopy notification values are gauges with the " +
                                                "body outline beside the rate chart, and the NM results print a metric per row and a detector per column, as in the Excel.";

    private const string MakeTemplatesNotes = "The practice's own test suites and test report templates, built into Olympus, with the templates " +
                                              "for specific makes: Siemens and GE mammography units and GE and Hologic DEXA units get their own test report.";

    /// <summary>Every practice suite's item: its suite version, its default template (the first that fits the base suite) and its make templates.</summary>
    private static List<ReleaseItem> Items(SqliteTransaction t, Plan plan, DateTime now)
    {
        var items = new List<ReleaseItem>();
        foreach (var suite in plan.Suites)
        {
            var item = new ReleaseItem { Modality = suite.File.Modality, SuiteVersionId = SuiteVersionFor(t, suite, now) };
            foreach (var template in suite.Templates)
            {
                var templateVersionId = TemplateVersionFor(t, template, now);
                if (template.FitsRelease && item.TemplateVersionID is null) item.TemplateVersionID = templateVersionId;
                if (template.FitsMake) item.MakeTemplates.Add(new ReleaseMakeTemplate(template.Make!, templateVersionId));
            }

            items.Add(item);
        }

        return items;
    }

    private static void SetDefault(SqliteTransaction t, string? before, int releaseId, DateTime now)
    {
        if (before == Id(releaseId)) return;
        AppSettings.Set(t, AppSettings.DefaultReleaseId, Id(releaseId));
        AuditTrail.Record(t, "PracticeDefaultRelease", "default", AuditTrail.Changed, "ReleaseID", before, Id(releaseId), now, SuiteSeeder.SystemUser);
    }

    /// <summary>Clears the last error and sets the markers of the steps this one covers (the files it wrote are the current ones, so every later step is done too).</summary>
    private static void Complete(SqliteTransaction t, DateTime now, bool defaults)
    {
        var stamp = now.ToString("O", CultureInfo.InvariantCulture);
        AppSettings.Remove(t, AppSettings.PracticeDefaultsLastError);
        if (defaults) AppSettings.Set(t, AppSettings.PracticeDefaultsCompleted, stamp);
        foreach (var marker in new[] { AppSettings.PracticeMakeTemplatesCompleted, AppSettings.PracticeShotTableCompleted, AppSettings.PracticeReportLayoutCompleted,
                     AppSettings.PracticeReportLeftoversCompleted })
            if (defaults || AppSettings.Get(t, marker) is null) AppSettings.Set(t, marker, stamp);
    }

    /// <summary>Writes every marker as <see cref="NotShipped"/>: this database never gets the practice defaults or a later step of them.</summary>
    internal static void MarkNotShipped(SqliteTransaction t)
    {
        foreach (var marker in new[] { AppSettings.PracticeDefaultsCompleted, AppSettings.PracticeMakeTemplatesCompleted, AppSettings.PracticeShotTableCompleted,
                     AppSettings.PracticeReportLayoutCompleted, AppSettings.PracticeReportLeftoversCompleted })
            AppSettings.Set(t, marker, NotShipped);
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

    /// <summary>What a release's items hold, for comparing two releases: per modality the suite version, the default template and (with makes) the make templates.</summary>
    private static string Key(IEnumerable<ReleaseItem> list, bool withMakes = true) => string.Join("|", list.OrderBy(i => i.Modality, StringComparer.Ordinal)
        .Select(i => $"{i.Modality}={i.SuiteVersionId.ToString(CultureInfo.InvariantCulture)}/{i.TemplateVersionID?.ToString(CultureInfo.InvariantCulture)}" +
                     (withMakes ? string.Concat(i.MakeTemplates.OrderBy(m => m.Make, StringComparer.OrdinalIgnoreCase)
                         .Select(m => $";{MakeNames.Brand(m.Make).ToUpperInvariant()}:{m.TemplateVersionID.ToString(CultureInfo.InvariantCulture)}")) : string.Empty)));

    /// <summary>The published release with exactly these items (one an administrator already made), or a new "Practice defaults" release.</summary>
    private static (int Id, string Name) ReleaseFor(SqliteTransaction t, List<ReleaseItem> items, DateTime now, string notes)
    {
        var wanted = Key(items);
        foreach (var (releaseId, releaseName) in Db.Query(t, "SELECT ID, Name FROM Releases WHERE State = $s ORDER BY ID", r => (r.GetInt32(0), r.GetString(1)), ("$s", SuiteStates.Published)))
            if (Key(ReleaseManager.GetItems(t, releaseId)) == wanted) return (releaseId, releaseName);

        var name = ReleaseName;
        for (var n = 2; Db.ScalarLong(t, "SELECT COUNT(*) FROM Releases WHERE Name = $n COLLATE NOCASE", ("$n", name)) > 0; n++)
            name = $"{ReleaseName} {n.ToString(CultureInfo.InvariantCulture)}";
        var id = ReleaseManager.InsertRelease(t, new Release
        {
            Name = name, State = SuiteStates.Published, ReportTemplate = Release.StandardTemplate,
            Notes = notes,
            CreatedDate = SeedDate, CreatedBy = SuiteSeeder.SystemUser, PublishedDate = SeedDate, PublishedBy = SuiteSeeder.SystemUser
        }, FreeUid(t, "Releases", SyncStore.Seeded("Releases", name)));
        foreach (var item in items)
            ReleaseManager.InsertItem(t, new ReleaseItem
            {
                ReleaseId = id, Modality = item.Modality, SuiteVersionId = item.SuiteVersionId, TemplateVersionID = item.TemplateVersionID,
                MakeTemplates = item.MakeTemplates.ToList()
            });
        var withTemplates = items.Count(i => i.TemplateVersionID is not null);
        var makeTemplates = items.SelectMany(i => i.MakeTemplates.Select(m => $"{i.Modality} {m.Make}")).ToList();
        AuditTrail.Record(t, "Release", Id(id), "Published", null, null,
            $"{name}: {items.Count.ToString(CultureInfo.InvariantCulture)} suite versions, {withTemplates.ToString(CultureInfo.InvariantCulture)} with a practice report template" +
            (makeTemplates.Count == 0 ? string.Empty : "; templates for specific makes: " + string.Join(", ", makeTemplates)),
            now, SuiteSeeder.SystemUser);
        return (id, name);
    }

    /// <summary>The computed Uid, or null (the trigger then gives the row a random one) when another row already has it.</summary>
    private static string? FreeUid(SqliteTransaction t, string table, string uid) =>
        Db.ScalarLong(t, $"SELECT COUNT(*) FROM {table} WHERE Uid = $u", ("$u", uid)) == 0 ? uid : null;

    private static string Id(int id) => id.ToString(CultureInfo.InvariantCulture);

    // ------------------------------------------------------------------ what to write

    /// <param name="FitsRelease">True when it fits the base suite (a candidate for the item's default template).</param>
    /// <param name="Make">The make it is the template of, or null.</param>
    /// <param name="FitsMake">True when it is a make's template and fits the suite with that make's layer (the item's make template).</param>
    private sealed record PlannedTemplate(string File, string Name, string Scope, string? Description, string Json, string ContentHash,
        string ChangeNote, string Source, bool FitsRelease, string? Make, bool FitsMake);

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

            var suiteName = $"the {suiteFile.Modality} practice suite";
            var fits = ReleaseManager.TemplateFitProblems(suiteFile.Modality, definition, suiteName, read.Name, read.Scope, layout);
            var make = suiteFile.MakeOf(templateFile);
            var makeFits = make is null ? null : ReleaseManager.TemplateFitProblems(suiteFile.Modality, definition, suiteName, read.Name, read.Scope, layout, make);
            if (makeFits is { Count: > 0 })
                LogService.Warn($"{templateFile} is published but is not the {make} template of the release: {makeFits[0]}");
            else if (make is null && fits.Count > 0)
                LogService.Info($"{templateFile} is published but not put in the release: {fits[0]}");
            return new PlannedTemplate(templateFile, read.Name, read.Scope, read.Description, LayoutJson.Write(layout),
                LayoutJson.ComputeHash(LayoutJson.Canonical(layout)), ChangeNoteFrom(read.ChangeNote, "report template", templateFile),
                $"Built-in practice report template ({templateFile})", fits.Count == 0, make, makeFits is { Count: 0 });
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
