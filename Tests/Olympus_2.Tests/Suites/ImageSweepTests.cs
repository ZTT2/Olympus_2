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

    /// <summary>A reference that cannot be read must never make a picture look unused: the references throw and the sweep deletes nothing.</summary>
    [Theory]
    [InlineData("missing library table")]
    [InlineData("missing version table")]
    [InlineData("unreadable version definition")]
    [InlineData("unreadable library entry")]
    public void When_the_references_cannot_be_read_the_sweep_deletes_nothing(string failure)
    {
        var store = new ContentImageStore(_subfolder);
        var now = DateTime.UtcNow;
        var oldOrphan = WriteFile("old-orphan.png", now.AddDays(-400));
        var oldReferenced = WriteFile("old-referenced.png", now.AddDays(-400));
        InsertVersion(SuiteStates.Published, 94, DefinitionWithImage("p", Image("old-referenced.png")));
        using (var c = _db.Open())
        {
            switch (failure)
            {
                case "missing library table": Db.Execute(c, "DROP TABLE TestLibrary"); break;
                case "missing version table": Db.Execute(c, "DROP TABLE TestSuiteVersions"); break;
                case "unreadable version definition": Db.Execute(c, "UPDATE TestSuiteVersions SET Definition = '{ not json' WHERE VersionNumber = 94"); break;
                default: TestLibrary.Save("Broken", null, WithImage("l", Image("lib.png"))); Db.Execute(c, "UPDATE TestLibrary SET Definition = '[1,2'"); break;
            }
        }

        Assert.ThrowsAny<Exception>(() => _manager.ReferencedImages());
        var deleted = SuiteImageSweep.SweepImages(store, _manager, now);

        Assert.Equal(0, deleted);
        Assert.True(File.Exists(oldOrphan));
        Assert.True(File.Exists(oldReferenced));
    }

    /// <summary>A picture named by a draft, a published version, a retired version, a library entry or an override op is kept however old it is, and a saved test session on a version does not change that.</summary>
    [Fact]
    public void SweepImages_keeps_every_referenced_picture_whatever_its_age()
    {
        var store = new ContentImageStore(_subfolder);
        var now = DateTime.UtcNow;
        var old = now.AddDays(-400);
        var draft = _manager.GetDraft(CtSuiteId) ?? _manager.CreateDraft(CtSuiteId, null);
        _manager.SaveDraft(draft.Id, new SuiteDefinition { Tests = { WithImage("d", Image("draft.png")) } });
        InsertVersion(SuiteStates.Published, 91, DefinitionWithImage("p", Image("published.png")));
        InsertVersion(SuiteStates.Retired, 92, DefinitionWithImage("r", Image("retired.png")));
        TestLibrary.Save("Library picture test", null, WithImage("l", Image("library.png")));
        var layer = new OverrideLayer { Make = "Siemens" };
        layer.Ops.Add(new OverrideOp { Op = OverrideOp.Add, Test = WithImage("o", Image("op.png")) });
        InsertVersion(SuiteStates.Published, 93, new SuiteDefinition { Overrides = { layer } }.ToJson());
        var names = new[] { "draft.png", "published.png", "retired.png", "library.png", "op.png" };
        var files = names.Select(n => WriteFile(n, old)).ToList();
        var orphan = WriteFile("orphan.png", old);

        // A saved test session run on the retired version: sessions hold the version's id, never a copy of its pictures.
        var unit = _db.AddSiteAndUnit().Unit;
        var session = Olympus_2.Tests.Integration.TestingTestData.CompleteSession(unit, DateTime.Today);
        using (var c = _db.Open())
            session.SuiteVersionId = Db.Query(c, "SELECT ID FROM TestSuiteVersions WHERE VersionNumber = 92", r => r.GetInt32(0)).Single();
        TestManager.SaveSession(session);

        var deleted = SuiteImageSweep.SweepImages(store, _manager, now);

        Assert.Equal(1, deleted);
        Assert.All(files, f => Assert.True(File.Exists(f), f));
        Assert.False(File.Exists(orphan));
    }

    /// <summary>The 30-day rule: an unreferenced picture is kept at 29 days and deleted at 31.</summary>
    [Fact]
    public void SweepImages_keeps_an_unreferenced_picture_younger_than_30_days_and_deletes_an_older_one()
    {
        var store = new ContentImageStore(_subfolder);
        var now = DateTime.UtcNow;
        var young = WriteFile("young.png", now.AddDays(-29));
        var fresh = WriteFile("fresh.png", now);
        var older = WriteFile("older.png", now.AddDays(-31));

        var deleted = SuiteImageSweep.SweepImages(store, _manager, now);

        Assert.Equal(1, deleted);
        Assert.True(File.Exists(young));
        Assert.True(File.Exists(fresh));
        Assert.False(File.Exists(older));
    }

    /// <summary>An import stores its pictures before the draft that names them is saved. If the draft is never saved (the import is cancelled or fails) the pictures are unreferenced but new, so a sweep right then keeps them.</summary>
    [Fact]
    public void SweepImages_keeps_the_pictures_of_an_import_that_has_not_saved_its_draft_yet()
    {
        using var bitmap = new SkiaSharp.SKBitmap(24, 16);
        bitmap.Erase(SkiaSharp.SKColors.Orange);
        using var data = SkiaSharp.SKImage.FromBitmap(bitmap).Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
        var definition = new SuiteDefinition { Tests = { WithImage("imp", "TestSuites/images/hand-edited-name.png") } };
        var result = _manager.StoreImportedImages(definition,
            new Dictionary<string, byte[]> { ["TestSuites/images/hand-edited-name.png"] = data.ToArray() });
        Assert.True(result.Ok);
        var stored = definition.Tests[0].Walkthrough.Steps[0].Image!;
        var imported = new ContentImageStore("TestSuites/images");
        try
        {
            Assert.True(imported.Exists(stored));
            Assert.DoesNotContain(stored, _manager.ReferencedImages());   // no draft names it yet

            var deleted = SuiteImageSweep.SweepImages(imported, _manager, DateTime.UtcNow);

            Assert.Equal(0, deleted);
            Assert.True(imported.Exists(stored));
        }
        finally
        {
            if (imported.Resolve(stored) is { } file) File.Delete(file);
        }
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
