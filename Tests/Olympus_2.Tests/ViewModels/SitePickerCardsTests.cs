using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// The site picker's cards shared by the Equipment Manager and Shielding (WP-31): a site photo overwritten on disk shows on
/// the card after the next rebuild (A17-19), and a chosen state that no site has after a reload is dropped (A03-01).
/// </summary>
public sealed class SitePickerCardsTests : IDisposable
{
    private readonly TestDatabase _db;

    public SitePickerCardsTests()
    {
        _db = TestDatabase.Create(includeSuites: false);
        SignInAsAdmin(_db);
        PhotoLoader.Clear();
    }

    public void Dispose()
    {
        GlobalConfig.currentUser = null;
        PhotoLoader.Clear();
        _db.Dispose();
    }

    private void SetSitePhoto(string path)
    {
        using var connection = _db.Open();
        using var update = connection.CreateCommand();
        update.CommandText = "UPDATE Sites SET PhotoPath = $path";
        update.Parameters.AddWithValue("$path", path);
        update.ExecuteNonQuery();
    }

    /// <summary>Writes a PNG <paramref name="width"/> pixels wide to <paramref name="path"/> (a new file when null).</summary>
    private static string WritePng(int width, string? path = null)
    {
        path ??= Path.Combine(GlobalConfig.assetsRoot, $"card-{Guid.NewGuid():N}.png");
        using var bmp = new WriteableBitmap(new PixelSize(width, 4), new Vector(96, 96),
            Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Opaque);
        using var file = File.Create(path);
        bmp.Save(file, new PngBitmapEncoderOptions());
        return path;
    }

    private static int? Width(IImage? photo) => (photo as Bitmap)?.PixelSize.Width;

    private static async Task<bool> Until(Func<bool> done)
    {
        for (var i = 0; i < 200 && !done(); i++) await Task.Delay(25);
        return done();
    }

    /// <summary>Overwrites the photo file in place (same stored path) with a narrower picture and a later write time.</summary>
    private static void Overwrite(string path)
    {
        var before = File.GetLastWriteTimeUtc(path);
        WritePng(500, path);
        File.SetLastWriteTimeUtc(path, before.AddMinutes(1));
    }

    [AvaloniaFact]
    public async Task Equipment_a_site_photo_overwritten_in_place_shows_on_the_card_after_a_reload()
    {
        _db.AddSiteAndUnit();
        var path = WritePng(900);
        SetSitePhoto(path);
        try
        {
            var vm = new EquipmentManagerViewModel();
            Assert.True(await Until(() => vm.SiteCards.Count > 0 && vm.SiteCards[0].Photo is not null));
            Assert.Equal(640, Width(vm.SiteCards[0].Photo));

            Overwrite(path);
            vm.LoadSource();
            Assert.True(await Until(() => vm.SiteCards.Count > 0 && Width(vm.SiteCards[0].Photo) == 500));
        }
        finally { File.Delete(path); }
    }

    [AvaloniaFact]
    public async Task Shielding_a_site_photo_overwritten_in_place_shows_on_the_card_after_a_reload()
    {
        _db.AddSiteAndUnit();
        var path = WritePng(900);
        SetSitePhoto(path);
        try
        {
            var vm = new ShieldingViewModel();
            Assert.True(await Until(() => vm.SiteCards.Count > 0 && vm.SiteCards[0].Photo is not null));
            Assert.Equal(640, Width(vm.SiteCards[0].Photo));

            Overwrite(path);
            vm.LoadSource();
            Assert.True(await Until(() => vm.SiteCards.Count > 0 && Width(vm.SiteCards[0].Photo) == 500));
        }
        finally { File.Delete(path); }
    }

    [AvaloniaFact]
    public async Task A_corrupt_site_photo_is_decoded_once_however_often_the_cards_are_rebuilt()
    {
        _db.AddSiteAndUnit();
        var path = Path.Combine(GlobalConfig.assetsRoot, $"card-{Guid.NewGuid():N}.png");
        File.WriteAllText(path, "not an image");
        SetSitePhoto(path);
        var decodes = 0;
        PhotoLoader.DecodeObserver = p => { if (string.Equals(p, path, StringComparison.OrdinalIgnoreCase)) Interlocked.Increment(ref decodes); };
        try
        {
            var vm = new EquipmentManagerViewModel();
            Assert.True(await Until(() => PhotoLoader.InFlight == 0 && decodes == 1));
            foreach (var text in new[] { "T", "Te", "" })
            {
                vm.SiteFilterString = text;
                await Until(() => PhotoLoader.InFlight == 0);
            }

            Assert.Equal(1, decodes);
            Assert.Null(vm.SiteCards[0].Photo);
        }
        finally
        {
            PhotoLoader.DecodeObserver = null;
            File.Delete(path);
        }
    }

    /// <summary>Alpha in Alaska and Gamma in Texas; the state "Alaska" chosen; then Alpha moves to Texas.</summary>
    private static void MoveAlphaToTexas()
    {
        var alpha = EquipmentManager.GetSites().Single(s => s.Name == "Alpha");
        alpha.State = "Texas";
        Assert.True(EquipmentManager.EditSite(alpha));
    }

    private void AddAlphaAndGamma()
    {
        _db.AddSiteAndUnit("Alpha", "SN-A");   // Alaska
        _db.AddSiteAndUnit("Gamma", "SN-G");
        var gamma = EquipmentManager.GetSites().Single(s => s.Name == "Gamma");
        gamma.State = "Texas";
        Assert.True(EquipmentManager.EditSite(gamma));
    }

    [AvaloniaFact]
    public void Equipment_a_chosen_state_no_site_has_after_a_reload_is_dropped()
    {
        AddAlphaAndGamma();
        var vm = new EquipmentManagerViewModel();
        vm.SelectedSiteState = "Alaska";
        Assert.Equal(new[] { "Alpha" }, vm.SiteCards.Select(c => c.Name));

        MoveAlphaToTexas();
        vm.LoadSource();

        Assert.Equal(new[] { "Texas" }, vm.SiteStates);
        Assert.Null(vm.SelectedSiteState);                                        // the drop-down's "All states" is true
        Assert.Equal(new[] { "Alpha", "Gamma" }, vm.SiteCards.Select(c => c.Name));
        Assert.False(vm.NoSitesMatch);
        Assert.False(vm.IsFiltering);
    }

    [AvaloniaFact]
    public void Shielding_a_chosen_state_no_site_has_after_a_reload_is_dropped()
    {
        AddAlphaAndGamma();
        var vm = new ShieldingViewModel();
        vm.SelectedSiteState = "Alaska";
        Assert.Equal(new[] { "Alpha" }, vm.SiteCards.Select(c => c.Name));

        MoveAlphaToTexas();
        vm.LoadSource();

        Assert.Equal(new[] { "Texas" }, vm.SiteStates);
        Assert.Null(vm.SelectedSiteState);
        Assert.Equal(new[] { "Alpha", "Gamma" }, vm.SiteCards.Select(c => c.Name));
        Assert.False(vm.NoSitesMatch);
        Assert.False(vm.IsFiltering);
    }
}
