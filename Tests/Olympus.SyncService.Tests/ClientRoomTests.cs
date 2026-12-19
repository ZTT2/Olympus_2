using System.Net;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Sync;

namespace Olympus.SyncService.Tests;

/// <summary>The browser client's experimental Room View (B3.35): signed in only, a unit the account cannot pull is not found, and the 5 G line.</summary>
public sealed class ClientRoomTests
{
    [Fact]
    public async Task The_room_needs_a_sign_in_and_an_unknown_unit_is_not_found()
    {
        using var service = new ServiceFixture();
        Assert.Equal(HttpStatusCode.Unauthorized, (await service.GetAsync(ClientRoom.Path("abc"), null)).StatusCode);
        await service.BootstrapAsync("admin", ServiceFixture.Password);
        var session = await service.SignInAsync("admin");
        Assert.Equal(HttpStatusCode.NotFound, (await service.GetAsync(ClientRoom.Path("0123456789abcdef0123456789abcdef"), session)).StatusCode);
    }

    [Fact]
    public void The_5_G_line_comes_from_the_reference_model()
    {
        var line = ClientRoomService.Fringe("""{"fringeField":"2.5","fringeAxial":"4.0","fringeContour":"0.5 mT"}""");
        Assert.Equal(new ClientFringeLine("5 G line (0.5 mT)", 2.5, 4.0), line);
        Assert.Equal("9 G line (0.9 mT)", ClientRoomService.Fringe("""{"fringeField":"2","fringeAxial":"3","fringeContour":"0.9 mT"}""")!.Label);
        Assert.Null(ClientRoomService.Fringe("""{"fringeField":"2.5"}"""));
        Assert.Null(ClientRoomService.Fringe("not json"));
    }
}
