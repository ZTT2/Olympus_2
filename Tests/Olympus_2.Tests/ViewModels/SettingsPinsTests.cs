using System;
using System.Linq;
using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>SET-08: Settings › Start page lists the sidebar's pins (ShellPlacesStore) in pin order, to move up or down and unpin.</summary>
public class SettingsPinsTests
{
    private static ShellPlace Site(int id, string name) =>
        new() { Kind = SearchHit.Site, Id = id, SiteId = id, Title = name, Subtitle = "Site", At = DateTime.Now };

    [AvaloniaFact]
    public void Pins_show_in_pin_order_and_can_be_moved_and_unpinned()
    {
        var (db, _, _) = TestUsers.Setup();
        using (db)
        {
            var userId = GlobalConfig.currentUser!.UserId!.Value;
            var state = new ShellPlacesState();
            state.TogglePin(Site(1, "Cedar Ridge"));
            state.TogglePin(Site(2, "Birch Valley"));
            Assert.True(ShellPlacesStore.Default.Save(userId, state));

            var vm = new SettingsViewModel();
            vm.ShowSection(SettingsViewModel.StartSection);
            Assert.Equal(new[] { "Cedar Ridge", "Birch Valley" }, vm.Pins.Select(p => p.Title));

            vm.Pins[1].MoveUpCommand.Execute(null);
            Assert.Equal(new[] { "Birch Valley", "Cedar Ridge" }, vm.Pins.Select(p => p.Title));
            Assert.Equal(new[] { 2, 1 }, ShellPlacesStore.Default.Load(userId).Pinned.Select(p => p.Id));

            vm.Pins[0].UnpinCommand.Execute(null);
            Assert.Equal(new[] { "Cedar Ridge" }, vm.Pins.Select(p => p.Title));
            Assert.Equal(new[] { 1 }, ShellPlacesStore.Default.Load(userId).Pinned.Select(p => p.Id));
        }
    }
}
