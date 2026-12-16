using System.Buffers.Binary;
using System.Text;
using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>The pictures of the site groups on the sync service (D378): one small PNG, staff only, and it goes with its group without ever keeping it.</summary>
public sealed class SiteGroupImageWriteTests : IDisposable
{
    private const string Table = SiteGroupImageRules.Table;
    private readonly ServiceFixture _s = new();
    private SyncDriver _one = null!;
    private SyncDriver _two = null!;

    public void Dispose() => _s.Dispose();

    private async Task StartAsync()
    {
        _s.AddAccount("admin", AccessLevel.Administrator);
        _one = new SyncDriver(_s, await _s.SignInAsync("admin"));
        _two = new SyncDriver(_s, await _s.SignInAsync("admin", device: "other PC"));
    }

    private StoredRow Held(string uid) => _s.Get<IRowStore>().Find(uid)!;

    private static PushChange Group(string uid, string name, long? baseSeq = null, int at = -60) =>
        Up("HealthSystems", uid, Row(("Name", name), ("Notes", null), ("CreatedBy", "Dana"), ("CreatedDate", "2026-12-01"), ("ParentID", null), ("Kind", null)), baseSeq, Clock.At(at));

    private static PushChange Picture(string uid, string group, byte[] png, long? baseSeq = null, int at = -60) =>
        Up(Table, uid, Row(("HealthSystemID", Link(group)), ("Image", new JsonObject { ["blob"] = Convert.ToBase64String(png) }), ("ModifiedDate", "2026-12-16T09:00:00Z"), ("ModifiedBy", "Dana")), baseSeq, Clock.At(at));

    /// <summary>The chunks of a PNG with this header; the pixels are not real, the service never decodes them.</summary>
    private static byte[] Png(int width = 64, int height = 64, int pixels = 40, params (string Type, int Length)[] extra)
    {
        var bytes = new List<byte> { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
        void Chunk(string type, byte[] data)
        {
            var number = new byte[4];
            BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
            bytes.AddRange(number);
            bytes.AddRange(Encoding.ASCII.GetBytes(type));
            bytes.AddRange(data);
            bytes.AddRange(new byte[4]);
        }

        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        (header[8], header[9]) = (8, 6);
        Chunk("IHDR", header);
        foreach (var (type, length) in extra) Chunk(type, new byte[length]);
        Chunk("IDAT", new byte[pixels]);
        Chunk("IEND", []);
        return [.. bytes];
    }

    [Fact]
    public void The_rules_take_one_small_png_with_nothing_else_in_the_file()
    {
        Assert.Null(SiteGroupImageRules.Problem(Png()));
        Assert.Null(SiteGroupImageRules.Problem(Png(256, 1)));
        Assert.Null(SiteGroupImageRules.Problem(Png(extra: ("sBIT", 4))));
        foreach (var (wrong, png) in new (string, byte[])[]
                 {
                     ("wide", Png(257, 10)), ("high", Png(10, 100_000)), ("no width", Png(0, 10)), ("large", Png(pixels: SiteGroupImageRules.MaxBytes)), ("text", Png(extra: ("tEXt", 20))),
                     ("exif", Png(extra: ("eXIf", 20))), ("frames", Png(extra: ("acTL", 8))), ("second header", Png(extra: ("IHDR", 13))), ("more after the end", [.. Png(), 1, 2, 3]),
                     ("cut off", Png()[..^14]), ("empty", []), ("a JPEG", [0xFF, 0xD8, 0xFF, 0xE0, 0, 16]), ("no pixels", Png(pixels: 0))
                 })
            Assert.True(SiteGroupImageRules.Problem(png) is not null, wrong);
    }

    [Fact]
    public async Task The_service_checks_the_bytes_itself_and_the_group()
    {
        await StartAsync();
        string group = NewUid(), other = NewUid(), site = NewUid(), picture = NewUid();
        await _one.PushAsync(Group(group, "Alpha"), Group(other, "Beta"), Site(site, "North Clinic"));
        Assert.Equal(ChangeStatus.Accepted, (await _one.PushOneAsync(Picture(picture, group, Png()))).Status);

        async Task RefusedAsync(PushChange change) => Assert.Equal(ChangeStatus.Rejected, (await _one.PushOneAsync(change)).Status);
        await RefusedAsync(Picture(NewUid(), other, Png(300, 300)));
        await RefusedAsync(Picture(NewUid(), other, Png(pixels: SiteGroupImageRules.MaxBytes)));
        await RefusedAsync(Picture(NewUid(), other, [1, 2, 3, 4]));
        await RefusedAsync(Picture(NewUid(), site, Png()));                                  // not a group
        await RefusedAsync(Picture(picture, other, Png(), Held(picture).Seq));               // never to another group
        var none = Picture(NewUid(), other, Png());
        none.Row!["Image"] = null;
        await RefusedAsync(none);
        var text = Picture(NewUid(), other, Png());
        text.Row!["Image"] = "iVBORw0KGgo=";
        await RefusedAsync(text);
        var more = Picture(NewUid(), other, Png());
        more.Row!["Comment"] = "a column that the table does not have";
        await RefusedAsync(more);
        var talk = Picture(NewUid(), other, Png());
        talk.Row!["ModifiedBy"] = new string('x', SiteGroupImageRules.MaxText + 1);
        await RefusedAsync(talk);

        Assert.Equal((ChangeStatus.Retry, ChangeReason.MissingParent), (await _one.PushOneAsync(Picture(NewUid(), NewUid(), Png()))) is var r ? (r.Status, r.Reason) : default);
        // One picture for each group: a second row names the first one.
        var second = await _two.PushOneAsync(Picture(NewUid(), group, Png(32, 32)));
        Assert.Equal((ChangeStatus.Rejected, ChangeReason.Duplicate, picture), (second.Status, second.Reason, second.OtherUid));
    }

    [Theory]
    [InlineData(AccessLevel.Client)]
    [InlineData(AccessLevel.Trainee)]
    public async Task A_client_or_trainee_never_gets_a_picture_and_never_writes_one(string level)
    {
        await StartAsync();
        string me = NewUid(), group = NewUid(), site = NewUid(), picture = NewUid();
        var grouped = Site(site, "Mine");
        grouped.Row!["HealthSystemID"] = Link(group);
        await _one.PushAsync(Group(group, "Alpha"), grouped, Picture(picture, group, Png()));
        _s.AddAccount("rae", level);
        await _one.PushOneAsync(User(me, "rae", level, [site]));
        var rae = new SyncDriver(_s, await _s.SignInAsync("rae", device: "rae PC"));

        Assert.DoesNotContain(await rae.PullAllAsync(), c => c.Table == Table || c.Uid == picture);
        var written = await rae.PushOneAsync(Picture(picture, group, Png(16, 16), Held(picture).Seq));
        Assert.Equal((ChangeStatus.Rejected, ChangeReason.Forbidden), (written.Status, written.Reason));
        Assert.Null(written.Payload);
        Assert.Equal(ChangeStatus.Rejected, (await rae.PushOneAsync(Del(Table, picture, Held(picture).Seq, group))).Status);
        Assert.False(Held(picture).Deleted);
        Assert.Contains(await _two.PullAllAsync(), c => c.Uid == picture);
    }

    [Fact]
    public async Task A_rename_and_a_picture_from_two_computers_both_stay_and_an_older_app_erases_nothing()
    {
        await StartAsync();
        string group = NewUid(), picture = NewUid();
        await _one.PushOneAsync(Group(group, "Alpha"));
        var seq = Held(group).Seq;
        Assert.Equal(ChangeStatus.Accepted, (await _two.PushOneAsync(Picture(picture, group, Png(), at: -50))).Status);
        Assert.Equal(ChangeStatus.Accepted, (await _one.PushOneAsync(Group(group, "Alpha Health", seq, -45))).Status);
        var older = new SyncDriver(_s, await _s.SignInAsync("admin", device: "old PC")) { CatalogueVersion = 73 };
        Assert.Equal(ChangeStatus.Accepted, (await older.PushOneAsync(Group(group, "Alpha Health System", Held(group).Seq, -40))).Status);

        Assert.Contains("Alpha Health System", Held(group).Payload);
        Assert.False(Held(picture).Deleted);
        Assert.Equal(group, Held(picture).ParentUid);
    }

    [Theory]
    [InlineData(73)]
    [InlineData(74)]
    public async Task A_picture_goes_with_its_group_also_when_the_app_that_deletes_it_does_not_know_the_picture(int catalogue)
    {
        await StartAsync();
        string group = NewUid(), picture = NewUid();
        await _one.PushAsync(Group(group, "Alpha"), Picture(picture, group, Png()));
        var deleting = new SyncDriver(_s, await _s.SignInAsync("admin", device: "third PC")) { CatalogueVersion = catalogue };

        Assert.Equal(ChangeStatus.Accepted, (await deleting.PushOneAsync(Del("HealthSystems", group, Held(group).Seq))).Status);
        Assert.True(Held(group).Deleted);
        Assert.True(Held(picture).Deleted);

        // A picture set offline for the deleted group is dropped; it does not bring the group back.
        var late = await _two.PushOneAsync(Picture(NewUid(), group, Png(20, 20), at: -10));
        Assert.Equal((ChangeStatus.Skipped, ChangeReason.ParentDeleted), (late.Status, late.Reason));
        Assert.True(Held(group).Deleted);
    }

    [Fact]
    public async Task A_picture_changed_elsewhere_since_does_not_keep_a_deleted_group()
    {
        await StartAsync();
        string group = NewUid(), picture = NewUid();
        await _one.PushAsync(Group(group, "Alpha"), Picture(picture, group, Png()));
        var known = Held(picture).Seq;
        await _two.PushOneAsync(Picture(picture, group, Png(20, 20), known, -40));

        var results = (await _one.PushAsync(Del("HealthSystems", group, Held(group).Seq, at: Clock.At(-30)), Del(Table, picture, known, group, Clock.At(-30)))).Results;

        Assert.All(results, r => Assert.Equal(ChangeStatus.Accepted, r.Status));
        Assert.True(Held(group).Deleted);
        Assert.True(Held(picture).Deleted);
    }
}
