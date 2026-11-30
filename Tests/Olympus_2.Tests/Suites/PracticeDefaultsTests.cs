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
        // The DEXA base suite has only the generic tests; both DEXA templates name a make layer's pages, so neither fits a release item (R603).
        Assert.Null(items.Single(i => i.Modality == Modalities.DEXA).TemplateVersionID);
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
}
