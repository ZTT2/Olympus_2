using Avalonia.Headless.XUnit;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services.Maps;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.Maps;

/// <summary>Sites.Latitude and Longitude in the database, the site editor's location fields and the Site Map dialog.</summary>
public class SiteLocationStorageTests
{
    private const string Found = """[{"lat":"42.6511674","lon":"-73.754968","display_name":"Albany City Hall"}]""";

    private static User Admin() => new() { UserId = 1, Username = "Admin", AccessLevel = AccessLevels.Administrator };

    [Fact]
    public void The_coordinates_are_saved_read_back_and_cleared()
    {
        var (db, site, _) = TestUsers.Setup();
        using (db)
        {
            Assert.Null(EquipmentManager.GetSite(site.SiteID!.Value)!.Latitude);

            site.Latitude = 42.6511674;
            site.Longitude = -73.754968;
            Assert.True(EquipmentManager.EditSite(site));
            var stored = EquipmentManager.GetSite(site.SiteID.Value)!;
            Assert.Equal(42.6511674, stored.Latitude);
            Assert.Equal(-73.754968, stored.Longitude);
            Assert.True(stored.HasLocation);

            stored.Latitude = stored.Longitude = null;
            Assert.True(EquipmentManager.EditSite(stored));
            Assert.False(EquipmentManager.GetSite(site.SiteID.Value)!.HasLocation);

            Assert.True(EquipmentManager.AddSite(new Sites
            {
                Name = "Placed", FacilityName = "F", AddressLine1 = "1 Main St", City = "Albany", State = "NY", ZIP = "12207",
                Shortcode = "PL", Latitude = 1.25, Longitude = -2.5
            }));
            var added = EquipmentManager.GetSites().Single(s => s.Name == "Placed");
            Assert.Equal((1.25, -2.5), (added.Latitude!.Value, added.Longitude!.Value));
        }
    }

    [AvaloniaFact]
    public async Task Find_from_address_shows_the_place_and_Use_this_location_fills_the_fields_that_are_saved()
    {
        var (db, site, _) = TestUsers.Setup();
        using (db)
        {
            var server = FakeOsmServer.Ok(Found);
            var editor = new SiteEditorViewModel(new DialogManager(), site, new Geocoder(server));

            await editor.Location.FindFromAddressCommand.ExecuteAsync(null);

            Assert.True(editor.Location.HasFound);
            Assert.Contains("Albany City Hall", editor.Location.FoundText);
            Assert.Null(editor.Location.LatitudeText);                               // not used until accepted
            var (uri, _, _) = Assert.Single(server.Requests);
            Assert.Contains(Uri.EscapeDataString(SiteLocation.Address(site)), uri.AbsoluteUri);

            editor.Location.UseFoundCommand.Execute(null);
            Assert.Equal("42.651167", editor.Location.LatitudeText);
            Assert.Equal("-73.754968", editor.Location.LongitudeText);
            editor.SaveCommand.Execute(null);

            Assert.Null(editor.ValidationMessage);
            var stored = EquipmentManager.GetSite(site.SiteID!.Value)!;
            Assert.Equal(42.651167, stored.Latitude);
            Assert.Equal(-73.754968, stored.Longitude);
        }
    }

    [AvaloniaFact]
    public async Task One_coordinate_alone_is_refused_and_an_unreachable_geocoder_says_so()
    {
        var (db, site, _) = TestUsers.Setup();
        using (db)
        {
            var editor = new SiteEditorViewModel(new DialogManager(), site, new Geocoder(FakeOsmServer.Offline()));

            await editor.Location.FindFromAddressCommand.ExecuteAsync(null);
            Assert.Equal(SiteLocationEditorViewModel.Unreachable, editor.Location.FindMessage);
            Assert.False(editor.Location.HasFound);

            editor.Location.LatitudeText = "42.5";
            editor.SaveCommand.Execute(null);
            Assert.Equal(SiteLocation.BothOrNeither, editor.ValidationMessage);
            Assert.Equal(SiteLocation.BothOrNeither, editor.Location.LongitudeError);
            Assert.Null(EquipmentManager.GetSite(site.SiteID!.Value)!.Latitude);
        }
    }

    [AvaloniaFact]
    public void The_Site_Map_lists_a_site_without_a_location_and_Add_location_puts_it_on_the_map()
    {
        var (db, site, unit) = TestUsers.Setup();
        using (db)
        {
            CalendarTaskRepository.EnsureTables();
            var map = new SiteMapViewModel(new DialogManager(), Admin(), () => SiteMapViewModel.ReadInput(DateTime.Today),
                NoMapTiles.Instance, new Geocoder(FakeOsmServer.Offline()));

            Assert.Empty(map.Pins);
            var missing = Assert.Single(map.Missing);
            Assert.Equal(site.SiteID, missing.Site.SiteID);

            map.StartAddLocationCommand.Execute(missing);
            Assert.True(map.IsLocating);
            map.Location.LatitudeText = "42.65";
            map.Location.LongitudeText = "-73.75";
            map.SaveLocationCommand.Execute(null);

            Assert.Null(map.LocationMessage);
            Assert.False(map.IsLocating);
            Assert.Empty(map.Missing);
            var pin = Assert.Single(map.Pins);
            Assert.Equal(PinTone.Error, pin.Tone);                                   // its unit was never tested
            Assert.True(map.Changed);

            map.DueWithin30Days = true;
            Assert.Single(map.Pins);                                                 // overdue counts as due within 30 days
            Assert.Equal("1 site on the map", map.Summary);
        }
    }

    [AvaloniaFact]
    public async Task Find_all_missing_saves_every_place_found()
    {
        var (db, site, _) = TestUsers.Setup();
        using (db)
        {
            CalendarTaskRepository.EnsureTables();
            var server = FakeOsmServer.Ok(Found);
            var map = new SiteMapViewModel(new DialogManager(), Admin(), () => SiteMapViewModel.ReadInput(DateTime.Today),
                NoMapTiles.Instance, new Geocoder(server));
            Assert.True(map.CanFindAllMissing);

            await map.FindAllMissingCommand.ExecuteAsync(null);

            Assert.Single(server.Requests);
            Assert.Equal("Found 1 of 1 sites.", map.FindAllProgress);
            Assert.Empty(map.Missing);
            Assert.Single(map.Pins);
            Assert.Equal(42.651167, EquipmentManager.GetSite(site.SiteID!.Value)!.Latitude);
        }
    }

    [AvaloniaFact]
    public void Physicists_can_add_locations_but_only_administrators_find_all_missing()
    {
        var (db, _, _) = TestUsers.Setup();
        using (db)
        {
            CalendarTaskRepository.EnsureTables();
            var physicist = new User { UserId = 2, Username = "pat", AccessLevel = AccessLevels.Physicist };
            var map = new SiteMapViewModel(new DialogManager(), physicist, () => SiteMapViewModel.ReadInput(DateTime.Today),
                NoMapTiles.Instance, new Geocoder(FakeOsmServer.Offline()));
            Assert.True(map.CanEditLocations);
            Assert.False(map.CanFindAllMissing);
        }
    }
}
