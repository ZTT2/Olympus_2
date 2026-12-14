using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Data;
using Olympus_2.Services.Sync;

namespace Olympus_2.ViewModels;

/// <summary>
/// Sign in with a sync server (Zack, 2026-12-13): on a new computer the sign-in step offers the live sync server, so a person signs
/// in with their own sync account and the computer joins their organisation's records, with no local administrator
/// (<see cref="SyncServerSignIn"/>). Unticked, the sign-in is the usual local one (the default administrator).
/// </summary>
public partial class LoginViewModel
{
    public const string JoiningServerText = "Joining the sync server…";

    /// <summary>True on a new computer that can join a sync service from here (<see cref="SyncServerSignIn.IsOffered"/>).</summary>
    public bool IsServerSignInOffered { get; } = SyncServerSignIn.IsOffered(GlobalConfig.ConnectionString);

    /// <summary>Sign in with the sync server below (on by default where offered); off signs in locally.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SignsInWithServer), nameof(Description))]
    private bool _useSyncServer = true;

    /// <summary>The server address, filled in with the live service; another one can be typed.</summary>
    [ObservableProperty] private string _serverAddressText = SyncServerSignIn.DefaultServer;

    /// <summary>Sign In joins the sync server first.</summary>
    public bool SignsInWithServer => IsServerSignInOffered && UseSyncServer;

    partial void OnServerAddressTextChanged(string value) => SignInError = null;
}
