using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Suites.Practice;
using static Olympus_2.Tests.Suites.SuiteTestHelpers;

namespace Olympus_2.Tests.Suites;

/// <summary>
/// The built-in practice defaults: the practice suites and report templates written into a new database and, once, into an existing
/// one (new suite versions, templates, the "Practice defaults" release as practice default), idempotent, deduplicated by content hash,
/// rolled back on failure.
/// </summary>
public class PracticeDefaultsTests
{
    private static readonly DateTime Now = new(2026, 11, 30, 10, 0, 0);

    /// <summary>Turns the practice defaults on for one test (they are off in the test run); dispose to turn them off again.</summary>
    private sealed class On : IDisposable
    {
        public On() { PracticeDefaults.Enabled = true; PracticeDefaults.ResetState(); }
        public void Dispose() { PracticeDefaults.Enabled = false; PracticeDefaults.ResetState(); }
    }

    private static void SignInAdmin(TestDatabase db)
    {
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
    }

    private static Release PracticeRelease() => ReleaseManager.GetReleases().Single(r => r.Name == PracticeDefaults.ReleaseName);

    // ------------------------------------------------------------------ the shipped files

    [Fact]
    public void Every_practice_suite_and_template_file_ships_and_every_modality_has_a_practice_suite()
    {
        var onDisk = Directory.GetFiles(PracticeHarness.Folder(""), "*.olympus-*.json", SearchOption.AllDirectories)
            .Select(p => Path.GetFileName(p)).OrderBy(f => f, StringComparer.Ordinal).ToList();
        var listed = PracticeDefaults.Files.SelectMany(f => f.TemplateFiles.Prepend(f.SuiteFile)).OrderBy(f => f, StringComparer.Ordinal).ToList();
        Assert.Equal(onDisk, listed);
        foreach (var file in listed) Assert.Equal(File.ReadAllBytes(Directory.GetFiles(PracticeHarness.Folder(""), file, SearchOption.AllDirectories).Single()),
            PracticeDefaults.ReadResource(file));
        Assert.Equal(Modalities.All, PracticeDefaults.Files.Select(f => f.Modality));
    }

    // ------------------------------------------------------------------ a new database

    [Fact]
    public void A_new_database_gets_the_practice_suites_their_templates_and_the_practice_defaults_release_as_default()
    {
        using var on = new On();
        using var db = TestDatabase.Create(includeSuites: true, fromEmpty: true);

        Assert.Equal(SeedOutcome.Seeded, PracticeDefaults.LastResult!.Outcome);
        Assert.NotNull(AppSettings.Get(AppSettings.PracticeDefaultsCompleted));
        var release = PracticeRelease();
        Assert.Equal(SuiteStates.Published, release.State);
        Assert.Equal(release.Id, ReleaseManager.DefaultRelease()!.Id);
        var items = ReleaseManager.GetItems(release.Id);
        Assert.Equal(Modalities.All.OrderBy(m => m, StringComparer.Ordinal), items.Select(i => i.Modality).OrderBy(m => m, StringComparer.Ordinal));
        foreach (var item in items)
        {
            var version = SuiteManager.GetVersion(item.SuiteVersionId)!;
            Assert.Equal(SuiteStates.Published, version.State);
            Assert.Equal(2, version.VersionNumber);                                 // version 1 is the sample protocol, kept as history
            Assert.StartsWith("Practice suite from ", version.ChangeNote);
            Assert.StartsWith("Built-in practice suite (", version.Source);
            Assert.True(SuiteManager.VerifyHash(version), item.Modality);
        }

        // The old sample protocols stay as history in "Imported protocols", which is no longer the default.
        var imported = ReleaseManager.GetReleases().Single(r => r.Name == SuiteSeeder.ImportedReleaseName);
        Assert.Equal(SuiteStates.Published, imported.State);
        Assert.NotEqual(imported.Id, release.Id);

        // Every practice template is published; the release carries the one that fits each base suite.
        var templateFiles = PracticeDefaults.Files.Sum(f => f.TemplateFiles.Count);
        Assert.Equal(templateFiles, Scalar(db, "SELECT COUNT(*) FROM ReportTemplateVersions WHERE State = 'Published' AND Source LIKE 'Built-in practice report template%'"));
        Assert.Equal("Mammography", ReportTemplateManager.GetTemplate(ReportTemplateManager.GetVersion(
            items.Single(i => i.Modality == Modalities.MammoRoom).TemplateVersionID!.Value)!.TemplateId)!.Name);
        Assert.NotNull(ReportTemplateManager.GetTemplateByName("Mammography (Siemens)"));
        Assert.NotNull(ReportTemplateManager.GetTemplateByName("DEXA (Hologic)"));
        foreach (var file in PracticeDefaults.Files.Where(f => f.Modality != Modalities.DEXA))
            Assert.True(items.Single(i => i.Modality == file.Modality).TemplateVersionID is not null, file.Modality);
        // The DEXA base suite has only the generic tests; both DEXA templates name a make layer's pages, so neither is the default (R603).
        Assert.Null(items.Single(i => i.Modality == Modalities.DEXA).TemplateVersionID);

        // Make templates (D141): each make's own template, checked against that make's layer.
        Assert.NotNull(AppSettings.Get(AppSettings.PracticeMakeTemplatesCompleted));
        Assert.NotNull(AppSettings.Get(AppSettings.PracticeShotTableCompleted));
        Assert.Equal(new[] { "GE=Mammography (GE)", "Siemens=Mammography (Siemens)" }, MakeTemplates(items, Modalities.MammoRoom));
        Assert.Equal(new[] { "GE=DEXA (GE)", "Hologic=DEXA (Hologic)" }, MakeTemplates(items, Modalities.DEXA));
        Assert.Equal(4, items.Sum(i => i.MakeTemplates.Count));   // the monitor Oversight template is a visit type, not a make: published only
    }

    private static string[] MakeTemplates(List<ReleaseItem> items, string modality) =>
        items.Single(i => i.Modality == modality).MakeTemplates
            .Select(m => $"{m.Make}={TemplateName(m.TemplateVersionID)}").OrderBy(s => s, StringComparer.Ordinal).ToArray();

    private static string? TemplateName(int? templateVersionId) =>
        templateVersionId is { } id ? ReportTemplateManager.GetTemplate(ReportTemplateManager.GetVersion(id)!.TemplateId)!.Name : null;

    [Theory]
    [InlineData(Modalities.MammoRoom, "GE HealthCare", "Mammography (GE)")]
    [InlineData(Modalities.MammoRoom, "Siemens Healthineers", "Mammography (Siemens)")]
    [InlineData(Modalities.MammoRoom, "Hologic", "Mammography")]
    [InlineData(Modalities.MammoRoom, "Fujifilm", "Mammography")]
    [InlineData(Modalities.DEXA, "GE Medical Systems", "DEXA (GE)")]
    [InlineData(Modalities.DEXA, "Hologic", "DEXA (Hologic)")]
    [InlineData(Modalities.DEXA, "Norland", null)]
    public void A_unit_gets_its_makes_practice_template_and_any_other_make_the_default(string modality, string make, string? template)
    {
        using var on = new On();
        using var db = TestDatabase.Create(includeSuites: true);

        var result = ReleaseManager.ResolveFor((int?)null, new Units { Modality = modality, Make = make, Model = "Any" });

        Assert.True(result.IsTestable, result.DisabledReason);
        Assert.Equal(template, TemplateName(result.Assignment!.TemplateVersionID));
    }

    [Fact]
    public void The_practice_defaults_release_would_pass_the_release_publish_check()
    {
        using var on = new On();
        using var db = TestDatabase.Create(includeSuites: true);
        SignInAdmin(db);

        var copy = ReleaseManager.CreateDraftRelease("Check", null, PracticeRelease().Id);
        var result = ReleaseManager.PublishRelease(copy.Id);

        Assert.True(result.Published, string.Join("\n", result.Problems));
    }

    [Fact]
    public void A_unit_is_tested_with_the_practice_suite_and_its_report_template()
    {
        using var on = new On();
        using var db = TestDatabase.Create(includeSuites: true);
        var (_, unit) = db.AddSiteAndUnit();

        var result = ReleaseManager.ResolveFor((int?)null, unit);

        Assert.True(result.IsTestable, result.DisabledReason);
        Assert.Equal(PracticeRelease().Id, result.Assignment!.Release!.Id);
        Assert.Equal(2, result.Assignment.SuiteVersion.VersionNumber);
        Assert.Equal("Radiographic", ReportTemplateManager.GetTemplate(ReportTemplateManager.GetVersion(result.Assignment.TemplateVersionID!.Value)!.TemplateId)!.Name);
    }

    // ------------------------------------------------------------------ an existing database

    [Fact]
    public void An_existing_database_gets_new_versions_keeps_the_old_ones_and_the_pins_and_a_second_run_changes_nothing()
    {
        using var db = TestDatabase.Create(includeSuites: true);                  // seeded by an earlier version: no practice defaults
        SignInAdmin(db);
        var imported = ReleaseManager.DefaultRelease()!;
        var admin = GlobalConfig.currentUser!.UserId!.Value;
        ReleaseManager.SetPin(admin, imported.Id);
        var before = Rows(db);
        GlobalConfig.currentUser = null;

        using var on = new On();
        DatabaseSchema.EnsureCreated(includeSuites: true);                        // the next start

        Assert.Equal(SeedOutcome.Seeded, PracticeDefaults.LastResult!.Outcome);
        Assert.Equal(PracticeRelease().Id, ReleaseManager.DefaultRelease()!.Id);
        Assert.Equal(imported.Id, ReleaseManager.GetPin(admin)!.ReleaseId);       // a pin is the user's choice: not touched
        Assert.Equal(SuiteStates.Published, ReleaseManager.GetRelease(imported.Id)!.State);
        var after = Rows(db);
        foreach (var row in before) Assert.Contains(row, after);                   // every old version unchanged (state, hash, definition)
        Assert.Equal(2 * Modalities.All.Length, Scalar(db, "SELECT COUNT(*) FROM TestSuiteVersions"));
        Assert.Equal(Modalities.All.Length, Scalar(db, "SELECT COUNT(*) FROM AuditLog WHERE Entity = 'TestSuiteVersion' AND Action = 'Published' AND NewValue LIKE 'Practice suite from %'"));
        Assert.Equal(1, Scalar(db, "SELECT COUNT(*) FROM AuditLog WHERE Entity = 'PracticeDefaultRelease' AND OldValue = '" + imported.Id + "'"));

        var counts = (Scalar(db, "SELECT COUNT(*) FROM TestSuiteVersions"), Scalar(db, "SELECT COUNT(*) FROM ReportTemplateVersions"),
            Scalar(db, "SELECT COUNT(*) FROM Releases"), Scalar(db, "SELECT COUNT(*) FROM AuditLog"));
        DatabaseSchema.EnsureCreated(includeSuites: true);                        // and the start after that
        Assert.Equal(SeedOutcome.AlreadySeeded, PracticeDefaults.LastResult!.Outcome);
        using (var c = db.Open()) AppSettings.Remove(c, AppSettings.PracticeDefaultsCompleted);   // even with the marker gone, nothing is duplicated
        DatabaseSchema.EnsureCreated(includeSuites: true);
        Assert.Equal(SeedOutcome.Seeded, PracticeDefaults.LastResult!.Outcome);
        Assert.Equal(counts.Item1, Scalar(db, "SELECT COUNT(*) FROM TestSuiteVersions"));
        Assert.Equal(counts.Item2, Scalar(db, "SELECT COUNT(*) FROM ReportTemplateVersions"));
        Assert.Equal(counts.Item3, Scalar(db, "SELECT COUNT(*) FROM Releases"));
    }

    // ------------------------------------------------------------------ a database from 2.16.0 (practice defaults without make templates)

    /// <summary>Turns a database with the practice defaults back into one that got them from 2.16.0: no make templates table, no marker.</summary>
    private static void AsFrom2160(TestDatabase db)
    {
        using var c = db.Open();
        Db.Execute(c, "DROP TABLE ReleaseItemTemplates");
        AppSettings.Remove(c, AppSettings.PracticeMakeTemplatesCompleted);
    }

    [Fact]
    public void A_database_from_2_16_0_gets_the_make_templates_once_in_a_new_release_that_becomes_the_default()
    {
        using var on = new On();
        using var db = TestDatabase.Create(includeSuites: true);
        AsFrom2160(db);
        var builtIn = PracticeRelease();
        var oldItems = ReleaseManager.GetItems(builtIn.Id);
        var templates = Scalar(db, "SELECT COUNT(*) FROM ReportTemplateVersions");
        PracticeDefaults.ResetState();
        Assert.True(PracticeDefaults.Pending());

        DatabaseSchema.EnsureCreated(includeSuites: true);                        // the first start of this version

        Assert.Equal(SeedOutcome.Seeded, PracticeDefaults.LastResult!.Outcome);
        Assert.False(PracticeDefaults.Pending());
        var release = ReleaseManager.DefaultRelease()!;
        Assert.Equal(PracticeDefaults.ReleaseName + " 2", release.Name);
        Assert.Equal(SuiteStates.Published, release.State);
        var items = ReleaseManager.GetItems(release.Id);
        Assert.Equal(oldItems.Select(i => (i.Modality, i.SuiteVersionId, i.TemplateVersionID)), items.Select(i => (i.Modality, i.SuiteVersionId, i.TemplateVersionID)));
        Assert.Equal(new[] { "GE=Mammography (GE)", "Siemens=Mammography (Siemens)" }, MakeTemplates(items, Modalities.MammoRoom));
        Assert.Equal(new[] { "GE=DEXA (GE)", "Hologic=DEXA (Hologic)" }, MakeTemplates(items, Modalities.DEXA));
        // The built-in release is published, so it is never changed: still published, still without make templates.
        Assert.Equal(SuiteStates.Published, ReleaseManager.GetRelease(builtIn.Id)!.State);
        Assert.All(ReleaseManager.GetItems(builtIn.Id), i => Assert.Empty(i.MakeTemplates));
        Assert.Equal(templates, Scalar(db, "SELECT COUNT(*) FROM ReportTemplateVersions"));   // every template version reused by its hash
        Assert.Equal(1, Scalar(db, $"SELECT COUNT(*) FROM AuditLog WHERE Entity = 'PracticeDefaultRelease' AND OldValue = '{builtIn.Id}' AND NewValue = '{release.Id}'"));
        Assert.Equal(1, Scalar(db, $"SELECT COUNT(*) FROM AuditLog WHERE Entity = 'Release' AND EntityID = '{release.Id}' AND NewValue LIKE '%templates for specific makes: Mammography (Room) Siemens%'"));

        var releases = Scalar(db, "SELECT COUNT(*) FROM Releases");
        DatabaseSchema.EnsureCreated(includeSuites: true);                        // the next start
        Assert.Equal(SeedOutcome.AlreadySeeded, PracticeDefaults.LastResult!.Outcome);
        using (var c = db.Open()) AppSettings.Remove(c, AppSettings.PracticeMakeTemplatesCompleted);   // even with the marker gone, nothing is duplicated
        DatabaseSchema.EnsureCreated(includeSuites: true);
        Assert.Equal(SeedOutcome.Seeded, PracticeDefaults.LastResult!.Outcome);
        Assert.Equal(releases, Scalar(db, "SELECT COUNT(*) FROM Releases"));
        Assert.Equal(release.Id, ReleaseManager.DefaultRelease()!.Id);
    }

    [Fact]
    public void When_an_administrator_chose_another_default_the_make_templates_release_is_published_and_the_default_left_alone()
    {
        using var on = new On();
        using var db = TestDatabase.Create(includeSuites: true);
        AsFrom2160(db);
        var imported = ReleaseManager.GetReleases().Single(r => r.Name == SuiteSeeder.ImportedReleaseName);
        using (var c = db.Open()) AppSettings.Set(c, AppSettings.DefaultReleaseId, imported.Id.ToString(System.Globalization.CultureInfo.InvariantCulture));
        PracticeDefaults.ResetState();

        DatabaseSchema.EnsureCreated(includeSuites: true);

        Assert.Equal(SeedOutcome.Seeded, PracticeDefaults.LastResult!.Outcome);
        Assert.Equal(imported.Id, ReleaseManager.DefaultRelease()!.Id);
        var added = ReleaseManager.GetReleases().Single(r => r.Name == PracticeDefaults.ReleaseName + " 2");
        Assert.Equal(SuiteStates.Published, added.State);
        Assert.Equal(4, ReleaseManager.GetItems(added.Id).Sum(i => i.MakeTemplates.Count));
    }

    [Fact]
    public void Start_up_backs_up_a_2_16_0_database_before_the_make_templates_and_reuses_that_copy_while_pending()
    {
        using var on = new On();
        using var db = TestDatabase.Create(includeSuites: true);
        AsFrom2160(db);
        ResetBackups();
        SuiteSeeder.ResetState();

        using (BlockBackups())
            Assert.True(SuiteSeeder.PrepareStartup(desktopLifetime: true, Now));   // the suites stay set up
        Assert.NotNull(PracticeDefaults.PostponedReason);
        DatabaseSchema.EnsureCreated(includeSuites: true);
        Assert.Equal(SeedOutcome.Postponed, PracticeDefaults.LastResult!.Outcome);
        Assert.Null(AppSettings.Get(AppSettings.PracticeMakeTemplatesCompleted));

        SuiteSeeder.ResetState();
        Assert.True(SuiteSeeder.PrepareStartup(desktopLifetime: true, Now.AddMinutes(5)));
        SuiteSeeder.ResetState();
        Assert.True(SuiteSeeder.PrepareStartup(desktopLifetime: true, Now.AddMinutes(10)));   // still pending: the copy is reused
        Assert.Single(UpgradeBackups());
        DatabaseSchema.EnsureCreated(includeSuites: true);
        Assert.Equal(SeedOutcome.Seeded, PracticeDefaults.LastResult!.Outcome);
        Assert.False(PracticeDefaults.Pending());
    }

    // ------------------------------------------------------------------ a database from before the X-ray shot table

    private static readonly string[] XRayModalities = { Modalities.XRayRoom, Modalities.XRayPortable };

    /// <summary>
    /// Turns a database with the current practice defaults back into one from before the X-ray shot table: the X-ray suite and report
    /// template versions it holds get another content hash (they stand for the four-table versions, which this build no longer ships),
    /// and the marker is gone. Returns the built-in release as it was.
    /// </summary>
    private static (Release Release, List<ReleaseItem> Items) AsBeforeShotTable(TestDatabase db)
    {
        var release = PracticeRelease();
        var items = ReleaseManager.GetItems(release.Id);
        using var c = db.Open();
        Db.Execute(c, "UPDATE TestSuiteVersions SET ContentHash = 'four-tables-' || ContentHash WHERE SuiteID IN (SELECT ID FROM TestSuites WHERE Modality IN ($a, $b))",
            ("$a", Modalities.XRayRoom), ("$b", Modalities.XRayPortable));
        Db.Execute(c, "UPDATE ReportTemplateVersions SET ContentHash = 'four-tables-' || ContentHash WHERE TemplateID IN (SELECT ID FROM ReportTemplates WHERE Name IN ('Radiographic', 'Radiographic (Portable)'))");
        AppSettings.Remove(c, AppSettings.PracticeShotTableCompleted);
        return (release, items);
    }

    [Fact]
    public void A_database_from_before_the_shot_table_gets_the_new_xray_versions_once_in_a_new_release_that_becomes_the_default()
    {
        using var on = new On();
        using var db = TestDatabase.Create(includeSuites: true);
        var (builtIn, oldItems) = AsBeforeShotTable(db);
        var suites = Scalar(db, "SELECT COUNT(*) FROM TestSuiteVersions");
        var templates = Scalar(db, "SELECT COUNT(*) FROM ReportTemplateVersions");
        PracticeDefaults.ResetState();
        Assert.True(PracticeDefaults.Pending());

        DatabaseSchema.EnsureCreated(includeSuites: true);                        // the first start of this version

        Assert.Equal(SeedOutcome.Seeded, PracticeDefaults.LastResult!.Outcome);
        Assert.False(PracticeDefaults.Pending());
        Assert.NotNull(AppSettings.Get(AppSettings.PracticeShotTableCompleted));
        var release = ReleaseManager.DefaultRelease()!;
        Assert.Equal(PracticeDefaults.ReleaseName + " 2", release.Name);
        Assert.Equal(SuiteStates.Published, release.State);
        var items = ReleaseManager.GetItems(release.Id);
        foreach (var item in items)
        {
            var old = oldItems.Single(i => i.Modality == item.Modality);
            if (XRayModalities.Contains(item.Modality))
            {
                // A new published version of the suite and of the report template, after the old one.
                Assert.NotEqual(old.SuiteVersionId, item.SuiteVersionId);
                Assert.NotEqual(old.TemplateVersionID, item.TemplateVersionID);
                Assert.Equal(SuiteManager.GetVersion(old.SuiteVersionId)!.VersionNumber + 1, SuiteManager.GetVersion(item.SuiteVersionId)!.VersionNumber);
                Assert.Equal(SuiteStates.Published, SuiteManager.GetVersion(item.SuiteVersionId)!.State);
                Assert.True(SuiteManager.VerifyHash(SuiteManager.GetVersion(item.SuiteVersionId)!));
                Assert.Contains("shots", SuiteManager.GetVersion(item.SuiteVersionId)!.Definition);
            }
            else
                Assert.Equal((old.SuiteVersionId, old.TemplateVersionID), (item.SuiteVersionId, item.TemplateVersionID));   // reused by content hash
            Assert.Equal(old.MakeTemplates.Select(m => (m.Make, m.TemplateVersionID)), item.MakeTemplates.Select(m => (m.Make, m.TemplateVersionID)));
        }
        // The old release is published, so it is never changed: the old X-ray versions stay in it (a session keeps the version it was started on).
        Assert.Equal(SuiteStates.Published, ReleaseManager.GetRelease(builtIn.Id)!.State);
        Assert.Equal(oldItems.Select(i => (i.Modality, i.SuiteVersionId, i.TemplateVersionID)),
            ReleaseManager.GetItems(builtIn.Id).Select(i => (i.Modality, i.SuiteVersionId, i.TemplateVersionID)));
        Assert.Equal(suites + XRayModalities.Length, Scalar(db, "SELECT COUNT(*) FROM TestSuiteVersions"));
        Assert.Equal(templates + XRayModalities.Length, Scalar(db, "SELECT COUNT(*) FROM ReportTemplateVersions"));
        Assert.Equal(1, Scalar(db, $"SELECT COUNT(*) FROM AuditLog WHERE Entity = 'PracticeDefaultRelease' AND OldValue = '{builtIn.Id}' AND NewValue = '{release.Id}'"));

        var releases = Scalar(db, "SELECT COUNT(*) FROM Releases");
        DatabaseSchema.EnsureCreated(includeSuites: true);                        // the next start
        Assert.Equal(SeedOutcome.AlreadySeeded, PracticeDefaults.LastResult!.Outcome);
        using (var c = db.Open()) AppSettings.Remove(c, AppSettings.PracticeShotTableCompleted);   // even with the marker gone, nothing is duplicated
        DatabaseSchema.EnsureCreated(includeSuites: true);
        Assert.Equal(SeedOutcome.Seeded, PracticeDefaults.LastResult!.Outcome);
        Assert.Equal(releases, Scalar(db, "SELECT COUNT(*) FROM Releases"));
        Assert.Equal(suites + XRayModalities.Length, Scalar(db, "SELECT COUNT(*) FROM TestSuiteVersions"));
        Assert.Equal(templates + XRayModalities.Length, Scalar(db, "SELECT COUNT(*) FROM ReportTemplateVersions"));
        Assert.Equal(release.Id, ReleaseManager.DefaultRelease()!.Id);
    }

    [Fact]
    public void A_session_started_before_the_shot_table_keeps_its_old_suite_version()
    {
        using var on = new On();
        using var db = TestDatabase.Create(includeSuites: true);
        var (builtIn, _) = AsBeforeShotTable(db);
        var oldVersion = ReleaseManager.GetItems(builtIn.Id).Single(i => i.Modality == Modalities.XRayRoom).SuiteVersionId;
        PracticeDefaults.ResetState();

        DatabaseSchema.EnsureCreated(includeSuites: true);

        // The old release still resolves to the old version; the new default resolves to a newer one.
        var current = ReleaseManager.GetItems(ReleaseManager.DefaultRelease()!.Id).Single(i => i.Modality == Modalities.XRayRoom).SuiteVersionId;
        Assert.NotEqual(oldVersion, current);
        Assert.Equal(SuiteStates.Published, SuiteManager.GetVersion(oldVersion)!.State);
        Assert.Equal(oldVersion, ReleaseManager.GetItems(builtIn.Id).Single(i => i.Modality == Modalities.XRayRoom).SuiteVersionId);
    }

    [Fact]
    public void When_an_administrator_chose_another_default_the_shot_table_release_is_published_and_the_default_left_alone()
    {
        using var on = new On();
        using var db = TestDatabase.Create(includeSuites: true);
        AsBeforeShotTable(db);
        var imported = ReleaseManager.GetReleases().Single(r => r.Name == SuiteSeeder.ImportedReleaseName);
        using (var c = db.Open()) AppSettings.Set(c, AppSettings.DefaultReleaseId, imported.Id.ToString(System.Globalization.CultureInfo.InvariantCulture));
        PracticeDefaults.ResetState();

        DatabaseSchema.EnsureCreated(includeSuites: true);

        Assert.Equal(SeedOutcome.Seeded, PracticeDefaults.LastResult!.Outcome);
        Assert.Equal(imported.Id, ReleaseManager.DefaultRelease()!.Id);
        var added = ReleaseManager.GetReleases().Single(r => r.Name == PracticeDefaults.ReleaseName + " 2");
        Assert.Equal(SuiteStates.Published, added.State);
        Assert.NotNull(AppSettings.Get(AppSettings.PracticeShotTableCompleted));
    }

    [Fact]
    public void When_an_administrator_chose_the_built_in_release_again_the_default_is_left_alone()
    {
        using var on = new On();
        using var db = TestDatabase.Create(includeSuites: true);
        var (builtIn, _) = AsBeforeShotTable(db);
        // The default is the built-in release, but the last word on it was an administrator's (its newest audit row).
        SignInAdmin(db);
        try { Assert.True(ReleaseManager.SetPracticeDefault(builtIn.Id, acknowledgedGaps: true).Changed); }
        finally { GlobalConfig.currentUser = null; }
        PracticeDefaults.ResetState();

        DatabaseSchema.EnsureCreated(includeSuites: true);

        Assert.Equal(SeedOutcome.Seeded, PracticeDefaults.LastResult!.Outcome);
        Assert.Equal(builtIn.Id, ReleaseManager.DefaultRelease()!.Id);
        Assert.Equal(SuiteStates.Published, ReleaseManager.GetReleases().Single(r => r.Name == PracticeDefaults.ReleaseName + " 2").State);
    }

    [Fact]
    public void Start_up_backs_up_a_database_from_before_the_shot_table_and_a_failure_rolls_back_and_retries()
    {
        using var on = new On();
        using var db = TestDatabase.Create(includeSuites: true);
        AsBeforeShotTable(db);
        ResetBackups();
        SuiteSeeder.ResetState();
        var builtIn = PracticeRelease().Id;

        using (BlockBackups())
            Assert.True(SuiteSeeder.PrepareStartup(desktopLifetime: true, Now));   // the suites stay set up
        Assert.NotNull(PracticeDefaults.PostponedReason);
        DatabaseSchema.EnsureCreated(includeSuites: true);
        Assert.Equal(SeedOutcome.Postponed, PracticeDefaults.LastResult!.Outcome);
        Assert.Null(AppSettings.Get(AppSettings.PracticeShotTableCompleted));

        SuiteSeeder.ResetState();
        Assert.True(SuiteSeeder.PrepareStartup(desktopLifetime: true, Now.AddMinutes(5)));
        Assert.Single(UpgradeBackups());

        var suites = Scalar(db, "SELECT COUNT(*) FROM TestSuiteVersions");
        using (var c = db.Open())
            Db.Execute(c, "CREATE TRIGGER BreakReleases BEFORE INSERT ON Releases BEGIN SELECT RAISE(ABORT, 'releases are broken'); END");
        DatabaseSchema.EnsureCreated(includeSuites: true);                        // never throws
        Assert.Equal(SeedOutcome.Failed, PracticeDefaults.LastResult!.Outcome);
        Assert.Contains("releases are broken", PracticeDefaults.LastError);
        Assert.Null(AppSettings.Get(AppSettings.PracticeShotTableCompleted));
        Assert.Equal(suites, Scalar(db, "SELECT COUNT(*) FROM TestSuiteVersions"));   // the new X-ray versions went in before the release, and rolled back
        Assert.Equal(builtIn, ReleaseManager.DefaultRelease()!.Id);

        using (var c = db.Open()) Db.Execute(c, "DROP TRIGGER BreakReleases");
        DatabaseSchema.EnsureCreated(includeSuites: true);
        Assert.Equal(SeedOutcome.Seeded, PracticeDefaults.LastResult!.Outcome);
        Assert.Null(PracticeDefaults.LastError);
        Assert.False(PracticeDefaults.Pending());
        Assert.NotEqual(builtIn, ReleaseManager.DefaultRelease()!.Id);
    }

    private static List<string> Rows(TestDatabase db)
    {
        using var c = db.Open();
        return Db.Query(c, "SELECT ID, SuiteID, VersionNumber, State, ContentHash, Definition, Uid FROM TestSuiteVersions ORDER BY ID",
            r => string.Join("|", Enumerable.Range(0, r.FieldCount).Select(i => r.IsDBNull(i) ? "" : r.GetValue(i).ToString())));
    }

    [Fact]
    public void A_practice_file_the_administrator_already_imported_and_published_is_reused_not_duplicated()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        SignInAdmin(db);
        var suiteRead = SuiteJson.ReadFile(PracticeDefaults.ReadResource("ct.olympus-suite.json")).Result;
        var draft = SuiteManager.ImportDraft(suiteRead, null, replaceExistingDraft: false);
        var published = SuiteManager.Publish(draft.Id, "By hand", SuiteValidator.Validate(suiteRead.Definition!, modality: Modalities.CT, forPublish: true).Select(p => p.Code).ToList());
        Assert.True(published.Published, string.Join("; ", published.Problems.Select(p => p.Message)));
        var templateRead = TemplateExchange.Read(PracticeDefaults.ReadResource("ct.olympus-template.json"));
        ReportTemplateManager.StoreImportedImages(templateRead.Layout!, templateRead.Images);
        var templateDraft = ReportTemplateManager.ImportDraft(templateRead, null, replaceExistingDraft: false);
        Assert.True(ReportTemplateManager.Publish(templateDraft.Id, "By hand").Published);
        GlobalConfig.currentUser = null;

        using var on = new On();
        DatabaseSchema.EnsureCreated(includeSuites: true);

        Assert.Equal(SeedOutcome.Seeded, PracticeDefaults.LastResult!.Outcome);
        var ct = SuiteManager.GetSuiteByModality(Modalities.CT)!;
        Assert.Equal(2, SuiteManager.GetVersions(ct.Id).Count);                   // v1 sample + the hand-published one, no third
        var item = ReleaseManager.GetItems(PracticeRelease().Id).Single(i => i.Modality == Modalities.CT);
        Assert.Equal(draft.Id, item.SuiteVersionId);
        Assert.Equal(templateDraft.Id, item.TemplateVersionID);
        Assert.Single(ReportTemplateManager.GetVersions(ReportTemplateManager.GetTemplateByName("CT Physics Evaluation")!.Id));
    }

    // ------------------------------------------------------------------ failure, backup and Try Again

    [Fact]
    public void A_failure_rolls_back_keeps_testing_on_the_old_release_and_the_next_run_retries()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var imported = ReleaseManager.DefaultRelease()!.Id;
        var versions = Scalar(db, "SELECT COUNT(*) FROM TestSuiteVersions");
        using (var c = db.Open())
            Db.Execute(c, "CREATE TRIGGER BreakReleases BEFORE INSERT ON Releases BEGIN SELECT RAISE(ABORT, 'releases are broken'); END");

        using var on = new On();
        DatabaseSchema.EnsureCreated(includeSuites: true);                        // never throws

        Assert.Equal(SeedOutcome.Failed, PracticeDefaults.LastResult!.Outcome);
        Assert.Contains("releases are broken", PracticeDefaults.LastError);
        Assert.Null(AppSettings.Get(AppSettings.PracticeDefaultsCompleted));
        Assert.Equal(versions, Scalar(db, "SELECT COUNT(*) FROM TestSuiteVersions"));    // the suite versions went in before the release, and rolled back
        Assert.Equal(1, Scalar(db, "SELECT COUNT(*) FROM ReportTemplateVersions"));      // Standard only
        Assert.Equal(imported, ReleaseManager.DefaultRelease()!.Id);
        Assert.False(SuiteSeeder.State.Pending);                                         // testing goes on with the current release
        Assert.True(ReleaseManager.ResolveFor((int?)null, db.AddSiteAndUnit().Unit).IsTestable);
        Assert.Contains("practice suites could not be set up", new Olympus_2.ViewModels.SuiteSeedBannerViewModel(_ => new SeedResult(SeedOutcome.Seeded)).Message);

        using (var c = db.Open()) Db.Execute(c, "DROP TRIGGER BreakReleases");
        DatabaseSchema.EnsureCreated(includeSuites: true);

        Assert.Equal(SeedOutcome.Seeded, PracticeDefaults.LastResult!.Outcome);
        Assert.Null(PracticeDefaults.LastError);
        Assert.Equal(PracticeRelease().Id, ReleaseManager.DefaultRelease()!.Id);
    }

    [Fact]
    public void Start_up_backs_up_an_existing_database_first_and_a_failed_backup_postpones_only_the_practice_defaults()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        ResetBackups();
        using var on = new On();
        SuiteSeeder.ResetState();
        Assert.True(PracticeDefaults.Pending());

        using (BlockBackups())
            Assert.True(SuiteSeeder.PrepareStartup(desktopLifetime: true, Now));   // the suites stay set up
        Assert.False(SuiteSeeder.State.Pending);
        Assert.NotNull(PracticeDefaults.PostponedReason);
        DatabaseSchema.EnsureCreated(includeSuites: true);
        Assert.Equal(SeedOutcome.Postponed, PracticeDefaults.LastResult!.Outcome);
        Assert.Null(AppSettings.Get(AppSettings.PracticeDefaultsCompleted));

        SuiteSeeder.ResetState();                                                // the next start
        Assert.True(SuiteSeeder.PrepareStartup(desktopLifetime: true, Now.AddMinutes(5)));
        var backup = Assert.Single(UpgradeBackups());
        Assert.StartsWith(SuiteSeeder.UpgradePrefix(), backup.FileName);
        DatabaseSchema.EnsureCreated(includeSuites: true);
        Assert.Equal(SeedOutcome.Seeded, PracticeDefaults.LastResult!.Outcome);
        Assert.False(PracticeDefaults.Pending());
    }

    [Fact]
    public void Try_again_takes_the_backup_and_writes_the_practice_defaults()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        ResetBackups();
        SignInAdmin(db);
        using var on = new On();
        SuiteSeeder.ResetState();
        using (BlockBackups()) SuiteSeeder.PrepareStartup(desktopLifetime: true, Now);
        DatabaseSchema.EnsureCreated(includeSuites: true);
        Assert.Equal(SeedOutcome.Postponed, PracticeDefaults.LastResult!.Outcome);

        var result = SuiteSeeder.TryAgain(Now.AddMinutes(1));

        Assert.Equal(SeedOutcome.Seeded, result.Outcome);
        Assert.Single(UpgradeBackups());
        Assert.Equal(PracticeRelease().Id, ReleaseManager.DefaultRelease()!.Id);
    }
    [Fact]
    public void A_database_from_before_the_report_layout_fixes_gets_the_changed_versions_once_in_a_new_release_that_becomes_the_default()
    {
        using var on = new On();
        using var db = TestDatabase.Create(includeSuites: true);
        var builtIn = PracticeRelease();
        var oldItems = ReleaseManager.GetItems(builtIn.Id);
        using (var c = db.Open())
        {
            // As before the fixes: the Fluoroscopy (Room) suite and the Ultrasound template were other versions, and the marker is missing.
            Db.Execute(c, "UPDATE TestSuiteVersions SET ContentHash = 'old-' || ContentHash WHERE SuiteID IN (SELECT ID FROM TestSuites WHERE Modality = $m)",
                ("$m", Modalities.FluoroRoom));
            Db.Execute(c, "UPDATE ReportTemplateVersions SET ContentHash = 'old-' || ContentHash WHERE TemplateID IN (SELECT ID FROM ReportTemplates WHERE Name = 'Ultrasound')");
            AppSettings.Remove(c, AppSettings.PracticeReportLayoutCompleted);
        }
        var suites = Scalar(db, "SELECT COUNT(*) FROM TestSuiteVersions");
        var templates = Scalar(db, "SELECT COUNT(*) FROM ReportTemplateVersions");
        PracticeDefaults.ResetState();
        Assert.True(PracticeDefaults.Pending());

        DatabaseSchema.EnsureCreated(includeSuites: true);                        // the first start of this version

        Assert.Equal(SeedOutcome.Seeded, PracticeDefaults.LastResult!.Outcome);
        Assert.False(PracticeDefaults.Pending());
        Assert.NotNull(AppSettings.Get(AppSettings.PracticeReportLayoutCompleted));
        var release = ReleaseManager.DefaultRelease()!;
        Assert.Equal(PracticeDefaults.ReleaseName + " 2", release.Name);
        var items = ReleaseManager.GetItems(release.Id);
        var fluoro = (Old: oldItems.Single(i => i.Modality == Modalities.FluoroRoom), New: items.Single(i => i.Modality == Modalities.FluoroRoom));
        var us = (Old: oldItems.Single(i => i.Modality == Modalities.Ultrasound), New: items.Single(i => i.Modality == Modalities.Ultrasound));
        var ct = (Old: oldItems.Single(i => i.Modality == Modalities.CT), New: items.Single(i => i.Modality == Modalities.CT));
        Assert.NotEqual(fluoro.Old.SuiteVersionId, fluoro.New.SuiteVersionId);
        Assert.Equal(fluoro.Old.TemplateVersionID, fluoro.New.TemplateVersionID);
        Assert.Equal(us.Old.SuiteVersionId, us.New.SuiteVersionId);
        Assert.NotEqual(us.Old.TemplateVersionID, us.New.TemplateVersionID);
        Assert.Equal((ct.Old.SuiteVersionId, ct.Old.TemplateVersionID), (ct.New.SuiteVersionId, ct.New.TemplateVersionID));   // reused by content hash
        Assert.Equal(suites + 1, Scalar(db, "SELECT COUNT(*) FROM TestSuiteVersions"));
        Assert.Equal(templates + 1, Scalar(db, "SELECT COUNT(*) FROM ReportTemplateVersions"));
        // The old release is published, so it is never changed.
        Assert.Equal(oldItems.Select(i => (i.Modality, i.SuiteVersionId, i.TemplateVersionID)),
            ReleaseManager.GetItems(builtIn.Id).Select(i => (i.Modality, i.SuiteVersionId, i.TemplateVersionID)));

        DatabaseSchema.EnsureCreated(includeSuites: true);                        // a second start changes nothing
        Assert.Equal(release.Id, ReleaseManager.DefaultRelease()!.Id);
        Assert.Equal(suites + 1, Scalar(db, "SELECT COUNT(*) FROM TestSuiteVersions"));
    }

    [Fact]
    public void A_database_from_before_the_remaining_report_fixes_gets_the_changed_versions_once_in_a_new_release_that_becomes_the_default()
    {
        using var on = new On();
        using var db = TestDatabase.Create(includeSuites: true);
        var builtIn = PracticeRelease();
        var oldItems = ReleaseManager.GetItems(builtIn.Id);
        using (var c = db.Open())
        {
            // As before the fixes: the Stereotactic suite and the Gamma Camera template were other versions, and the marker is missing.
            Db.Execute(c, "UPDATE TestSuiteVersions SET ContentHash = 'old-' || ContentHash WHERE SuiteID IN (SELECT ID FROM TestSuites WHERE Modality = $m)",
                ("$m", Modalities.MammoStereotactic));
            Db.Execute(c, "UPDATE ReportTemplateVersions SET ContentHash = 'old-' || ContentHash WHERE TemplateID IN (SELECT ID FROM ReportTemplates WHERE Name = 'Gamma Camera')");
            AppSettings.Remove(c, AppSettings.PracticeReportLeftoversCompleted);
        }
        var suites = Scalar(db, "SELECT COUNT(*) FROM TestSuiteVersions");
        var templates = Scalar(db, "SELECT COUNT(*) FROM ReportTemplateVersions");
        PracticeDefaults.ResetState();
        Assert.True(PracticeDefaults.Pending());

        DatabaseSchema.EnsureCreated(includeSuites: true);                        // the first start of this version

        Assert.Equal(SeedOutcome.Seeded, PracticeDefaults.LastResult!.Outcome);
        Assert.False(PracticeDefaults.Pending());
        Assert.NotNull(AppSettings.Get(AppSettings.PracticeReportLeftoversCompleted));
        var release = ReleaseManager.DefaultRelease()!;
        Assert.Equal(PracticeDefaults.ReleaseName + " 2", release.Name);
        var items = ReleaseManager.GetItems(release.Id);
        var stereo = (Old: oldItems.Single(i => i.Modality == Modalities.MammoStereotactic), New: items.Single(i => i.Modality == Modalities.MammoStereotactic));
        var nm = (Old: oldItems.Single(i => i.Modality == Modalities.NMGammaCamera), New: items.Single(i => i.Modality == Modalities.NMGammaCamera));
        Assert.NotEqual(stereo.Old.SuiteVersionId, stereo.New.SuiteVersionId);
        Assert.Equal(nm.Old.SuiteVersionId, nm.New.SuiteVersionId);
        Assert.NotEqual(nm.Old.TemplateVersionID, nm.New.TemplateVersionID);
        Assert.Equal(suites + 1, Scalar(db, "SELECT COUNT(*) FROM TestSuiteVersions"));
        Assert.Equal(templates + 1, Scalar(db, "SELECT COUNT(*) FROM ReportTemplateVersions"));

        DatabaseSchema.EnsureCreated(includeSuites: true);                        // a second start changes nothing
        Assert.Equal(release.Id, ReleaseManager.DefaultRelease()!.Id);
        Assert.Equal(suites + 1, Scalar(db, "SELECT COUNT(*) FROM TestSuiteVersions"));
    }
}
