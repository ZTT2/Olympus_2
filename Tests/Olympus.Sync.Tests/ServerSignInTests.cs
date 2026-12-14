using Microsoft.Data.Sqlite;
using Olympus.Sync.Tests.Harness;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Services.Sync;
using static Olympus.Sync.Tests.Harness.Fixtures;

namespace Olympus.Sync.Tests;

/// <summary>
/// Signing in with a sync server from the sign-in screen (<see cref="SyncServerSignIn"/>): a new computer joins with a person's own
/// sync account and no local administrator; a computer with its own records, a plain-http address, a wrong password or an empty
/// service change nothing here.
/// </summary>
public sealed class ServerSignInTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>The app on <paramref name="at"/> at the sign-in screen: nobody signed in, the harness's service as the server.</summary>
    private sealed class SignInScreenOn : IDisposable
    {
        private readonly IDisposable _folder;

        public SignInScreenOn(Installation at)
        {
            _folder = GlobalConfig.UseDataFolder(at.Folder);
            GlobalConfig.currentUser = null;
            AppSyncSetup.HttpForTests.Value = _ => at.Context.Http;
            var secrets = new InMemorySecrets();   // one store: the token saved at the join is read back
            AppSyncSetup.DeviceForTests.Value = () => ("test-installation", secrets);
            MakeNew();
        }

        /// <summary>As a new install: the default administrator only, never signed in with.</summary>
        private static void MakeNew()
        {
            using var connection = Db.Open();
            Db.Execute(connection, "DELETE FROM Users WHERE Username <> $u", ("$u", EquipmentManager.DefaultAdminUsername));
            Db.Execute(connection, "UPDATE Users SET PasswordResetFlag = 1");
        }

        public void Dispose()
        {
            AppSyncSetup.HttpForTests.Value = null;
            AppSyncSetup.DeviceForTests.Value = null;
            SqliteConnection.ClearAllPools();
            _folder.Dispose();
        }
    }

    private const string Server = "http://localhost";

    private static async Task<(Installation A, Installation B)> FoundAndAddNewAsync(SyncHarness h)
    {
        var a = await h.AddAsync("A");
        h.AddSiteAndUnit(a, "SN-SHARED", "Shared Clinic");
        Assert.True((await SyncEngine.FoundingUploadAsync(a.Context, Cancel)).Succeeded);
        var b = await h.AddAsync("B", signIn: false);
        return (a, b);
    }

    private static long CountHere(string sql)
    {
        using var connection = Db.Open();
        return Db.ScalarLong(connection, sql);
    }

    [Fact]
    public async Task A_new_computer_joins_with_the_persons_sync_account_and_they_can_sign_in_here()
    {
        using var h = new SyncHarness();
        var (_, b) = await FoundAndAddNewAsync(h);
        using var screen = new SignInScreenOn(b);
        Assert.True(SyncServerSignIn.IsOffered(GlobalConfig.ConnectionString));

        Assert.Null(await SyncServerSignIn.JoinAsync(Server, SyncHarness.AdminUsername, SyncHarness.ServicePassword, Cancel));

        Assert.Equal(1, CountHere("SELECT COUNT(*) FROM Units WHERE SerialNumber = 'SN-SHARED'"));
        Assert.NotNull(SyncSettings.ServerAddress(GlobalConfig.ConnectionString));
        Assert.True(AppSyncSetup.TokensFor(SyncHarness.AdminUsername)!.HasToken);
        Assert.NotNull(UserManager.Authenticate(SyncHarness.AdminUsername, SyncHarness.ServicePassword, recordSignIn: false));
        // Joined now: the sign-in screen no longer offers it.
        Assert.False(SyncServerSignIn.IsOffered(GlobalConfig.ConnectionString));
    }

    [Fact]
    public async Task A_physicist_joins_a_new_computer_with_their_own_account()
    {
        using var h = new SyncHarness();
        var (a, b) = await FoundAndAddNewAsync(h);
        var patId = h.As(a, () => UserManager.SaveAccount(
            new User { Username = "pat", FirstName = "Pat", LastName = "Physicist", AccessLevel = AccessLevels.Physicist },
            "local-password-1", [], null, false));
        await h.SyncAsync(a);
        var accounts = h.Service<Olympus.SyncService.Accounts.AccountStore>();
        var pat = accounts.FindByUserUid(Scalar(a, "SELECT Uid FROM Users WHERE ID = $id", ("$id", patId))!)!;
        accounts.SetPassword(pat.AccountUid, Olympus.Sync.Contracts.PasswordHasher.Hash("pat service password", 1000));
        using var screen = new SignInScreenOn(b);

        Assert.Null(await SyncServerSignIn.JoinAsync(Server, "pat", "pat service password", Cancel));

        var signedIn = UserManager.Authenticate("pat", "pat service password", recordSignIn: false);
        Assert.Equal(AccessLevels.Physicist, signedIn?.AccessLevel);
        Assert.True(AppSyncSetup.TokensFor("pat")!.HasToken);
    }

    [Fact]
    public async Task A_wrong_password_changes_nothing_and_the_option_stays()
    {
        using var h = new SyncHarness();
        var (_, b) = await FoundAndAddNewAsync(h);
        using var screen = new SignInScreenOn(b);

        Assert.Equal("The user name or password is wrong.",
            await SyncServerSignIn.JoinAsync(Server, SyncHarness.AdminUsername, "not the password", Cancel));

        Assert.Equal(0, CountHere("SELECT COUNT(*) FROM Units WHERE SerialNumber = 'SN-SHARED'"));
        Assert.Null(SyncSettings.ServerAddress(GlobalConfig.ConnectionString));
        Assert.DoesNotContain(BackupService.GetBackups(), x => x.IsBeforeJoining);
        Assert.True(SyncServerSignIn.IsOffered(GlobalConfig.ConnectionString));
    }

    [Theory]
    [InlineData("http://sync.example.com", "https://")]
    [InlineData("https://sync.example.com/admin", "without a path")]
    [InlineData("", "Enter the sync service's address.")]
    public async Task Only_an_https_server_address_is_used(string typed, string expected)
    {
        using var h = new SyncHarness();
        var (_, b) = await FoundAndAddNewAsync(h);
        using var screen = new SignInScreenOn(b);

        Assert.Contains(expected, await SyncServerSignIn.JoinAsync(typed, SyncHarness.AdminUsername, SyncHarness.ServicePassword, Cancel));
        Assert.Null(SyncSettings.ServerAddress(GlobalConfig.ConnectionString));
    }

    [Fact]
    public async Task A_computer_with_its_own_accounts_is_not_joined_from_the_sign_in_screen()
    {
        using var h = new SyncHarness();
        var (_, b) = await FoundAndAddNewAsync(h);
        using var screen = new SignInScreenOn(b);
        UserManager.SaveAccount(new User { Username = "local", FirstName = "Local", LastName = "User", AccessLevel = AccessLevels.Physicist },
            "local-password-1", [], null, false);

        Assert.False(SyncServerSignIn.IsOffered(GlobalConfig.ConnectionString));
        Assert.StartsWith("This computer already has its own records.",
            await SyncServerSignIn.JoinAsync(Server, SyncHarness.AdminUsername, SyncHarness.ServicePassword, Cancel));
        Assert.Equal(0, CountHere("SELECT COUNT(*) FROM Units WHERE SerialNumber = 'SN-SHARED'"));
    }

    [Fact]
    public async Task A_computer_whose_administrator_has_signed_in_is_not_offered_it()
    {
        using var h = new SyncHarness();
        var (_, b) = await FoundAndAddNewAsync(h);
        using var screen = new SignInScreenOn(b);
        using (var connection = Db.Open()) Db.Execute(connection, "UPDATE Users SET PasswordResetFlag = 0");

        Assert.False(SyncServerSignIn.IsOffered(GlobalConfig.ConnectionString));
    }

    [Fact]
    public async Task An_empty_service_is_never_founded_from_the_sign_in_screen()
    {
        using var h = new SyncHarness();
        var b = await h.AddAsync("B", signIn: false);
        h.AddSiteAndUnit(b, "SN-ONLY-HERE", "Only here");
        using var screen = new SignInScreenOn(b);

        var problem = await SyncServerSignIn.JoinAsync(Server, SyncHarness.AdminUsername, SyncHarness.ServicePassword, Cancel);

        Assert.NotNull(problem);
        Assert.Equal(1, CountHere("SELECT COUNT(*) FROM Units WHERE SerialNumber = 'SN-ONLY-HERE'"));
        Assert.Null(SyncSettings.ServerAddress(GlobalConfig.ConnectionString));
        using (var connection = Db.Open()) Assert.False(SyncStore.IsJoined(connection));
        Assert.True(SyncServerSignIn.IsOffered(GlobalConfig.ConnectionString));
    }

    [Fact]
    public void The_live_server_is_the_default_and_is_https()
    {
        Assert.Null(SyncSettings.Normalise(SyncServerSignIn.DefaultServer, out var address));
        Assert.Equal("https://sync.olympusmedicalphysics.com/", address!.ToString());
    }
}
