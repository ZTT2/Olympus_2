using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Data;
using Olympus_2.Services;
using Olympus_2.Services.Notifications;
using Olympus_2.ViewModels.Notifications;

namespace Olympus_2.ViewModels;

/// <summary>
/// One row of Settings › Notifications (SET-09): a kind of notice, shown in the bell or not, counted in the daily summary or not.
/// A change is saved at once and offers Undo.
/// </summary>
public sealed partial class NotificationKindChoice : ObservableObject
{
    private readonly Action<NotificationKindChoice, bool> _changed;
    private bool _quiet;

    public NotificationKindChoice(NotificationKind kind, bool inBell, bool inSummary, Action<NotificationKindChoice, bool> changed)
    {
        Kind = kind;
        _inBell = inBell;
        _inSummary = inSummary;
        _changed = changed;
    }

    public NotificationKind Kind { get; }

    public string Title => NotificationItem.GroupTitle(Kind);

    /// <summary>Show in bell.</summary>
    [ObservableProperty] private bool _inBell;

    /// <summary>Include in daily summary.</summary>
    [ObservableProperty] private bool _inSummary;

    partial void OnInBellChanged(bool value)
    {
        if (!_quiet) _changed(this, true);
    }

    partial void OnInSummaryChanged(bool value)
    {
        if (!_quiet) _changed(this, false);
    }

    /// <summary>Puts a value back without saving or offering Undo again (the Undo itself).</summary>
    internal void Restore(bool bell, bool value)
    {
        _quiet = true;
        if (bell) InBell = value;
        else InSummary = value;
        _quiet = false;
    }
}

/// <summary>
/// Settings › Notifications (administrators and physicists): the daily summary on or off and, per kind of notice, the bell and the
/// summary (SET-09). Kept for this account on this computer (<see cref="NotificationStateStore"/>).
/// </summary>
public partial class SettingsViewModel
{
    /// <summary>The panel shows for the accounts that have the notification centre.</summary>
    public bool CanUseNotifications => GlobalConfig.currentUser is { CanUsePhysicistApplications: true, UserId: not null };

    private bool _loadingNotifications;

    /// <summary>Daily summary: on unless the account turned it off. Saved at once.</summary>
    [ObservableProperty] private bool _dailySummary = true;

    /// <summary>One row per kind of notice, in the bell's order.</summary>
    public BulkObservableCollection<NotificationKindChoice> NotificationKindChoices { get; } = new();

    /// <summary>Where the choices are kept (tests use their own).</summary>
    internal NotificationStateStore NotificationStore { get; set; } = NotificationStateStore.Default;

    private void LoadNotificationSettings()
    {
        if (GlobalConfig.currentUser is not { CanUsePhysicistApplications: true, UserId: { } id }) return;
        _loadingNotifications = true;
        var state = NotificationStore.Load(id);
        DailySummary = state.DailySummary;
        NotificationKindChoices.ReplaceAll(Enum.GetValues<NotificationKind>().Select(kind => new NotificationKindChoice(kind,
            !state.HiddenFromBell.Contains(kind.ToString()), !state.LeftOutOfSummary.Contains(kind.ToString()), KindChanged)));
        _loadingNotifications = false;
    }

    partial void OnDailySummaryChanged(bool value)
    {
        if (_loadingNotifications || GlobalConfig.currentUser is not { CanUsePhysicistApplications: true, UserId: { } id }) return;
        if (NotificationCentreViewModel.SaveDailySummarySetting(id, value, NotificationStore))
            OfferUndo(value ? "The daily summary is on" : "The daily summary is off", () =>
            {
                _loadingNotifications = true;
                DailySummary = !value;
                _loadingNotifications = false;
                NotificationCentreViewModel.SaveDailySummarySetting(id, !value, NotificationStore);
            });
        else
            NotifyUser("Settings", "The daily summary setting could not be saved.", success: false);
    }

    private void KindChanged(NotificationKindChoice choice, bool bell)
    {
        if (GlobalConfig.currentUser is not { UserId: { } id }) return;
        var value = bell ? choice.InBell : choice.InSummary;
        if (!SaveKind(id, choice.Kind, bell, value))
        {
            NotifyUser("Settings", "The notification setting could not be saved.", success: false);
            return;
        }
        var where = bell ? "the bell" : "the daily summary";
        OfferUndo($"{choice.Title}: {(value ? "shown in" : "left out of")} {where}", () =>
        {
            choice.Restore(bell, !value);
            SaveKind(id, choice.Kind, bell, !value);
        });
    }

    private bool SaveKind(int userId, NotificationKind kind, bool bell, bool shown)
    {
        var state = NotificationStore.Load(userId);
        NotificationKinds.Set(bell ? state.HiddenFromBell : state.LeftOutOfSummary, kind, shown);
        return NotificationStore.Save(userId, state);
    }

    /// <summary>A choice made at once: the Undo toast (SET-03) instead of a plain "saved" toast.</summary>
    private static void OfferUndo(string done, Action undo) => UndoOffers.Offer(new ReversibleAction(done, undo));

    /// <summary>The kinds this account has left out of the bell (tests).</summary>
    internal IReadOnlyList<string> HiddenFromBell =>
        GlobalConfig.currentUser is { UserId: { } id } ? NotificationStore.Load(id).HiddenFromBell : Array.Empty<string>();
}
