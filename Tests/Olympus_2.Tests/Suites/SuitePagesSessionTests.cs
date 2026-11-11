using System.Reflection;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services.Reporting.Blocks;
using Olympus_2.Tests.Infrastructure;
using TestResult = Olympus_2.Models.Testing.TestResult;
namespace Olympus_2.Tests.Suites;
public class SuitePagesSessionTests
{
    [Fact] public void A_session_stamped_with_a_layer_resolves_the_same_pages_later()
    {
        using var db = TestDatabase.Create(includeSuites:true); db.SkipAdminPasswordChange(); GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        try
        {
            var manager = new SuiteManager(); var d = PageFixtures.Definition(); var suite = manager.GetSuiteByModality("CT")!;
            var version = new SuiteVersion { SuiteId = suite.Id, VersionNumber = 100, SchemaVersion = 4, State = SuiteStates.Published, Definition = SuiteJson.Canonical(d) };
            using (var c = db.Open()) { using var tx = c.BeginTransaction(); version.Id = SuiteManager.InsertVersion(tx,version); tx.Commit(); }
            var session = new TestSession { UnitId = 1, UnitType = "CT", ProtocolName = "Pages", Status = TestSession.Draft, SuiteVersionId = version.Id, OverrideMake = "Acme", TestDate = new DateTime(2026,11,10) };
            TestManager.SaveSession(session); var loaded = TestManager.GetSession(session.Id!.Value)!;
            var resolved = SuiteResolver.Resolve(manager.GetVersion(loaded.SuiteVersionId)!.ParseDefinition(),loaded.OverrideMake,loaded.OverrideModel);
            Assert.Equal(new[] { "70 kVp", "90 kVp", "110 kVp" }, resolved.Pages[0].Tables[0].Rows.Labels);
            Assert.Equal(SuiteJson.Canonical(d),manager.GetVersion(version.Id)!.Definition);
        }
        finally { GlobalConfig.currentUser = null; }
    }
    [Fact] public void Seeded_old_sessions_re_save_InputData_byte_identically()
    {
        using var db = TestDatabase.Create(includeSuites:true); db.SkipAdminPasswordChange(); GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        try
        {
            var s = new TestSession { UnitId = 1, UnitType = "CT", ProtocolName = "Old", Status = TestSession.Draft, TestDate = new DateTime(2026,11,10), Results = { new TestResult { TestId = "x", TestName = "Old", Inputs = { ["x#1"] = "12.3", ["x:target"] = "12", ["x#2"] = "12.4" } } } };
            TestManager.SaveSession(s); var before = SuiteTestHelpers.Text(db,$"SELECT InputData FROM TestResults WHERE SessionID = {s.Id}"); var loaded = TestManager.GetSession(s.Id!.Value)!; TestManager.SaveSession(loaded);
            Assert.Equal(before,SuiteTestHelpers.Text(db,$"SELECT InputData FROM TestResults WHERE SessionID = {s.Id}"));
        }
        finally { GlobalConfig.currentUser = null; }
    }
    [Fact] public void A_session_with_page_keys_is_not_changed_by_the_two_readers_of_ReadingKeys()
    {
        var r = new TestResult { Inputs = { ["@p.t.x#1"] = "12", ["@p.c"] = "4", ["@p#rev"] = "1", ["x#1"] = "9" } }; var text = r.InputsJson();
        Assert.Null(TableBlocks.MultiReadingText(r,"@p.t.x")); var to = new TestResult();
        typeof(TestSessionFactory).GetMethod("CopyReadings",BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null,new object[] { r,new SuiteTest { Inputs = { new() { Id = "x", Readings = "n" } } },to });
        Assert.Single(to.Inputs); Assert.Equal("9",to.Inputs["x#1"]); Assert.Equal(text,r.InputsJson());
    }
    [Fact] public void A_stray_page_key_survives_a_save()
    {
        using var db = TestDatabase.Create(); db.SkipAdminPasswordChange(); GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        try
        {
            var s = new TestSession { UnitId = 1, UnitType = "CT", ProtocolName = "Old", Status = TestSession.Draft, TestDate = new DateTime(2026,11,10), Results = { new TestResult { TestId = "x", TestName = "Old", Inputs = { ["@stray.cell"] = "untouched" } } } };
            TestManager.SaveSession(s); var loaded = TestManager.GetSession(s.Id!.Value)!; Assert.Equal("untouched",Assert.Single(loaded.Results).Inputs["@stray.cell"]); TestManager.SaveSession(loaded); Assert.Equal("untouched",Assert.Single(TestManager.GetSession(s.Id.Value)!.Results).Inputs["@stray.cell"]);
        }
        finally { GlobalConfig.currentUser = null; }
    }

    [Fact] public void A_seed_upgrade_preserves_stored_published_text_and_hashes()
    {
        using var db = TestDatabase.Create(includeSuites:true); var manager = new SuiteManager();
        var before = manager.GetSuites().SelectMany(s => manager.GetVersions(s.Id)).ToDictionary(v => v.Id,v => (v.Definition,v.ContentHash));
        DatabaseSchema.EnsureCreated();
        foreach (var (id,value) in before) { var v = manager.GetVersion(id)!; Assert.Equal(value.Definition,v.Definition); Assert.Equal(value.ContentHash,v.ContentHash); }
    }

    [Fact] public void Results_CSV_and_history_are_unchanged_by_page_keys()
    {
        using var db = TestDatabase.Create(); db.SkipAdminPasswordChange(); GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        try
        {
            var s = new TestSession { UnitId = 1, UnitType = "CT", ProtocolName = "Old", Status = TestSession.Complete, TestDate = new DateTime(2026,11,10), Results = { new TestResult { TestId = "x", TestName = "Old", ResultValue = 2, Status = TestStatus.Pass, Inputs = { ["x"] = "2" } } } };
            TestManager.SaveSession(s); var before = Olympus_2.Services.CsvWriter.Results(new[] { 1 }); var history = TestManager.GetResults(new[] { 1 }); Assert.Single(history);
            s.Results[0].Inputs["@p.t.x#1"] = "page entry"; s.Results[0].Inputs["@p#rev"] = "4"; TestManager.SaveSession(s);
            Assert.Equal(before,Olympus_2.Services.CsvWriter.Results(new[] { 1 })); Assert.Equal(history,TestManager.GetResults(new[] { 1 }));
        }
        finally { GlobalConfig.currentUser = null; }
    }
}
