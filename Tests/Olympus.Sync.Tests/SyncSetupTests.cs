using Olympus.Sync.Tests.Harness;
using Olympus_2.Data;
using Olympus_2.Services.Sync;

namespace Olympus.Sync.Tests;

/// <summary>
/// What Admin › Multi-user sync stands on (3b W1; OLY-19 §10.3, §15): the saved server address and device name, the
/// per-account token store, and the client's devices, revoke, sign-out, bootstrap and forced password change.
/// </summary>
public sealed class SyncSetupTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("sync.example.org", "https://sync.example.org/")]
    [InlineData(" https://sync.example.org:8443 ", "https://sync.example.org:8443/")]
    [InlineData("https://sync.example.org/", "https://sync.example.org/")]
    [InlineData("http://localhost:5080", "http://localhost:5080/")]
    [InlineData("http://127.0.0.1:5080", "http://127.0.0.1:5080/")]
    public void A_server_address_is_normalised(string typed, string expected)
    {
        Assert.Null(SyncSettings.Normalise(typed, out var address));
        Assert.Equal(expected, address!.AbsoluteUri);
    }

    [Theory]
    [InlineData("")]
    [InlineData("http://sync.example.org")]          // plain http only on this computer
    [InlineData("https://sync.example.org/olympus")] // no path
    [InlineData("https://user@sync.example.org")]    // no user name
    [InlineData("ftp://sync.example.org")]
    [InlineData("not a host")]
    public void A_server_address_that_is_not_safe_or_not_bare_is_refused(string typed)
    {
        Assert.NotNull(SyncSettings.Normalise(typed, out var address));
        Assert.Null(address);
    }

    [Fact]
    public async Task The_address_and_device_name_are_kept_in_the_database_and_disconnect_forgets_only_the_address()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A", signIn: false);
        var cs = a.Context.ConnectionString;
        Assert.Null(SyncSettings.ServerAddress(cs));
        Assert.Equal(SyncSettings.DefaultDeviceName(), SyncSettings.DeviceName(cs));

        SyncSettings.Normalise("https://sync.example.org", out var address);
        SyncSettings.Save(cs, address!, "  Physics laptop\n2 ");
        Assert.Equal("https://sync.example.org/", SyncSettings.ServerAddress(cs)!.AbsoluteUri);
        Assert.Equal("Physics laptop 2", SyncSettings.DeviceName(cs));

        SyncSettings.ClearServerAddress(cs);
        Assert.Null(SyncSettings.ServerAddress(cs));
        Assert.Equal("Physics laptop 2", SyncSettings.DeviceName(cs));
    }

    [Fact]
    public void Each_account_keeps_its_own_token_and_saving_none_removes_it()
    {
        var secrets = new InMemorySecrets();
        var first = new DeviceTokenStore(secrets, "inst1", "Pat Smith");
        var second = new DeviceTokenStore(secrets, "inst1", "lee@example.org");
        first.Save("token-one");
        Assert.Equal("token-one", first.RefreshToken);
        Assert.Null(second.RefreshToken);
        // Read back from the store, by the username as the service matches it (case-insensitive).
        Assert.Equal("token-one", new DeviceTokenStore(secrets, "inst1", "PAT SMITH").RefreshToken);

        first.Save(null);
        Assert.False(first.HasToken);
        Assert.Null(secrets.Read(DeviceSecrets.RefreshTokenName("inst1", "Pat Smith")));
    }

    [Fact]
    public async Task An_account_sees_its_devices_and_revoking_one_stops_that_installation()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        var b = await h.AddAsync("B");

        var devices = await new SyncClient(a.Context).DevicesAsync(Cancel);
        Assert.Equal(2, devices.Count(d => !d.Revoked));
        var mine = Assert.Single(devices, d => d.Current);
        Assert.Equal("A", mine.Name);
        var other = Assert.Single(devices, d => d.Name == "B");

        await new SyncClient(a.Context).RevokeDeviceAsync(other.DeviceUid, Cancel);
        var stopped = await h.SyncAsync(b, expectSuccess: false);
        Assert.Equal("invalid_token", stopped.ErrorCode);
        Assert.Null(b.Context.Tokens.RefreshToken);
        Assert.True((await h.SyncAsync(a)).Succeeded);
    }

    [Fact]
    public async Task Two_clients_sharing_one_token_refresh_in_turn_and_both_work()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");

        // A refresh token works once: without taking turns the second refresh is refused and the token forgotten.
        for (var i = 0; i < 5; i++)
        {
            await Task.WhenAll(new SyncClient(a.Context).HelloAsync(Cancel), new SyncClient(a.Context).DevicesAsync(Cancel));
            Assert.NotNull(a.Context.Tokens.RefreshToken);
        }
        Assert.True((await h.SyncAsync(a)).Succeeded);
    }

    [Fact]
    public async Task Signing_out_revokes_the_device_and_forgets_the_token_even_when_the_service_is_gone()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        var b = await h.AddAsync("B");

        await new SyncClient(a.Context).LogoutAsync(Cancel);
        Assert.Null(a.Context.Tokens.RefreshToken);
        Assert.Equal("not_signed_in", (await h.SyncAsync(a, expectSuccess: false)).ErrorCode);
        Assert.Single(await new SyncClient(b.Context).DevicesAsync(Cancel), d => !d.Revoked);

        // Offline: the request fails, the token is still forgotten.
        b.Interceptor.Faults = (_, _) => Fault.BeforeSend;
        await Assert.ThrowsAnyAsync<HttpRequestException>(() => new SyncClient(b.Context).LogoutAsync(Cancel));
        Assert.Null(b.Context.Tokens.RefreshToken);
    }

    [Fact]
    public async Task Setting_up_a_service_that_is_already_set_up_or_with_the_wrong_secret_says_why()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");   // the harness bootstraps the service

        var again = await Assert.ThrowsAsync<SyncRefusedException>(() =>
            SyncClient.BootstrapAsync(a.Context.Http, SyncHarness.SetupSecret, "Second", "another password", Cancel));
        Assert.Equal("already_bootstrapped", again.Code);
        var wrong = await Assert.ThrowsAsync<SyncRefusedException>(() =>
            SyncClient.BootstrapAsync(a.Context.Http, "not-the-secret-not-the-secret-not-the-secret", "Second", "another password", Cancel));
        Assert.Equal("invalid_setup_secret", wrong.Code);
    }

    [Fact]
    public async Task An_account_with_a_temporary_password_changes_it_then_signs_in()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A", signIn: false);
        var accounts = h.Service<Olympus.SyncService.Accounts.AccountStore>();
        var admin = accounts.FindByUsername(SyncHarness.AdminUsername)!;
        accounts.SetTemporaryPassword(admin.AccountUid, Olympus.Sync.Contracts.PasswordHasher.Hash("temporary pass", 1000));

        var refused = await Assert.ThrowsAsync<SyncRefusedException>(() => h.SignInAsync(a, SyncHarness.AdminUsername, "temporary pass"));
        Assert.Equal("password_change_required", refused.Code);

        await SyncClient.ChangeRequiredPasswordAsync(a.Context.Http, SyncHarness.AdminUsername, "temporary pass", "a new password", Cancel);
        await h.SignInAsync(a, SyncHarness.AdminUsername, "a new password");
        Assert.NotNull(a.Context.Tokens.RefreshToken);
    }
}
