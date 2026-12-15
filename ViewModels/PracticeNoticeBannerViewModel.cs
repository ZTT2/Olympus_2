using System;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services.Notifications;

namespace Olympus_2.ViewModels;

/// <summary>
/// The practice notice bar at the top of the shell (Q83): shows the practice's current line to staff accounts until the account
/// presses Got it. The dismissal is kept per account on this computer (<see cref="NotificationUserState.DismissedNotices"/>), by the
/// notice's Uid, so a new line shows again; clients and signed-out windows see nothing.
/// </summary>
public sealed partial class PracticeNoticeBannerViewModel : ObservableObject
{
    private readonly Func<User?> _user;
    private readonly NotificationStateStore _store;
    private readonly Func<DateTime> _now;
    private readonly Func<DateTime, PracticeNotice?> _current;
    private PracticeNotice? _shown;

    public PracticeNoticeBannerViewModel(Func<User?>? user = null, NotificationStateStore? store = null, Func<DateTime>? now = null,
        Func<DateTime, PracticeNotice?>? current = null)
    {
        _user = user ?? (() => GlobalConfig.currentUser);
        _store = store ?? NotificationStateStore.Default;
        _now = now ?? (() => DateTime.Now);
        _current = current ?? PracticeNotices.Current;
    }

    [ObservableProperty] private bool _isVisible;
    [ObservableProperty] private string _text = string.Empty;

    /// <summary>"Posted by dana, 12 Dec · until 20 Dec", for the tooltip.</summary>
    [ObservableProperty] private string _detail = string.Empty;

    /// <summary>Reads the current notice again (at a sign-in, after a sync run).</summary>
    public void Refresh()
    {
        if (_user() is not { UserId: { } userId } user || !user.CanUsePhysicistApplications || ClientAccess.IsClient(user)
            || _current(_now()) is not { } notice)
        {
            Hide();
            return;
        }

        var state = _store.Load(userId);
        // Dismissals of notices that are gone are dropped, so the list never grows.
        if (state.DismissedNotices.RemoveAll(u => u != notice.Uid) > 0) _store.Save(userId, state);
        if (state.DismissedNotices.Contains(notice.Uid))
        {
            Hide();
            return;
        }

        _shown = notice;
        Text = notice.Text;
        Detail = $"Posted by {notice.PostedBy}, {notice.PostedAt.ToLocalTime().ToString("d MMM", System.Globalization.CultureInfo.CurrentCulture)}"
                 + (notice.EndsOn is { } end ? $" · until {end.ToString("d MMM", System.Globalization.CultureInfo.CurrentCulture)}" : "");
        IsVisible = true;
    }

    private void Hide()
    {
        _shown = null;
        IsVisible = false;
        Text = Detail = string.Empty;
    }

    /// <summary>Got it: this account does not see this line again.</summary>
    [RelayCommand]
    private void GotIt()
    {
        if (_shown is not { } notice || _user() is not { UserId: { } userId }) return;
        var state = _store.Load(userId);
        if (!state.DismissedNotices.Contains(notice.Uid)) state.DismissedNotices.Add(notice.Uid);
        _store.Save(userId, state);
        Hide();
    }
}
