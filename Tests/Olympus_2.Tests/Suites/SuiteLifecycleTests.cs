using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using static Olympus_2.Tests.Suites.SuiteTestHelpers;

namespace Olympus_2.Tests.Suites;

/// <summary>Suite version lifecycle: one draft, copy, immutability of published versions, retire, delete, hash check.</summary>
public sealed class SuiteLifecycleTests : IDisposable
{
    private readonly TestDatabase _db;

    public SuiteLifecycleTests()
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

    private int CtSuiteId => SuiteManager.GetSuiteByModality("CT")!.Id;

    private int InsertPublished(int number, string? definition = null, string? hash = null)
    {
        var text = definition ?? new SuiteDefinition().ToJson();
        var version = new SuiteVersion
        {
            SuiteId = CtSuiteId, State = SuiteStates.Published, VersionNumber = number, Definition = text,
            SchemaVersion = SuiteDefinition.CurrentSchemaVersion, ContentHash = hash ?? SuiteJson.ComputeHash(SuiteJson.CanonicalOfStored(text)),
            CreatedDate = DateTime.UtcNow, PublishedDate = DateTime.UtcNow
        };
        using var c = _db.Open();
        using var t = c.BeginTransaction();
        var id = SuiteManager.InsertVersion(t, version);
        t.Commit();
        return id;
    }

    private void IncludeInPublishedRelease(int versionId)
    {
        using var c = _db.Open();
        using var t = c.BeginTransaction();
        var releaseId = ReleaseManager.InsertRelease(t, new Release { Name = "Lifecycle " + Guid.NewGuid().ToString("N"), State = SuiteStates.Published });
        ReleaseManager.InsertItem(t, new ReleaseItem { ReleaseId = releaseId, Modality = "CT", SuiteVersionId = versionId });
        t.Commit();
    }

    [Fact]
    public void Creates_a_suite_with_a_normalised_modality_and_one_per_modality()
    {
        // Every modality that the seed does not use is free; remove the CT suite's versions to reuse the modality name.
        var existing = SuiteManager.GetSuites().Select(s => s.Modality).ToHashSet();
        var free = Modalities.All
            .FirstOrDefault(m => !existing.Contains(m));
        if (free is not null)
        {
            var suite = SuiteManager.CreateSuite(free.ToUpperInvariant(), " Extra ", "d");
            Assert.Equal(free, suite.Modality);
            Assert.Equal("Extra", suite.Name);
            Assert.NotNull(SuiteManager.GetSuiteByModality(free));
        }
        Assert.Throws<SuiteLifecycleException>(() => SuiteManager.CreateSuite("ct", "Again", null));
    }

    [Fact]
    public void A_suite_has_at_most_one_draft()
    {
        var draft = SuiteManager.CreateDraft(CtSuiteId, null);
        Assert.Equal(SuiteStates.Draft, draft.State);
        Assert.Null(draft.VersionNumber);
        var ex = Assert.Throws<SuiteLifecycleException>(() => SuiteManager.CreateDraft(CtSuiteId, null));
        Assert.Contains("already has a draft", ex.Message);
    }

    [Fact]
    public void A_draft_can_be_copied_from_a_published_version_but_not_from_a_draft()
    {
        var published = InsertPublished(50, new SuiteDefinition { Equipment = { "Phantom" } }.ToJson());
        var copy = SuiteManager.CreateDraft(CtSuiteId, published);
        Assert.Equal(published, copy.BasedOnVersionId);
        Assert.Equal(SuiteManager.GetVersion(published)!.Definition, copy.Definition);
        Assert.Equal(SuiteManager.GetVersion(published)!.SchemaVersion, copy.SchemaVersion);

        SuiteManager.DeleteDraft(copy.Id);
        var empty = SuiteManager.CreateDraft(CtSuiteId, null);
        Assert.Throws<SuiteLifecycleException>(() => SuiteManager.CreateDraft(CtSuiteId, empty.Id));
    }

    [Fact]
    public void A_draft_can_be_saved_and_deleted()
    {
        var draft = SuiteManager.CreateDraft(CtSuiteId, null);
        SuiteManager.SaveDraft(draft.Id, new SuiteDefinition { Equipment = { "Water phantom" } });
        var saved = SuiteManager.GetVersion(draft.Id)!;
        Assert.Contains("Water phantom", saved.Definition);
        Assert.NotNull(saved.ModifiedDate);

        SuiteManager.DeleteDraft(draft.Id);
        Assert.Null(SuiteManager.GetVersion(draft.Id));
        Assert.Null(SuiteManager.GetDraft(CtSuiteId));
    }

    [Fact]
    public void A_published_version_cannot_be_saved_or_deleted()
    {
        var id = InsertPublished(50);
        var before = SuiteManager.GetVersion(id)!.Definition;
        Assert.Throws<SuiteLifecycleException>(() => SuiteManager.SaveDraft(id, new SuiteDefinition { Equipment = { "x" } }));
        Assert.Throws<SuiteLifecycleException>(() => SuiteManager.DeleteDraft(id));
        Assert.Equal(before, SuiteManager.GetVersion(id)!.Definition);
    }

    [Fact]
    public void Retiring_a_published_version_is_audited_and_final()
    {
        var id = InsertPublished(50);
        SuiteManager.Retire(id);
        var retired = SuiteManager.GetVersion(id)!;
        Assert.Equal(SuiteStates.Retired, retired.State);
        Assert.NotNull(retired.RetiredDate);
        Assert.Equal(1, Scalar(_db, $"SELECT COUNT(*) FROM AuditLog WHERE Entity = 'TestSuiteVersion' AND EntityID = '{id}' AND Action = 'Retired'"));

        Assert.Throws<SuiteLifecycleException>(() => SuiteManager.Retire(id));   // no un-retire, and not retired twice
        var copy = SuiteManager.CreateDraft(CtSuiteId, id);                       // a retired version can be copied
        Assert.Equal(id, copy.BasedOnVersionId);
    }

    [Fact]
    public void Retiring_is_refused_while_a_published_release_includes_the_version()
    {
        var id = InsertPublished(50);
        IncludeInPublishedRelease(id);
        Assert.Throws<SuiteLifecycleException>(() => SuiteManager.Retire(id));
        Assert.Equal(SuiteStates.Published, SuiteManager.GetVersion(id)!.State);
    }

    [Fact]
    public void A_suite_with_a_published_version_cannot_be_deleted_but_an_empty_one_can()
    {
        Assert.Throws<SuiteLifecycleException>(() => SuiteManager.DeleteSuite(CtSuiteId));   // the seed publishes version 1

        var existing = SuiteManager.GetSuites().Select(s => s.Modality).ToHashSet();
        var free = Modalities.All
            .FirstOrDefault(m => !existing.Contains(m));
        if (free is null) return;
        var suite = SuiteManager.CreateSuite(free, "Temp", null);
        SuiteManager.CreateDraft(suite.Id, null);
        SuiteManager.DeleteSuite(suite.Id);
        Assert.Null(SuiteManager.GetSuiteByModality(free));
        Assert.Equal(0, Scalar(_db, $"SELECT COUNT(*) FROM TestSuiteVersions WHERE SuiteID = {suite.Id}"));
    }

    [Fact]
    public void Only_an_administrator_can_change_suites()
    {
        var id = InsertPublished(50);
        var physicist = UserManager.GetUser(UserManager.AddUser(new User { Username = "phys", FirstName = "Pat", AccessLevel = AccessLevels.Physicist }, "phys-pass"))!;
        GlobalConfig.currentUser = physicist;
        Assert.Throws<UnauthorizedAccessException>(() => SuiteManager.CreateSuite("MRI", "x", null));
        Assert.Throws<UnauthorizedAccessException>(() => SuiteManager.CreateDraft(CtSuiteId, null));
        Assert.Throws<UnauthorizedAccessException>(() => SuiteManager.Retire(id));
        Assert.Throws<UnauthorizedAccessException>(() => SuiteManager.DeleteSuite(CtSuiteId));
    }

    [Fact]
    public void The_hash_check_detects_a_changed_definition()
    {
        var id = InsertPublished(50);
        Assert.True(SuiteManager.IsHashValid(id));
        using (var c = _db.Open())
            Db.Execute(c, "UPDATE TestSuiteVersions SET Definition = $d WHERE ID = $id", ("$d", "{\"equipment\":[\"tampered\"]}"), ("$id", id));
        Assert.False(SuiteManager.IsHashValid(id));
        Assert.False(SuiteManager.VerifyHash(SuiteManager.GetVersion(id)!));
    }
}
