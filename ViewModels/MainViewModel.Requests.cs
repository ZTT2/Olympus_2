using System.ComponentModel;
using Olympus_2.Data;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// What the taskbar list, the key for every program and a second start ask for (Q85): a unit, New follow-up or Quick capture. A request
/// waits while nobody is signed in or Olympus is locked; it runs after the person signed in or unlocked, with that account's rights.
/// Only the newest waits, and a sign-out forgets it.
/// </summary>
public partial class MainViewModel
{
    private AppRequest? _waitingRequest;
    private HomeViewModel? _requestHome;

    /// <summary>Something waits for the person to sign in or unlock.</summary>
    internal bool HasWaitingRequest => _waitingRequest is not null;

    /// <summary>Brings the window to the front (set by the main window).</summary>
    internal System.Action ComeForward { get; set; } = () => { };

    internal void Take(AppRequest request)
    {
        if (request.Kind == AppRequestKind.Show) return;   // the window comes forward, nothing more
        _waitingRequest = request;
        RunWaitingRequest();
    }

    private void RunWaitingRequest()
    {
        if (_waitingRequest is not { } request || GlobalConfig.currentUser is null || IdleLock.IsLocked) return;
        if (CurrentPage is not HomeViewModel { IsStartingPage: false } home) return;
        _waitingRequest = null;
        home.Take(request);
    }

    private void FollowDesktopShortcuts()
    {
        DesktopShortcuts.Current.CaptureRequested = CaptureFromAnywhere;
        IdleLock.Lock.LockChanged += (_, _) =>
        {
            if (GlobalConfig.currentUser is not null) DesktopShortcuts.Current.SetLocked(IdleLock.IsLocked);
            RunWaitingRequest();
        };
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(CurrentPage)) FollowHomeForRequests();
        };
    }

    private void CaptureFromAnywhere()
    {
        ComeForward();
        Take(new AppRequest(AppRequestKind.QuickCapture));
    }

    private void FollowHomeForRequests()
    {
        if (_requestHome is not null) _requestHome.PropertyChanged -= OnHomeChangedForRequests;
        _requestHome = CurrentPage as HomeViewModel;
        if (_requestHome is null)
        {
            EndDesktopShortcuts();   // the sign-in page
            return;
        }
        if (GlobalConfig.currentUser is not { } user) return;
        _requestHome.PropertyChanged += OnHomeChangedForRequests;
        _requestHome.Places.Remembered = DesktopShortcuts.Current.UnitsChanged;
        DesktopShortcuts.Current.RecentUnits = _requestHome.Places.RecentUnits;
        DesktopShortcuts.Current.SignedIn(user);
        RunWaitingRequest();
    }

    /// <summary>Sign-out and exit: the taskbar shows no names any more, and the key is free.</summary>
    private static void EndDesktopShortcuts() => DesktopShortcuts.Current.SignedOut();

    private void OnHomeChangedForRequests(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(HomeViewModel.IsStartingPage)) RunWaitingRequest();
    }
}
