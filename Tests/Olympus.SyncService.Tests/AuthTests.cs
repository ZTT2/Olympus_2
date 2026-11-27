using Olympus.Sync.Contracts;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Olympus.SyncService.Accounts;

namespace Olympus.SyncService.Tests;

public sealed class AuthTests : IDisposable
{
    private readonly ServiceFixture _s = new();

    public void Dispose() => _s.Dispose();

    [Fact]
    public async Task Bootstrap_CreatesTheFirstAdministratorOnce()
    {
        var first = await _s.BootstrapAsync("Admin", "long enough");
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);

        var second = await _s.BootstrapAsync("Other", "long enough");
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Equal("already_bootstrapped", await _s.ErrorOf(second));

        var login = await _s.LoginAsync("admin", "long enough");
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }

    [Fact]
    public async Task Bootstrap_WithRequestsAtTheSameTime_CreatesOnlyOneAdministrator()
    {
        var requests = Enumerable.Range(0, 8)
            .Select(i => Task.Run(() => _s.BootstrapAsync("Admin" + i, "long enough")))
            .ToArray();
        var responses = await Task.WhenAll(requests);

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        Assert.All(responses.Where(r => r.StatusCode != HttpStatusCode.Created), r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));
    }

    [Fact]
    public async Task Bootstrap_WithoutASetupSecretInTheConfiguration_IsRefused()
    {
        using var open = new ServiceFixture(settings => settings.Remove("Sync:SetupSecret"));
        var response = await open.BootstrapAsync("Admin", "long enough", secret: "anything");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("setup_disabled", await open.ErrorOf(response));
        Assert.False(open.Get<AccountStore>().Any());

        // An empty header must not match an empty (unset) secret either.
        Assert.Equal(HttpStatusCode.Forbidden, (await open.BootstrapAsync("Admin", "long enough", secret: "")).StatusCode);
        Assert.False(open.Get<AccountStore>().Any());
    }

    [Fact]
    public async Task Bootstrap_WithASetupSecretShorterThan32Characters_IsRefusedEvenWhenItMatches()
    {
        const string weak = "0123456789012345678901234567890"; // 31 characters
        using var weakService = new ServiceFixture(settings => settings["Sync:SetupSecret"] = weak);
        var response = await weakService.BootstrapAsync("Admin", "long enough", weak);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("setup_disabled", await weakService.ErrorOf(response));
        Assert.False(weakService.Get<AccountStore>().Any());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("wrong-secret")]
    [InlineData(ServiceFixture.SetupSecret + " ")]
    [InlineData("test-setup-secret-0123456789-abcdefghij")]
    public async Task Bootstrap_WithAMissingOrWrongSecret_IsRefusedAndCreatesNothing(string? secret)
    {
        var response = await _s.BootstrapAsync("Admin", "long enough", secret);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("invalid_setup_secret", await _s.ErrorOf(response));
        Assert.False(_s.Get<AccountStore>().Any());
    }

    [Fact]
    public async Task Bootstrap_OnceAnAccountExists_RefusesBeforeLookingAtTheBody()
    {
        _s.AddAccount("phys", AccessLevel.Physicist);

        // A body that would fail validation (400) still gets 409: nothing is validated or hashed once an account exists.
        var response = await _s.BootstrapAsync("", "x");
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("already_bootstrapped", await _s.ErrorOf(response));
        // And a wrong secret still gets no hint that the service is already set up.
        Assert.Equal("invalid_setup_secret", await _s.ErrorOf(await _s.BootstrapAsync("Admin", "long enough", "wrong-secret")));
    }

    [Fact]
    public async Task RefreshToken_Reused_RevokesThatDevice_ButNotTheAccountsOtherDevices()
    {
        _s.AddAccount("phys", AccessLevel.Physicist);
        var laptop = await _s.SignInAsync("phys", device: "Laptop");
        var other = await _s.SignInAsync("phys", device: "Other PC");

        var first = await _s.Client.PostAsJsonAsync("/auth/refresh", new { refreshToken = laptop.RefreshToken });
        var renewed = await ServiceFixture.ReadSessionAsync(first);
        Assert.Equal(HttpStatusCode.OK, (await _s.GetAsync("/sync/hello", renewed)).StatusCode);

        var reuse = await _s.Client.PostAsJsonAsync("/auth/refresh", new { refreshToken = laptop.RefreshToken });
        Assert.Equal(HttpStatusCode.Unauthorized, reuse.StatusCode);

        // The thief's reuse also killed the token the real client got, and its access token.
        Assert.Equal(HttpStatusCode.Unauthorized, (await _s.Client.PostAsJsonAsync("/auth/refresh", new { refreshToken = renewed.RefreshToken })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _s.GetAsync("/sync/hello", renewed)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _s.GetAsync("/sync/hello", other)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _s.Client.PostAsJsonAsync("/auth/refresh", new { refreshToken = other.RefreshToken })).StatusCode);
    }

    [Fact]
    public async Task RefreshToken_ThatWasNeverIssued_RevokesNothing()
    {
        _s.AddAccount("phys", AccessLevel.Physicist);
        var laptop = await _s.SignInAsync("phys");
        foreach (var garbage in new[] { "not-a-token", new string('A', 43), laptop.AccessToken })
            Assert.Equal(HttpStatusCode.Unauthorized, (await _s.Client.PostAsJsonAsync("/auth/refresh", new { refreshToken = garbage })).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await _s.GetAsync("/sync/hello", laptop)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _s.Client.PostAsJsonAsync("/auth/refresh", new { refreshToken = laptop.RefreshToken })).StatusCode);
    }

    [Fact]
    public async Task RefreshToken_Reuse_IsStillDetectedAfterARestartWithTheSameKeyFile()
    {
        _s.AddAccount("phys", AccessLevel.Physicist);
        var laptop = await _s.SignInAsync("phys");
        var renewed = await ServiceFixture.ReadSessionAsync(await _s.Client.PostAsJsonAsync("/auth/refresh", new { refreshToken = laptop.RefreshToken }));
        Assert.Equal(32, new FileInfo(Path.Combine(_s.Folder, "refresh.key")).Length);

        using var restarted = new ServiceFixture(settings => settings["Sync:DataFolder"] = _s.Folder);
        Assert.Equal(HttpStatusCode.Unauthorized, (await restarted.Client.PostAsJsonAsync("/auth/refresh", new { refreshToken = laptop.RefreshToken })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await restarted.Client.PostAsJsonAsync("/auth/refresh", new { refreshToken = renewed.RefreshToken })).StatusCode);
    }

    [Fact]
    public async Task AStoreWithoutAKeyFile_StillRefreshes_AndGetsAKeyThatDetectsReuseFromThenOn()
    {
        _s.AddAccount("phys", AccessLevel.Physicist);
        var laptop = await _s.SignInAsync("phys"); // issued before the key existed, as in an older store
        var keyFile = Path.Combine(_s.Folder, "refresh.key");
        var oldKey = File.ReadAllBytes(keyFile);
        File.Delete(keyFile);

        using var restarted = new ServiceFixture(settings => settings["Sync:DataFolder"] = _s.Folder);
        Assert.NotEqual(oldKey, File.ReadAllBytes(keyFile));
        var renewed = await restarted.Client.PostAsJsonAsync("/auth/refresh", new { refreshToken = laptop.RefreshToken });
        Assert.Equal(HttpStatusCode.OK, renewed.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await restarted.Client.PostAsJsonAsync("/auth/refresh", new { refreshToken = laptop.RefreshToken })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await restarted.GetAsync("/sync/hello", await ServiceFixture.ReadSessionAsync(renewed))).StatusCode);
    }

    [Fact]
    public async Task TwoRefreshesWithTheSameTokenAtOnce_RevokeTheDevice_WithNoGracePeriod()
    {
        _s.AddAccount("phys", AccessLevel.Physicist);
        for (var round = 0; round < 5; round++)
        {
            var laptop = await _s.SignInAsync("phys", device: "Laptop " + round);
            var both = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ =>
                Task.Run(() => _s.Client.PostAsJsonAsync("/auth/refresh", new { refreshToken = laptop.RefreshToken }))));

            Assert.Single(both, r => r.StatusCode == HttpStatusCode.OK);
            Assert.Single(both, r => r.StatusCode == HttpStatusCode.Unauthorized);
            var winner = await ServiceFixture.ReadSessionAsync(both.Single(r => r.StatusCode == HttpStatusCode.OK));
            Assert.Equal(HttpStatusCode.Unauthorized, (await _s.GetAsync("/sync/hello", winner)).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await _s.Client.PostAsJsonAsync("/auth/refresh", new { refreshToken = winner.RefreshToken })).StatusCode);
        }
    }

    [Fact]
    public async Task ForcedPasswordChange_NeedsNoTokenAndThenAllowsSignIn()
    {
        _s.AddAccount("newbie", AccessLevel.Physicist, passwordChangeRequired: true);

        var wrong = await _s.Client.PostAsJsonAsync("/auth/password", new { username = "newbie", currentPassword = "nope", newPassword = "brand new pass" });
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        var weak = await _s.Client.PostAsJsonAsync("/auth/password", new { username = "newbie", currentPassword = ServiceFixture.Password, newPassword = "short" });
        Assert.Equal(HttpStatusCode.BadRequest, weak.StatusCode);

        var changed = await _s.Client.PostAsJsonAsync("/auth/password", new { username = "newbie", currentPassword = ServiceFixture.Password, newPassword = "brand new pass" });
        Assert.Equal(HttpStatusCode.NoContent, changed.StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await _s.LoginAsync("newbie")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _s.LoginAsync("newbie", "brand new pass")).StatusCode);
    }

    [Fact]
    public async Task Bootstrap_RefusesABlankUserName()
    {
        var response = await _s.BootstrapAsync("  ", "long enough");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Login_WithABlankUserNameOrNoPassword_IsABadRequest()
    {
        Assert.Equal(HttpStatusCode.BadRequest, (await _s.LoginAsync("  ", "anything")).StatusCode);
        var noPassword = await _s.Client.PostAsJsonAsync("/auth/login", new { username = "phys", deviceName = "PC" });
        Assert.Equal(HttpStatusCode.BadRequest, noPassword.StatusCode);
    }

    [Fact]
    public async Task Bootstrap_RefusesAShortPassword()
    {
        var response = await _s.BootstrapAsync("Admin", "short");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Login_WithGoodCredentials_ReturnsTokensAndTheyWork()
    {
        _s.AddAccount("phys", AccessLevel.Physicist);
        var session = await _s.SignInAsync("PHYS");

        var hello = await _s.GetAsync("/sync/hello", session);
        Assert.Equal(HttpStatusCode.OK, hello.StatusCode);
        using var json = JsonDocument.Parse(await hello.Content.ReadAsStringAsync());
        Assert.Equal("Physicist", json.RootElement.GetProperty("accessLevel").GetString());
    }

    [Fact]
    public async Task Login_WrongPasswordUnknownUserAndDisabledAccount_AllGetTheSameAnswer()
    {
        _s.AddAccount("phys", AccessLevel.Physicist);
        var disabled = _s.AddAccount("gone", AccessLevel.Physicist);
        _s.Get<AccountStore>().SetDisabled(disabled.AccountUid, true);

        foreach (var (user, password) in new[] { ("phys", "wrong"), ("nobody", ServiceFixture.Password), ("gone", ServiceFixture.Password) })
        {
            var response = await _s.LoginAsync(user, password);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.Equal("invalid_credentials", await _s.ErrorOf(response));
        }
    }

    [Fact]
    public async Task Login_WhenPasswordChangeIsRequired_GivesNoToken()
    {
        _s.AddAccount("newbie", AccessLevel.Physicist, passwordChangeRequired: true);
        var response = await _s.LoginAsync("newbie");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("password_change_required", await _s.ErrorOf(response));
    }

    [Fact]
    public async Task ProtectedEndpoints_RefuseMissingAndUnknownTokens()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await _s.GetAsync("/sync/hello", null)).StatusCode);
        var bogus = new Session("x", "not-a-token", "x");
        Assert.Equal(HttpStatusCode.Unauthorized, (await _s.GetAsync("/sync/hello", bogus)).StatusCode);
    }

    [Fact]
    public async Task AccessToken_ExpiresAfterFifteenMinutes_AndRefreshGivesANewOne()
    {
        _s.AddAccount("phys", AccessLevel.Physicist);
        var session = await _s.SignInAsync("phys");

        _s.Time.Advance(TimeSpan.FromMinutes(14));
        Assert.Equal(HttpStatusCode.OK, (await _s.GetAsync("/sync/hello", session)).StatusCode);

        _s.Time.Advance(TimeSpan.FromMinutes(2));
        Assert.Equal(HttpStatusCode.Unauthorized, (await _s.GetAsync("/sync/hello", session)).StatusCode);

        var refreshed = await _s.Client.PostAsJsonAsync("/auth/refresh", new { refreshToken = session.RefreshToken });
        Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);
        var renewed = await ServiceFixture.ReadSessionAsync(refreshed);
        Assert.Equal(session.DeviceUid, renewed.DeviceUid);
        Assert.Equal(HttpStatusCode.OK, (await _s.GetAsync("/sync/hello", renewed)).StatusCode);
    }

    [Fact]
    public async Task RefreshToken_CanBeUsedOnce()
    {
        _s.AddAccount("phys", AccessLevel.Physicist);
        var session = await _s.SignInAsync("phys");

        var first = await _s.Client.PostAsJsonAsync("/auth/refresh", new { refreshToken = session.RefreshToken });
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var again = await _s.Client.PostAsJsonAsync("/auth/refresh", new { refreshToken = session.RefreshToken });
        Assert.Equal(HttpStatusCode.Unauthorized, again.StatusCode);
    }

    [Fact]
    public async Task RefreshToken_SlidesForThirtyDays_ThenExpires()
    {
        _s.AddAccount("phys", AccessLevel.Physicist);
        var session = await _s.SignInAsync("phys");

        _s.Time.Advance(TimeSpan.FromDays(25));
        var first = await _s.Client.PostAsJsonAsync("/auth/refresh", new { refreshToken = session.RefreshToken });
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var renewed = await ServiceFixture.ReadSessionAsync(first);

        _s.Time.Advance(TimeSpan.FromDays(25)); // 50 days after sign-in, 25 after the last refresh
        var second = await _s.Client.PostAsJsonAsync("/auth/refresh", new { refreshToken = renewed.RefreshToken });
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        var last = await ServiceFixture.ReadSessionAsync(second);

        _s.Time.Advance(TimeSpan.FromDays(31));
        var expired = await _s.Client.PostAsJsonAsync("/auth/refresh", new { refreshToken = last.RefreshToken });
        Assert.Equal(HttpStatusCode.Unauthorized, expired.StatusCode);
    }

    [Fact]
    public async Task Refresh_WithAnUnknownToken_IsRefused()
    {
        var response = await _s.Client.PostAsJsonAsync("/auth/refresh", new { refreshToken = "nope" });
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Administrator_CanRevokeAnyDevice_AndItsTokensStopAtOnce()
    {
        _s.AddAccount("root", AccessLevel.Administrator);
        _s.AddAccount("phys", AccessLevel.Physicist);
        var admin = await _s.SignInAsync("root");
        var laptop = await _s.SignInAsync("phys", device: "Laptop");

        var revoke = await _s.SendAsync(HttpMethod.Delete, "/devices/" + laptop.DeviceUid, admin);
        Assert.Equal(HttpStatusCode.NoContent, revoke.StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await _s.GetAsync("/sync/hello", laptop)).StatusCode);
        var refresh = await _s.Client.PostAsJsonAsync("/auth/refresh", new { refreshToken = laptop.RefreshToken });
        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
    }

    [Fact]
    public async Task NonAdministrator_CanRevokeOnlyOwnDevices()
    {
        _s.AddAccount("phys", AccessLevel.Physicist);
        _s.AddAccount("other", AccessLevel.Physicist);
        var mine = await _s.SignInAsync("phys");
        var mineToo = await _s.SignInAsync("phys", device: "Second");
        var theirs = await _s.SignInAsync("other");

        var denied = await _s.SendAsync(HttpMethod.Delete, "/devices/" + theirs.DeviceUid, mine);
        Assert.Equal(HttpStatusCode.NotFound, denied.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _s.GetAsync("/sync/hello", theirs)).StatusCode);

        var allowed = await _s.SendAsync(HttpMethod.Delete, "/devices/" + mineToo.DeviceUid, mine);
        Assert.Equal(HttpStatusCode.NoContent, allowed.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _s.GetAsync("/sync/hello", mineToo)).StatusCode);
    }

    [Fact]
    public async Task Logout_RevokesTheCallingDevice()
    {
        _s.AddAccount("phys", AccessLevel.Physicist);
        var session = await _s.SignInAsync("phys");
        Assert.Equal(HttpStatusCode.NoContent, (await _s.SendAsync(HttpMethod.Post, "/auth/logout", session)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _s.GetAsync("/sync/hello", session)).StatusCode);
    }

    [Fact]
    public async Task DeviceList_ShowsOwnDevicesToUsers_AndAllToAdministrators()
    {
        _s.AddAccount("root", AccessLevel.Administrator);
        _s.AddAccount("phys", AccessLevel.Physicist);
        var admin = await _s.SignInAsync("root");
        var phys = await _s.SignInAsync("phys");

        async Task<int> CountAsync(Session session)
        {
            var response = await _s.GetAsync("/devices", session);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            return json.RootElement.GetArrayLength();
        }

        Assert.Equal(1, await CountAsync(phys));
        Assert.Equal(2, await CountAsync(admin));
    }

    [Fact]
    public async Task PasswordChange_RevokesOtherDevices_KeepsThisOne_AndSwitchesThePassword()
    {
        _s.AddAccount("phys", AccessLevel.Physicist);
        var desk = await _s.SignInAsync("phys", device: "Desk");
        var laptop = await _s.SignInAsync("phys", device: "Laptop");

        var wrong = await _s.SendAsync(HttpMethod.Post, "/account/password", desk,
            JsonContent.Create(new { currentPassword = "nope", newPassword = "brand new pass" }));
        Assert.Equal(HttpStatusCode.Forbidden, wrong.StatusCode);

        var change = await _s.SendAsync(HttpMethod.Post, "/account/password", desk,
            JsonContent.Create(new { currentPassword = ServiceFixture.Password, newPassword = "brand new pass" }));
        Assert.Equal(HttpStatusCode.NoContent, change.StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await _s.GetAsync("/sync/hello", desk)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _s.GetAsync("/sync/hello", laptop)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _s.LoginAsync("phys")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _s.LoginAsync("phys", "brand new pass")).StatusCode);
    }

    [Fact]
    public async Task DisabledAccount_LosesAccessAtOnce()
    {
        var account = _s.AddAccount("phys", AccessLevel.Physicist);
        var session = await _s.SignInAsync("phys");
        _s.Get<AccountStore>().SetDisabled(account.AccountUid, true);

        Assert.Equal(HttpStatusCode.Unauthorized, (await _s.GetAsync("/sync/hello", session)).StatusCode);
        var refresh = await _s.Client.PostAsJsonAsync("/auth/refresh", new { refreshToken = session.RefreshToken });
        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
    }

    [Fact]
    public void Accounts_UserNamesAreUniqueWithoutCase()
    {
        _s.AddAccount("Phys", AccessLevel.Physicist);
        Assert.Null(_s.Get<AccountStore>().Create("PHYS", "hash", AccessLevel.Client, false));
    }

    [Fact]
    public async Task SyncPushAndPull_AreStubbedUntilStage2b()
    {
        _s.AddAccount("phys", AccessLevel.Physicist);
        var session = await _s.SignInAsync("phys");

        Assert.Equal(HttpStatusCode.NotImplemented, (await _s.SendAsync(HttpMethod.Post, "/sync/push", session)).StatusCode);
        Assert.Equal(HttpStatusCode.NotImplemented, (await _s.GetAsync("/sync/pull", session)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _s.SendAsync(HttpMethod.Post, "/sync/push", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _s.GetAsync("/sync/pull", null)).StatusCode);
    }
}
