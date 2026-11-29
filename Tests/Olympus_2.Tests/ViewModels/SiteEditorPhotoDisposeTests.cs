using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.ViewModels;

/// <summary>SiteEditorViewModel.SetPhoto disposes the bitmap it replaces (WP-75; A20-24 did the same for the unit editor).</summary>
public class SiteEditorPhotoDisposeTests
{
    private static WriteableBitmap NewBitmap() =>
        new(new PixelSize(2, 2), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);

    [AvaloniaFact]
    public void A_replaced_site_photo_is_disposed_and_the_same_photo_again_is_kept()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit();
        var editor = new SiteEditorViewModel(new DialogManager(), site);
        var first = NewBitmap();
        var second = NewBitmap();
        editor.SetPhoto(first);
        editor.SetPhoto(first);   // the same picture again: kept
        first.Lock().Dispose();

        editor.SetPhoto(second);

        Assert.Same(second, editor.Photo);
        Assert.ThrowsAny<ObjectDisposedException>(() => first.Lock());
        second.Lock().Dispose();
    }
}
