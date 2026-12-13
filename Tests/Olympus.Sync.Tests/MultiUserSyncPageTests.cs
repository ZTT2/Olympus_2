using Olympus.Sync.Tests.Harness;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services.Sync;
using Olympus_2.ViewModels;

namespace Olympus.Sync.Tests;

/// <summary>
/// Admin › Multi-user Sync against the in-process service (3b W2; OLY-19 §15): connect as the signed-in account, a refused
/// password, set up a service that already is, the first-sync step, devices, Sync Now and Disconnect.
/// </summary>
public sealed class MultiUserSyncPageTests
{
    private static readonly User Admin = new() { UserId = 1, Username = SyncHarness.AdminUsername, AccessLevel = AccessLevels.Administrator };

    private sealed class Page : IDisposable
    {
        public List<(string Title, string Message, bool Success)> Toasts { get; } = [];
        public MultiUserSyncViewModel Model { get; }
        public InMemorySecrets Secrets { get; } = new();

        public Page(Installation installation, User? user = null)
        {
            AppSyncSetup.HttpForTests.Value = _ => installation.Context.Http;
            AppSyncSetup.DeviceForTests.Value = () => ("test-installation", Secrets);
            Model = new MultiUserSyncViewModel((t, m, s) => Toasts.Add((t, m, s)), () => user ?? Admin,
                () => installation.Context.ConnectionString, () => installation.Context.AssetsRoot);
            Model.Load();
        }

        public void Dispose()
        {
            Model.Dispose();
            AppSyncSetup.HttpForTests.Value = null;
            AppSyncSetup.DeviceForTests.Value = null;
        }
    }

    private static async Task ConnectAsync(Page page, string password = SyncHarness.ServicePassword)
    {
        page.Model.ServerAddress = "http://localhost";
        page.Model.DeviceName = "Physics laptop";
        page.Model.Password = password;
        await page.Model.ConnectCommand.ExecuteAsync(null);
    }

    [Fact]
    public async Task A_physicist_connects_but_never_sets_up_a_service_or_makes_the_first_sync()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A", signIn: false);
        using var page = new Page(a, new User { UserId = 2, Username = "dana", AccessLevel = AccessLevels.Physicist });

        page.Model.Password = "a password";
        page.Model.SetupSecret = "a secret";
        Assert.False(page.Model.IsAdministrator);
        Assert.True(page.Model.ConnectCommand.CanExecute(null));
        Assert.False(page.Model.SetUpServerCommand.CanExecute(null));
        Assert.False(page.Model.CanFound);
        Assert.False(page.Model.CanJoin);
        Assert.StartsWith("An administrator uploads", page.Model.FirstSyncText);
    }

    [Fact]
    public async Task A_physicist_can_never_save_a_server_address_for_the_installation()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A", signIn: false);
        using var page = new Page(a, new User { UserId = 2, Username = "dana", AccessLevel = AccessLevels.Physicist });
        Assert.False(page.Model.CanEditServerAddress);

        // Every account's token and online sign-in go to the saved address (security review of 3 Dec, finding 1).
        page.Model.ServerAddress = "https://somewhere-else.example.org";
        page.Model.Password = "a password";
        await page.Model.ConnectCommand.ExecuteAsync(null);

        Assert.Equal("An administrator connects this computer to a sync service first.", page.Model.FormProblem);
        Assert.Null(SyncSettings.ServerAddress(a.Context.ConnectionString));
        Assert.True(page.Model.IsNotConnected);
    }

    [Fact]
    public async Task An_administrators_Disconnect_forgets_every_accounts_token_on_this_computer()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A", signIn: false);
        h.As(a, () => UserManager.AddUser(new User { Username = "dana", FirstName = "Dana", AccessLevel = AccessLevels.Physicist }, "secret1"),
            Admin);
        using var page = new Page(a);
        await ConnectAsync(page);
        // dana connected here earlier: her token would otherwise outlive the address it was for (security review of 3 Dec, finding 3).
        AppSyncSetup.TokensFor("dana")!.Save("dana's refresh token");
        Assert.Contains(AppSyncSetup.AccountsWithTokens(a.Context.ConnectionString), u => u.Username == "dana");

        await page.Model.DisconnectCommand.ExecuteAsync(null);

        Assert.False(AppSyncSetup.TokensFor(Admin)!.HasToken);
        Assert.False(AppSyncSetup.TokensFor("dana")!.HasToken);
        Assert.Null(SyncSettings.ServerAddress(a.Context.ConnectionString));
    }

    [Fact]
    public async Task A_new_installation_shows_the_connect_form_and_a_wrong_password_says_so()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A", signIn: false);
        using var page = new Page(a);
        Assert.True(page.Model.IsNotConnected);
        Assert.False(page.Model.ConnectCommand.CanExecute(null));   // no password yet

        await ConnectAsync(page, "wrong password");
        Assert.True(page.Model.IsNotConnected);
        Assert.Equal("The user name or password is wrong.", page.Model.FormProblem);
        Assert.Empty(page.Model.Password);
        Assert.Null(SyncSettings.ServerAddress(a.Context.ConnectionString));
    }

    [Fact]
    public async Task Connecting_keeps_the_address_and_a_token_but_nothing_syncs_until_the_first_sync_step()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A", signIn: false);
        using var page = new Page(a);

        await ConnectAsync(page);
        Assert.Empty(page.Model.FormProblem);
        Assert.True(page.Model.IsConnected);
        Assert.True(page.Model.NeedsFirstSync);
        Assert.False(page.Model.SyncNowCommand.CanExecute(null));
        Assert.Equal("http://localhost/", SyncSettings.ServerAddress(a.Context.ConnectionString)!.AbsoluteUri);
        Assert.Equal("Physics laptop", SyncSettings.DeviceName(a.Context.ConnectionString));
        Assert.True(AppSyncSetup.TokensFor(Admin)!.HasToken);
        Assert.Contains("Physics laptop", page.Model.ConnectionSummary);

        // The schedule stays idle until the founding upload or joining (§14.3: no merging of two real databases).
        Assert.NotNull(AppSyncSetup.ContextFor(Admin, a.Context.ConnectionString, a.Context.AssetsRoot));
        Assert.Null(AppSyncSetup.ScheduledContextFor(Admin, a.Context.ConnectionString, a.Context.AssetsRoot));
    }

    [Fact]
    public async Task Setting_up_a_service_that_is_already_set_up_says_so_and_does_not_connect()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A", signIn: false);
        using var page = new Page(a);
        page.Model.ServerAddress = "http://localhost";
        page.Model.Password = SyncHarness.ServicePassword;
        page.Model.SetupSecret = SyncHarness.SetupSecret;

        await page.Model.SetUpServerCommand.ExecuteAsync(null);
        Assert.Equal("The sync service is already set up; connect with an account instead.", page.Model.FormProblem);
        Assert.True(page.Model.IsNotConnected);
        Assert.Empty(page.Model.SetupSecret);
    }

    [Fact]
    public async Task Setting_up_with_a_short_password_says_how_long_it_must_be_and_sends_nothing()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A", signIn: false);
        using var page = new Page(a);
        page.Model.ServerAddress = "http://localhost";
        page.Model.Password = "short";
        page.Model.SetupSecret = SyncHarness.SetupSecret;

        await page.Model.SetUpServerCommand.ExecuteAsync(null);
        // Nothing reached the service (it is already set up, so a sent request would say so instead).
        Assert.Equal("The password on the sync service needs at least 8 characters.", page.Model.FormProblem);
        Assert.True(page.Model.IsNotConnected);
        Assert.Equal("short", page.Model.Password);              // kept, so only the password needs fixing
        Assert.Equal(SyncHarness.SetupSecret, page.Model.SetupSecret);
    }

    [Fact]
    public async Task A_joined_installation_lists_its_devices_syncs_now_and_disconnects()
    {
        using var h = new SyncHarness();
        var other = await h.AddAsync("Other");   // a second device of the same account
        var a = await h.AddAsync("A", signIn: false);
        using var page = new Page(a);
        await ConnectAsync(page);

        var context = AppSyncSetup.ContextFor(Admin, a.Context.ConnectionString, a.Context.AssetsRoot)!;
        Assert.True((await SyncEngine.FoundingUploadAsync(context, TestContext.Current.CancellationToken)).Succeeded);
        page.Model.Load();
        await page.Model.DevicesRefresh;
        Assert.True(page.Model.IsSyncing);
        Assert.Equal(2, page.Model.Devices.Count);
        Assert.Contains(page.Model.Devices, d => d.Name == "Physics laptop (this computer)" && !d.CanRevoke);
        var otherRow = Assert.Single(page.Model.Devices, d => d.Name == "Other");
        Assert.True(otherRow.CanRevoke);

        await page.Model.RevokeDeviceCommand.ExecuteAsync(otherRow);
        Assert.Equal("invalid_token", (await h.SyncAsync(other, expectSuccess: false)).ErrorCode);
        Assert.Contains(page.Model.Devices, d => d.Name == "Other" && d.LastSeenText == "Revoked");

        await page.Model.DisconnectCommand.ExecuteAsync(null);
        Assert.True(page.Model.IsNotConnected);
        Assert.Null(SyncSettings.ServerAddress(a.Context.ConnectionString));
        Assert.False(AppSyncSetup.TokensFor(Admin)!.HasToken);
        Assert.True(AppSyncSetup.IsJoined(a.Context.ConnectionString));   // the records and joined state stay
    }
}
