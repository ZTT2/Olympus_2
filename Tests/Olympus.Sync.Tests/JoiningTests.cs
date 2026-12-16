using Microsoft.Data.Sqlite;
using Olympus.Sync.Tests.Harness;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Services.Sync;
using static Olympus.Sync.Tests.Harness.Fixtures;

namespace Olympus.Sync.Tests;

/// <summary>
/// Joining from the app (3b W3; OLY-19 §14.2, decision 3A) and the first online sign-in on a joined installation (decision 2A):
/// the database in the data folder is replaced and the old one kept as "before joining"; a refused password changes nothing; a
/// join whose first pull fails puts the old database back; a pulled account signs in with its service password, which is kept.
/// </summary>
public sealed class JoiningTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static readonly User Admin = new() { UserId = 1, Username = SyncHarness.AdminUsername, AccessLevel = AccessLevels.Administrator };

    /// <summary>
    /// Acts as the app on <paramref name="at"/> for an async test: its data folder, the administrator signed in, the harness's
    /// service as the server, and an in-memory device secret store.
    /// </summary>
    private sealed class AppOn : IDisposable
    {
        private readonly IDisposable _folder;
        public InMemorySecrets Secrets { get; } = new();

        public AppOn(Installation at)
        {
            _folder = GlobalConfig.UseDataFolder(at.Folder);
            GlobalConfig.currentUser = Admin;
            AppSyncSetup.HttpForTests.Value = _ => at.Context.Http;
            AppSyncSetup.DeviceForTests.Value = () => ("test-installation", Secrets);
        }

        public void Dispose()
        {
            GlobalConfig.currentUser = null;
            AppSyncSetup.HttpForTests.Value = null;
            AppSyncSetup.DeviceForTests.Value = null;
            SqliteConnection.ClearAllPools();
            _folder.Dispose();
        }
    }

    /// <summary>A founds the service with a unit; B is a separate installation with its own unit, connected as Admin.</summary>
    private static async Task<(Installation A, Installation B)> FoundAndConnectAsync(SyncHarness h)
    {
        var a = await h.AddAsync("A");
        h.AddSiteAndUnit(a, "SN-SHARED", "Shared Clinic");
        Assert.True((await SyncEngine.FoundingUploadAsync(a.Context, Cancel)).Succeeded);
        var b = await h.AddAsync("B", signIn: false);
        h.AddSiteAndUnit(b, "SN-ONLY-ON-B", "B Clinic");
        return (a, b);
    }

    private static async Task ConnectAsync(Installation b)
    {
        SyncSettings.Normalise("http://localhost", out var address);
        var tokens = AppSyncSetup.TokensFor(SyncHarness.AdminUsername)!;
        var context = AppSyncSetup.ContextFor(Admin, GlobalConfig.ConnectionString, GlobalConfig.assetsRoot, tokens, requireToken: false, address: address)!;
        await SyncEngine.SignInAsync(context, SyncHarness.AdminUsername, SyncHarness.ServicePassword, "B laptop", Cancel);
        SyncSettings.Save(GlobalConfig.ConnectionString, address!, "B laptop");
        Assert.True(await SyncJoining.ServiceHasRecordsAsync(context, Cancel));
    }

    private static long CountHere(string sql)
    {
        using var connection = Db.Open();
        return Db.ScalarLong(connection, sql);
    }

    [Fact]
    public async Task Joining_replaces_the_database_with_the_services_records_and_keeps_the_old_one_as_a_backup()
    {
        using var h = new SyncHarness();
        var (_, b) = await FoundAndConnectAsync(h);
        using var app = new AppOn(b);
        await ConnectAsync(b);

        Assert.Null(await SyncJoining.JoinAsync(Admin, SyncHarness.ServicePassword, Cancel));

        Assert.Equal(1, CountHere("SELECT COUNT(*) FROM Units WHERE SerialNumber = 'SN-SHARED'"));
        Assert.Equal(0, CountHere("SELECT COUNT(*) FROM Units WHERE SerialNumber = 'SN-ONLY-ON-B'"));
        using (var connection = Db.Open())
        {
            Assert.True(SyncStore.IsJoined(connection));
            Assert.False(SyncStore.IsJoinPending(connection));
        }
        // The settings and the account's token carried over; the old database is a "before joining" backup.
        Assert.Equal("B laptop", SyncSettings.DeviceName(GlobalConfig.ConnectionString));
        Assert.NotNull(SyncSettings.ServerAddress(GlobalConfig.ConnectionString));
        Assert.True(AppSyncSetup.TokensFor(SyncHarness.AdminUsername)!.HasToken);
        var before = Assert.Single(BackupService.GetBackups(), x => x.IsBeforeJoining);
        Assert.Equal("Before joining", before.Kind);
        // 2A for the joining account: its service password is now its local one.
        Assert.NotNull(UserManager.Authenticate(SyncHarness.AdminUsername, SyncHarness.ServicePassword, recordSignIn: false));
        // And the schedule runs now: the database has joined.
        Assert.NotNull(AppSyncSetup.ScheduledContextFor(Admin, GlobalConfig.ConnectionString, GlobalConfig.assetsRoot));
    }

    [Fact]
    public async Task A_wrong_password_changes_nothing()
    {
        using var h = new SyncHarness();
        var (_, b) = await FoundAndConnectAsync(h);
        using var app = new AppOn(b);
        await ConnectAsync(b);

        Assert.Equal("The user name or password is wrong.", await SyncJoining.JoinAsync(Admin, "not the password", Cancel));
        Assert.Equal(1, CountHere("SELECT COUNT(*) FROM Units WHERE SerialNumber = 'SN-ONLY-ON-B'"));
        Assert.DoesNotContain(BackupService.GetBackups(), x => x.IsBeforeJoining);
        Assert.True(AppSyncSetup.TokensFor(SyncHarness.AdminUsername)!.HasToken);   // still connected as before
    }

    [Fact]
    public async Task A_join_whose_first_pull_fails_puts_the_old_database_back()
    {
        using var h = new SyncHarness();
        var (_, b) = await FoundAndConnectAsync(h);
        using var app = new AppOn(b);
        await ConnectAsync(b);
        b.Interceptor.Faults = (request, _) => request.RequestUri?.AbsolutePath == "/sync/pull" ? Fault.BeforeSend : Fault.None;

        var problem = await SyncJoining.JoinAsync(Admin, SyncHarness.ServicePassword, Cancel);
        Assert.StartsWith("Joining failed:", problem);
        Assert.Equal(1, CountHere("SELECT COUNT(*) FROM Units WHERE SerialNumber = 'SN-ONLY-ON-B'"));
        Assert.Equal(0, CountHere("SELECT COUNT(*) FROM Units WHERE SerialNumber = 'SN-SHARED'"));
        using (var connection = Db.Open()) Assert.False(SyncStore.IsJoined(connection));
        Assert.False(AppSyncSetup.TokensFor(SyncHarness.AdminUsername)!.HasToken);   // connect again to retry
        Assert.Contains(BackupService.GetBackups(), x => x.IsBeforeJoining);
    }

    [Fact]
    public async Task A_join_that_fails_half_way_puts_the_old_database_back_whoever_is_signed_in_by_then()
    {
        using var h = new SyncHarness();
        var (_, b) = await FoundAndConnectAsync(h);
        using var app = new AppOn(b);
        await ConnectAsync(b);
        var scheduled = 0;
        var factory = AppSync.ContextFactory;
        AppSync.ContextFactory = () => { scheduled++; return null; };
        try
        {
            b.Interceptor.Faults = (request, _) =>
            {
                if (request.RequestUri?.AbsolutePath != "/sync/pull") return Fault.None;
                Assert.True(SyncJoining.IsJoining);
                AppSync.NextContext();   // the schedule comes round in the middle of the join
                // What a failed run did before: the administrator is signed out, or somebody without the right is there.
                GlobalConfig.currentUser = new User { UserId = 2, Username = "pat", AccessLevel = AccessLevels.Physicist };
                return Fault.AfterResponse;
            };

            var problem = await SyncJoining.JoinAsync(Admin, SyncHarness.ServicePassword, Cancel);

            Assert.StartsWith("Joining failed:", problem);
            Assert.EndsWith("The database is back as it was; connect again to retry.", problem);
            Assert.Equal(0, scheduled);
            AppSync.NextContext();
            Assert.Equal(1, scheduled);
        }
        finally
        {
            AppSync.ContextFactory = factory;
        }
        Assert.Equal(1, CountHere("SELECT COUNT(*) FROM Units WHERE SerialNumber = 'SN-ONLY-ON-B'"));
        using (var connection = Db.Open()) Assert.False(SyncStore.IsJoined(connection));
        Assert.Equal(1, CountHere($"SELECT COUNT(*) FROM AuditLog WHERE Action = 'Restored' AND UserName = '{SyncHarness.AdminUsername}'"));

        // The way back is for the copy of that one join, once; a person without the right still can't restore it.
        var before = Assert.Single(BackupService.GetBackups(), x => x.IsBeforeJoining);
        Assert.Throws<InvalidOperationException>(() => BackupService.PutBackBeforeJoining(before, DateTime.Now));
        Assert.Throws<UnauthorizedAccessException>(() => BackupService.Restore(before.Path, DateTime.Now));
    }

    /// <summary>A key store that stops working once the join has replaced the database.</summary>
    private sealed class RefusingSecrets(IDeviceSecrets inner) : IDeviceSecrets
    {
        public bool Refuses { get; set; }
        public string Kind => inner.Kind;
        public byte[]? Read(string name) => Ask(() => inner.Read(name));
        public void Write(string name, byte[] value) => Ask(() => { inner.Write(name, value); return true; });
        public void Delete(string name) => Ask(() => { inner.Delete(name); return true; });

        private T Ask<T>(Func<T> call) =>
            Refuses ? throw new System.Security.Cryptography.CryptographicException("The key store refused.") : call();
    }

    [Fact]
    public async Task A_key_store_that_refuses_after_the_swap_does_not_stop_the_way_back()
    {
        using var h = new SyncHarness();
        var (_, b) = await FoundAndConnectAsync(h);
        using var app = new AppOn(b);
        var secrets = new RefusingSecrets(app.Secrets);
        AppSyncSetup.DeviceForTests.Value = () => ("test-installation", secrets);
        await ConnectAsync(b);
        EventHandler onSwap = (_, _) => secrets.Refuses = true;
        BackupService.DatabaseRestoring += onSwap;
        try
        {
            Assert.StartsWith("Joining failed:", await SyncJoining.JoinAsync(Admin, SyncHarness.ServicePassword, Cancel));
        }
        finally
        {
            BackupService.DatabaseRestoring -= onSwap;
        }
        AssertOldDatabaseIsBack();
    }

    [Fact]
    public async Task Broken_answers_put_the_old_database_back_before_the_device_is_signed_out()
    {
        using var h = new SyncHarness();
        var (_, b) = await FoundAndConnectAsync(h);
        using var app = new AppOn(b);
        await ConnectAsync(b);
        var isPulling = false;
        var wasBackAtLogout = false;
        b.Interceptor.Respond = request =>
        {
            var path = request.RequestUri?.AbsolutePath;
            if (path == "/sync/pull") isPulling = true;
            else if (!isPulling || path?.EndsWith("/logout", StringComparison.Ordinal) != true) return null;
            else wasBackAtLogout = CountHere("SELECT COUNT(*) FROM Units WHERE SerialNumber = 'SN-ONLY-ON-B'") == 1;
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent("{ \"rows\": [", System.Text.Encoding.UTF8, "application/json") };
        };

        Assert.StartsWith("Joining failed:", await SyncJoining.JoinAsync(Admin, SyncHarness.ServicePassword, Cancel));
        Assert.True(isPulling);
        Assert.True(wasBackAtLogout);
        Assert.False(AppSyncSetup.TokensFor(SyncHarness.AdminUsername)!.HasToken);
        AssertOldDatabaseIsBack();
    }

    private static void AssertOldDatabaseIsBack()
    {
        Assert.Equal(1, CountHere("SELECT COUNT(*) FROM Units WHERE SerialNumber = 'SN-ONLY-ON-B'"));
        using var connection = Db.Open();
        Assert.False(SyncStore.IsJoined(connection));
    }

    [Fact]
    public async Task A_pulled_account_signs_in_with_its_service_password_once_then_locally()
    {
        using var h = new SyncHarness();
        var (a, b) = await FoundAndConnectAsync(h);

        // An administrator on A adds Pat; the service makes Pat's account from the synced record.
        var patId = h.As(a, () => UserManager.SaveAccount(
            new User { Username = "pat", FirstName = "Pat", LastName = "Physicist", AccessLevel = AccessLevels.Physicist },
            "local-password-1", [], null, false));
        await h.SyncAsync(a);
        var accounts = h.Service<Olympus.SyncService.Accounts.AccountStore>();
        var pat = accounts.FindByUserUid(Scalar(a, "SELECT Uid FROM Users WHERE ID = $id", ("$id", patId))!)!;
        accounts.SetPassword(pat.AccountUid, Olympus.Sync.Contracts.PasswordHasher.Hash("pat service password", 1000));

        using var app = new AppOn(b);
        await ConnectAsync(b);
        Assert.Null(await SyncJoining.JoinAsync(Admin, SyncHarness.ServicePassword, Cancel));

        // Pulled with an unusable password: the local check fails, the service's succeeds and is kept.
        Assert.Null(UserManager.Authenticate("pat", "pat service password", recordSignIn: false));
        Assert.Equal(new OnlineSignInResult(false, "The user name or password is wrong."), await SyncSignIn.TryAsync("pat", "wrong", Cancel));
        Assert.Equal(new OnlineSignInResult(true, null), await SyncSignIn.TryAsync("pat", "pat service password", Cancel));
        Assert.NotNull(UserManager.Authenticate("pat", "pat service password", recordSignIn: false));
        Assert.True(AppSyncSetup.TokensFor("pat")!.HasToken);

        // An account this installation doesn't have is never sent to the service.
        Assert.Equal(new OnlineSignInResult(false, null), await SyncSignIn.TryAsync("nobody", "whatever", Cancel));
    }
}
