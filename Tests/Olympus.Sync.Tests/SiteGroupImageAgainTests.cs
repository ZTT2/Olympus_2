using System.Text.Json;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services.Imaging;
using Olympus_2.Services.Sync;
using Olympus.Sync.Contracts;
using Olympus.Sync.Tests.Harness;
using SkiaSharp;

namespace Olympus.Sync.Tests;

/// <summary>
/// A picture of a site group that is removed and set again before a sync (D378): it goes as the next version of the same row, and a computer whose
/// outbox or stored batch holds an edit and a delete of one record still syncs, with nothing in the batch lost.
/// </summary>
public sealed class SiteGroupImageAgainTests
{
    private const string Table = SiteGroupImageRules.Table;

    private static byte[] Picture(uint colour)
    {
        using var bitmap = new SKBitmap(new SKImageInfo(24, 24, SKColorType.Rgba8888, SKAlphaType.Premul));
        bitmap.Erase(new SKColor(colour));
        using var image = SKImage.FromBitmap(bitmap);
        using var png = image.Encode(SKEncodedImageFormat.Png, 100);
        return SiteGroupPicture.Make(png.ToArray(), "logo.png");
    }

    private static readonly byte[] Red = Picture(0xFFB00020), Blue = Picture(0xFF1F5FA8), Green = Picture(0xFF1B5E3F);

    private static int Group(Installation at) => (int)Fixtures.Count(at, "SELECT ID FROM HealthSystems WHERE Name = 'Alpha'");

    private static void Set(SyncHarness h, Installation at, byte[]? png, User? by = null) => h.As(at, () => SiteGroupImages.Set(Group(at), png), by);

    private static byte[]? Shown(SyncHarness h, Installation at) => h.As(at, () => SiteGroupImages.Of(Group(at)));

    private static string? PictureUid(Installation at) => Fixtures.Scalar(at, "SELECT Uid FROM SiteGroupImages");

    private static long Markers(Installation at) => Fixtures.Count(at, "SELECT COUNT(*) FROM SyncDeleteMarkers WHERE PushedSeq IS NULL");

    private static void Sql(Installation at, string sql, params (string, object?)[] parameters)
    {
        using var connection = at.Open();
        Db.Execute(connection, sql, parameters);
    }

    /// <summary>A picture set as version 2.101.0 did before the repair: a new row with a Uid of its own, beside the marker of the removed one.</summary>
    private static void SetUnderAnotherUid(Installation at, byte[] png) =>
        Sql(at, "INSERT INTO SiteGroupImages (HealthSystemID, Image, ModifiedDate, ModifiedBy) VALUES ($g, $p, $d, 'x')", ("$g", Group(at)), ("$p", png), ("$d", DateTime.UtcNow.ToString("O")));

    /// <summary>The unsent marker of the picture that is here: what an earlier repair of two rows could leave.</summary>
    private static void LeaveMarker(Installation at, long baseSeq) =>
        Sql(at, """
                INSERT INTO SyncDeleteMarkers (TableName, RowUid, ParentTable, ParentUid, DeletedAt, BaseSeq)
                SELECT 'SiteGroupImages', i.Uid, 'HealthSystems', g.Uid, strftime('%Y-%m-%dT%H:%M:%fZ','now'), $b FROM SiteGroupImages i JOIN HealthSystems g ON g.ID = i.HealthSystemID
                """, ("$b", baseSeq));

    private static async Task<(Installation A, Installation B)> TwoAsync(SyncHarness h)
    {
        var a = await h.AddAsync("A");
        h.As(a, () => HealthSystems.Save(null, "Alpha", null, null));
        Set(h, a, Red);
        await h.SyncAsync(a);
        var b = await h.AddAsync("B", join: true);
        await h.SyncAsync(b);
        Assert.Equal(Red, Shown(h, b));
        return (a, b);
    }

    private static async Task EndsWithAsync(SyncHarness h, Installation a, Installation b, byte[] png)
    {
        await h.SyncAllAsync();
        foreach (var at in new[] { a, b })
        {
            Assert.Equal(png, Shown(h, at));
            Assert.Equal(1, Fixtures.Count(at, "SELECT COUNT(*) FROM SiteGroupImages"));
            Assert.Equal(0, Markers(at));
            Assert.Equal(0, Fixtures.Count(at, "SELECT COUNT(*) FROM SyncOutbox"));
            Assert.Empty(SyncConflictList.For(at.Context.ConnectionString, null, isAdministrator: true));
        }

        Assert.Equal(1, h.ServiceCount($"SELECT COUNT(*) FROM Rows WHERE TableName = '{Table}' AND Deleted = 0"));
        Projection.AssertConverged(a, b, "HealthSystems", Table);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Removed_and_set_before_a_sync_is_the_next_version_of_the_same_row(bool repaired)
    {
        using var h = new SyncHarness();
        var (a, b) = await TwoAsync(h);
        var uid = PictureUid(a);
        Set(h, a, null);
        Assert.Equal(1, Markers(a));
        if (repaired) Set(h, a, Blue); else SetUnderAnotherUid(a, Blue);
        Assert.Equal(repaired, PictureUid(a) == uid);
        Assert.Equal(repaired ? 0 : 1, Markers(a));

        await EndsWithAsync(h, a, b, Blue);
        if (repaired) Assert.Equal(uid, PictureUid(a));
        Set(h, b, null);   // and Remove still works
        await h.SyncAllAsync();
        Assert.Null(Shown(h, a));
        Assert.Null(Shown(h, b));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task One_account_removes_and_the_other_one_sets_on_the_same_computer(bool repaired)
    {
        using var h = new SyncHarness();
        var (at, ann, bob) = await PrivateRowsSharedComputerTests.SharedAsync(h);
        await PrivateRowsSharedComputerTests.SignInAsync(h, at, ann);
        h.As(at, () => HealthSystems.Save(null, "Alpha", null, null), ann);
        Set(h, at, Red, ann);
        await h.SyncAsync(at);
        Set(h, at, null, ann);      // not sent: ann signs out

        await PrivateRowsSharedComputerTests.SignInAsync(h, at, bob);
        if (repaired) Set(h, at, Blue, bob); else SetUnderAnotherUid(at, Blue);
        await h.SyncAsync(at);
        Assert.Equal(0, Markers(at));

        await PrivateRowsSharedComputerTests.SignInAsync(h, at, ann);
        Set(h, at, Green, ann);
        await h.SyncAsync(at);
        await PrivateRowsSharedComputerTests.SignInAsync(h, at, bob);
        await h.SyncAsync(at);

        Assert.Equal(Green, Shown(h, at));
        Assert.Equal(0, Markers(at));
        Assert.Equal(0, Fixtures.Count(at, "SELECT COUNT(*) FROM SyncOutbox WHERE TableName = $t", ("$t", Table)));
        Assert.Equal(1, h.ServiceCount($"SELECT COUNT(*) FROM Rows WHERE TableName = '{Table}' AND Deleted = 0"));
    }

    [Fact]
    public async Task The_remove_of_one_account_stays_wanted_when_the_other_one_takes_its_own_picture_away_while_it_is_sent()
    {
        using var h = new SyncHarness();
        var (at, ann, bob) = await PrivateRowsSharedComputerTests.SharedAsync(h);
        await PrivateRowsSharedComputerTests.SignInAsync(h, at, ann);
        h.As(at, () => HealthSystems.Save(null, "Alpha", null, null), ann);
        Set(h, at, Red, ann);
        await h.SyncAsync(at);
        Set(h, at, null, ann);

        await PrivateRowsSharedComputerTests.SignInAsync(h, at, bob);
        SetUnderAnotherUid(at, Blue);
        at.Interceptor.BeforePush = () =>
        {
            Set(h, at, null, bob);
            return Task.CompletedTask;
        };
        await h.SyncAsync(at);
        Assert.Equal(1, Markers(at));

        await PrivateRowsSharedComputerTests.SignInAsync(h, at, ann);
        await h.SyncAsync(at);
        Assert.Null(Shown(h, at));
        Assert.Equal(0, Markers(at));
        Assert.Equal(0, h.ServiceCount($"SELECT COUNT(*) FROM Rows WHERE TableName = '{Table}' AND Deleted = 0"));
    }

    [Theory]
    [InlineData("TimeOffNotes")]
    [InlineData("SafetyNoticeUnits")]
    [InlineData("LogbookEntries")]
    [InlineData(Table)]
    public async Task A_duplicate_of_which_no_row_is_here_any_more_leaves_the_delete_of_the_services_row_waiting(string table)
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        var (gone, held) = (SyncUid.New(), SyncUid.New());
        Sql(a, "INSERT INTO SyncDeleteMarkers (TableName, RowUid, DeletedAt, BaseSeq) VALUES ($t, $u, '2026-12-16T09:00:00.000Z', 5)", ("$t", table), ("$u", held));
        new SyncApplier(a.Context).Run(transaction => PrivateRowReader.Adopt(transaction, new SyncTranslator(transaction, a.Context.AssetsRoot), SyncSchema.Find(table)!, gone, held));
        Assert.Equal(1, Fixtures.Count(a, "SELECT COUNT(*) FROM SyncDeleteMarkers WHERE TableName = $t AND RowUid = $u AND PushedSeq IS NULL", ("$t", table), ("$u", held)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task With_more_than_one_batch_waiting_the_delete_left_behind_takes_nothing_away(bool stillWaiting)
    {
        using var h = new SyncHarness();
        var (a, b) = await TwoAsync(h);
        var first = Fixtures.Count(a, "SELECT Seq FROM SyncRowState WHERE TableName = 'SiteGroupImages'");
        Set(h, a, Blue);
        if (!stillWaiting) await h.SyncAsync(a);   // the new picture is sent; only the marker is left
        LeaveMarker(a, first);
        Sql(a, $"""
                WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < {PushRequest.MaxUpserts + 30})
                INSERT INTO HealthSystems (Name, CreatedBy, CreatedDate) SELECT 'Network ' || i, 'x', '2026-12-16' FROM n
                """);

        await EndsWithAsync(h, a, b, Blue);
        Assert.Equal(PushRequest.MaxUpserts + 31, Fixtures.Count(b, "SELECT COUNT(*) FROM HealthSystems"));
    }

    /// <summary>The batch stored on the computer holds an edit and a delete of the picture, and a test that was signed: the answer to it came (and could not be read) or not.</summary>
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task A_stored_batch_with_an_edit_and_a_delete_of_one_record_goes_through_and_loses_nothing(bool answered, bool deletedSince)
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A", suites: true);
        h.As(a, () => HealthSystems.Save(null, "Alpha", null, null));
        Set(h, a, Red);
        var session = Fixtures.Uid(a, "TestSessions", h.AddSession(a, h.AddSiteAndUnit(a), "to sign", TestSession.Complete, "kvp"));
        await h.SyncAsync(a);
        var b = await h.AddAsync("B", join: true);
        await h.SyncAsync(b);

        var first = Fixtures.Count(a, "SELECT Seq FROM SyncRowState WHERE TableName = 'SiteGroupImages'");
        Set(h, a, Blue);
        h.SignSession(a, session, "Dr Test");
        Store(a, first);
        if (answered)
        {
            a.Interceptor.Faults = (request, _) => request.RequestUri!.AbsolutePath == "/sync/push" ? Fault.AfterResponse : Fault.None;
            await h.SyncAsync(a, expectSuccess: false);
            a.Interceptor.Faults = null;
            Assert.NotNull(SyncEngine.GetState(a.Context, SyncEngine.PendingBatchKey));
        }

        if (deletedSince) Set(h, a, null);
        await h.SyncAsync(a);

        Assert.Null(SyncEngine.GetState(a.Context, SyncEngine.PendingBatchKey));
        if (!deletedSince) await EndsWithAsync(h, a, b, Blue);
        else
        {
            await h.SyncAllAsync();
            Assert.Null(Shown(h, a));
            Assert.Null(Shown(h, b));
            Assert.Equal(0, Markers(a));
        }

        foreach (var at in new[] { a, b }) Assert.Equal("Dr Test", Fixtures.Scalar(at, "SELECT SignedBy FROM TestSessions WHERE Uid = $u", ("$u", session)));
        Projection.AssertConverged(a, b, "TestSessions", "HealthSystems", Table);
    }

    /// <summary>Packs what waits, adds the delete of the picture as the packer did before the repair, and stores the batch as sent.</summary>
    private static void Store(Installation at, long baseSeq)
    {
        using var connection = at.Open();
        using var transaction = Db.BeginWrite(connection);
        var device = SyncStore.GetState(connection, SyncEngine.DeviceUidKey);
        var batch = SyncPacker.Pack(transaction, $"{device}:{SyncUid.New()}", TimeSpan.Zero, at.Context.AssetsRoot, account: at.Context.Account)!;
        var picture = Assert.Single(batch.Request.Changes!, c => c.Table == Table);
        Assert.Contains(batch.Request.Changes!, c => c.Table == "TestSessions");
        var delete = new PushChange(Table, picture.Uid, SyncOp.Delete, baseSeq, picture.ChangedAt, ParentUid: SyncPayload.LinkUid(picture.Row!, SiteGroupImageRules.GroupColumn));
        batch = batch with
        {
            Request = batch.Request with { Changes = [.. batch.Request.Changes!, delete] },
            Deletes = [.. batch.Deletes ?? [], new PackedDelete(Table, picture.Uid!, picture.Uid!)]
        };
        SyncStore.SetState(transaction, SyncEngine.PendingBatchKey, JsonSerializer.Serialize(batch, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        transaction.Commit();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Of_two_first_pictures_the_later_one_stays_also_when_the_first_one_came_with_the_pull(bool laterHere)
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        h.As(a, () => HealthSystems.Save(null, "Alpha", null, null));
        await h.SyncAsync(a);
        var b = await h.AddAsync("B", join: true);
        await h.SyncAsync(b);
        Set(h, a, Red);
        await h.SyncAsync(a);
        await Fixtures.Later();

        // B sets one after its push and before its pull, which then brings the one of A.
        var set = false;
        b.Interceptor.Faults = (request, _) =>
        {
            if (set || request.RequestUri!.AbsolutePath != "/sync/pull") return Fault.None;
            set = true;
            Set(h, b, Blue);
            if (!laterHere) Sql(b, "UPDATE SiteGroupImages SET ModifiedDate = '2020-01-01T00:00:00.0000000Z'");
            return Fault.None;
        };
        await h.SyncAsync(b);
        b.Interceptor.Faults = null;
        Assert.True(set);
        Assert.Equal(2, Fixtures.Count(b, "SELECT COUNT(*) FROM SiteGroupImages"));

        await EndsWithAsync(h, a, b, laterHere ? Blue : Red);
    }
}
