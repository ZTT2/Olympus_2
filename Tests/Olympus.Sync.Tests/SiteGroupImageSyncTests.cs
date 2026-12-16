using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services.Imaging;
using Olympus_2.Services.Sync;
using Olympus.Sync.Contracts;
using Olympus.Sync.Tests.Harness;
using SkiaSharp;

namespace Olympus.Sync.Tests;

/// <summary>The picture of a site group on two computers (D378): a rename here and a picture there both stay, one picture is left for a group, and it goes with the group.</summary>
public sealed class SiteGroupImageSyncTests
{
    private const string Groups = "HealthSystems";

    private static byte[] Picture(uint colour, int side = 32)
    {
        using var bitmap = new SKBitmap(new SKImageInfo(side, side, SKColorType.Rgba8888, SKAlphaType.Premul));
        bitmap.Erase(new SKColor(colour));
        using var image = SKImage.FromBitmap(bitmap);
        using var png = image.Encode(SKEncodedImageFormat.Png, 100);
        return SiteGroupPicture.Make(png.ToArray(), "logo.png");
    }

    private static int Id(Installation at, string uid) => (int)Fixtures.Count(at, $"SELECT ID FROM {Groups} WHERE Uid = $u", ("$u", uid));

    private static byte[]? Of(SyncHarness h, Installation at, string uid) => h.As(at, () => SiteGroupImages.Of(Id(at, uid)));

    private static long Rows(Installation at) => Fixtures.Count(at, "SELECT COUNT(*) FROM SiteGroupImages");

    private static async Task<(Installation A, Installation B, string Group)> TwoAsync(SyncHarness h)
    {
        var a = await h.AddAsync("A");
        h.As(a, () => HealthSystems.Save(null, "Alpha", null, null));
        await h.SyncAsync(a);
        var b = await h.AddAsync("B", join: true);
        await h.SyncAsync(b);
        return (a, b, Fixtures.Scalar(a, $"SELECT Uid FROM {Groups}")!);
    }

    private static async Task ConvergedAsync(SyncHarness h, Installation a, Installation b)
    {
        await h.SyncAllAsync();
        Assert.Equal(0, Fixtures.Count(a, "SELECT COUNT(*) FROM SyncOutbox"));
        Assert.Equal(0, Fixtures.Count(b, "SELECT COUNT(*) FROM SyncOutbox"));
        Projection.AssertConverged(a, b, Groups, SiteGroupImageRules.Table);
    }

    [Fact]
    public async Task A_rename_here_and_a_picture_there_both_stay()
    {
        using var h = new SyncHarness();
        var (a, b, group) = await TwoAsync(h);
        var red = Picture(0xFFB00020);
        h.As(a, () => HealthSystems.Save(Id(a, group), "Alpha Health", null, null));
        h.As(b, () => SiteGroupImages.Set(Id(b, group), red));
        await h.SyncAsync(a);
        await h.SyncAsync(b);
        await ConvergedAsync(h, a, b);
        Assert.Equal("Alpha Health", Fixtures.Scalar(b, $"SELECT Name FROM {Groups}"));
        Assert.Equal(red, Of(h, a, group));

        h.As(a, () => SiteGroupImages.Set(Id(a, group), null));
        await ConvergedAsync(h, a, b);
        Assert.Null(Of(h, b, group));
        Assert.Equal((0, 0), (Rows(a), Rows(b)));
    }

    [Fact]
    public async Task Two_first_pictures_for_one_group_end_as_the_later_one_with_no_conflict_to_solve()
    {
        using var h = new SyncHarness();
        var (a, b, group) = await TwoAsync(h);
        var (red, blue) = (Picture(0xFFB00020), Picture(0xFF1F5FA8));
        h.As(a, () => SiteGroupImages.Set(Id(a, group), red));
        await Fixtures.Later();
        h.As(b, () => SiteGroupImages.Set(Id(b, group), blue));
        await h.SyncAsync(a);
        await h.SyncAsync(b);
        await ConvergedAsync(h, a, b);
        Assert.Equal((1, 1), (Rows(a), Rows(b)));
        Assert.Equal(blue, Of(h, a, group));
        Assert.Empty(SyncConflictList.For(b.Context.ConnectionString, null, isAdministrator: true));
    }

    [Fact]
    public async Task A_group_deleted_here_takes_the_picture_set_there_along()
    {
        using var h = new SyncHarness();
        var (a, b, group) = await TwoAsync(h);
        h.As(a, () => HealthSystems.Delete(Id(a, group)));
        h.As(b, () => SiteGroupImages.Set(Id(b, group), Picture(0xFF1F5FA8)));
        await h.SyncAsync(b);
        await h.SyncAsync(a);   // the picture is on the service already: it does not keep the group
        await ConvergedAsync(h, a, b);
        Assert.Equal((0, 0), (Rows(a), Rows(b)));
        Assert.Equal((0, 0), (Fixtures.Count(a, $"SELECT COUNT(*) FROM {Groups}"), Fixtures.Count(b, $"SELECT COUNT(*) FROM {Groups}")));
    }

    [Fact]
    public async Task A_picture_set_there_for_a_group_that_is_gone_already_goes_too()
    {
        using var h = new SyncHarness();
        var (a, b, group) = await TwoAsync(h);
        h.As(a, () => HealthSystems.Delete(Id(a, group)));
        await h.SyncAsync(a);
        h.As(b, () => SiteGroupImages.Set(Id(b, group), Picture(0xFF1F5FA8)));
        await h.SyncAsync(b);
        await ConvergedAsync(h, a, b);
        Assert.Equal((0, 0), (Rows(b), Fixtures.Count(b, $"SELECT COUNT(*) FROM {Groups}")));
    }
}
