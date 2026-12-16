using System.Globalization;
using System.Net;
using System.Net.Http;
using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Services.Maps;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Maps;

/// <summary>Placing mode of the Site Map: Add Location and Move Pin, their save, their refusals and their Undo.</summary>
public sealed class SiteMapPlacingTests : IDisposable
{
    private readonly TestDatabase _db;
    private readonly Sites _site;
    private readonly FakeOsmServer _server = FakeOsmServer.Ok("""[{"lat":"42.6511674","lon":"-73.754968","display_name":"Albany City Hall"}]""");

    public SiteMapPlacingTests()
    {
        (_db, _site, _) = TestUsers.Setup();
        CalendarTaskRepository.EnsureTables();
        UndoJournal.Shared.Clear();
    }

    public void Dispose()
    {
        UndoJournal.Shared.Clear();
        GlobalConfig.currentUser = null;
        _db.Dispose();
    }

    private int Id => _site.SiteID!.Value;

    private SiteMapViewModel Map(User? viewer = null) =>
        new(viewer ?? GlobalConfig.currentUser!, () => SiteMapViewModel.ReadInput(DateTime.Today), NoMapTiles.Instance, new Geocoder(_server));

    private static SiteCoordinates Stored(int id) => SiteCoordinates.Of(EquipmentManager.GetSite(id)!);

    private static long Scalar(string sql) => Db.Query(sql, r => r.GetInt64(0))[0];

    private static int AddSite(string name, string city = "Albany", string state = "NY", double? latitude = null, double? longitude = null)
    {
        Assert.True(EquipmentManager.AddSite(new Sites
        {
            Name = name, FacilityName = name, Shortcode = name[..3], AddressLine1 = "1 Example St", City = city, State = state, ZIP = "12207",
            Latitude = latitude, Longitude = longitude
        }));
        return EquipmentManager.GetSites().Single(s => s.Name == name).SiteID!.Value;
    }

    private static List<(string Field, string? Old, string? New)> Audit(int siteId) =>
        Db.Query("SELECT Field, OldValue, NewValue FROM AuditLog WHERE EntityID = $id AND Field IN ('Latitude', 'Longitude') ORDER BY ID",
            r => (r.GetString(0), r.IsDBNull(1) ? null : r.GetString(1), r.IsDBNull(2) ? null : r.GetString(2)),
            ("$id", siteId.ToString(CultureInfo.InvariantCulture)));

    /// <summary>Places a site of the Missing list at a marker and saves.</summary>
    private static void Place(SiteMapViewModel map, int siteId, double latitude, double longitude)
    {
        map.StartAddLocationCommand.Execute(map.Missing.Single(m => m.Site.SiteID == siteId));
        map.PlacingMarker = new GeoPoint(latitude, longitude);
        map.SaveLocationCommand.Execute(null);
        Assert.Null(map.LocationMessage);
        Assert.False(map.IsPlacing);
    }

    [AvaloniaFact]
    public void Save_Location_writes_the_markers_place_with_an_audit_entry_per_value_and_a_change_for_sync()
    {
        var map = Map();
        map.StartAddLocationCommand.Execute(Assert.Single(map.Missing));
        Assert.True(map.IsPlacing);
        Assert.Equal($"Click the map to place {_site.Name}", map.PlacingTitle);
        Assert.Null(map.PlacingMarker);

        map.PlacingMarker = new GeoPoint(42.651167, -73.754968);
        Assert.Equal("42.651167", map.Location.LatitudeText);
        Assert.Equal("-73.754968", map.Location.LongitudeText);
        Assert.Null(Stored(Id).Latitude);   // nothing is written before Save Location
        Db.Execute("DELETE FROM SyncOutbox");

        map.SaveLocationCommand.Execute(null);

        Assert.Null(map.LocationMessage);
        Assert.Equal(new SiteCoordinates(42.651167, -73.754968), Stored(Id));
        Assert.Equal([("Latitude", null, "42.651167"), ("Longitude", null, "-73.754968")], Audit(Id));
        Assert.Equal(1, Scalar("SELECT COUNT(*) FROM SyncOutbox WHERE TableName = 'Sites'"));
        Assert.False(map.IsPlacing);
        Assert.Empty(map.Missing);
        Assert.Single(map.Pins);
        Assert.Empty(_server.Requests);
    }

    [AvaloniaFact]
    public void A_save_keeps_the_other_fields_as_somebody_else_saved_them_meanwhile()
    {
        var map = Map();
        var newer = EquipmentManager.GetSite(Id)!;
        newer.AddressLine1 = "99 New Street";
        Assert.True(EquipmentManager.EditSite(newer));

        Place(map, Id, 42, -73);

        Assert.Equal("99 New Street", EquipmentManager.GetSite(Id)!.AddressLine1);
        Assert.Equal(new SiteCoordinates(42, -73), Stored(Id));
    }

    [AvaloniaFact]
    public void The_marker_follows_typed_coordinates_and_goes_away_while_they_cant_be_read()
    {
        var map = Map();
        map.StartAddLocationCommand.Execute(map.Missing[0]);
        map.Location.LatitudeText = "42.5";
        Assert.Null(map.PlacingMarker);
        map.Location.LongitudeText = "-73.25";
        Assert.Equal(new GeoPoint(42.5, -73.25), map.PlacingMarker);

        map.Location.LongitudeText = "-190";
        Assert.Null(map.PlacingMarker);
        map.SaveLocationCommand.Execute(null);
        Assert.True(map.IsPlacing);
        Assert.Equal(SiteLocation.LongitudeProblem, map.Location.LongitudeError);

        map.Location.LatitudeText = map.Location.LongitudeText = string.Empty;
        map.SaveLocationCommand.Execute(null);
        Assert.Equal(SiteMapViewModel.NoMarker, map.LocationMessage);
        Assert.Null(Stored(Id).Latitude);
    }

    [AvaloniaFact]
    public void Cancel_and_Esc_write_nothing()
    {
        var map = Map();
        var rows = Scalar("SELECT COUNT(*) FROM AuditLog");
        map.IsMissingOpen = true;
        map.StartAddLocationCommand.Execute(map.Missing[0]);
        Assert.False(map.IsMissingOpen);   // the map gets the room
        map.PlacingMarker = new GeoPoint(42, -73);
        map.CancelPlacingCommand.Execute(null);
        Assert.False(map.IsPlacing);
        Assert.Null(map.PlacingMarker);
        Assert.True(map.IsMissingOpen);

        map.StartAddLocationCommand.Execute(map.Missing[0]);
        map.PlacingMarker = new GeoPoint(42, -73);
        Assert.True(map.StepBack());
        Assert.False(map.IsPlacing);
        Assert.False(map.StepBack());      // nothing left to take back: Esc closes the window

        Assert.Null(Stored(Id).Latitude);
        Assert.Equal(rows, Scalar("SELECT COUNT(*) FROM AuditLog"));
        Assert.False(map.Changed);
    }

    [AvaloniaFact]
    public void After_a_save_the_next_site_is_offered_and_starts_near_the_one_just_placed()
    {
        (_site.City, _site.State) = ("Albany", "NY");
        Assert.True(EquipmentManager.EditSite(_site));
        var next = AddSite("Zeta Clinic");
        var map = Map();
        map.Viewport.SetSize(1000, 600);
        Place(map, Id, 42.65, -73.75);

        Assert.True(map.HasNextToPlace);
        Assert.Equal(next, Assert.Single(map.Missing).Site.SiteID);
        Assert.Equal("Place the next one: Zeta Clinic", map.NextText);
        map.PlaceNextCommand.Execute(null);

        Assert.Equal("Click the map to place Zeta Clinic", map.PlacingTitle);
        Assert.False(map.HasNextToPlace);
        Assert.Equal(42.65, map.Viewport.Latitude, 4);
        Assert.Equal(SitePlacing.CityZoom, map.Viewport.Zoom);
        Assert.Empty(_server.Requests);   // no address was sent to anybody
    }

    [AvaloniaFact]
    public async Task Find_from_Address_asks_only_on_a_click_and_sets_a_marker_that_is_not_saved_yet()
    {
        var map = Map();
        map.Viewport.SetSize(1000, 600);
        map.StartAddLocationCommand.Execute(map.Missing[0]);
        Assert.Empty(_server.Requests);

        await map.Location.FindFromAddressCommand.ExecuteAsync(null);

        Assert.Single(_server.Requests);
        Assert.Equal(new GeoPoint(42.651167, -73.754968), map.PlacingMarker);
        Assert.False(map.Location.HasFound);
        Assert.Contains("Albany City Hall", map.PlacingNote);
        Assert.Contains(OsmHttp.Attribution, map.PlacingNote);
        Assert.Equal(42.651167, map.Viewport.Latitude, 5);
        Assert.Null(Stored(Id).Latitude);

        map.PlacingMarker = new GeoPoint(42.66, -73.76);   // still draggable
        map.SaveLocationCommand.Execute(null);
        Assert.Equal(new SiteCoordinates(42.66, -73.76), Stored(Id));
    }

    private sealed class SlowServer(Task until) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await until.WaitAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""[{"lat":"1","lon":"2","display_name":"Elsewhere"}]""") };
        }
    }

    [AvaloniaFact]
    public async Task An_answer_for_a_site_that_is_no_longer_placed_is_dropped()
    {
        var other = AddSite("Zeta Clinic");
        var answer = new TaskCompletionSource();
        var map = new SiteMapViewModel(GlobalConfig.currentUser!, () => SiteMapViewModel.ReadInput(DateTime.Today), NoMapTiles.Instance,
            new Geocoder(new SlowServer(answer.Task)));
        map.StartAddLocationCommand.Execute(map.Missing.Single(m => m.Site.SiteID == Id));
        var asked = map.Location.FindFromAddressCommand.ExecuteAsync(null);
        map.StartAddLocationCommand.Execute(map.Missing.Single(m => m.Site.SiteID == other));
        answer.SetResult();
        await asked;

        Assert.Null(map.PlacingMarker);
        Assert.Null(map.PlacingNote);
        Assert.False(map.Location.HasFound);
    }

    [AvaloniaFact]
    public void Move_Pin_starts_on_the_pin_and_Undo_writes_the_exact_earlier_values_back_with_an_audit_entry()
    {
        // Stored with more digits than the app shows (an import).
        EquipmentManager.SetSiteLocation(Id, new SiteCoordinates(42.65116745, -73.75496812));
        var map = Map();
        var pin = Assert.Single(map.Pins);
        map.StartMovePinCommand.Execute(pin);
        Assert.Equal(new GeoPoint(42.651167, -73.754968), map.PlacingMarker);
        Assert.Contains(_site.Name!, map.PlacingTitle);
        Assert.False(map.StartMovePinCommand.CanExecute(pin));

        map.PlacingMarker = new GeoPoint(43, -74);
        map.SaveLocationCommand.Execute(null);
        Assert.Equal(new SiteCoordinates(43, -74), Stored(Id));
        Assert.False(map.HasNextToPlace);
        var rows = Audit(Id).Count;

        var offer = Assert.Single(UndoJournal.Shared.Entries);
        Assert.Equal($"Moved the pin of {_site.Name}", offer.Message);
        Assert.True(UndoJournal.Shared.Undo(offer));

        Assert.Equal(new SiteCoordinates(42.65116745, -73.75496812), Stored(Id));
        Assert.Equal(rows + 2, Audit(Id).Count);
        Assert.Equal(("Latitude", "43", "42.651167"), Audit(Id)[rows]);
        Assert.Equal(42.65116745, map.Pins[0].Latitude);
    }

    [AvaloniaFact]
    public void Undo_of_a_first_location_takes_it_away_again()
    {
        var map = Map();
        Place(map, Id, 43, -74);
        Assert.True(UndoJournal.Shared.UndoLast());
        Assert.Equal(new SiteCoordinates(null, null), Stored(Id));
        Assert.Single(map.Missing);
        Assert.Empty(map.Pins);
    }

    [AvaloniaFact]
    public void Undo_does_not_overwrite_a_newer_location_and_says_so()
    {
        Place(Map(), Id, 43, -74);
        EquipmentManager.SetSiteLocation(Id, new SiteCoordinates(44, -75));   // somebody else, or the site editor

        var refused = Assert.Throws<InvalidOperationException>(() => UndoJournal.Shared.UndoLast());

        Assert.Equal(EquipmentManager.LocationChangedSince, refused.Message);
        Assert.Equal(new SiteCoordinates(44, -75), Stored(Id));
    }

    [AvaloniaFact]
    public void A_pin_saved_where_it_was_writes_nothing_and_offers_no_Undo()
    {
        EquipmentManager.SetSiteLocation(Id, new SiteCoordinates(42.65116745, -73.75496812));
        var map = Map();
        var rows = Audit(Id).Count;
        map.StartMovePinCommand.Execute(map.Pins[0]);
        map.SaveLocationCommand.Execute(null);

        Assert.False(map.IsPlacing);
        Assert.Equal(new SiteCoordinates(42.65116745, -73.75496812), Stored(Id));
        Assert.Equal(rows, Audit(Id).Count);
        Assert.Empty(UndoJournal.Shared.Entries);
        Assert.False(map.Changed);
    }

    [AvaloniaTheory]
    [InlineData(91.0, 0.0)]
    [InlineData(0.0, 180.5)]
    [InlineData(10.0, null)]
    public void The_save_itself_refuses_coordinates_out_of_range_and_one_alone(double latitude, double? longitude)
    {
        Assert.Throws<InvalidOperationException>(() => EquipmentManager.SetSiteLocation(Id, new SiteCoordinates(latitude, longitude)));
        Assert.Null(Stored(Id).Latitude);
    }

    [AvaloniaFact]
    public void Clients_and_trainees_see_neither_Add_Location_nor_Move_Pin_and_their_save_is_refused()
    {
        EquipmentManager.SetSiteLocation(Id, new SiteCoordinates(42, -73));
        foreach (var level in new[] { AccessLevels.Client, AccessLevels.Trainee })
        {
            TestUsers.SignInAsAdmin();
            var account = TestUsers.AddAccount($"user{level}", level);
            GlobalConfig.currentUser = account;
            var map = Map(account);
            Assert.False(map.CanEditLocations);
            Assert.False(map.StartMovePinCommand.CanExecute(map.Pins.FirstOrDefault()));
            Assert.Throws<UnauthorizedAccessException>(() => EquipmentManager.SetSiteLocation(Id, new SiteCoordinates(1, 1)));
        }
        Assert.Equal(new SiteCoordinates(42, -73), Stored(Id));
    }

    [AvaloniaFact]
    public void An_account_that_lost_its_right_meanwhile_can_neither_save_nor_undo()
    {
        var physicist = TestUsers.AddAccount("pat", AccessLevels.Physicist);
        GlobalConfig.currentUser = physicist;
        var map = Map(physicist);
        Place(map, Id, 43, -74);

        // An administrator on another computer makes the account a client; the signed-in copy here still says physicist.
        Db.Execute("UPDATE Users SET AccessLevel = $l WHERE ID = $id", ("$l", AccessLevels.Client), ("$id", physicist.UserId));
        Assert.Throws<UnauthorizedAccessException>(() => UndoJournal.Shared.UndoLast());
        map.StartMovePinCommand.Execute(map.Pins[0]);
        map.PlacingMarker = new GeoPoint(1, 1);
        map.SaveLocationCommand.Execute(null);
        Assert.Equal(ClientAccess.ClientMessage, map.LocationMessage);
        Assert.True(map.IsPlacing);   // the marker stays for another try
        Assert.Equal(new SiteCoordinates(43, -74), Stored(Id));

        Db.Execute("DELETE FROM Users WHERE ID = $id", ("$id", physicist.UserId));
        map.SaveLocationCommand.Execute(null);
        Assert.NotNull(map.LocationMessage);
        Assert.Equal(new SiteCoordinates(43, -74), Stored(Id));
    }

    [AvaloniaFact]
    public void A_site_deleted_meanwhile_is_refused_with_a_reason()
    {
        var other = AddSite("Zeta Clinic");
        var map = Map();
        map.StartAddLocationCommand.Execute(map.Missing.Single(m => m.Site.SiteID == other));
        map.PlacingMarker = new GeoPoint(43, -74);
        EquipmentManager.DeleteSite(other);
        map.SaveLocationCommand.Execute(null);
        Assert.Equal("The site no longer exists.", map.LocationMessage);
    }

    [AvaloniaFact]
    public void A_filter_fits_the_pins_left_and_a_save_leaves_the_map_where_it_is()
    {
        AddSite("Miami Clinic", "Miami", "FL", 25.76, -80.19);
        AddSite("Guam Clinic", "Hagatna", "GU", 13.44, 144.79);
        var map = Map();
        map.Viewport.SetSize(1000, 600);
        var all = map.Viewport.Zoom;
        map.DueWithin30Days = true;          // no unit at either clinic: nothing to fit, the view stays
        Assert.Empty(map.Pins);
        Assert.Equal(all, map.Viewport.Zoom);
        map.DueWithin30Days = false;

        map.StartAddLocationCommand.Execute(map.Missing[0]);
        map.PlacingMarker = new GeoPoint(42.65, -73.75);
        map.Viewport.ZoomBy(3);
        var position = map.Viewport.Position;
        map.SaveLocationCommand.Execute(null);
        Assert.Equal(position, map.Viewport.Position);

        map.DueWithin30Days = true;          // only the site just placed has a unit that is due
        Assert.Single(map.Pins);
        Assert.Equal(WebMercator.MaxFitZoom, map.Viewport.Zoom);
    }

    [AvaloniaFact]
    public void The_dashboard_is_told_once_on_close_and_by_an_Undo_after_it()
    {
        var map = Map();
        var told = 0;
        map.RecordsChanged += () => told++;
        Place(map, Id, 43, -74);
        Assert.Equal(0, told);
        map.Close();
        map.Close();
        Assert.Equal(1, told);
        Assert.True(UndoJournal.Shared.UndoLast());   // the Undo list in the header still has it
        Assert.Equal(2, told);
    }
}
