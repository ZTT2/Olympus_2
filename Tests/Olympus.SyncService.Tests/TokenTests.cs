using System.Net;
using System.Net.Http.Json;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>
/// An account's access end date on the service (ADM.10): past it, the account can't sign in, refresh, change its password or
/// use a token it holds. The service compares the UTC date with one day of margin, so no time zone ends an account early.
/// </summary>
public sealed class TokenTests : IDisposable
{
    private readonly ServiceFixture _s = new();   // the clock: 8 Nov 2026 12:00 UTC

    public void Dispose() => _s.Dispose();

    [Fact]
    public async Task Account_past_ActiveUntil_cannot_login_or_refresh()
    {
        _s.AddAccount("admin", AccessLevel.Administrator);
        var admin = new SyncDriver(_s, await _s.SignInAsync("admin"));
        Assert.Equal(ChangeStatus.Accepted, (await admin.PushOneAsync(User(NewUid(), "admin", AccessLevel.Administrator))).Status);
        _s.AddAccount("pat", AccessLevel.Physicist);
        var patUid = NewUid();
        Assert.Equal(ChangeStatus.Accepted, (await admin.PushOneAsync(User(patUid, "pat", AccessLevel.Physicist))).Status);
        var pat = await _s.SignInAsync("pat");

        async Task SetActiveUntil(string? day) => Assert.Equal(ChangeStatus.Accepted,
            (await admin.PushOneAsync(Up("Users", patUid, Row(("ActiveUntil", day)), _s.Get<IRowStore>().Find(patUid)!.Seq))).Status);

        // The last day was 6 Nov: on 8 Nov (UTC) it is past, margin included.
        await SetActiveUntil("2026-11-06");
        Assert.Equal(new DateOnly(2026, 11, 6), _s.Get<AccountStore>().FindByUsername("pat")!.ActiveUntil);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _s.GetAsync("/sync/hello", pat)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await _s.Client.PostAsJsonAsync("/auth/refresh", new { refreshToken = pat.RefreshToken })).StatusCode);
        Assert.Equal("invalid_credentials", await _s.ErrorOf(await _s.LoginAsync("pat")));
        var change = await _s.Client.PostAsJsonAsync("/auth/password",
            new { username = "pat", currentPassword = ServiceFixture.Password, newPassword = "another password" });
        Assert.Equal(HttpStatusCode.Unauthorized, change.StatusCode);

        // The last day was 7 Nov: 8 Nov (UTC) may still be 7 Nov where the account is, so it signs in.
        await SetActiveUntil("2026-11-07");
        Assert.Equal(HttpStatusCode.OK, (await _s.GetAsync("/sync/hello", pat)).StatusCode);   // the end date revokes nothing
        var again = await _s.SignInAsync("pat", device: "Second PC");

        // A day later it has ended everywhere.
        _s.Time.Advance(TimeSpan.FromDays(1));
        Assert.Equal("invalid_credentials", await _s.ErrorOf(await _s.LoginAsync("pat")));
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await _s.Client.PostAsJsonAsync("/auth/refresh", new { refreshToken = again.RefreshToken })).StatusCode);

        // No end date: signs in again (the administrator's own access token ran out meanwhile).
        admin = new SyncDriver(_s, await _s.SignInAsync("admin", device: "Admin PC 2"));
        await SetActiveUntil(null);
        await _s.SignInAsync("pat", device: "Third PC");
    }
}
