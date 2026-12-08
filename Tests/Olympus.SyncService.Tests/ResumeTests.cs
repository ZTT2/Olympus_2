using System.Net;
using System.Net.Http.Json;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Tests;

/// <summary>
/// Resuming after a service restore (D299, architecture §12): a restore rolls a device's refresh chain back with
/// <c>rows.db</c>; the device signs with the key it gave at sign-in and gets a new chain, once per restore, while it is not
/// revoked and its account may sign in. The restore is simulated as it looks to the service: the device's row is put back to
/// an older refresh token and a last-seen time before the restore marker was made.
/// </summary>
public sealed class ResumeTests : IDisposable
{
    private readonly ServiceFixture _s = new();

    public void Dispose() => _s.Dispose();

    private async Task<(Session Session, string PublicKey, byte[] PrivateKey)> SignInWithKeyAsync(string username = "phys")
    {
        _s.AddAccount(username, AccessLevel.Physicist);
        var (publicKey, privateKey) = ResumeKeys.Create();
        var response = await _s.Client.PostAsJsonAsync("/auth/login",
            new { username, password = ServiceFixture.Password, deviceName = "Laptop", databaseEncrypted = true, resumeKey = publicKey });
        response.EnsureSuccessStatusCode();
        return (await ServiceFixture.ReadSessionAsync(response), publicKey, privateKey);
    }

    private async Task<Session> RefreshAsync(string refreshToken)
    {
        var response = await _s.Client.PostAsJsonAsync("/auth/refresh", new { refreshToken });
        response.EnsureSuccessStatusCode();
        return await ServiceFixture.ReadSessionAsync(response);
    }

    /// <summary>Puts the device's row back as a backup taken before <paramref name="olderRefresh"/>'s successor holds it.</summary>
    private void Restore(string deviceUid, string olderRefresh)
    {
        using var connection = _s.Get<SqliteDatabase>().Open();
        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE Devices SET RefreshHash = $hash, LastSeenAt = $seen WHERE DeviceUid = $device";
        command.Parameters.AddWithValue("$hash", Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(olderRefresh))));
        command.Parameters.AddWithValue("$seen", SqliteDatabase.ToText(_s.Get<ServiceMarker>().MadeAt!.Value.AddHours(-1)));
        command.Parameters.AddWithValue("$device", deviceUid);
        command.ExecuteNonQuery();
    }

    private Task<HttpResponseMessage> ResumeAsync(string publicKey, byte[] privateKey, long? at = null, string? signWith = null)
    {
        var time = at ?? _s.Time.GetUtcNow().ToUnixTimeSeconds();
        var signature = ResumeKeys.Sign(privateKey, signWith ?? publicKey, time);
        return _s.Client.PostAsJsonAsync("/auth/resume", new { resumeKey = publicKey, at = time, signature });
    }

    [Fact]
    public async Task A_device_restored_behind_its_refresh_token_resumes_once_with_its_key()
    {
        var (first, publicKey, privateKey) = await SignInWithKeyAsync();
        var later = await RefreshAsync(first.RefreshToken);
        Restore(first.DeviceUid, first.RefreshToken);

        Assert.Equal(HttpStatusCode.Unauthorized, (await _s.Client.PostAsJsonAsync("/auth/refresh", new { refreshToken = later.RefreshToken })).StatusCode);

        var resumed = await ResumeAsync(publicKey, privateKey);
        Assert.Equal(HttpStatusCode.OK, resumed.StatusCode);
        var session = await ServiceFixture.ReadSessionAsync(resumed);
        Assert.Equal(first.DeviceUid, session.DeviceUid);
        Assert.Equal(HttpStatusCode.OK, (await _s.GetAsync("/sync/hello", session)).StatusCode);
        await RefreshAsync(session.RefreshToken);                                            // the new chain refreshes

        Assert.Equal(HttpStatusCode.Unauthorized, (await ResumeAsync(publicKey, privateKey)).StatusCode);   // once per restore
    }

    [Fact]
    public async Task Without_a_restore_since_the_device_was_last_seen_the_key_gets_nothing()
    {
        var (_, publicKey, privateKey) = await SignInWithKeyAsync();

        var response = await ResumeAsync(publicKey, privateKey);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("invalid_token", await _s.ErrorOf(response));
    }

    [Fact]
    public async Task A_revoked_device_or_a_disabled_account_does_not_resume()
    {
        var (first, publicKey, privateKey) = await SignInWithKeyAsync();
        Restore(first.DeviceUid, first.RefreshToken);
        _s.Get<TokenService>().RevokeDevice(first.DeviceUid);

        Assert.Equal(HttpStatusCode.Unauthorized, (await ResumeAsync(publicKey, privateKey)).StatusCode);

        var (second, key2, private2) = await SignInWithKeyAsync("phys2");
        Restore(second.DeviceUid, second.RefreshToken);
        var account = _s.Get<AccountStore>().FindByUsername("phys2")!;
        _s.Get<AccountStore>().SetDisabled(account.AccountUid, true);
        Assert.Equal(HttpStatusCode.Unauthorized, (await ResumeAsync(key2, private2)).StatusCode);
    }

    private void SetDevice(string deviceUid, string column, object? value)
    {
        using var connection = _s.Get<SqliteDatabase>().Open();
        using var command = connection.CreateCommand();
        command.CommandText = $"UPDATE Devices SET {column} = $v WHERE DeviceUid = $device";
        command.Parameters.AddWithValue("$v", value ?? DBNull.Value);
        command.Parameters.AddWithValue("$device", deviceUid);
        command.ExecuteNonQuery();
    }

    [Fact]
    public async Task A_device_revoked_after_the_restored_point_does_not_resume_though_the_restore_brought_it_back()
    {
        var (first, publicKey, privateKey) = await SignInWithKeyAsync();
        _s.Get<TokenService>().RevokeDevice(first.DeviceUid);
        Restore(first.DeviceUid, first.RefreshToken);
        SetDevice(first.DeviceUid, "RevokedAt", null);   // rows.db from before the revocation

        Assert.Equal(HttpStatusCode.Unauthorized, (await ResumeAsync(publicKey, privateKey)).StatusCode);
        Assert.Contains("device " + first.DeviceUid, File.ReadAllText(Path.Combine(_s.Folder, "revocations")));
    }

    [Fact]
    public async Task A_device_whose_sign_in_had_expired_does_not_resume()
    {
        var (first, publicKey, privateKey) = await SignInWithKeyAsync();
        Restore(first.DeviceUid, first.RefreshToken);
        SetDevice(first.DeviceUid, "RefreshExpiresAt", SqliteDatabase.ToText(_s.Time.GetUtcNow().AddMinutes(-1)));

        Assert.Equal(HttpStatusCode.Unauthorized, (await ResumeAsync(publicKey, privateKey)).StatusCode);
    }

    [Fact]
    public void The_revocations_file_refuses_a_listed_device_and_devices_last_seen_before_their_account_was_signed_out()
    {
        var journal = new RevocationJournal(Path.Combine(_s.Folder, "journal-test"));
        var at = new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);
        journal.Device("dev-1", at);
        journal.Account("acct-1", at);

        Assert.True(journal.Blocks("dev-1", "acct-9", at.AddDays(1)));
        Assert.True(journal.Blocks("dev-2", "acct-1", at.AddHours(-1)));    // seen before the account's sign-out
        Assert.False(journal.Blocks("dev-3", "acct-1", at.AddHours(1)));    // a device signed in since
        Assert.False(journal.Blocks("dev-4", "acct-2", at));
        Assert.False(new RevocationJournal(Path.Combine(_s.Folder, "none")).Blocks("dev-1", "acct-1", at));
    }

    [Fact]
    public async Task Another_key_a_stale_time_or_a_device_without_a_key_does_not_resume()
    {
        var (first, publicKey, privateKey) = await SignInWithKeyAsync();
        Restore(first.DeviceUid, first.RefreshToken);
        var (otherPublic, otherPrivate) = ResumeKeys.Create();

        Assert.Equal(HttpStatusCode.Unauthorized, (await ResumeAsync(publicKey, otherPrivate)).StatusCode);       // signed by another key
        Assert.Equal(HttpStatusCode.Unauthorized, (await ResumeAsync(otherPublic, otherPrivate)).StatusCode);     // a key no device has
        var stale = _s.Time.GetUtcNow().AddMinutes(-10).ToUnixTimeSeconds();
        Assert.Equal(HttpStatusCode.Unauthorized, (await ResumeAsync(publicKey, privateKey, stale)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await ResumeAsync(publicKey, privateKey)).StatusCode);                   // the real one still works
    }

    [Fact]
    public async Task A_sign_in_with_a_malformed_device_key_is_refused()
    {
        _s.AddAccount("phys", AccessLevel.Physicist);

        var response = await _s.Client.PostAsJsonAsync("/auth/login",
            new { username = "phys", password = ServiceFixture.Password, deviceName = "Laptop", databaseEncrypted = true, resumeKey = "not a key" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public void A_marker_from_before_resume_lets_no_device_resume()
    {
        var folder = Path.Combine(Path.GetTempPath(), "olympus-marker-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(folder);
            var file = Path.Combine(folder, "restore-marker");
            File.WriteAllText(file, """{"restoreId":"0123456789abcdef0123456789abcdef","restoredSeq":0,"highestSeq":5}""");
            Assert.Null(ServiceMarker.Load(file, 5).MadeAt);
            Assert.NotNull(ServiceMarker.Load(file, 3).MadeAt);   // a real restore makes a new marker with its time
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }
}
