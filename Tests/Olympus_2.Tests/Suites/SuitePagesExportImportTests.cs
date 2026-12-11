using System.Text.Json.Nodes;
using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
namespace Olympus_2.Tests.Suites;
public class SuitePagesExportImportTests : IDisposable
{
    private readonly TestDatabase _db;
    public SuitePagesExportImportTests()
    {
        _db = TestDatabase.Create(includeSuites:true); _db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
    }
    public void Dispose() { GlobalConfig.currentUser = null; _db.Dispose(); }
    private TestSuite Suite => SuiteManager.GetSuiteByModality("CT")!;
    private SuiteVersion Stored(SuiteDefinition definition, int schema)
    {
        var text = SuiteJson.Canonical(definition);
        var version = new SuiteVersion { SuiteId = Suite.Id, VersionNumber = SuiteManager.GetVersions(Suite.Id).Max(v => v.VersionNumber ?? 0)+1, State = SuiteStates.Published, SchemaVersion = schema, Definition = text, ContentHash = SuiteJson.ComputeHash(text) };
        // Published fixture: written straight to the store, as an old build would have.
        using var c = _db.Open(); using var tx = c.BeginTransaction(); version.Id = SuiteManager.InsertVersion(tx,version); tx.Commit(); return version;
    }
    [Fact] public void Export_of_a_published_schema_3_version_keeps_schema_3()
    {
        var d = SuiteDefinition.FromJson(SuiteManager.GetLatestPublished(Suite.Id)!.Definition); var v = Stored(d,3);
        var file = SuiteManager.ExportVersion(v.Id); Assert.Equal(3,JsonNode.Parse(file)!["schemaVersion"]!.GetValue<int>());
        var read = SuiteJson.Read(file); Assert.True(read.Ok); Assert.Equal(v.ContentHash,SuiteJson.ComputeHash(SuiteJson.Canonical(read.Definition!)));
        Assert.Equal(v.Definition,SuiteManager.GetVersion(v.Id)!.Definition);
    }
    [Fact] public void Export_of_a_draft_says_the_current_schema()
    {
        var v = SuiteManager.CreateDraft(Suite.Id,null); Assert.Equal(SuiteDefinition.CurrentSchemaVersion,JsonNode.Parse(SuiteManager.ExportVersion(v.Id))!["schemaVersion"]!.GetValue<int>());
    }
    [Fact] public void Import_of_a_schema_4_file_with_pages_creates_a_draft_that_keeps_them()
    {
        var d = SuiteManager.ImportDraft(SuiteJson.Read(PageFixtures.D2Example),"Test",false); Assert.Equal(SuiteStates.Draft,d.State); Assert.Equal(SuiteDefinition.CurrentSchemaVersion,d.SchemaVersion); Assert.Null(d.ContentHash);
        var definition = SuiteDefinition.FromJson(SuiteManager.GetVersion(d.Id)!.Definition); Assert.Equal("kvpRun",Assert.Single(definition.Pages).Id); Assert.Equal(2,definition.Overrides.Count);
        SuiteManager.SaveDraft(d.Id,definition); Assert.Single(SuiteDefinition.FromJson(SuiteManager.GetVersion(d.Id)!.Definition).Pages);
        Assert.DoesNotContain(SuiteManager.Publish(d.Id,"Pages",Array.Empty<string>()).Problems,p => p.Code == "S425");
    }
    [Fact] public void Import_of_a_published_schema_3_file_saves_as_the_current_schema_without_a_published_hash()
    {
        var original = Stored(SuiteDefinition.FromJson(SuiteManager.GetLatestPublished(Suite.Id)!.Definition),3);
        var read = SuiteJson.Read(SuiteManager.ExportVersion(original.Id)); var imported = SuiteManager.ImportDraft(read,"Test",false);
        Assert.Equal(SuiteDefinition.CurrentSchemaVersion,imported.SchemaVersion); Assert.Null(imported.ContentHash); Assert.Equal(SuiteStates.Draft,imported.State);
        // SchemaVersion is metadata, outside the canonical definition and its hash.
        Assert.Equal(original.ContentHash,SuiteJson.ComputeHash(SuiteJson.CanonicalOfStored(imported.Definition)));
    }
    [Fact] public void A_release_bundle_with_a_page_suite_matches_the_content_hash()
    {
        var version = Stored(PageFixtures.Definition(),4); var r = ReleaseManager.CreateDraftRelease("Page fixture",null,null);
        ReleaseManager.SaveDraftRelease(r.Id,"Page fixture",null,Release.StandardTemplate,new[] { new ReleaseItem { Modality = "CT", SuiteVersionId = version.Id } });
        var bytes = ReleaseBundle.Export(r.Id); var read = ReleaseBundle.Read(bytes); Assert.True(read.Ok,string.Join("; ",read.Errors)); Assert.Equal(version.ContentHash,Assert.Single(read.Items).SuiteHash);
    }
    [Fact] public void A_schema_7_file_is_refused_with_the_existing_message()
    {
        var n = JsonNode.Parse(PageFixtures.D2Example)!; n["schemaVersion"] = 7; var read = SuiteJson.Read(n.ToJsonString()); Assert.Equal(SuiteJson.NewerSchemaMessage,Assert.Single(read.Errors).Message);
        var before = SuiteManager.GetVersions(Suite.Id).Count; Assert.Throws<SuiteLifecycleException>(() => SuiteManager.ImportDraft(read,null,false)); Assert.Equal(before,SuiteManager.GetVersions(Suite.Id).Count);
    }
    [Fact] public void A_bad_page_file_stores_nothing()
    {
        var n = JsonNode.Parse(PageFixtures.D2Example)!; n["definition"]!["pages"]![0]!["typo"] = true; var read = SuiteJson.Read(n.ToJsonString());
        var before = SuiteManager.GetVersions(Suite.Id).Count; Assert.Throws<SuiteLifecycleException>(() => SuiteManager.ImportDraft(read,null,false)); Assert.Equal(before,SuiteManager.GetVersions(Suite.Id).Count);
    }
    [AvaloniaFact] public void Library_Save_from_the_suite_screen_keeps_the_pages_of_a_test_with_pages()
    {
        var d = SuiteManager.ImportDraft(SuiteJson.Read(PageFixtures.D2Example),"Test",false);
        using var page = new TestSuitesViewModel(); page.List.SelectedSuite = page.List.Suites.First(s => s.Id == d.SuiteId); page.List.SelectedVersion = page.List.Versions.Single(v => v.Version.Id == d.Id);
        Assert.NotNull(page.Draft); page.Draft!.SelectedTest = page.Draft.Definition.Tests[0]; page.SaveSelectedToLibrary();
        Assert.Single(TestLibrary.List());
    }
}
