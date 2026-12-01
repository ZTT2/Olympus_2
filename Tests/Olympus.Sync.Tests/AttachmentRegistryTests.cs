using System.Security.Cryptography;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;

namespace Olympus.Sync.Tests;

/// <summary>The sync file registry (design §4.3, §9; D146): registration, hashing, missing files, pruning, JSON paths.</summary>
public sealed class AttachmentRegistryTests
{
    private static string Write(string relative, string content)
    {
        var full = Path.Combine(GlobalConfig.assetsRoot, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content);
        return full;
    }

    private static string Sha(string full) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(full)));

    [Fact]
    public void A_registered_file_is_hashed_rehashed_when_it_changes_and_marked_missing_when_gone()
    {
        using var db = TestDatabase.Create();
        using var c = db.Open();
        var name = $"Sites/hash_{Guid.NewGuid():N}.png";
        var full = Write(name, "one");
        SyncRows.Insert(c, SyncSchema.Find("Sites")!, new Dictionary<string, object?> { ["Photopath"] = name });

        SyncAttachmentHasher.RunPass(c, GlobalConfig.assetsRoot, TestContext.Current.CancellationToken);
        Assert.Equal(Sha(full), Db.Query(c, "SELECT Sha256 FROM SyncAttachments WHERE LocalPath = $p", r => r.GetString(0), ("$p", name)).Single());

        File.WriteAllText(full, "two, longer");
        Assert.Equal(1, SyncAttachmentHasher.RunPass(c, GlobalConfig.assetsRoot, TestContext.Current.CancellationToken));
        Assert.Equal(Sha(full), Db.Query(c, "SELECT Sha256 FROM SyncAttachments WHERE LocalPath = $p", r => r.GetString(0), ("$p", name)).Single());
        Assert.Equal(0, SyncAttachmentHasher.RunPass(c, GlobalConfig.assetsRoot, TestContext.Current.CancellationToken));   // unchanged: not hashed again

        File.Delete(full);
        SyncAttachmentHasher.RunPass(c, GlobalConfig.assetsRoot, TestContext.Current.CancellationToken);
        Assert.Equal("Missing", Db.Query(c, "SELECT State FROM SyncAttachments WHERE LocalPath = $p", r => r.GetString(0), ("$p", name)).Single());
    }

    [Fact]
    public void An_entry_whose_record_no_longer_names_the_file_is_removed()
    {
        using var db = TestDatabase.Create();
        using var c = db.Open();
        var row = SyncRows.Insert(c, SyncSchema.Find("Sites")!, new Dictionary<string, object?> { ["Photopath"] = "Sites/old.png" });
        Db.Execute(c, "UPDATE Sites SET Photopath = 'Sites/new.png' WHERE rowid = $r", ("$r", row));
        Assert.Equal(2, Db.ScalarLong(c, "SELECT COUNT(*) FROM SyncAttachments WHERE OwnerTable = 'Sites'"));

        SyncAttachmentHasher.Prune(c);
        Assert.Equal(["Sites/new.png"], Db.Query(c, "SELECT LocalPath FROM SyncAttachments WHERE OwnerTable = 'Sites'", r => r.GetString(0)));
    }

    [Fact]
    public void The_files_inside_a_floorplan_are_registered_and_pruned_with_it()
    {
        using var db = TestDatabase.Create();
        using var c = db.Open();
        const string plan = """{"UnderlayPath":"Shielding/u.png","Items":[{"ImagePath":"Shielding/i.png"},{"ImagePath":null}]}""";
        var row = SyncRows.Insert(c, SyncSchema.Find("ShieldingDesigns")!, new Dictionary<string, object?> { ["FloorplanData"] = plan, ["Status"] = "Draft" });

        SyncAttachmentHasher.RunPass(c, GlobalConfig.assetsRoot, TestContext.Current.CancellationToken);
        Assert.Equal(["Shielding/i.png", "Shielding/u.png"],
            Db.Query(c, "SELECT LocalPath FROM SyncAttachments WHERE ColumnName = 'FloorplanData' ORDER BY LocalPath", r => r.GetString(0)));

        Db.Execute(c, """UPDATE ShieldingDesigns SET FloorplanData = '{"UnderlayPath":"Shielding/u.png","Items":[]}' WHERE rowid = $r""", ("$r", row));
        SyncAttachmentHasher.Prune(c);
        Assert.Equal(["Shielding/u.png"], Db.Query(c, "SELECT LocalPath FROM SyncAttachments WHERE ColumnName = 'FloorplanData'", r => r.GetString(0)));
    }

    [Fact]
    public void A_path_outside_the_Assets_folder_is_never_read()
    {
        using var db = TestDatabase.Create();
        using var c = db.Open();
        var outside = Path.Combine(TestEnvironment.Root, $"outside_{Guid.NewGuid():N}.png");
        File.WriteAllText(outside, "secret");
        SyncRows.Insert(c, SyncSchema.Find("Sites")!, new Dictionary<string, object?> { ["Photopath"] = outside });

        SyncAttachmentHasher.RunPass(c, GlobalConfig.assetsRoot, TestContext.Current.CancellationToken);
        Assert.Equal("Missing", Db.Query(c, "SELECT State FROM SyncAttachments WHERE LocalPath = $p", r => r.GetString(0), ("$p", outside)).Single());
    }
}
