using System.Net;
using System.Net.Http.Json;
using Olympus.SyncService.Accounts;

namespace Olympus.SyncService.Tests;

/// <summary>A09-02: sign-in back-off, tested through the endpoints (and the counter store for memory bounds).</summary>
public sealed class ThrottleTests : IDisposable
{
    private readonly ServiceFixture _s = new();

    public void Dispose() => _s.Dispose();

    private static int RetryAfter(HttpResponseMessage response) =>
        (int)response.Headers.RetryAfter!.Delta!.Value.TotalSeconds;

    private async Task FailAsync(string username, int times)
    {
        for (var i = 0; i < times; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await _s.LoginAsync(username, "wrong")).StatusCode);
    }

    [Fact]
    public async Task SixthAttemptForOneAccount_IsRefusedWith429AndARetryAfter()
    {
        _s.AddAccount("phys", AccessLevel.Physicist);
        await FailAsync("phys", 5);

        var refused = await _s.LoginAsync("phys", "wrong");
        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
        Assert.Equal("too_many_attempts", await _s.ErrorOf(refused));
        Assert.Equal(2, RetryAfter(refused));
    }

    [Fact]
    public async Task ACorrectPasswordWhileOverTheLimit_IsStillRefused_UntilTheWaitIsOver()
    {
        _s.AddAccount("phys", AccessLevel.Physicist);
        await FailAsync("phys", 5);

        Assert.Equal(HttpStatusCode.TooManyRequests, (await _s.LoginAsync("phys")).StatusCode);
        _s.Time.Advance(TimeSpan.FromSeconds(2));
        Assert.Equal(HttpStatusCode.OK, (await _s.LoginAsync("phys")).StatusCode);
    }

    [Fact]
    public async Task TheWaitDoublesWithEachFurtherFailure_AndStopsAtFiveMinutes()
    {
        _s.AddAccount("phys", AccessLevel.Physicist);
        await FailAsync("phys", 5);

        var expected = new[] { 2, 4, 8, 16, 32, 64, 128, 256, 300, 300 };
        foreach (var seconds in expected)
        {
            var refused = await _s.LoginAsync("phys", "wrong");
            Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
            Assert.Equal(seconds, RetryAfter(refused));
            _s.Time.Advance(TimeSpan.FromSeconds(seconds)); // wait it out, then the next wrong guess is checked again
            Assert.Equal(HttpStatusCode.Unauthorized, (await _s.LoginAsync("phys", "wrong")).StatusCode);
        }
    }

    [Fact]
    public async Task RefusedAttempts_DoNotExtendTheWait()
    {
        _s.AddAccount("phys", AccessLevel.Physicist);
        await FailAsync("phys", 5);
        for (var i = 0; i < 20; i++)
            Assert.Equal(HttpStatusCode.TooManyRequests, (await _s.LoginAsync("phys", "wrong")).StatusCode);

        _s.Time.Advance(TimeSpan.FromSeconds(2));
        Assert.Equal(HttpStatusCode.OK, (await _s.LoginAsync("phys")).StatusCode);
    }

    [Fact]
    public async Task ACorrectPassword_ResetsTheAccountsCounter()
    {
        _s.AddAccount("phys", AccessLevel.Physicist);
        await FailAsync("phys", 4);
        Assert.Equal(HttpStatusCode.OK, (await _s.LoginAsync("phys")).StatusCode);

        await FailAsync("phys", 4); // would be refused if the first four still counted
        Assert.Equal(HttpStatusCode.OK, (await _s.LoginAsync("phys")).StatusCode);
    }

    [Fact]
    public async Task AccountsAreNeverLockedPermanently_FailuresExpireAfterFifteenMinutes()
    {
        _s.AddAccount("phys", AccessLevel.Physicist);
        await FailAsync("phys", 5);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await _s.LoginAsync("phys")).StatusCode);

        _s.Time.Advance(TimeSpan.FromMinutes(15) + TimeSpan.FromSeconds(1));
        await FailAsync("phys", 5); // a fresh allowance
        Assert.Equal(HttpStatusCode.TooManyRequests, (await _s.LoginAsync("phys", "wrong")).StatusCode);
    }

    [Fact]
    public async Task AnUnknownUserName_GetsTheSame429AsARealAccount()
    {
        _s.AddAccount("phys", AccessLevel.Physicist);
        await FailAsync("phys", 5);
        await FailAsync("ghost", 5);

        var real = await _s.LoginAsync("phys", "wrong");
        var ghost = await _s.LoginAsync("ghost", "wrong");
        Assert.Equal(HttpStatusCode.TooManyRequests, real.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, ghost.StatusCode);
        Assert.Equal(await real.Content.ReadAsStringAsync(), await ghost.Content.ReadAsStringAsync());
        Assert.Equal(RetryAfter(real), RetryAfter(ghost));
        // A name that was never tried is still checked normally, whether it exists or not.
        Assert.Equal(HttpStatusCode.Unauthorized, (await _s.LoginAsync("nobody", "wrong")).StatusCode);
    }

    [Fact]
    public async Task UserNamesCountTheSameInAnyCaseOrWithSpaces()
    {
        _s.AddAccount("phys", AccessLevel.Physicist);
        foreach (var name in new[] { "phys", "PHYS", " Phys ", "pHys", "phYs" })
            Assert.Equal(HttpStatusCode.Unauthorized, (await _s.LoginAsync(name, "wrong")).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await _s.LoginAsync("Phys", "wrong")).StatusCode);
    }

    [Fact]
    public async Task OneAccountBeingLockedOut_DoesNotAffectAnother()
    {
        _s.AddAccount("phys", AccessLevel.Physicist);
        _s.AddAccount("tech", AccessLevel.Physicist);
        await FailAsync("phys", 5);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await _s.LoginAsync("phys", "wrong")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _s.LoginAsync("tech")).StatusCode);
    }

    [Fact]
    public async Task TwentyFailuresFromOneAddress_RefuseThatAddress_ButNotOthers()
    {
        using var proxied = new ServiceFixture(settings => settings["Sync:TrustedProxies:0"] = ServiceFixture.ConnectionAddress);
        proxied.AddAccount("phys", AccessLevel.Physicist);
        for (var i = 0; i < 20; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await proxied.LoginFromAsync("203.0.113.7", "guess" + i, "wrong")).StatusCode);

        var refused = await proxied.LoginFromAsync("203.0.113.7", "phys");
        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await proxied.LoginFromAsync("203.0.113.8", "phys")).StatusCode);
    }

    [Fact]
    public async Task ForwardedAddress_FromAnUntrustedConnection_IsIgnored()
    {
        // No trusted proxy configured: a client cannot dodge the address limit by inventing X-Forwarded-For.
        for (var i = 0; i < 20; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await _s.LoginFromAsync("198.51.100." + i, "guess" + i, "wrong")).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await _s.LoginFromAsync("198.51.100.99", "guess99", "wrong")).StatusCode);
    }

    [Fact]
    public async Task WithATrustedProxy_UsersBehindItAreNotThrottledAsOne()
    {
        using var proxied = new ServiceFixture(settings => settings["Sync:TrustedProxies:0"] = ServiceFixture.ConnectionAddress);
        for (var i = 0; i < 40; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await proxied.LoginFromAsync("192.0.2." + i, "guess" + i, "wrong")).StatusCode);
    }

    [Fact]
    public async Task TheForcedPasswordEndpoint_ShareTheSameLimit()
    {
        _s.AddAccount("newbie", AccessLevel.Physicist, passwordChangeRequired: true);
        for (var i = 0; i < 5; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await _s.Client.PostAsJsonAsync("/auth/password",
                new { username = "newbie", currentPassword = "nope", newPassword = "brand new pass" })).StatusCode);

        var refused = await _s.Client.PostAsJsonAsync("/auth/password",
            new { username = "newbie", currentPassword = ServiceFixture.Password, newPassword = "brand new pass" });
        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await _s.LoginAsync("newbie")).StatusCode);
    }

    [Fact]
    public async Task ABadRequest_DoesNotCountAsAFailure()
    {
        _s.AddAccount("phys", AccessLevel.Physicist);
        for (var i = 0; i < 10; i++)
            Assert.Equal(HttpStatusCode.BadRequest, (await _s.Client.PostAsJsonAsync("/auth/login", new { username = "phys" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _s.LoginAsync("phys")).StatusCode);
    }

    [Fact]
    public void Counters_AreBounded_ExpireAfterTheWindow_AndAreThreadSafe()
    {
        var time = new ManualTime();
        var throttle = new LoginThrottle(time);

        for (var i = 0; i < LoginThrottle.DefaultMaxTrackedKeys + 5_000; i++) throttle.Admit("spray" + i, "10.0." + (i % 250) + "." + (i / 250 % 250));
        Assert.True(throttle.TrackedAccounts <= LoginThrottle.DefaultMaxTrackedKeys);
        Assert.True(throttle.TrackedAddresses <= LoginThrottle.DefaultMaxTrackedKeys);

        time.Advance(LoginThrottle.Window + TimeSpan.FromMinutes(2));
        throttle.Admit("late", "10.9.9.9");
        Assert.Equal(1, throttle.TrackedAccounts);
        Assert.Equal(1, throttle.TrackedAddresses);

        var admitted = 0;
        Parallel.For(0, 200, _ =>
        {
            if (throttle.Admit("one-account", "10.1.1.1").RetryAfterSeconds is null) Interlocked.Increment(ref admitted);
        });
        Assert.Equal(LoginThrottle.AccountLimit, admitted); // parallel guesses cannot slip past a check-then-record gap
    }

    [Fact]
    public async Task APatientAttackerAtTheAllowedPace_StaysAt300Seconds_AndAQuietFifteenMinutesStartsFresh()
    {
        _s.AddAccount("phys", AccessLevel.Physicist);
        await FailAsync("phys", 5);

        var waits = new List<int>();
        for (var i = 0; i < 20; i++)
        {
            var refused = await _s.LoginAsync("phys", "wrong");
            Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
            var wait = RetryAfter(refused);
            waits.Add(wait);
            _s.Time.Advance(TimeSpan.FromSeconds(wait)); // exactly as fast as allowed
            Assert.Equal(HttpStatusCode.Unauthorized, (await _s.LoginAsync("phys", "wrong")).StatusCode);
        }

        Assert.Equal(new[] { 2, 4, 8, 16, 32, 64, 128, 256, 300 }, waits.Take(9));
        Assert.All(waits.Skip(8), w => Assert.Equal(300, w)); // never falls back although few attempts remain in the 15-minute window
        Assert.Equal(HttpStatusCode.TooManyRequests, (await _s.LoginAsync("phys")).StatusCode); // even a correct password

        _s.Time.Advance(LoginThrottle.Window + TimeSpan.FromSeconds(1));
        await FailAsync("phys", 5);
        Assert.Equal(2, RetryAfter(await _s.LoginAsync("phys", "wrong")));
    }

    [Fact]
    public async Task ACorrectPassword_AlsoResetsTheBackOffLevel()
    {
        _s.AddAccount("phys", AccessLevel.Physicist);
        await FailAsync("phys", 5);
        for (var i = 0; i < 4; i++)
        {
            var wait = RetryAfter(await _s.LoginAsync("phys", "wrong"));
            _s.Time.Advance(TimeSpan.FromSeconds(wait));
            if (i < 3) Assert.Equal(HttpStatusCode.Unauthorized, (await _s.LoginAsync("phys", "wrong")).StatusCode);
        }

        Assert.Equal(HttpStatusCode.OK, (await _s.LoginAsync("phys")).StatusCode);
        await FailAsync("phys", 5);
        Assert.Equal(2, RetryAfter(await _s.LoginAsync("phys", "wrong")));
    }

    [Fact]
    public async Task IPv6Addresses_ShareTheirSlash64_AndIPv4MappedAddressesCountAsIPv4()
    {
        using var proxied = new ServiceFixture(settings => settings["Sync:TrustedProxies:0"] = ServiceFixture.ConnectionAddress);
        proxied.AddAccount("phys", AccessLevel.Physicist);
        for (var i = 0; i < 20; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await proxied.LoginFromAsync("2001:db8:abcd:12::" + (i + 1).ToString("x"), "guess" + i, "wrong")).StatusCode);

        Assert.Equal(HttpStatusCode.TooManyRequests, (await proxied.LoginFromAsync("2001:db8:abcd:12:ffff::9", "phys")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await proxied.LoginFromAsync("2001:db8:abcd:13::1", "phys")).StatusCode);

        using var mapped = new ServiceFixture(settings => settings["Sync:TrustedProxies:0"] = ServiceFixture.ConnectionAddress);
        mapped.AddAccount("phys", AccessLevel.Physicist);
        for (var i = 0; i < 10; i++)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await mapped.LoginFromAsync("203.0.113.7", "a" + i, "wrong")).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await mapped.LoginFromAsync("::ffff:203.0.113.7", "b" + i, "wrong")).StatusCode);
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, (await mapped.LoginFromAsync("203.0.113.7", "phys")).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await mapped.LoginFromAsync("::ffff:203.0.113.7", "phys")).StatusCode);
    }

    [Fact]
    public void AddressKey_FoldsIPv4MappedAndCutsIPv6ToItsPrefix()
    {
        Assert.Equal("203.0.113.7", LoginThrottle.AddressKey(System.Net.IPAddress.Parse("::ffff:203.0.113.7")));
        Assert.Equal("203.0.113.7", LoginThrottle.AddressKey(System.Net.IPAddress.Parse("203.0.113.7")));
        Assert.Equal(LoginThrottle.AddressKey(System.Net.IPAddress.Parse("2001:db8:1:2::1")), LoginThrottle.AddressKey(System.Net.IPAddress.Parse("2001:db8:1:2:aaaa:bbbb:cccc:dddd")));
        Assert.NotEqual(LoginThrottle.AddressKey(System.Net.IPAddress.Parse("2001:db8:1:2::1")), LoginThrottle.AddressKey(System.Net.IPAddress.Parse("2001:db8:1:3::1")));
        Assert.Equal("unknown", LoginThrottle.AddressKey(null));
    }

    [Fact]
    public void WhenTheMapIsFull_FreeKeysGoFirst_HeldKeysAreNeverForgotten_AndNewKeysAreRefusedIfNothingCanGo()
    {
        var time = new ManualTime();
        var throttle = new LoginThrottle(time, maxTrackedKeys: 10);

        for (var i = 0; i < 9; i++)
            for (var attempt = 0; attempt < LoginThrottle.AccountLimit; attempt++) throttle.Admit("held" + i, "addr-held" + i);
        throttle.Admit("free", "addr-free"); // the one key that is under its limit
        Assert.Equal(10, throttle.TrackedAccounts);

        Assert.Null(throttle.Admit("new1", "addr-new1").RetryAfterSeconds); // the free key makes room
        Assert.Equal(10, throttle.TrackedAccounts);
        Assert.DoesNotContain(false, Enumerable.Range(0, 9).Select(i => throttle.Admit("held" + i, "addr-held" + i).RetryAfterSeconds is not null));

        // Now every key is held or new1 (one attempt, free again), so another new key evicts new1 ...
        Assert.Null(throttle.Admit("new2", "addr-new2").RetryAfterSeconds);
        throttle.Admit("new2", "addr-new2"); // make it a counting key; still under the limit
        for (var attempt = 0; attempt < LoginThrottle.AccountLimit; attempt++) throttle.Admit("new2", "addr-new2");
        // ... and once nothing is free, new keys are refused instead of anything being forgotten.
        var refused = throttle.Admit("new3", "addr-new3");
        Assert.Equal(LoginThrottle.BusyRetryAfterSeconds, refused.RetryAfterSeconds);
        Assert.Equal(10, throttle.TrackedAccounts);
        Assert.NotNull(throttle.Admit("held0", "addr-held0").RetryAfterSeconds); // still remembered as blocked
    }

    [Fact]
    public async Task TrustedProxies_WithOnlyInvalidEntries_StopTheServiceStarting()
    {
        Assert.ThrowsAny<Exception>(() => new ServiceFixture(settings => settings["Sync:TrustedProxies:0"] = "not-an-ip"));

        using var mixed = new ServiceFixture(settings =>
        {
            settings["Sync:TrustedProxies:0"] = "not-an-ip"; // warned about and ignored
            settings["Sync:TrustedProxies:1"] = ServiceFixture.ConnectionAddress;
        });
        mixed.AddAccount("phys", AccessLevel.Physicist);
        for (var i = 0; i < 20; i++) await mixed.LoginFromAsync("203.0.113.7", "guess" + i, "wrong");
        Assert.Equal(HttpStatusCode.TooManyRequests, (await mixed.LoginFromAsync("203.0.113.7", "phys")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await mixed.LoginFromAsync("203.0.113.8", "phys")).StatusCode);
    }

    [Fact]
    public async Task SeveralProxyHops_AreWalkedFromTheRight_AndInventedEntriesAreNeverBelieved()
    {
        using var chained = new ServiceFixture(settings =>
        {
            settings["Sync:TrustedProxies:0"] = ServiceFixture.ConnectionAddress;
            settings["Sync:TrustedProxies:1"] = "10.0.0.2";
        });
        chained.AddAccount("phys", AccessLevel.Physicist);
        // The client is the first address from the right that is not a listed proxy, whatever it put to the left.
        for (var i = 0; i < 20; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await chained.LoginFromAsync($"198.51.100.{i}, 203.0.113.7, 10.0.0.2", "guess" + i, "wrong")).StatusCode);

        Assert.Equal(HttpStatusCode.TooManyRequests, (await chained.LoginFromAsync("203.0.113.7, 10.0.0.2", "phys")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await chained.LoginFromAsync("203.0.113.8, 10.0.0.2", "phys")).StatusCode);
    }
}
