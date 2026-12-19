using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Sync;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>
/// The browser client's experimental Room View (B3.35): signed in only, read through the account's pull (another site's unit is not found),
/// only the approved design and a signed verification count, results matched by barrier key, and the 5 G line from the reference model.
/// </summary>
public sealed class ClientRoomTests : IDisposable
{
    private readonly ServiceFixture _s = new();

    public void Dispose() => _s.Dispose();

    private static JsonObject Children(string table, string child, params JsonObject[] rows)
    {
        var children = new JsonObject();
        foreach (var c in SyncSchema.ChildrenOf(table))
            children[c.Name] = c.Name == child ? new JsonArray(rows.Select(r => (JsonNode)r).ToArray()) : new JsonArray();
        return children;
    }

    private static PushChange Design(string uid, string unit, string status, string created, params JsonObject[] barriers) =>
        Up("ShieldingDesigns", uid, Row(("UnitID", Link(unit)), ("Name", "Design " + status), ("Status", status), ("Version", 1L),
            ("CreatedDate", created)), null, null, Children("ShieldingDesigns", "ShieldingBarriers", barriers));

    private static JsonObject Barrier(string name, string? wallId, string material, string thickness, double? required, double? requiredThickness = null) =>
        Row(("Name", name), ("WallId", wallId), ("Material", material), ("SpecifiedThickness", thickness), ("RequiredLeadEquivalent", required),
            ("RequiredThickness", requiredThickness), ("AdjacentArea", "Corridor"));

    private static PushChange Verification(string uid, string unit, string design, string status, string date, params (string Key, string Result)[] results) =>
        Up("ShieldingVerifications", uid, Row(("DesignID", Link(design)), ("UnitID", Link(unit)), ("Status", status), ("Date", date), ("Version", 1L)), null,
            null, Children("ShieldingVerifications", "ShieldingVerificationBarriers",
                results.Select(r => Row(("BarrierKey", r.Key), ("BarrierName", "named differently"), ("Result", r.Result))).ToArray()));

    private async Task<SyncDriver> AdminAsync()
    {
        _s.AddAccount("admin", AccessLevel.Administrator);
        var admin = new SyncDriver(_s, await _s.SignInAsync("admin"));
        Assert.Equal(ChangeStatus.Accepted, (await admin.PushOneAsync(User(NewUid(), "admin", AccessLevel.Administrator))).Status);
        return admin;
    }

    [Fact]
    public async Task The_room_needs_a_sign_in()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await _s.GetAsync(ClientRoom.Path("abc"), null)).StatusCode);
    }

    [Fact]
    public async Task Only_the_approved_design_and_a_signed_verification_show_and_another_sites_unit_is_not_found()
    {
        var admin = await AdminAsync();
        var (mine, theirs, unit, other) = (NewUid(), NewUid(), NewUid(), NewUid());
        var (approved, draft) = (NewUid(), NewUid());
        var results = await admin.PushAsync(Site(mine, "Mine"), Site(theirs, "Theirs"), Unit(unit, mine, "SN-1"), Unit(other, theirs, "SN-2"),
            Design(approved, unit, "Approved", "2026-01-01",
                Barrier("North wall", "w1", "Lead", "2 mm", 1.5), Barrier("Wall B", "w2", "Lead", "1.8", null, 1.2)),
            Design(draft, unit, "Draft", "2026-06-01", Barrier("Draft wall", "w9", "Lead", "9", 9)),
            Verification(NewUid(), unit, approved, "Signed", "2026-02-01", ("w1", "Pass"), ("w2", "Fail")),
            Verification(NewUid(), unit, approved, "Draft", "2026-03-01", ("w1", "Fail")));
        Assert.All(results.Results, r => Assert.Equal(ChangeStatus.Accepted, r.Status));

        var response = await _s.GetAsync(ClientRoom.Path(unit), admin.Session);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var room = (await response.Content.ReadFromJsonAsync<ClientRoomResponse>(Json, TestContext.Current.CancellationToken))!;
        Assert.Equal("Design Approved", room.DesignName);
        Assert.Equal(["North wall", "Wall B"], room.Walls.Select(w => w.Name));
        var north = room.Walls[0];
        Assert.Equal(0, north.Bearing);
        Assert.Equal(1.5, north.RequiredLeadMm);
        Assert.Equal("2 mm Lead", north.Specified);           // as written
        Assert.Equal("Pass", north.Verified);                  // the signed one, matched by key; the draft's Fail is not shown
        Assert.Equal(1.2, room.Walls[1].RequiredLeadMm);       // a lead barrier's required thickness
        Assert.Equal("Fail", room.Walls[1].Verified);
        Assert.Null(room.Walls[1].Bearing);

        _s.AddAccount("jo", AccessLevel.Client);
        Assert.Equal(ChangeStatus.Accepted, (await admin.PushOneAsync(User(NewUid(), "jo", AccessLevel.Client, theirs))).Status);
        var client = await _s.SignInAsync("jo", device: "jo PC");
        Assert.Equal(HttpStatusCode.NotFound, (await _s.GetAsync(ClientRoom.Path(unit), client)).StatusCode);
    }

    [Fact]
    public async Task Reads_are_throttled_per_account()
    {
        var admin = await AdminAsync();
        var codes = new List<HttpStatusCode>();
        for (var i = 0; i < 31; i++) codes.Add((await _s.GetAsync(ClientRoom.Path("0123456789abcdef0123456789abcdef"), admin.Session)).StatusCode);
        Assert.All(codes.Take(30), c => Assert.Equal(HttpStatusCode.NotFound, c));
        Assert.Equal(HttpStatusCode.TooManyRequests, codes[^1]);
    }

    [Fact]
    public void Wall_directions_and_the_5_G_line()
    {
        Assert.Equal(0, ClientRoom.BearingOf("North wall"));
        Assert.Equal(45, ClientRoom.BearingOf("north-east partition"));
        Assert.Equal(180, ClientRoom.BearingOf("Wall to the south, then east"));   // the first direction word
        Assert.Equal(135, ClientRoom.BearingOf("SE wall"));
        Assert.Null(ClientRoom.BearingOf("SE corridor"));                         // a letter counts only next to "wall"
        Assert.Null(ClientRoom.BearingOf("SE wall", letterScheme: true));
        Assert.True(ClientRoom.UsesLetterScheme(["Wall A", "Wall B"]));
        Assert.False(ClientRoom.UsesLetterScheme(["N wall", "Door"]));

        var line = ClientRoomService.Fringe("""{"fringeField":"2.5","fringeAxial":"4.0","fringeContour":"0.5 mT"}""");
        Assert.Equal(new ClientFringeLine("5 G line (0.5 mT)", 2.5, 4.0), line);
        Assert.Null(ClientRoomService.Fringe("""{"fringeField":"2.5"}"""));
        Assert.Null(ClientRoomService.Fringe("not json"));
    }
}
