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
/// One row of Settings › Notifications (SET-09, SET.03): a kind of notice and its channels: shown in the bell, counted in the daily
/// summary, popped up as a toast, flashing the taskbar button. A change is saved at once and offers Undo.
/// </summary>
public sealed partial class NotificationKindChoice : ObservableObject
{
    private readonly Action<NotificationKindChoice, NotificationChannel> _changed;
    private bool _quiet;

    public NotificationKindChoice(NotificationKind kind, bool inBell, bool inSummary, Action<NotificationKindChoice, NotificationChannel> changed,
        bool asToast = false, bool onTaskbar = false, bool byEmail = false)
    {
        Kind = kind;
        _inBell = inBell;
        _inSummary = inSummary;
        _asToast = asToast;
        _onTaskbar = onTaskbar;
        _byEmail = byEmail;
        _changed = changed;
    }

    public NotificationKind Kind { get; }

    public string Title => NotificationItem.GroupTitle(Kind);

    /// <summary>Show in bell.</summary>
    [ObservableProperty] private bool _inBell;

    /// <summary>Include in daily summary.</summary>
    [ObservableProperty] private bool _inSummary;

    /// <summary>Pop up a toast for each new notice (SET.03).</summary>
    [ObservableProperty] private bool _asToast;

    /// <summary>Flash the taskbar button for a new notice (SET.03).</summary>
    [ObservableProperty] private bool _onTaskbar;

    /// <summary>Email each new notice to the account (SET.03), sent by the sync service.</summary>
    [ObservableProperty] private bool _byEmail;

    partial void OnInBellChanged(bool value) => Changed(NotificationChannel.Bell);
    partial void OnInSummaryChanged(bool value) => Changed(NotificationChannel.Summary);
    partial void OnAsToastChanged(bool value) => Changed(NotificationChannel.Toast);
    partial void OnOnTaskbarChanged(bool value) => Changed(NotificationChannel.Taskbar);
    partial void OnByEmailChanged(bool value) => Changed(NotificationChannel.Email);

    private void Changed(NotificationChannel channel)
    {
        if (!_quiet) _changed(this, channel);
    }

    /// <summary>The value of one channel.</summary>
    public bool Get(NotificationChannel channel) => channel switch
    {
        NotificationChannel.Bell => InBell,
        NotificationChannel.Summary => InSummary,
        NotificationChannel.Toast => AsToast,
        NotificationChannel.Email => ByEmail,
        _ => OnTaskbar
    };

    /// <summary>Puts a value back without saving or offering Undo again (the Undo itself).</summary>
    internal void Restore(NotificationChannel channel, bool value)
    {
        _quiet = true;
        switch (channel)
        {
            case NotificationChannel.Bell: InBell = value; break;
            case NotificationChannel.Summary: InSummary = value; break;
            case NotificationChannel.Toast: AsToast = value; break;
            case NotificationChannel.Email: ByEmail = value; break;
            default: OnTaskbar = value; break;
        }
        _quiet = false;
    }
}

/// <summary>
/// Settings › Notifications (administrators and physicists): the daily summary on or off, quiet hours (SET.02) and, per kind of
/// notice, the bell, the summary, a toast and the taskbar (SET-09, SET.03). Kept for this account on this computer
/// (<see cref="NotificationStateStore"/>).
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

    /// <summary>Quiet hours on (SET.02). Saved at once.</summary>
    [ObservableProperty] private bool _quietHoursOn;

    /// <summary>Quiet hours start ("HH:mm").</summary>
    [ObservableProperty] private string _quietFrom = "18:00";

    /// <summary>Quiet hours end ("HH:mm").</summary>
    [ObservableProperty] private string _quietUntil = "07:00";

    /// <summary>All of Saturday and Sunday are quiet too.</summary>
    [ObservableProperty] private bool _quietWeekends = true;

    /// <summary>The times the quiet hours drop-downs offer.</summary>
    public IReadOnlyList<string> QuietTimes => NotificationRouting.Times;

    private void LoadNotificationSettings()
    {
        if (GlobalConfig.currentUser is not { CanUsePhysicistApplications: true, UserId: { } id }) return;
        _loadingNotifications = true;
        var state = NotificationStore.Load(id);
        DailySummary = state.DailySummary;
        QuietHoursOn = state.QuietHours.On;
        QuietFrom = NotificationRouting.TryTime(state.QuietHours.From, out _) ? state.QuietHours.From : "18:00";
        QuietUntil = NotificationRouting.TryTime(state.QuietHours.Until, out _) ? state.QuietHours.Until : "07:00";
        QuietWeekends = state.QuietHours.Weekends;
        NotificationKindChoices.ReplaceAll(Enum.GetValues<NotificationKind>().Select(kind => new NotificationKindChoice(kind,
            NotificationRouting.Uses(state, kind, NotificationChannel.Bell), NotificationRouting.Uses(state, kind, NotificationChannel.Summary),
            KindChanged, NotificationRouting.Uses(state, kind, NotificationChannel.Toast),
            NotificationRouting.Uses(state, kind, NotificationChannel.Taskbar), NotificationRouting.Uses(state, kind, NotificationChannel.Email))));
        _ = LoadEmailChannelAsync();
        _loadingNotifications = false;
    }

    partial void OnDailySummaryChanged(bool value)
    {
        if (_loadingNotifications || GlobalConfig.currentUser is not { CanUsePhysicistApplications: true, UserId: { } id }) return;
        if (NotificationCentreViewModel.SaveDailySummarySetting(id, value, NotificationStore))
        {
            RecordChange(NotificationsSection, "Daily summary", OnOff(!value), OnOff(value), "Daily summary", (!value).ToString());
            OfferUndo(value ? "The daily summary is on" : "The daily summary is off", () =>
            {
                _loadingNotifications = true;
                DailySummary = !value;
                _loadingNotifications = false;
                NotificationCentreViewModel.SaveDailySummarySetting(id, !value, NotificationStore);
            });
        }
        else
            NotifyUser("Settings", "The daily summary setting could not be saved.", success: false);
    }

    partial void OnQuietHoursOnChanged(bool value) => SaveQuietHours();
    partial void OnQuietFromChanged(string value) => SaveQuietHours();
    partial void OnQuietUntilChanged(string value) => SaveQuietHours();
    partial void OnQuietWeekendsChanged(bool value) => SaveQuietHours();

    private void SaveQuietHours()
    {
        if (_loadingNotifications || GlobalConfig.currentUser is not { CanUsePhysicistApplications: true, UserId: { } id }) return;
        var state = NotificationStore.Load(id);
        var before = QuietText(state.QuietHours);
        state.QuietHours = new QuietHoursSetting { On = QuietHoursOn, From = QuietFrom, Until = QuietUntil, Weekends = QuietWeekends };
        if (!NotificationStore.Save(id, state))
        {
            NotifyUser("Settings", "The quiet hours could not be saved.", success: false);
            return;
        }
        RecordChange(NotificationsSection, "Quiet hours", before, QuietText(state.QuietHours));
    }

    /// <summary>"18:00 to 07:00 and weekends", or "Off".</summary>
    internal static string QuietText(QuietHoursSetting quiet) =>
        !quiet.On ? "Off" : $"{quiet.From} to {quiet.Until}{(quiet.Weekends ? " and weekends" : "")}";

    private static string OnOff(bool on) => on ? "On" : "Off";

    private void KindChanged(NotificationKindChoice choice, NotificationChannel channel)
    {
        if (GlobalConfig.currentUser is not { UserId: { } id }) return;
        var value = choice.Get(channel);
        if (!SaveKind(id, choice.Kind, channel, value))
        {
            NotifyUser("Settings", "The notification setting could not be saved.", success: false);
            return;
        }
        var where = channel switch
        {
            NotificationChannel.Bell => "the bell",
            NotificationChannel.Summary => "the daily summary",
            NotificationChannel.Toast => "toasts",
            NotificationChannel.Email => "email",
            _ => "the taskbar"
        };
        RecordChange(NotificationsSection, $"{choice.Title}: {where}", OnOff(!value), OnOff(value), $"kind:{choice.Kind}:{channel}",
            (!value).ToString());
        OfferUndo($"{choice.Title}: {(value ? "shown in" : "left out of")} {where}", () =>
        {
            choice.Restore(channel, !value);
            SaveKind(id, choice.Kind, channel, !value);
        });
    }

    private bool SaveKind(int userId, NotificationKind kind, NotificationChannel channel, bool on)
    {
        var state = NotificationStore.Load(userId);
        NotificationRouting.Set(state, kind, channel, on);
        return NotificationStore.Save(userId, state);
    }

    /// <summary>Settings › Notifications back to its defaults (SET.11): every channel as new, quiet hours off, the daily summary on.</summary>
    private void ResetNotifications()
    {
        if (GlobalConfig.currentUser is not { CanUsePhysicistApplications: true, UserId: { } id }) return;
        var state = NotificationStore.Load(id);
        var fresh = new NotificationUserState { Read = state.Read, LastSummaryDay = state.LastSummaryDay };
        if (!NotificationStore.Save(id, fresh)) return;
        LoadNotificationSettings();
        OfferUndo("Notifications reset to defaults", () =>
        {
            var now = NotificationStore.Load(id);
            state.Read = now.Read;
            state.LastSummaryDay = now.LastSummaryDay;
            NotificationStore.Save(id, state);
            LoadNotificationSettings();
        });
    }

    /// <summary>A choice made at once: the Undo toast (SET-03) instead of a plain "saved" toast.</summary>
    private static void OfferUndo(string done, Action undo) => UndoOffers.Offer(new ReversibleAction(done, undo));

    /// <summary>The kinds this account has left out of the bell (tests).</summary>
    internal IReadOnlyList<string> HiddenFromBell =>
        GlobalConfig.currentUser is { UserId: { } id } ? NotificationStore.Load(id).HiddenFromBell : Array.Empty<string>();
}
