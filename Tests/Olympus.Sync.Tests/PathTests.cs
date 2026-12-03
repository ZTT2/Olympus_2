using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus.Sync.Tests.Harness;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services.Sync;
using static Olympus.Sync.Tests.Harness.Fixtures;

namespace Olympus.Sync.Tests;

/// <summary>
/// File paths, the paths inside JSON columns and keyed settings rows on the wire (design OLY-19 §7, F3, F12; D162). Each
/// installation rebuilds a file's folder from its own row values; bytes move in Stage 4, so a pulled file is registered as
/// Missing with its hash.
/// </summary>
public sealed class PathTests
{
    /// <summary>A and B each make a unit first, so the same unit has a different local row ID on each.</summary>
    private static async Task<(SyncHarness H, Installation A, Installation B)> SwappedIdsAsync()
    {
        var h = new SyncHarness();
        var a = await h.AddAsync("A");
        var b = await h.AddAsync("B");
        h.AddSiteAndUnit(a, "SN-A", "Site A");
        h.AddSiteAndUnit(b, "SN-B", "Site B");
        await h.SyncAllAsync();
        Assert.NotEqual(h.UnitId(a, "SN-A"), h.UnitId(b, "SN-A"));
        return (h, a, b);
    }

    private static string Sha(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    [Fact]
    public async Task A_unit_report_file_lands_in_the_report_folder_of_the_receivers_own_unit()
    {
        var (h, a, b) = await SwappedIdsAsync();
        using var _ = h;
        var source = Path.Combine(h.Root, "Annual survey.pdf");
        var bytes = "%PDF-1.7 report"u8.ToArray();
        File.WriteAllBytes(source, bytes);
        var unitOnA = h.UnitId(a, "SN-A");
        h.As(a, () => UnitReportManager.AddReport(new UnitReport { UnitID = unitOnA, Title = "Annual" }, source));

        await h.SyncAllAsync();

        var uid = Scalar(a, "SELECT Uid FROM UnitReports")!;
        Assert.Equal($"Reports/{unitOnA}/Annual survey.pdf", Scalar(a, "SELECT FilePath FROM UnitReports WHERE Uid = $u", ("$u", uid)));
        Assert.Equal($"Reports/{h.UnitId(b, "SN-A")}/Annual survey.pdf", Scalar(b, "SELECT FilePath FROM UnitReports WHERE Uid = $u", ("$u", uid)));
        // The service holds the tail and the hash, never A's folder (its local unit row ID).
        var stored = h.Service<Olympus.SyncService.Data.IRowStore>().Find(uid)!.Payload;
        Assert.Contains("\"path\":\"Annual survey.pdf\"", stored);
        Assert.Contains(Sha(bytes), stored);
        // B knows the file it still has to fetch (Stage 4).
        Assert.Equal("Missing", Scalar(b, "SELECT State FROM SyncAttachments WHERE OwnerUid = $u", ("$u", uid)));
        Assert.Equal(Sha(bytes), Scalar(b, "SELECT Sha256 FROM SyncAttachments WHERE OwnerUid = $u", ("$u", uid)));
        Projection.AssertConverged(a, b, "UnitReports");
        Assert.Equal((0, 0), ((await h.SyncAsync(a)).Pushed, (await h.SyncAsync(b)).Pushed));
    }

    [Fact]
    public async Task Paths_inside_a_verifications_floor_plan_snapshot_move_to_the_receivers_verification_folder()
    {
        var (h, a, b) = await SwappedIdsAsync();
        using var _ = h;
        var table = SyncSchema.Find("ShieldingVerifications")!;
        long Insert(Installation at, string serial)
        {
            var unit = h.UnitId(at, serial);
            using var c = at.Open();
            var design = SyncRows.Insert(c, SyncSchema.Find("ShieldingDesigns")!,
                new Dictionary<string, object?> { ["UnitID"] = unit, ["Status"] = "Draft", ["FloorplanImagePath"] = null, ["FloorplanData"] = null });
            return SyncRows.Insert(c, table, new Dictionary<string, object?>
            {
                ["DesignID"] = design, ["UnitID"] = unit, ["Status"] = "Draft", ["SourceInstrumentID"] = null, ["MeterInstrumentID"] = null,
                ["SignedDate"] = null
            });
        }

        Insert(b, "SN-B");   // B's own verification takes the first row ID there
        var idOnA = Insert(a, "SN-A");
        var image = $"Shielding/Verifications/{idOnA}/floorplan-abc/plan.png";
        var bytes = new byte[] { 137, 80, 78, 71, 1, 2, 3 };
        Directory.CreateDirectory(Path.Combine(a.Context.AssetsRoot, "Shielding", "Verifications", idOnA.ToString(), "floorplan-abc"));
        File.WriteAllBytes(Path.Combine(a.Context.AssetsRoot, image.Replace('/', Path.DirectorySeparatorChar)), bytes);
        var data = new JsonObject { ["UnderlayPath"] = $"Shielding/Verifications/{idOnA}/floorplan-abc/under.png" }.ToJsonString();
        var snapshot = new JsonObject { ["FloorplanImagePath"] = image, ["FloorplanData"] = data }.ToJsonString();
        using (var c = a.Open()) Db.Execute(c, "UPDATE ShieldingVerifications SET FloorplanSnapshot = $s WHERE ID = $id", ("$s", snapshot), ("$id", idOnA));
        var uid = Scalar(a, "SELECT Uid FROM ShieldingVerifications WHERE ID = $id", ("$id", idOnA))!;

        await h.SyncAllAsync();

        var idOnB = Count(b, "SELECT ID FROM ShieldingVerifications WHERE Uid = $u", ("$u", uid));
        Assert.NotEqual(idOnA, idOnB);
        var onB = JsonNode.Parse(Scalar(b, "SELECT FloorplanSnapshot FROM ShieldingVerifications WHERE Uid = $u", ("$u", uid))!)!;
        Assert.Equal($"Shielding/Verifications/{idOnB}/floorplan-abc/plan.png", onB["FloorplanImagePath"]!.GetValue<string>());
        Assert.Equal($"Shielding/Verifications/{idOnB}/floorplan-abc/under.png",
            JsonNode.Parse(onB["FloorplanData"]!.GetValue<string>())!["UnderlayPath"]!.GetValue<string>());
        Assert.Equal(Sha(bytes), Scalar(b, "SELECT Sha256 FROM SyncAttachments WHERE OwnerUid = $u AND LocalPath LIKE '%plan.png'", ("$u", uid)));
        Assert.DoesNotContain($"Verifications/{idOnA}/", h.Service<Olympus.SyncService.Data.IRowStore>().Find(uid)!.Payload);
        Projection.AssertConverged(a, b, "ShieldingVerifications");
    }

    [Fact]
    public async Task The_default_release_setting_names_the_receivers_own_row_of_that_release()
    {
        var (h, a, b) = await SwappedIdsAsync();
        using var _ = h;
        var releases = SyncSchema.Find("Releases")!;
        // The suite seeder makes AppSettings in the app; the test template has no suites.
        foreach (var at in new[] { a, b })
        {
            using var c = at.Open();
            Db.Execute(c, AppSettings.TableSql);
            Olympus_2.Models.Testing.Suites.ReleaseManager.CreateTables(c);
            SyncStore.EnsureSchema(c);
        }
        using (var c = b.Open()) SyncRows.Insert(c, releases, new Dictionary<string, object?> { ["Name"] = "B's own release", ["State"] = "Published" });
        long releaseOnA;
        using (var c = a.Open())
        {
            releaseOnA = SyncRows.Insert(c, releases, new Dictionary<string, object?> { ["Name"] = "2026.1", ["State"] = "Published" });
            AppSettings.Set(c, AppSettings.DefaultReleaseId, releaseOnA.ToString());
        }

        await h.SyncAllAsync();

        var releaseOnB = Scalar(b, "SELECT ID FROM Releases WHERE Name = '2026.1'");
        Assert.NotEqual(releaseOnA.ToString(), releaseOnB);
        Assert.Equal(releaseOnB, Scalar(b, "SELECT Value FROM AppSettings WHERE Key = 'DefaultReleaseID'"));
        Assert.Equal((0, 0), ((await h.SyncAsync(a)).Pushed, (await h.SyncAsync(b)).Pushed));
    }

    [Fact]
    public void A_pulled_path_can_never_leave_its_folder()
    {
        foreach (var tail in new[] { "../x.pdf", "a/../../x", "/etc/passwd", "C:/x", "a\\b", "a//b", "./x" })
            Assert.Throws<FormatException>(() => SyncPaths.FromWire(new JsonObject { ["path"] = tail }));
        Assert.Throws<FormatException>(() => SyncPaths.FromWire(new JsonObject { ["path"] = "x.pdf", ["sha256"] = "not-a-hash" }));
        Assert.Equal("Reports/7/sub/x.pdf", SyncPaths.Local(SyncPaths.FromWire(new JsonObject { ["path"] = "sub/x.pdf" })!, "Reports/7"));
    }

    [Fact]
    public void Folder_rules_keep_plain_and_single_column_segments_and_stop_at_a_name_pattern()
    {
        Assert.Equal(["Reports", "{UnitID}"], SyncPaths.FolderSegments("Reports/{UnitID}"));
        Assert.Equal(["Images", "{UnitID}", "{Uid}"], SyncPaths.FolderSegments("Images/{UnitID}/{Uid}"));
        Assert.Equal(["Sites"], SyncPaths.FolderSegments("Sites/{SiteName}_{State}[_{hex8}]"));
        Assert.Equal(["Shielding"], SyncPaths.FolderSegments("Shielding/{file}"));
        Assert.Equal(["Shielding", "Verifications", "{ID}"], SyncPaths.FolderSegments("Shielding/Verifications/{ID}/floorplan-{n}"));
        Assert.Equal(["Practice"], SyncPaths.FolderSegments("Practice/logo-{n}"));
        // A same-named file with another hash gets the next free name (§7).
        Assert.Equal("Reports/3/x (3).pdf", SyncPaths.Unique("Reports/3/x.pdf", p => p is "Reports/3/x.pdf" or "Reports/3/x (2).pdf"));
    }
}
