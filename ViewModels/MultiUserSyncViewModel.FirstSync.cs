using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Services.Sync;

namespace Olympus_2.ViewModels;

/// <summary>
/// Admin › Multi-user Sync, the first sync (OLY-19 §14, 3b W3): connected but not yet founded or joined, the tab asks the service
/// whether it is empty. Empty: *Upload This Computer's Records* (the founding upload). Not empty: *Join* (this database is
/// replaced by the service's records; the old one is kept as a "before joining" backup and everyone is signed out).
/// </summary>
public sealed partial class MultiUserSyncViewModel
{
    /// <summary>Asks before something that can't be undone from this tab: (title, message, action label, what to do on yes).</summary>
    private Action<string, string, string, Action> _confirm = (_, _, _, yes) => yes();

    /// <summary>The page's confirmation dialog (Admin passes its own); tests answer yes.</summary>
    internal void UseConfirm(Action<string, string, string, Action> confirm) => _confirm = confirm;

    /// <summary>Null while unknown (not asked, or the service can't be reached); true when it already has records.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanFound), nameof(CanJoin), nameof(FirstSyncText))]
    [NotifyCanExecuteChangedFor(nameof(FoundingUploadCommand), nameof(JoinCommand))]
    private bool? _serviceHasRecords;

    /// <summary>"Uploading…", "Joining…" while the first sync runs.</summary>
    [ObservableProperty] private string _progressText = string.Empty;

    // The first sync replaces or uploads the whole database: an administrator's step (Settings › Multi-user sync shows physicists why).
    public bool CanFound => IsAdministrator && NeedsFirstSync && ServiceHasRecords == false;

    public bool CanJoin => IsAdministrator && NeedsFirstSync && ServiceHasRecords == true;

    public string FirstSyncText => !IsAdministrator
        ? "An administrator uploads this computer's records to the sync service or joins it first, in Administration › Multi-user Sync."
        : ServiceHasRecords switch
    {
        false => "The sync service is empty. Upload this computer's records to it; they become everyone's shared records.",
        true => "The sync service already has records. Join it: this computer's database is replaced by the service's records. " +
                "The current database is kept as a \"before joining\" backup, and everyone is signed out afterwards.",
        _ => "Checking the sync service…"
    };

    partial void OnIsConnectedChanged(bool value) => NotifyFirstSync();

    partial void OnIsJoinedChanged(bool value) => NotifyFirstSync();

    private void NotifyFirstSync()
    {
        OnPropertyChanged(nameof(CanFound));
        OnPropertyChanged(nameof(CanJoin));
        FoundingUploadCommand.NotifyCanExecuteChanged();
        JoinCommand.NotifyCanExecuteChanged();
    }

    /// <summary>The check <see cref="Load"/> started (tests wait on it).</summary>
    internal Task FirstSyncCheck { get; private set; } = Task.CompletedTask;

    private void CheckServiceAfterLoad()
    {
        ServiceHasRecords = null;
        if (NeedsFirstSync && IsAdministrator) FirstSyncCheck = CheckServiceAsync();
    }

    private async Task CheckServiceAsync()
    {
        if (AppSyncSetup.ContextFor(_user(), _connectionString(), _assetsRoot()) is not { } context) return;
        var hasRecords = false;
        if (await CallServiceAsync(async () => hasRecords = await SyncJoining.ServiceHasRecordsAsync(context, CancellationToken.None), "check")
            is { } problem)
            FormProblem = problem;
        else
            ServiceHasRecords = hasRecords;
    }

    private bool CanFoundingUpload => CanFound && !IsBusy;

    /// <summary>*Upload This Computer's Records*: the founding upload, after a yes (it can't be taken back from here).</summary>
    [RelayCommand(CanExecute = nameof(CanFoundingUpload))]
    private void FoundingUpload() =>
        _confirm("Upload this computer's records?",
            "Every record on this computer is sent to the sync service and becomes the shared copy that other computers join. " +
            "This can take several minutes; Olympus stays usable. If it stops, run it again: nothing is sent twice.",
            "Upload", () => _ = FoundingUploadNowAsync());

    internal async Task FoundingUploadNowAsync()
    {
        if (AppSyncSetup.ContextFor(_user(), _connectionString(), _assetsRoot()) is not { } context) return;
        IsBusy = true;
        ProgressText = "Uploading this computer's records…";
        try
        {
            var result = await SyncJoining.FoundingUploadAsync(context, CancellationToken.None);
            if (result.Succeeded)
                NotifyUser(Title, $"Uploaded {result.Pushed.ToString(CultureInfo.CurrentCulture)} records. Other computers can join now.");
            else
                NotifyUser(Title, $"The upload stopped: {result.Error} Run it again to carry on.", success: false);
        }
        finally
        {
            ProgressText = string.Empty;
            IsBusy = false;
            Load();
        }
    }

    private bool CanJoinNow => CanJoin && !IsBusy && Password.Length > 0;

    /// <summary>*Join*: after a yes, replaces this database with the service's records (decision 3A).</summary>
    [RelayCommand(CanExecute = nameof(CanJoinNow))]
    private void Join() =>
        _confirm("Join the sync service?",
            "This computer's database is replaced by the sync service's records. The current database is kept in the Backups folder " +
            "as \"before joining\", so it can be restored. Everyone is signed out afterwards; sign in with your sync password.",
            "Join", () => _ = JoinNowAsync());

    internal async Task JoinNowAsync()
    {
        if (_user() is not { } user) return;
        IsBusy = true;
        ProgressText = "Joining: fetching the sync service's records…";
        var password = Password;
        try
        {
            if (await SyncJoining.JoinAsync(user, password, CancellationToken.None) is { } problem)
                NotifyUser(Title, problem, success: false);
        }
        finally
        {
            Password = string.Empty;
            ProgressText = string.Empty;
            IsBusy = false;
        }
        // On success everyone is signed out and this page closes; on a failure the database is back and the page reloads.
        Load();
    }
}
