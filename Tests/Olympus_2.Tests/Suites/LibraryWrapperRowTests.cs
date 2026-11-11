using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Suites;

/// <summary>Test library rows that own input pages (S§7.2a): the wrapper round trip, bare rows unchanged, Update keeping pages, and the image sweep reading wrappers.</summary>
public sealed class LibraryWrapperRowTests : IDisposable
{
    private readonly TestDatabase _db;

    public LibraryWrapperRowTests()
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

    private static SuiteTest Test(string image = "") => new()
    {
        Id = "kv", Name = "kV check", Formula = "{data.kvp_run.avg}",
        Walkthrough = new TestWalkthrough { Steps = { new WalkthroughStep { Text = "Step", Image = string.IsNullOrEmpty(image) ? null : image } } }
    };

    private static SuitePage Page(string id = "kvp_run") => new() { Id = id, Name = "kVp run", Test = "kv" };

    private static string Stored(int id)
    {
        using var c = Db.Open();
        return Db.Query(c, "SELECT Definition FROM TestLibrary WHERE ID = $id", r => r.GetString(0), ("$id", id)).Single();
    }

    [Fact]
    public void A_test_with_owned_pages_is_stored_as_a_wrapper_and_read_back_with_its_pages()
    {
        var id = TestLibrary.Save("With page", "CT", Test(), new[] { Page() });

        var json = Stored(id);
        var entry = TestLibrary.Get(id)!;

        Assert.Contains("\"schemaVersion\":4", json.Replace(" ", ""));
        Assert.Equal("kv", entry.Test.Id);
        Assert.Equal("kvp_run", Assert.Single(entry.Pages).Id);
    }

    [Fact]
    public void A_wrapper_read_ignores_unknown_keys()
    {
        using (var c = Db.Open())
            Db.Execute(c, "INSERT INTO TestLibrary (Name, Modality, Definition, ModifiedBy) VALUES ('Future', NULL, '{\"schemaVersion\":9,\"extra\":1,\"test\":{\"id\":\"kv\",\"name\":\"kV\",\"later\":true},\"pages\":[{\"id\":\"p\",\"name\":\"P\",\"unknown\":[]}]}', 'admin')");

        var entry = TestLibrary.List().Single();

        Assert.Equal("kv", entry.Test.Id);
        Assert.Equal("p", Assert.Single(entry.Pages).Id);
    }

    [Fact]
    public void Update_without_pages_keeps_the_stored_pages_and_with_a_list_replaces_them()
    {
        var id = TestLibrary.Save("Keep", null, Test(), new[] { Page() });

        TestLibrary.Update(id, "Keep", null, Test());
        Assert.Equal("kvp_run", Assert.Single(TestLibrary.Get(id)!.Pages).Id);

        TestLibrary.Update(id, "Keep", null, Test(), new[] { Page("other") });
        Assert.Equal("other", Assert.Single(TestLibrary.Get(id)!.Pages).Id);

        TestLibrary.Update(id, "Keep", null, Test(), new List<SuitePage>());
        Assert.Empty(TestLibrary.Get(id)!.Pages);
        Assert.DoesNotContain("schemaVersion", Stored(id));
    }

    [Fact]
    public void A_bare_row_stays_byte_identical_and_old_rows_read_unchanged()
    {
        var withNull = TestLibrary.Save("Bare", null, Test());
        var withEmpty = TestLibrary.Save("Bare empty", null, Test(), new List<SuitePage>());
        using (var c = Db.Open())
            Db.Execute(c, "INSERT INTO TestLibrary (Name, Modality, Definition, ModifiedBy) VALUES ('Old', 'CT', '{\"id\":\"old\",\"name\":\"Old\"}', 'admin')");

        Assert.Equal(Stored(withNull), Stored(withEmpty));
        Assert.DoesNotContain("schemaVersion", Stored(withNull));
        Assert.Empty(TestLibrary.Get(withNull)!.Pages);
        var old = TestLibrary.List("CT").Single(e => e.Name == "Old");
        Assert.Equal("old", old.Test.Id);
        Assert.Empty(old.Pages);
    }

    [Fact]
    public void ReferencedImages_sees_the_step_images_of_a_wrapper_and_an_unreadable_entry_still_throws()
    {
        TestLibrary.Save("Pictured", null, Test("pics/step.png"), new[] { Page() });
        var manager = new SuiteManager();

        Assert.Contains("pics/step.png", manager.ReferencedImages());

        using (var c = Db.Open()) Db.Execute(c, "UPDATE TestLibrary SET Definition = '[1,2'");
        Assert.ThrowsAny<Exception>(() => manager.ReferencedImages());
    }
}
