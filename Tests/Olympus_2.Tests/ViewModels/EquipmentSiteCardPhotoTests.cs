using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Olympus_2.Data;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.ViewModels;

/// <summary>Site-card photos (WP-24): the card shows its placeholder at once and gets the bitmap when the background decode finishes.</summary>
public sealed class EquipmentSiteCardPhotoTests : IDisposable
{
    private readonly TestDatabase _db;

    public EquipmentSiteCardPhotoTests()
    {
        _db = TestDatabase.Create(includeSuites: false);
        SignInAsAdmin(_db);
        PhotoLoader.Clear();
    }

    public void Dispose()
    {
        GlobalConfig.currentUser = null;
        _db.Dispose();
    }

    private void SetSitePhoto(string path, string? siteName = null)
    {
        using var connection = _db.Open();
        using var update = connection.CreateCommand();
        update.CommandText = "UPDATE Sites SET PhotoPath = $path WHERE $name IS NULL OR SiteName = $name";
        update.Parameters.AddWithValue("$path", path);
        update.Parameters.AddWithValue("$name", (object?)siteName ?? DBNull.Value);
        update.ExecuteNonQuery();
    }

    private static string WritePng()
    {
        var path = Path.Combine(GlobalConfig.assetsRoot, $"card-{Guid.NewGuid():N}.png");
        using var bmp = new WriteableBitmap(new PixelSize(900, 4), new Vector(96, 96),
            Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Opaque);
        using var file = File.Create(path);
        bmp.Save(file, new PngBitmapEncoderOptions());
        return path;
    }

    private static async Task<bool> Until(Func<bool> done)
    {
        for (var i = 0; i < 200 && !done(); i++) await Task.Delay(25);
        return done();
    }

    [AvaloniaFact]
    public async Task A_site_card_shows_its_placeholder_then_updates_when_the_bitmap_arrives()
    {
        _db.AddSiteAndUnit();
        var path = WritePng();
        SetSitePhoto(path);
        try
        {
            var vm = new EquipmentManagerViewModel();
            Assert.NotEmpty(vm.SiteCards);
            Assert.Null(vm.SiteCards[0].Photo);                                     // placeholder: the decode has not finished
            Assert.True(await Until(() => vm.SiteCards.Count > 0 && vm.SiteCards[0].Photo is not null));
            Assert.Equal(640, ((Bitmap)vm.SiteCards[0].Photo!).PixelSize.Width);
        }
        finally { File.Delete(path); }
    }

    [AvaloniaFact]
    public async Task A_site_card_with_a_corrupt_photo_keeps_its_placeholder()
    {
        _db.AddSiteAndUnit();
        var path = Path.Combine(GlobalConfig.assetsRoot, $"card-{Guid.NewGuid():N}.png");
        File.WriteAllText(path, "not an image");
        SetSitePhoto(path);
        try
        {
            var vm = new EquipmentManagerViewModel();
            await Until(() => PhotoLoader.InFlight == 0);
            await Task.Delay(100);
            Assert.NotEmpty(vm.SiteCards);
            Assert.Null(vm.SiteCards[0].Photo);
        }
        finally { File.Delete(path); }
    }

    [AvaloniaFact]
    public async Task A_card_filtered_out_while_its_decode_waits_is_never_decoded_and_gets_its_photo_when_shown_again()
    {
        var names = new[] { "Alpha", "Bravo", "Charlie" };
        var files = new Dictionary<string, string>();
        foreach (var name in names)
        {
            _db.AddSiteAndUnit(name, "SN-" + name);
            files[name] = WritePng();
            SetSitePhoto(files[name], name);
        }

        var byPath = files.ToDictionary(kv => kv.Value, kv => kv.Key, StringComparer.OrdinalIgnoreCase);
        var release = new ManualResetEventSlim();
        var started = new System.Collections.Concurrent.ConcurrentQueue<string>();
        PhotoLoader.DecodeObserver = p =>
        {
            if (!byPath.ContainsKey(p)) return;
            started.Enqueue(p);
            release.Wait(TimeSpan.FromSeconds(10));   // holds its decode slot
        };
        try
        {
            var vm = new EquipmentManagerViewModel();
            Assert.True(await Until(() => started.Count == 2));                  // both decode slots are taken
            await Task.Delay(100);
            Assert.Equal(2, started.Count);                                      // the third card waits for a slot
            var waiting = names.Single(n => !started.Contains(files[n]));
            vm.SiteFilterString = byPath[started.First()];                       // the waiting card is filtered out
            release.Set();
            Assert.True(await Until(() => PhotoLoader.InFlight == 0));
            Assert.DoesNotContain(files[waiting], started);                      // never decoded

            vm.SiteFilterString = "";
            Assert.True(await Until(() => vm.SiteCards.FirstOrDefault(c => c.Name == waiting)?.Photo is not null));
        }
        finally
        {
            PhotoLoader.DecodeObserver = null;
            release.Set();
            foreach (var f in files.Values) File.Delete(f);
        }
    }
}
