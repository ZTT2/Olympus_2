using System.Text.Json.Nodes;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Suites;

/// <summary>The orphan sweep of test suite step images: which pictures the database names, and the start-up sweep that deletes old unused ones.</summary>
public sealed class ImageSweepTests : IDisposable
{
    private readonly TestDatabase _db;
    private readonly SuiteManager _manager = new();
    private readonly string _subfolder = "TestSuites/images-sweep-" + Guid.NewGuid().ToString("N");

    public ImageSweepTests()
    {
        _db = TestDatabase.Create(includeSuites: true);
        _db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
    }

    public void Dispose()
    {
        GlobalConfig.currentUser = null;
        if (Directory.Exists(FolderPath())) Directory.Delete(FolderPath(), recursive: true);
        _db.Dispose();
    }

    private int CtSuiteId => _manager.GetSuiteByModality("CT")!.Id;

    private string FolderPath() => Path.Combine(GlobalConfig.assetsRoot, _subfolder.Replace('/', Path.DirectorySeparatorChar));

    private string Image(string name) => _subfolder + "/" + name;

    private static SuiteTest WithImage(string id, string image) => new()
    {
        Id = id, Name = id,
        Walkthrough = new TestWalkthrough { Steps = { new WalkthroughStep { Text = "Do it", Image = image } } }
    };

    private static string DefinitionWithImage(string testId, string image) =>
        new SuiteDefinition { Tests = { WithImage(testId, image) } }.ToJson();

    private void InsertVersion(string state, int number, string definition)
    {
        var version = new SuiteVersion
        {
            SuiteId = CtSuiteId, State = state, VersionNumber = number, Definition = definition,
            SchemaVersion = SuiteDefinition.CurrentSchemaVersion, CreatedDate = DateTime.UtcNow, PublishedDate = DateTime.UtcNow
        };
        using var c = _db.Open();
        using var t = c.BeginTransaction();
        SuiteManager.InsertVersion(t, version);
        t.Commit();
    }

    private string WriteFile(string name, DateTime lastWriteUtc)
    {
        Directory.CreateDirectory(FolderPath());
        var path = Path.Combine(FolderPath(), name);
        File.WriteAllBytes(path, new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A });
        File.SetLastWriteTimeUtc(path, lastWriteUtc);
        return path;
    }

    /// <summary>A draft, a published and a retired version, and a test library entry each name a picture; a fifth picture is named by nothing.</summary>
    [Fact]
    public void ReferencedImages_includes_pictures_named_by_every_state_and_the_test_library()
    {
        var draftImage = Image("draft.png");
        var publishedImage = Image("published.png");
        var retiredImage = Image("retired.png");
        var libraryImage = Image("library.png");
        var orphan = Image("orphan.png");

        var draft = _manager.GetDraft(CtSuiteId) ?? _manager.CreateDraft(CtSuiteId, null);
        _manager.SaveDraft(draft.Id, new SuiteDefinition { Tests = { WithImage("d", draftImage) } });
        InsertVersion(SuiteStates.Published, 91, DefinitionWithImage("p", publishedImage));
        InsertVersion(SuiteStates.Retired, 92, DefinitionWithImage("r", retiredImage));
        TestLibrary.Save("Library picture test", null, WithImage("l", libraryImage));

        var images = _manager.ReferencedImages();

        Assert.Contains(draftImage, images);
        Assert.Contains(publishedImage, images);
        Assert.Contains(retiredImage, images);
        Assert.Contains(libraryImage, images);
        Assert.DoesNotContain(orphan, images);
    }

    /// <summary>Pictures named inside an override op's test and inside a patch op's walkthrough steps count as in use; a text-only patch step names none.</summary>
    [Fact]
    public void ReferencedImages_includes_pictures_named_by_override_ops_and_patches()
    {
        var replaceImage = Image("replace.png");
        var patchImage = Image("patch.png");
        var patch = JsonNode.Parse("{\"walkthrough\":{\"steps\":[\"Text only\",{\"text\":\"Step\",\"image\":\"" + patchImage + "\"}]}}")!.AsObject();
        var definition = new SuiteDefinition
        {
            Overrides =
            {
                new OverrideLayer
                {
                    Make = "Acme",
                    Ops =
                    {
                        new OverrideOp { Op = OverrideOp.Replace, Id = "t", Test = WithImage("t", replaceImage) },
                        new OverrideOp { Op = OverrideOp.Patch, Id = "t", Set = patch }
                    }
                }
            }
        };
        InsertVersion(SuiteStates.Published, 93, definition.ToJson());

        var images = _manager.ReferencedImages();

        Assert.Contains(replaceImage, images);
        Assert.Contains(patchImage, images);
        Assert.Equal(2, images.Count);
    }

    /// <summary>A missing test library table is "not set up yet": the references still come from the suite versions and nothing throws.</summary>
    [Fact]
    public void ReferencedImages_treats_a_missing_test_library_table_as_empty()
    {
        var publishedImage = Image("published-no-library.png");
        InsertVersion(SuiteStates.Published, 94, DefinitionWithImage("p", publishedImage));
        using (var c = _db.Open()) Db.Execute(c, "DROP TABLE TestLibrary");

        var images = _manager.ReferencedImages();

        Assert.Contains(publishedImage, images);
    }

    /// <summary>A folder that does not exist yet has nothing to sweep: the count is zero and nothing throws.</summary>
    [Fact]
    public void SweepImages_returns_zero_when_the_folder_does_not_exist()
    {
        var store = new ContentImageStore(_subfolder);

        var deleted = SuiteImageSweep.SweepImages(store, _manager, DateTime.UtcNow);

        Assert.Equal(0, deleted);
    }

    /// <summary>The sweep deletes the old unreferenced picture, keeps the old referenced one and the recent unreferenced one, and returns the count.</summary>
    [Fact]
    public void SweepImages_deletes_only_old_unreferenced_pictures()
    {
        var store = new ContentImageStore(_subfolder);
        var now = DateTime.UtcNow;
        var oldReferenced = WriteFile("old-referenced.png", now.AddDays(-40));
        var oldOrphan = WriteFile("old-orphan.png", now.AddDays(-40));
        var recentOrphan = WriteFile("recent-orphan.png", now.AddDays(-2));
        InsertVersion(SuiteStates.Published, 95, DefinitionWithImage("s", Image("old-referenced.png")));

        var deleted = SuiteImageSweep.SweepImages(store, _manager, now);

        Assert.Equal(1, deleted);
        Assert.False(File.Exists(oldOrphan));
        Assert.True(File.Exists(oldReferenced));
        Assert.True(File.Exists(recentOrphan));
    }
}
