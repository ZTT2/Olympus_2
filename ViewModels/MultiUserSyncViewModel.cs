using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Services.Sync;

namespace Olympus_2.ViewModels;

/// <summary>
/// Admin › Multi-user Sync (OLY-19 §15, §10.3; 3b): connect this installation to a sync service as the signed-in account, set
/// up a new service, see the status and last run, *Sync Now*, the devices (an administrator sees every account's and may revoke
/// one), *Disconnect*. Holds no reference to the page: toasts go through <c>notify</c>. The founding upload and joining (§14)
/// are the next step after connecting.
/// </summary>
public sealed partial class MultiUserSyncViewModel : ViewModelBase, IDisposable
{
    private const string Title = "Multi-user sync";
    private readonly Action<string, string, bool> _notify;
    private readonly Func<User?> _user;
    private readonly Func<string> _connectionString;
    private readonly Func<string> _assetsRoot;

    /// <param name="notify">Shows a toast on the page (title, message, success).</param>
    /// <param name="user">The signed-in account (it is the one that syncs, §10.3); tests pass their own.</param>
    /// <param name="connectionString">The database's connection string with its key.</param>
    /// <param name="assetsRoot">The installation's Assets folder.</param>
    public MultiUserSyncViewModel(Action<string, string, bool> notify, Func<User?>? user = null, Func<string>? connectionString = null,
        Func<string>? assetsRoot = null)
    {
        _notify = notify;
        _user = user ?? (() => GlobalConfig.currentUser);
        _connectionString = connectionString ?? (() => GlobalConfig.ConnectionString);
        _assetsRoot = assetsRoot ?? (() => GlobalConfig.assetsRoot);
        Conflicts = new SyncConflictsViewModel(notify, _user, _connectionString, _assetsRoot, () => _confirm);
        Links = new ExpiringLinkListViewModel(notify, _user, (title, text, button, yes) => _confirm(title, text, button, yes));
        AppSync.Scheduler.RunFinished += OnRunFinished;
    }

    /// <summary>The Sync Conflicts card (3b W5): this account's conflicts here, an administrator's all.</summary>
    public SyncConflictsViewModel Conflicts { get; }

    /// <summary>The Expiring links card (Q87, Q91): staff of a connected, joined installation.</summary>
    public ExpiringLinkListViewModel Links { get; }

    public void Dispose() => AppSync.Scheduler.RunFinished -= OnRunFinished;

    protected override void NotifyUser(string title, string message, bool success = true) => _notify(title, message, success);

    // ------------------------------------------------------------------ state

    /// <summary>A server address is saved and the signed-in account holds a token on this computer.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotConnected), nameof(NeedsFirstSync), nameof(IsSyncing))]
    [NotifyCanExecuteChangedFor(nameof(SyncNowCommand), nameof(DisconnectCommand), nameof(RefreshDevicesCommand), nameof(SaveSyncCheckCommand))]
    private bool _isConnected;

    public bool IsNotConnected => !IsConnected;

    /// <summary>This database has founded or joined the service (§14); until then nothing syncs on a schedule.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NeedsFirstSync), nameof(IsSyncing))]
    [NotifyCanExecuteChangedFor(nameof(SyncNowCommand), nameof(SaveSyncCheckCommand))]
    private bool _isJoined;

    /// <summary>Connected, but neither the founding upload nor joining has run (§14): the next step is one of them.</summary>
    public bool NeedsFirstSync => IsConnected && !IsJoined;

    /// <summary>Connected and joined: the status, *Sync Now* and the devices show.</summary>
    public bool IsSyncing => IsConnected && IsJoined;

    /// <summary>A connect, set-up, sync or disconnect is in progress; the buttons wait.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConnectCommand), nameof(SetUpServerCommand), nameof(SyncNowCommand), nameof(DisconnectCommand),
        nameof(RevokeDeviceCommand), nameof(RefreshDevicesCommand), nameof(FoundingUploadCommand), nameof(JoinCommand), nameof(SaveSyncCheckCommand))]
    private bool _isBusy;

    [ObservableProperty] private string _serverAddress = string.Empty;
    [ObservableProperty] private string _deviceName = SyncSettings.DefaultDeviceName();

    /// <summary>The signed-in account's password on the sync service (never kept).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConnectCommand), nameof(SetUpServerCommand), nameof(JoinCommand))]
    private string _password = string.Empty;

    /// <summary>The secret the new service was started with (Set Up Server only; never kept).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SetUpServerCommand))]
    private string _setupSecret = string.Empty;

    /// <summary>Why the last connect or set-up was refused, under the form; empty when it worked.</summary>
    [ObservableProperty] private string _formProblem = string.Empty;

    /// <summary>"Connected to https://sync.example.org/ as Admin, this computer is called Physics laptop."</summary>
    [ObservableProperty] private string _connectionSummary = string.Empty;

    /// <summary>"Last synced 03/12/2026 10:42." / "Sync problem: … Last synced …" / "Not synced yet."</summary>
    [ObservableProperty] private string _statusText = string.Empty;

    [ObservableProperty] private bool _hasStatusProblem;

    /// <summary>The account that will sync (the signed-in one).</summary>
    public string AccountName => _user()?.Username ?? "nobody";

    /// <summary>
    /// Set Up Server and the first sync are an administrator's (Admin › Multi-user Sync); a physicist connects, syncs and
    /// disconnects their own account from Settings › Multi-user sync (3b W4b).
    /// </summary>
    public bool IsAdministrator => _user()?.IsAdministrator == true;

    public ObservableCollection<SyncDeviceRow> Devices { get; } = new();

    [ObservableProperty] private string _devicesProblem = string.Empty;

    /// <summary>Reads the saved settings and the state; called when the page loads and after every change here.</summary>
    internal void Load()
    {
        var cs = _connectionString();
        var address = SafeRead(() => SyncSettings.ServerAddress(cs));
        ServerAddress = address?.AbsoluteUri.TrimEnd('/') ?? ServerAddress;
        DeviceName = SafeRead(() => SyncSettings.DeviceName(cs)) ?? DeviceName;
        IsJoined = AppSyncSetup.IsJoined(cs);
        IsConnected = address is not null && AppSyncSetup.TokensFor(_user())?.HasToken == true;
        ConnectionSummary = IsConnected
            ? $"Connected to {address!.AbsoluteUri.TrimEnd('/')} as {AccountName}. This computer is called {DeviceName} there."
            : string.Empty;
        OnPropertyChanged(nameof(AccountName));
        OnPropertyChanged(nameof(IsAdministrator));
        OnPropertyChanged(nameof(CanEditServerAddress));
        SetUpServerCommand.NotifyCanExecuteChanged();
        UpdateStatus(AppSync.Scheduler.LastResult);
        if (IsConnected) Conflicts.Load();
        if (IsSyncing) DevicesRefresh = RefreshDevicesAsync();
        LoadMailIfShown();   // the mail server card (MSG.20), administrators
        LoadApiIfShown();   // the practice API card (B3.30), administrators
        if (IsSyncing) Links.Load();
        CheckServiceAfterLoad();
        AppSync.NotifyStatusChanged();
    }

    /// <summary>The devices refresh <see cref="Load"/> started (tests wait on it).</summary>
    internal Task DevicesRefresh { get; private set; } = Task.CompletedTask;

    private T? SafeRead<T>(Func<T?> read) where T : class
    {
        T? value = null;
        var problem = Attempt(() => value = read(), "The sync settings could not be read.");
        if (problem is not null) NotifyUser(Title, problem, success: false);
        return value;
    }

    private void OnRunFinished(SyncRunResult result) => Dispatcher.UIThread.Post(() =>
    {
        UpdateStatus(result);
        if (IsConnected) Conflicts.Load();
    });

    private void UpdateStatus(SyncRunResult? result)
    {
        if (!IsConnected)
        {
            StatusText = string.Empty;
            HasStatusProblem = false;
            return;
        }

        var cs = _connectionString();
        var lastRun = SyncSettings.State(cs, SyncEngine.LastRunKey);
        var lastError = result?.Error ?? SyncSettings.State(cs, SyncEngine.LastErrorKey);
        HasStatusProblem = lastError is not null;
        var synced = DateTimeOffset.TryParse(lastRun, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var at)
            ? "Last synced " + at.ToLocalTime().ToString("g", CultureInfo.CurrentCulture) + "."
            : "Not synced yet.";
        StatusText = lastError is null ? synced : $"Sync problem: {lastError} {synced}";
    }

    /// <summary>
    /// Calls the sync service: null when it worked, else the sentence to show. Only the service's own refusals (with this build's
    /// wording, <see cref="SyncClient.Describe"/>), an unreachable service and a timeout are expected; anything else is a bug.
    /// </summary>
    private static async Task<string?> CallServiceAsync(Func<Task> call, string what)
    {
        try
        {
            await call();
            return null;
        }
        catch (SyncRefusedException e)
        {
            LogService.Info($"Sync: {what} refused ({e.Code})");
            return e.Message;
        }
        catch (HttpRequestException e)
        {
            LogService.Warn($"Sync: {what}: the service could not be reached", e);
            return "The sync service could not be reached. Check the address and that this computer is online.";
        }
        catch (TaskCanceledException e)
        {
            LogService.Warn($"Sync: {what}: the service did not answer in time", e);
            return "The sync service did not answer in time.";
        }
    }

    // ------------------------------------------------------------------ connect and set up

    private bool CanConnect => !IsBusy && Password.Length > 0;

    /// <summary>
    /// *Connect*: signs the signed-in account in to the service at <see cref="ServerAddress"/> (the service registers this computer
    /// as a device and returns a token, kept in the device secret store), then saves the address and device name.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanConnect))]
    private Task Connect() => RunFormAsync(async cancel =>
    {
        var (user, address) = CheckForm();
        await SignInAsync(user, address, cancel);
        NotifyUser(Title, $"Connected to {address.Host}.");
    });

    private bool CanSetUpServer => IsAdministrator && !IsBusy && Password.Length > 0 && SetupSecret.Length > 0;

    /// <summary>
    /// *Set Up Server*: makes the signed-in account the first administrator of a new, empty service (§10.4, with the setup secret
    /// the service was started with), then connects as it. The founding upload comes next.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanSetUpServer))]
    private Task SetUpServer()
    {
        // The service refuses a shorter password with a bare invalid_request; say why here and keep what was typed.
        if (Password.Length < Olympus.Sync.Contracts.PasswordHasher.MinSyncPasswordLength)
        {
            FormProblem = $"The password on the sync service needs at least {Olympus.Sync.Contracts.PasswordHasher.MinSyncPasswordLength} characters.";
            return Task.CompletedTask;
        }
        return SetUpServerOnServiceAsync();
    }

    private Task SetUpServerOnServiceAsync() => RunFormAsync(async cancel =>
    {
        var (user, address) = CheckForm();
        if (!user.IsAdministrator) throw new SyncRefusedException("forbidden", "Only an administrator account can set up a sync service.");
        await SyncClient.BootstrapAsync(AppSyncSetup.HttpFor(address), SetupSecret.Trim(), user.Username!, Password, cancel);
        await SignInAsync(user, address, cancel);
        NotifyUser(Title, $"The sync service at {address.Host} is set up with {user.Username} as its first administrator.");
    });

    private (User User, Uri Address) CheckForm()
    {
        if (_user() is not { Username.Length: > 0 } user) throw new SyncRefusedException("not_signed_in", "Sign in to Olympus first.");
        // The address is the whole installation's: every account's token and online sign-in go there. Only an administrator
        // sets or changes it; anyone else connects to the one already saved (security review of 3 Dec, finding 1).
        if (!user.IsAdministrator)
            return (user, SafeRead(() => SyncSettings.ServerAddress(_connectionString()))
                          ?? throw new SyncRefusedException("forbidden", "An administrator connects this computer to a sync service first."));
        if (SyncSettings.Normalise(ServerAddress, out var address) is { } problem) throw new SyncRefusedException("invalid_request", problem);
        return (user, address!);
    }

    /// <summary>Only an administrator types the server address; anyone else sees the saved one.</summary>
    public bool CanEditServerAddress => IsAdministrator;

    private async Task SignInAsync(User user, Uri address, CancellationToken cancel)
    {
        var cs = _connectionString();
        var tokens = AppSyncSetup.TokensFor(user) ?? throw new SyncRefusedException("error", "This computer's key store is not ready.");
        var context = AppSyncSetup.ContextFor(user, cs, _assetsRoot(), tokens, requireToken: false, address: address)
                      ?? throw new SyncRefusedException("error", "Sync can't be set up while the database is locked.");
        var deviceName = SyncSettings.CleanDeviceName(DeviceName);
        await SyncEngine.SignInAsync(context, user.Username!, Password, deviceName, cancel);
        if (Attempt(() => SyncSettings.Save(cs, address, deviceName), "The sync settings could not be saved.") is { } problem)
            throw new SyncRefusedException("error", problem);
    }

    /// <summary>Runs a connect or set-up: busy while it runs; a refusal shows under the form; the password is cleared either way.</summary>
    private async Task RunFormAsync(Func<CancellationToken, Task> work)
    {
        IsBusy = true;
        FormProblem = string.Empty;
        try
        {
            FormProblem = await CallServiceAsync(() => work(CancellationToken.None), "connect") ?? string.Empty;
        }
        finally
        {
            Password = string.Empty;
            SetupSecret = string.Empty;
            IsBusy = false;
            Load();
        }
    }

    // ------------------------------------------------------------------ sync now and disconnect

    private bool CanSyncNow => IsSyncing && !IsBusy;

    /// <summary>*Sync Now*: one run now, with the status updated when it ends (one run at a time, D167).</summary>
    [RelayCommand(CanExecute = nameof(CanSyncNow))]
    private async Task SyncNow()
    {
        IsBusy = true;
        StatusText = "Syncing…";
        HasStatusProblem = false;
        try
        {
            var result = await Task.Run(() => AppSync.Scheduler.RunOnceAsync());
            if (result is null) NotifyUser(Title, "Sync isn't set up for the account that is signed in.", success: false);
            UpdateStatus(result);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool CanDisconnect => IsConnected && !IsBusy;

    /// <summary>
    /// *Disconnect*: stops any run, signs this computer's device out of the service (when it can be reached) and forgets the
    /// token. A non-administrator's forgets only their own; an administrator's forgets the address and every account's token here
    /// (each signed out first), since the address is the installation's (security review of 3 Dec, finding 3). This database keeps
    /// its records and its joined state; connecting again carries on where it stopped.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanDisconnect))]
    private async Task Disconnect()
    {
        IsBusy = true;
        try
        {
            await Task.Run(AppSync.CancelRun);
            var cs = _connectionString();
            var accounts = new List<User?> { _user() };
            if (IsAdministrator)
                accounts.AddRange(AppSyncSetup.AccountsWithTokens(cs).Where(u => u.Username != _user()?.Username));
            foreach (var account in accounts)
            {
                // The token is forgotten even when the service can't be reached; the device then lapses there.
                if (AppSyncSetup.ContextFor(account, cs, _assetsRoot()) is { } context)
                    await CallServiceAsync(() => new SyncClient(context).LogoutAsync(CancellationToken.None), "sign-out");
                AppSyncSetup.TokensFor(account)?.Save(null);
            }
            if (!IsAdministrator)
                // Only this account leaves; the address is the installation's and the other accounts keep syncing.
                NotifyUser(Title, "Disconnected. Your account doesn't sync on this computer until you connect again.");
            else if (Attempt(() => SyncSettings.ClearServerAddress(cs), "The sync settings could not be saved.") is { } problem)
                NotifyUser(Title, problem, success: false);
            else
                NotifyUser(Title, "Disconnected. Nothing syncs on this computer until you connect again.");
        }
        finally
        {
            IsBusy = false;
            Devices.Clear();
            Load();
        }
    }

    // ------------------------------------------------------------------ devices

    private bool CanRefreshDevices => IsConnected && !IsBusy;

    [RelayCommand(CanExecute = nameof(CanRefreshDevices))]
    private Task RefreshDevices() => RefreshDevicesAsync();

    private async Task RefreshDevicesAsync()
    {
        if (AppSyncSetup.ContextFor(_user(), _connectionString(), _assetsRoot()) is not { } context) return;
        System.Collections.Generic.IReadOnlyList<SyncDevice> devices = [];
        DevicesProblem = await CallServiceAsync(async () => devices = await new SyncClient(context).DevicesAsync(CancellationToken.None), "devices")
                         ?? string.Empty;
        if (DevicesProblem.Length > 0) return;
        var isAdmin = _user()?.IsAdministrator == true;
        Devices.Clear();
        foreach (var device in devices.OrderByDescending(d => d.Current).ThenBy(d => d.Revoked)
                     .ThenBy(d => d.Username, StringComparer.CurrentCultureIgnoreCase).ThenBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase))
            Devices.Add(new SyncDeviceRow(device, canRevoke: !device.Revoked && !device.Current && (isAdmin || device.Username == _user()?.Username)));
    }

    private bool CanRevoke(SyncDeviceRow? row) => row is { CanRevoke: true } && !IsBusy;

    /// <summary>*Revoke*: that device's token stops working; it must sign in again to sync (§10.3).</summary>
    [RelayCommand(CanExecute = nameof(CanRevoke))]
    private async Task RevokeDevice(SyncDeviceRow? row)
    {
        if (row is null || AppSyncSetup.ContextFor(_user(), _connectionString(), _assetsRoot()) is not { } context) return;
        IsBusy = true;
        try
        {
            if (await CallServiceAsync(() => new SyncClient(context).RevokeDeviceAsync(row.Device.DeviceUid, CancellationToken.None), "revoke") is { } problem)
                NotifyUser(Title, problem, success: false);
            else
                NotifyUser(Title, $"{row.Name} ({row.Username}) is revoked. It must sign in again to sync.");
        }
        finally
        {
            IsBusy = false;
        }
        await RefreshDevicesAsync();
    }
}

/// <summary>One row of Admin › Multi-user Sync › Devices.</summary>
public sealed class SyncDeviceRow(SyncDevice device, bool canRevoke)
{
    public SyncDevice Device { get; } = device;
    public string Name => Device.Current ? Device.Name + " (this computer)" : Device.Name;
    public string Username => Device.Username;
    public bool CanRevoke { get; } = canRevoke;

    public string LastSeenText => Device.Revoked
        ? "Revoked"
        : Device.LastSeenAt is { } seen ? "Last seen " + seen.ToLocalTime().ToString("g", CultureInfo.CurrentCulture) : "Never seen";
}
