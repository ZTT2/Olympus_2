using Olympus.Sync.Contracts;
using Olympus.Sync.Tests.Harness;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services.Sync;
using Olympus_2.ViewModels;

namespace Olympus.Sync.Tests;

/// <summary>
/// The editors' "Changed on another computer by …. Reload" banner (3b W6; OLY-19 §8.6): it shows when a pull changes the open
/// record, names who changed it, ignores other records, and Reload hides it and runs the editor's reload.
/// </summary>
public sealed class RecordChangedBannerTests
{
    private static int AddSite(SyncHarness h, Installation at, string name) => h.As(at, () =>
    {
        var site = new Sites
        {
            Name = name, FacilityName = "Test Health", AddressLine1 = "1 Main St", City = "Anchorage", State = "Alaska", ZIP = "99501",
            Shortcode = name[..Math.Min(3, name.Length)].ToUpperInvariant()
        };
        Assert.True(EquipmentManager.AddSite(site));
        return site.SiteID!.Value;
    });

    [Fact]
    public async Task A_pulled_change_to_the_open_record_shows_who_changed_it_and_Reload_reloads()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        var b = await h.AddAsync("B");
        var siteOnA = AddSite(h, a, "North Clinic");
        AddSite(h, a, "South Clinic");
        await h.SyncAllAsync();

        var reloads = 0;
        using var banner = new RecordChangedBannerViewModel("Sites", siteOnA, () => reloads++, () => a.Context.ConnectionString, action => action());
        var uid = SyncRecordInfo.UidOf(a.Context.ConnectionString, "Sites", siteOnA)!;

        // Another record changing says nothing.
        AppSyncNotifier.Instance.RecordsChanged(["Sites"], [SyncUid.New()]);
        Assert.False(banner.IsVisible);

        h.As(b, () =>
        {
            var site = EquipmentManager.GetSites().Single(s => s.Name == "North Clinic");
            site.City = "Fairbanks";
            Assert.True(EquipmentManager.EditSite(site));
        });
        await h.SyncAsync(b);
        await h.SyncAsync(a);
        AppSyncNotifier.Instance.RecordsChanged(["Sites"], [uid]);   // what the app's notifier passes on after A's pull

        Assert.True(banner.IsVisible);
        Assert.StartsWith("Changed on another computer by ", banner.Message);

        banner.ReloadCommand.Execute(null);
        Assert.False(banner.IsVisible);
        Assert.Equal(1, reloads);
    }

    [Fact]
    public async Task A_record_not_saved_yet_never_shows_the_banner()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        using var banner = new RecordChangedBannerViewModel("Sites", null, () => { }, () => a.Context.ConnectionString, action => action());

        AppSyncNotifier.Instance.RecordsChanged(["Sites"], [SyncUid.New()]);

        Assert.False(banner.IsVisible);
    }
}
