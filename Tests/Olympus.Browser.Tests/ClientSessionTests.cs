using Avalonia.Headless.XUnit;
using Olympus.Browser.Services;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Tests;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.Browser.Tests;

/// <summary>The browser client's sign-in and its calls against the real sync service, in-process.</summary>
public sealed class ClientSessionTests : IDisposable
{
    private readonly ServiceFixture _service = new();
    private readonly ClientApi _api;
    private readonly string _site = NewUid(), _unit = NewUid();

    public ClientSessionTests()
    {
        // The page sends this computer's date, which the service compares with its own clock.
        _service.Time.Advance(DateTimeOffset.UtcNow - _service.Time.GetUtcNow());
        _api = new ClientApi(_service.Client);
    }

    public void Dispose() => _service.Dispose();

    private async Task<ClientSession> SignInAsync()
    {
        _service.AddAccount("admin", AccessLevel.Administrator);
        var admin = new SyncDriver(_service, await _service.SignInAsync("admin"));
        await admin.PushOneAsync(User(NewUid(), "admin", AccessLevel.Administrator));
        _service.AddAccount("client", AccessLevel.Client);
        var pushed = await admin.PushAsync(Site(_site, "Alpha"), Unit(_unit, _site, "SN-1"), User(NewUid(), "client", AccessLevel.Client, _site));
        Assert.All(pushed.Results, r => Assert.Equal(ChangeStatus.Accepted, r.Status));
        return (await _api.SignInAsync(" client ", ServiceFixture.Password))!;
    }

    [Fact]
    public async Task A_client_signs_in_and_reads_its_sites()
    {
        var session = await SignInAsync();

        Assert.Equal("client", session.AccountName);
        Assert.Equal("Alpha", Assert.Single((await session.DashboardAsync()).Sites).SiteName);
        Assert.Equal(_unit, Assert.Single((await session.UnitsAsync()).Units).UnitUid);
        Assert.Equal("SN-1", (await session.UnitAsync(_unit)).Unit.SerialNumber);
        Assert.Empty((await session.ConversationsAsync()).Conversations);
    }

    [Fact]
    public async Task A_wrong_password_is_a_plain_sentence()
    {
        var problem = await Assert.ThrowsAsync<ClientProblemException>(() => _api.SignInAsync("client", "nope"));
        Assert.Equal("Wrong username or password.", problem.Message);
    }

    [Fact]
    public async Task A_temporary_password_is_replaced_then_signs_in()
    {
        _service.AddAccount("client", AccessLevel.Client, passwordChangeRequired: true);

        Assert.Null(await _api.SignInAsync("client", ServiceFixture.Password));
        await _api.ChangePasswordAsync("client", ServiceFixture.Password, "a new password");
        Assert.NotNull(await _api.SignInAsync("client", "a new password"));
    }

    /// <summary>On the UI thread, as in the browser, which has one thread: there two calls never start a renewal at the same moment.</summary>
    [AvaloniaFact]
    public async Task An_expired_access_token_is_renewed_once_for_calls_made_together()
    {
        var session = await SignInAsync();
        var expired = 0;
        session.Expired += (_, _) => expired++;
        _service.Time.Advance(TimeSpan.FromMinutes(16));   // the access token lasts 15; a refresh token works only once

        await Task.WhenAll(session.ConversationsAsync(), session.ConversationsAsync(), session.ConversationsAsync());
        await session.ConversationsAsync();

        Assert.Equal(0, expired);
        Assert.False(session.IsOver);
    }

    [Fact]
    public async Task A_sign_in_the_service_no_longer_takes_ends_once()
    {
        var session = await SignInAsync();
        var expired = 0;
        session.Expired += (_, _) => expired++;
        _service.Time.Advance(TimeSpan.FromDays(31));   // past the refresh token too

        await Assert.ThrowsAsync<SessionOverException>(session.ConversationsAsync);
        await Assert.ThrowsAsync<SessionOverException>(session.ConversationsAsync);

        Assert.Equal(1, expired);
        Assert.True(session.IsOver);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(16)]   // the idle sign-out comes after the access token has expired
    public async Task Signing_out_ends_the_device_on_the_service_too(int minutesLater)
    {
        var session = await SignInAsync();
        var expired = 0;
        session.Expired += (_, _) => expired++;
        _service.Time.Advance(TimeSpan.FromMinutes(minutesLater));

        await session.SignOutAsync();

        Assert.Equal(0, expired);
        await Assert.ThrowsAsync<SessionOverException>(session.ConversationsAsync);
        Assert.True(_service.Get<TokenService>().ListDevices(null).Single(d => d.Name == "Browser").Revoked);
    }

    [Theory]
    [InlineData(500, "The sync server had a problem. Try again in a few minutes.")]
    [InlineData(404, "This is not here any more, or your account cannot see it.")]
    public async Task A_refused_call_is_a_plain_sentence_and_the_sign_in_stays(int status, string sentence)
    {
        var fake = FakeService.WithData();
        var session = (await new ClientApi(fake.Client).SignInAsync("client", "x"))!;
        fake.Answers["GET /client/units"] = () => FakeService.Error(status);

        Assert.Equal(sentence, (await Assert.ThrowsAsync<ClientProblemException>(session.UnitsAsync)).Message);
        Assert.False(session.IsOver);
    }

    [Fact]
    public async Task A_message_is_not_sent_again_when_the_person_signs_out_during_the_renewal()
    {
        const string send = "POST /client/conversations/c1/messages";
        var fake = FakeService.WithData();
        var session = (await new ClientApi(fake.Client).SignInAsync("client", "x"))!;
        fake.Answers[send] = () => FakeService.Error(401);
        fake.Answers["POST /auth/refresh"] = () =>
        {
            _ = session.SignOutAsync();
            return FakeService.Ok(new { accessToken = "a2", refreshToken = "r2" });
        };

        await Assert.ThrowsAsync<SessionOverException>(() => session.SendMessageAsync("c1", "Tuesday is fine."));
        Assert.Single(fake.Requests, r => r == send);
    }

    [Fact]
    public async Task No_network_while_renewing_does_not_end_the_sign_in()
    {
        var fake = FakeService.WithData();
        var session = (await new ClientApi(fake.Client).SignInAsync("client", "x"))!;
        fake.Answers["GET /client/units"] = () => FakeService.Error(401);
        fake.Answers["POST /auth/refresh"] = FakeService.Unreachable;

        Assert.StartsWith("Cannot reach the sync server", (await Assert.ThrowsAsync<ClientProblemException>(session.UnitsAsync)).Message);
        Assert.False(session.IsOver);
    }
}
