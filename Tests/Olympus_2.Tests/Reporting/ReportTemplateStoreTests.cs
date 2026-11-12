using System.Text.Json.Nodes;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using static Olympus_2.Tests.Suites.SuiteTestHelpers;

namespace Olympus_2.Tests.Reporting;

/// <summary>Test report template storage: tables, one draft, publish, immutability, retire, delete, access and the Standard seed.</summary>
public sealed class ReportTemplateStoreTests : IDisposable
{
    private readonly TestDatabase _db;

    public ReportTemplateStoreTests()
    {
        _db = TestDatabase.Create(includeSuites: true);
        _db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
    }

    public void Dispose()
    {
        GlobalConfig.currentUser = null;
        _db.Dispose();
    }

    private static ReportLayout Layout(string text = "Hello")
    {
        var layout = new ReportLayout();
        layout.Body.Add(new ReportBlock { Type = "text", Id = "b1", Props = new JsonObject { ["text"] = text } });
        return layout;
    }

    private (ReportTemplate Template, ReportTemplateVersion Draft) NewDraft(string name = "Custom", string text = "Hello")
    {
        var template = ReportTemplateManager.CreateTemplate(name, "Any", null);
        var draft = ReportTemplateManager.CreateDraft(template.Id, null);
        ReportTemplateManager.SaveDraft(draft.Id, Layout(text));
        return (template, draft);
    }

    private int NewPublished(string name = "Published", string text = "Hello")
    {
        var (_, draft) = NewDraft(name, text);
        Assert.True(ReportTemplateManager.Publish(draft.Id, "Setup").Published);
        return draft.Id;
    }

    private long AuditCount(int versionId, string action) =>
        Scalar(_db, $"SELECT COUNT(*) FROM AuditLog WHERE Entity = 'ReportTemplateVersion' AND EntityID = '{versionId}' AND Action = '{action}'");

    // ------------------------------------------------------------------ migration

    [Fact]
    public void The_migration_creates_the_tables_indexes_and_columns_and_is_idempotent()
    {
        for (var pass = 0; pass < 2; pass++)
        {
            using (var c = _db.Open()) SuiteSeeder.CreateSuiteSchema(c);
            Assert.True(HasTable(_db, "ReportTemplates"));
            Assert.True(HasTable(_db, "ReportTemplateVersions"));
            Assert.True(HasColumn(_db, "ReleaseItems", "TemplateVersionID"));
            Assert.True(HasColumn(_db, "TestSessions", "TemplateVersionID"));
            Assert.Equal(2, Scalar(_db, "SELECT COUNT(*) FROM sqlite_master WHERE type = 'index' AND name IN ('UX_ReportTemplateVersions_Number', 'UX_ReportTemplateVersions_OneDraft')"));
        }
    }

    // ------------------------------------------------------------------ lifecycle

    [Fact]
    public void A_template_has_at_most_one_draft()
    {
        var (template, _) = NewDraft("One draft");
        Assert.Throws<TemplateLifecycleException>(() => ReportTemplateManager.CreateDraft(template.Id, null));
    }

    [Fact]
    public void Publishing_numbers_the_version_hashes_the_layout_and_audits_with_the_change_note()
    {
        var (template, draft) = NewDraft("Numbered");
        var result = ReportTemplateManager.Publish(draft.Id, " First version ");
        Assert.True(result.Published);
        var stored = ReportTemplateManager.GetVersion(draft.Id)!;
        Assert.Equal(SuiteStates.Published, stored.State);
        Assert.Equal(1, stored.VersionNumber);
        Assert.Equal("First version", stored.ChangeNote);
        Assert.Equal("Admin", stored.PublishedBy);
        Assert.NotNull(stored.PublishedDate);
        Assert.Equal(LayoutJson.ComputeHash(LayoutJson.Canonical(Layout())), stored.ContentHash);
        Assert.Equal(1, AuditCount(draft.Id, "Published"));
        Assert.Equal("First version", Text(_db, $"SELECT NewValue FROM AuditLog WHERE Entity = 'ReportTemplateVersion' AND EntityID = '{draft.Id}' AND Action = 'Published'"));

        var second = ReportTemplateManager.CreateDraft(template.Id, draft.Id);
        Assert.Equal(draft.Id, second.BasedOnVersionId);
        Assert.True(ReportTemplateManager.Publish(second.Id, "Again").Published);
        Assert.Equal(2, ReportTemplateManager.GetVersion(second.Id)!.VersionNumber);
    }

    [Fact]
    public void Publishing_needs_a_change_note()
    {
        var (_, draft) = NewDraft("No note");
        Assert.Throws<TemplateLifecycleException>(() => ReportTemplateManager.Publish(draft.Id, "  "));
        Assert.Equal(SuiteStates.Draft, ReportTemplateManager.GetVersion(draft.Id)!.State);
    }

    [Fact]
    public void A_validation_error_stops_publishing_and_writes_nothing()
    {
        var (_, draft) = NewDraft("Bad token", "{unit.serialNo}");
        var result = ReportTemplateManager.Publish(draft.Id, "Try");
        Assert.False(result.Published);
        Assert.Contains(result.Problems, p => p.Code == "R602");
        var stored = ReportTemplateManager.GetVersion(draft.Id)!;
        Assert.Equal(SuiteStates.Draft, stored.State);
        Assert.Null(stored.VersionNumber);
        Assert.Equal(0, AuditCount(draft.Id, "Published"));
    }

    [Fact]
    public void A_published_version_is_immutable()
    {
        var id = NewPublished("Immutable");
        Assert.Throws<TemplateLifecycleException>(() => ReportTemplateManager.SaveDraft(id, Layout("Changed")));
        Assert.Throws<TemplateLifecycleException>(() => ReportTemplateManager.DeleteDraft(id));
        Assert.Throws<TemplateLifecycleException>(() => ReportTemplateManager.Publish(id, "Twice"));
    }

    [Fact]
    public void Retiring_is_audited_and_refused_while_a_published_release_includes_the_version()
    {
        var id = NewPublished("Retirable");
        int releaseId;
        using (var c = _db.Open())
        {
            using var t = c.BeginTransaction();
            releaseId = ReleaseManager.InsertRelease(t, new Release { Name = "Uses template " + Guid.NewGuid().ToString("N"), State = SuiteStates.Published });
            Db.Execute(t, "INSERT INTO ReleaseItems (ReleaseID, Modality, SuiteVersionID, TemplateVersionID) VALUES ($r, 'CT', 0, $v)", ("$r", releaseId), ("$v", id));
            t.Commit();
        }

        Assert.Throws<TemplateLifecycleException>(() => ReportTemplateManager.Retire(id));
        Assert.Equal(SuiteStates.Published, ReportTemplateManager.GetVersion(id)!.State);

        using (var c = _db.Open()) Db.Execute(c, "UPDATE Releases SET State = 'Retired' WHERE ID = $r", ("$r", releaseId));
        ReportTemplateManager.Retire(id);
        var retired = ReportTemplateManager.GetVersion(id)!;
        Assert.Equal(SuiteStates.Retired, retired.State);
        Assert.Equal("Admin", retired.RetiredBy);
        Assert.Equal(1, AuditCount(id, "Retired"));
    }

    [Fact]
    public void Standard_version_1_is_not_retired_while_a_published_release_has_a_null_template_version()
    {
        var standard = ReportTemplateManager.GetStandardVersion1()!;
        int releaseId;
        using (var c = _db.Open())
        {
            using var t = c.BeginTransaction();
            releaseId = ReleaseManager.InsertRelease(t, new Release { Name = "Null template " + Guid.NewGuid().ToString("N"), State = SuiteStates.Published });
            Db.Execute(t, "INSERT INTO ReleaseItems (ReleaseID, Modality, SuiteVersionID, TemplateVersionID) VALUES ($r, 'CT', 0, NULL)", ("$r", releaseId));
            t.Commit();
        }

        Assert.Throws<TemplateLifecycleException>(() => ReportTemplateManager.Retire(standard.Id));
        Assert.Equal(SuiteStates.Published, ReportTemplateManager.GetVersion(standard.Id)!.State);

        // The seed's own published release (null template version) counts too: retire every release.
        using (var c = _db.Open()) Db.Execute(c, "UPDATE Releases SET State = 'Retired'");
        ReportTemplateManager.Retire(standard.Id);
        Assert.Equal(SuiteStates.Retired, ReportTemplateManager.GetVersion(standard.Id)!.State);
    }

    [Fact]
    public void Publishing_a_layout_that_cannot_be_read_keeps_the_reader_code()
    {
        var template = ReportTemplateManager.CreateTemplate("Unknown block", "Any", null);
        var draft = ReportTemplateManager.CreateDraft(template.Id, null);
        using (var c = _db.Open())
            Db.Execute(c, "UPDATE ReportTemplateVersions SET Layout = $l WHERE ID = $id",
                ("$l", """{"schemaVersion":1,"body":[{"type":"summryTable","id":"b1","props":{}}]}"""), ("$id", draft.Id));

        var result = ReportTemplateManager.Publish(draft.Id, "Try");

        Assert.False(result.Published);
        Assert.Contains(result.Problems, p => p.Code == "R601");
        Assert.DoesNotContain(result.Problems, p => p.Code == "R600");
    }

    [Fact]
    public void The_seed_leaves_the_marker_unset_when_the_embedded_layout_cannot_be_read()
    {
        using (var c = _db.Open())
        {
            Db.Execute(c, "DELETE FROM ReportTemplateVersions");
            Db.Execute(c, "DELETE FROM ReportTemplates");
            AppSettings.Remove(c, ReportTemplateManager.SeedCompletedKey);
        }

        ReportTemplateManager.StandardJsonForTests = () => "not json {";
        try
        {
            using var c = _db.Open();
            ReportTemplateManager.SeedStandard(c);
            Assert.Null(AppSettings.Get(c, ReportTemplateManager.SeedCompletedKey));
            Assert.Equal(0, Db.ScalarLong(c, "SELECT COUNT(*) FROM ReportTemplateVersions"));
        }
        finally
        {
            ReportTemplateManager.StandardJsonForTests = null;
        }

        using (var c = _db.Open())
        {
            ReportTemplateManager.SeedStandard(c);
            Assert.NotNull(AppSettings.Get(c, ReportTemplateManager.SeedCompletedKey));
            Assert.Equal(1, Db.ScalarLong(c, "SELECT COUNT(*) FROM ReportTemplateVersions"));
        }
    }

    [Fact]
    public void A_template_with_a_published_version_is_not_deleted_but_one_with_only_a_draft_is()
    {
        var id = NewPublished("Kept");
        var template = ReportTemplateManager.GetVersion(id)!.TemplateId;
        Assert.False(ReportTemplateManager.DeleteTemplate(template));
        Assert.NotNull(ReportTemplateManager.GetTemplate(template));

        var (draftOnly, _) = NewDraft("Throwaway");
        Assert.True(ReportTemplateManager.DeleteTemplate(draftOnly.Id));
        Assert.Null(ReportTemplateManager.GetTemplate(draftOnly.Id));
    }

    [Fact]
    public void Every_write_needs_an_administrator()
    {
        var (template, draft) = NewDraft("Guarded");
        var published = NewPublished("Guarded published");
        GlobalConfig.currentUser = new User { Username = "phys", AccessLevel = AccessLevels.Physicist };

        Assert.Throws<UnauthorizedAccessException>(() => ReportTemplateManager.CreateTemplate("Nope", "Any", null));
        Assert.Throws<UnauthorizedAccessException>(() => ReportTemplateManager.CreateDraft(template.Id, null));
        Assert.Throws<UnauthorizedAccessException>(() => ReportTemplateManager.SaveDraft(draft.Id, Layout()));
        Assert.Throws<UnauthorizedAccessException>(() => ReportTemplateManager.DeleteDraft(draft.Id));
        Assert.Throws<UnauthorizedAccessException>(() => ReportTemplateManager.DeleteTemplate(template.Id));
        Assert.Throws<UnauthorizedAccessException>(() => ReportTemplateManager.Publish(draft.Id, "Nope"));
        Assert.Throws<UnauthorizedAccessException>(() => ReportTemplateManager.Retire(published));
    }

    // ------------------------------------------------------------------ the Standard seed

    [Fact]
    public void The_seed_creates_Standard_version_1_once_as_the_system()
    {
        var standard = ReportTemplateManager.GetStandardVersion1();
        Assert.NotNull(standard);
        Assert.Equal(1, standard.VersionNumber);
        Assert.Equal(SuiteStates.Published, standard.State);
        Assert.Equal("system", standard.PublishedBy);
        var template = ReportTemplateManager.GetTemplate(standard.TemplateId)!;
        Assert.Equal("Standard", template.Name);
        Assert.Equal("Any", template.Scope);
        Assert.NotNull(AppSettings.Get(ReportTemplateManager.SeedCompletedKey));
        Assert.Equal(SyncStore.Seeded("ReportTemplates", "Standard"), Text(_db, "SELECT Uid FROM ReportTemplates WHERE Name = 'Standard'"));

        SuiteSeeder.Run();
        Assert.Equal(1, Scalar(_db, "SELECT COUNT(*) FROM ReportTemplates WHERE Name = 'Standard'"));
        Assert.Equal(1, Scalar(_db, "SELECT COUNT(*) FROM ReportTemplateVersions"));
    }

    [Fact]
    public void A_corrupted_Standard_row_falls_back_to_the_embedded_layout()
    {
        var standard = ReportTemplateManager.GetStandardVersion1()!;
        using (var c = _db.Open())
            Db.Execute(c, "UPDATE ReportTemplateVersions SET Layout = 'not json {' WHERE ID = $id", ("$id", standard.Id));

        var layout = ReportTemplateManager.LayoutFor(null);
        Assert.NotNull(layout);
        Assert.Equal(ReportTemplateManager.StandardLayout().Body.Count, layout.Body.Count);
    }

    [Fact]
    public void LayoutFor_a_missing_version_falls_back_and_the_embedded_Standard_layout_is_a_layout()
    {
        Assert.NotNull(ReportTemplateManager.StandardLayout());
        Assert.NotEmpty(ReportTemplateManager.StandardLayout().Body);
        Assert.Equal(ReportTemplateManager.StandardLayout().Body.Count, ReportTemplateManager.LayoutFor(987654).Body.Count);
        Assert.Equal("Hello", ReportTemplateManager.LayoutFor(NewPublished("Own layout")).Body[0].Str("text"));
    }
}
