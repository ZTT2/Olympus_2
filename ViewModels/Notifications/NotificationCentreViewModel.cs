using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Services.Notifications;

namespace Olympus_2.ViewModels.Notifications;

/// <summary>
/// The notification centre: the bell in the shell's header, its unread count and its flyout of notifications grouped by kind
/// (<see cref="NotificationBuilder"/>), each with Open, and Mark all read. For administrators and physicists, and for client
/// accounts with only their requests and messages (item 30, D309); trainees get no bell. Read state and the daily summary setting are kept per account on this computer
/// (<see cref="NotificationStateStore"/>). It reads at the first page of a sign-in, when the bell opens, every
/// <see cref="RefreshInterval"/> and after each sync run (SHL-03), off the UI thread, and shows the day's summary toast once
/// (<see cref="DailySummary"/>). No reference to the shell (D52): Open is an event.
/// </summary>
public sealed partial class NotificationCentreViewModel : ObservableObject
{
    /// <summary>How often the notifications are read again while the app runs.</summary>
    public static readonly TimeSpan RefreshInterval = TimeSpan.FromMinutes(5);

    /// <summary>How long after the last audited save the bell reads again (a burst of saves gives one read).</summary>
    public static readonly TimeSpan SaveRefreshDelay = TimeSpan.FromSeconds(3);

    public const string SummaryTitle = "Daily summary";

    private readonly Func<User?> _user;
    private readonly Func<int> _syncConflicts;
    private readonly NotificationStateStore _store;
    private readonly Func<DateTime> _now;
    private readonly Func<Func<NotificationSources>, Task<NotificationSources>> _read;
    private NotificationSources? _sources;
    private IReadOnlyList<NotificationItem> _items = Array.Empty<NotificationItem>();
    private IReadOnlyList<NotificationItem> _all = Array.Empty<NotificationItem>();   // before the account's Show in bell choices
    private IReadOnlyList<NotificationItem> _snoozedItems = Array.Empty<NotificationItem>();
    private int? _userId;
    private int _version;
    private IDraftTimer? _timer;
    private IDraftTimer? _saveTimer;

    /// <summary>The daily summary is shown only once the shell's view has attached the timer (not by a view model a test builds).</summary>
    private bool _showsDailySummary;

    /// <param name="user">The signed-in account.</param>
    /// <param name="syncConflicts">The account's sync conflicts (the sync status indicator's count).</param>
    /// <param name="store">Where read state and the daily summary setting are kept.</param>
    /// <param name="now">The clock.</param>
    /// <param name="read">Runs the read: on the thread pool in the app (<see cref="Loader.Heavy{T}"/>); tests run it at once.</param>
    public NotificationCentreViewModel(Func<User?>? user = null, Func<int>? syncConflicts = null, NotificationStateStore? store = null,
        Func<DateTime>? now = null, Func<Func<NotificationSources>, Task<NotificationSources>>? read = null)
    {
        _user = user ?? (() => GlobalConfig.currentUser);
        _syncConflicts = syncConflicts ?? (() => 0);
        _store = store ?? NotificationStateStore.Default;
        _now = now ?? (() => DateTime.Now);
        _read = read ?? Loader.Heavy;
    }

    /// <summary>An administrator, physicist or client account is signed in: the bell is shown.</summary>
    [ObservableProperty] private bool _isAvailable;

    /// <summary>"See on Dashboard" at the flyout's foot: staff only (a client account has no Dashboard).</summary>
    [ObservableProperty] private bool _showsDashboardLink = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUnread), nameof(BadgeText), nameof(ButtonTip))]
    private int _unreadCount;

    [ObservableProperty] private bool _hasItems;

    /// <summary>The badge shows: unread notices outside quiet hours (SET.02: inside them notices wait silently).</summary>
    public bool HasUnread => UnreadCount > 0 && !IsQuiet;

    /// <summary>Quiet hours are on now (SET.02): no badge, toast, taskbar flash or daily summary until they end.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUnread), nameof(ButtonTip))]
    private bool _isQuiet;

    /// <summary>The keys listed at the last read (null before the first read), to find new notices for toasts (SET.03).</summary>
    private HashSet<string>? _seen;

    /// <summary>New notices that arrived during quiet hours, counted in one notice when they end (SET.02).</summary>
    private int _heldWhileQuiet;

    /// <summary>A new notice of a kind routed to the taskbar (SET.03): the shell flashes the taskbar button.</summary>
    public event Action? AttentionRequested;
    /// <summary>The counts beside the sidebar's Messages, Follow-ups and Boards (SHL.07); none while they are turned off.</summary>
    [ObservableProperty] private SidebarCounts _sidebar = SidebarCounts.None;

    private bool _showsSidebarCounts = true;

    /// <summary>Settings › Start page › Show counts in the sidebar, for the signed-in account (the shell sets it).</summary>
    public bool ShowsSidebarCounts
    {
        get => _showsSidebarCounts;
        set
        {
            if (_showsSidebarCounts == value) return;
            _showsSidebarCounts = value;
            Sidebar = value && _sources is not null ? SidebarCounts.From(_all, _sources.TasksAwaitingApproval) : SidebarCounts.None;
        }
    }


    /// <summary>The badge on the bell: the unread count, "99+" above 99.</summary>
    public string BadgeText => UnreadCount > 99 ? "99+" : UnreadCount.ToString(System.Globalization.CultureInfo.CurrentCulture);

    /// <summary>Tooltip and screen-reader name of the bell, e.g. "Notifications: 3 unread".</summary>
    public string ButtonTip => IsQuiet ? "Notifications: quiet hours" : HasUnread ? $"Notifications: {UnreadCount} unread" : "Notifications";

    /// <summary>"Snoozed (n)": how many notices are snoozed now (Q9).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SnoozedText), nameof(HasSnoozed))]
    private int _snoozedCount;

    /// <summary>The Snoozed list is open in the flyout.</summary>
    [ObservableProperty] private bool _showsSnoozed;

    public bool HasSnoozed => SnoozedCount > 0;

    public string SnoozedText => $"Snoozed ({SnoozedCount})";

    /// <summary>The snoozed notices with when each returns, and Wake.</summary>
    public BulkObservableCollection<SnoozedRow> SnoozedRows { get; } = new();

    /// <summary>The flyout's groups, in <see cref="NotificationKind"/> order.</summary>
    public BulkObservableCollection<NotificationGroup> Groups { get; } = new();

    /// <summary>Open on a row: the shell opens the destination as it opens a Dashboard worklist row.</summary>
    public event Action<DashboardDestination>? OpenRequested;

    /// <summary>Open on the sync conflicts row: the shell shows the sync status flyout.</summary>
    public event Action? SyncStatusRequested;

    /// <summary>The daily summary toast's Open: the shell opens the notification centre's flyout.</summary>
    public event Action? ShowRequested;

    /// <summary>The daily summary was shown: the shell flashes the taskbar button when the window is in the background.</summary>
    public event Action? DailySummaryShown;

    /// <summary>
    /// Reads again every <see cref="RefreshInterval"/> on <paramref name="timer"/> (the app's UI-thread timer, attached by the shell's
    /// view), and from then on shows the daily summary when it is due. <paramref name="afterSave"/> waits
    /// <see cref="SaveRefreshDelay"/> after a save (<see cref="Saved"/>). A second timer is ignored until the first is taken away
    /// (<see cref="DetachTimer"/>).
    /// </summary>
    public void AttachTimer(IDraftTimer timer, IDraftTimer? afterSave = null)
    {
        ArgumentNullException.ThrowIfNull(timer);
        if (_timer is not null) return;
        _timer = timer;
        _showsDailySummary = true;
        timer.Tick += OnTimerTick;
        timer.Start(RefreshInterval);
        if (afterSave is null) return;
        _saveTimer = afterSave;
        afterSave.Tick += () =>
        {
            afterSave.Stop();
            _ = RefreshAsync();
        };
    }

    /// <summary>
    /// The view that gave <paramref name="timer"/> left the window: both timers stop until a view attaches its own, so a shell that
    /// is gone reads nothing.
    /// </summary>
    public void DetachTimer(IDraftTimer timer)
    {
        if (!ReferenceEquals(_timer, timer)) return;
        _timer = null;
        timer.Tick -= OnTimerTick;
        timer.Stop();
        _saveTimer?.Stop();
        _saveTimer = null;
    }

    private void OnTimerTick() => _ = RefreshAsync();

    /// <summary>
    /// Something was saved (an audit entry was written, SHL-03): the bell reads again <see cref="SaveRefreshDelay"/> after the
    /// last save, so a save's own notifications (a failed test, a new follow-up) show without opening the bell. Call it on the UI
    /// thread. Nothing happens before the shell's view has attached its timers or while the bell is not shown.
    /// </summary>
    public void Saved()
    {
        if (_saveTimer is null || !IsAvailable) return;
        _saveTimer.Start(SaveRefreshDelay);
    }

    /// <summary>
    /// Reads the notifications again for the signed-in account (nothing for clients, trainees or nobody), then shows the daily
    /// summary when it is due. A read that fails keeps what was shown (logged); a read overtaken by a newer one is dropped.
    /// </summary>
    public async Task RefreshAsync()
    {
        // Staff get every kind; a client account its requests' decisions and its unread messages (item 30, D309).
        if (_user() is not { UserId: { } userId } user || !(user.CanUsePhysicistApplications || ClientAccess.IsClient(user)))
        {
            Clear();
            return;
        }
        IsAvailable = true;
        var version = ++_version;
        var now = _now();
        var staff = user.CanUsePhysicistApplications;
        ShowsDashboardLink = staff;
        var sources = await NotificationSources.TryReadAsync(
            () => staff ? NotificationSources.Read(userId, now) : NotificationSources.ReadForClient(user), _read);
        if (sources is null) return;
        if (version != _version || _user()?.UserId != userId) return;
        _userId = userId;
        _sources = sources;
        Rebuild(now);
        Route(userId, now);
        ShowDailySummaryIfDue(userId, now);
    }

    /// <summary>
    /// Quiet hours and channels (SET.02, SET.03): a new unread notice of a kind routed to a toast pops up with Open; one routed to
    /// the taskbar flashes its button; one routed to email is emailed by the sync service. During quiet hours they are only counted, and one notice says how many when they end.
    /// </summary>
    private void Route(int userId, DateTime now)
    {
        var state = _store.Load(userId);
        var wasQuiet = IsQuiet;
        IsQuiet = NotificationRouting.IsQuiet(state.QuietHours, now);
        var fresh = NotificationRouting.NewSince(_seen, _all, state.Read);
        _seen = _all.Select(i => i.Key).ToHashSet(StringComparer.Ordinal);
        if (!_showsDailySummary) return;
        var routed = fresh.Where(i => NotificationRouting.Uses(state, i.Kind, NotificationChannel.Toast)
                                      || NotificationRouting.Uses(state, i.Kind, NotificationChannel.Taskbar)).ToList();
        if (IsQuiet)
        {
            _heldWhileQuiet += routed.Count;
            return;
        }
        if (wasQuiet && _heldWhileQuiet > 0)
        {
            UserNotices.Info("Notifications", NotificationRouting.HeldText(_heldWhileQuiet), () => ShowRequested?.Invoke());
            _heldWhileQuiet = 0;
        }
        var flash = false;
        foreach (var item in routed)
        {
            if (NotificationRouting.Uses(state, item.Kind, NotificationChannel.Toast))
            {
                var destination = item.Destination;
                UserNotices.Info(NotificationItem.GroupTitle(item.Kind), NotificationRouting.ToastText(item), () =>
                {
                    if (destination is { } d) OpenRequested?.Invoke(d);
                    else SyncStatusRequested?.Invoke();
                });
            }
            flash |= NotificationRouting.Uses(state, item.Kind, NotificationChannel.Taskbar);
        }
        if (flash) AttentionRequested?.Invoke();
        foreach (var item in fresh.Where(i => NotificationRouting.Uses(state, i.Kind, NotificationChannel.Email))) _ = EmailAsync(item);
    }

    /// <summary>
    /// A new notice of a kind routed to email (SET.03): the sync service sends it to the account's own address, each notice once
    /// (D330). A refusal (no mail server, no address, the hourly limit) is logged, never a toast.
    /// </summary>
    private static async Task EmailAsync(NotificationItem item)
    {
        if (await EmailBridge.Current.SendNoticeAsync(NotificationRouting.EmailOf(item)) is { } problem)
            LogService.Info($"Notifications: a notice was not emailed ({problem})");
    }

    /// <summary>The account the last read was started for (<see cref="RefreshForSignInAsync"/>).</summary>
    private int? _readStartedFor;

    /// <summary>
    /// A page opened (SHL-03): reads only when nothing has been read for the signed-in account yet (its first page after sign-in).
    /// Otherwise the bell keeps its count until it is opened, the timer ticks or a sync run ends.
    /// </summary>
    public Task RefreshForSignInAsync()
    {
        var userId = _user()?.UserId;
        if (userId is not null && userId == _readStartedFor) return Task.CompletedTask;
        _readStartedFor = userId;
        return RefreshAsync();
    }

    /// <summary>A new sign-in: its first page reads the notifications again, also for the account that signed in last.</summary>
    public void ReadAgainAtNextPage() => _readStartedFor = null;

    /// <summary>The sync conflict count changed: the list is built again without reading anything.</summary>
    public void SyncConflictsChanged()
    {
        if (_sources is not null && _userId is not null) Rebuild(_now());
    }

    /// <summary>Open: marks the notification read and goes where it points (the sync status flyout for sync conflicts).</summary>
    [RelayCommand]
    private void Open(NotificationRow? row)
    {
        if (row is null || _userId is not { } userId) return;
        var state = _store.Load(userId);
        state.Read = NotificationReads.MarkRead(state.Read, row.Item.Key, _items);
        _store.Save(userId, state);
        ApplyRows(state);
        // Q8: opening a reminder finishes it; it leaves the bell at the next read
        if (row.Item.Key.StartsWith("reminder:", StringComparison.Ordinal)
            && int.TryParse(row.Item.Key["reminder:".Length..], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var reminderId))
        {
            Models.Reminders.Done(userId, reminderId);
            _ = RefreshAsync();
        }
        if (row.Item.Destination is { } destination) OpenRequested?.Invoke(destination);
        else SyncStatusRequested?.Invoke();
    }

    /// <summary>Snooze on a row (Q9): the notice leaves the bell, its count and the toasts until its time or until it changes.</summary>
    private void SnoozeRow(NotificationRow row, SnoozeUntil choice)
    {
        if (_userId is not { } userId || _sources is null) return;
        var state = _store.Load(userId);
        state.Snoozed = NotificationSnooze.Snooze(state.Snoozed, row.Item, choice, _now());
        _store.Save(userId, state);
        Rebuild(_now());
    }

    /// <summary>Wake on a snoozed row: the notice returns to the bell, unread.</summary>
    private void Wake(NotificationItem item)
    {
        if (_userId is not { } userId || _sources is null) return;
        var state = _store.Load(userId);
        state.Snoozed.RemoveAll(m => m.Key == item.Key);
        state.Read.RemoveAll(k => k == item.Key);
        _store.Save(userId, state);
        Rebuild(_now());
    }

    /// <summary>"Snoozed (n)" in the flyout: shows or hides the snoozed notices.</summary>
    [RelayCommand]
    private void ToggleSnoozed() => ShowsSnoozed = !ShowsSnoozed && SnoozedCount > 0;

    /// <summary>"See on Dashboard" at the flyout's foot (DSH-18): the Dashboard, whose tiles count the same things.</summary>
    [RelayCommand]
    private void SeeOnDashboard() => OpenRequested?.Invoke(new DashboardDestination(ApplicationPageNames.Dashboard));

    /// <summary>Mark all read: every notification listed now is read; new ones will count again.</summary>
    [RelayCommand]
    private void MarkAllRead()
    {
        if (_userId is not { } userId) return;
        var state = _store.Load(userId);
        state.Read = NotificationReads.MarkAllRead(_items);
        _store.Save(userId, state);
        ApplyRows(state);
    }

    private void Rebuild(DateTime now)
    {
        var state = _store.Load(_userId!.Value);
        var built = NotificationBuilder.Build(_sources! with { SyncConflicts = _syncConflicts() }, now);
        var split = NotificationSnooze.Split(built, state.Snoozed, now);
        if (split.Marks.Count != state.Snoozed.Count || split.Woken.Count > 0)
        {
            // a snooze that ended or whose notice is gone: the mark goes, a woken notice is unread again (Q9)
            state.Snoozed = split.Marks;
            state.Read.RemoveAll(split.Woken.Contains);
            _store.Save(_userId.Value, state);
        }
        _all = split.Visible;
        _snoozedItems = split.Snoozed;
        _items = NotificationKinds.Keep(_all, state.HiddenFromBell);
        Sidebar = _showsSidebarCounts ? SidebarCounts.From(_all, _sources!.TasksAwaitingApproval) : SidebarCounts.None;
        ApplyRows(state);
    }

    private void ApplyRows(NotificationUserState state)
    {
        Groups.ReplaceAll(NotificationReads.Groups(_items, state.Read, SnoozeRow));
        SnoozedRows.ReplaceAll(_snoozedItems.Select(i => new SnoozedRow(i,
            NotificationSnooze.UntilText(state.Snoozed.FirstOrDefault(m => m.Key == i.Key)), Wake)));
        SnoozedCount = _snoozedItems.Count;
        if (SnoozedCount == 0) ShowsSnoozed = false;
        UnreadCount = NotificationReads.UnreadCount(_items, state.Read);
        HasItems = _items.Count > 0;
    }

    private void ShowDailySummaryIfDue(int userId, DateTime now)
    {
        if (!_showsDailySummary || IsQuiet) return;
        var state = _store.Load(userId);
        if (!DailySummary.IsDue(now, state.DailySummary, state.LastSummaryDay)) return;
        var text = DailySummary.Text(NotificationKinds.Keep(_all, state.LeftOutOfSummary));
        if (text.Length == 0) return;   // nothing to say: a later read today may still show it
        state.LastSummaryDay = DailySummary.DayKey(now);
        _store.Save(userId, state);
        UserNotices.Info(SummaryTitle, text, () => ShowRequested?.Invoke());
        DailySummaryShown?.Invoke();
    }

    private void Clear()
    {
        _version++;
        _readStartedFor = null;
        _userId = null;
        _sources = null;
        _items = Array.Empty<NotificationItem>();
        _all = Array.Empty<NotificationItem>();
        _snoozedItems = Array.Empty<NotificationItem>();
        SnoozedRows.ReplaceAll(Array.Empty<SnoozedRow>());
        SnoozedCount = 0;
        ShowsSnoozed = false;
        _seen = null;
        _heldWhileQuiet = 0;
        IsQuiet = false;
        IsAvailable = false;
        Groups.ReplaceAll(Array.Empty<NotificationGroup>());
        Sidebar = SidebarCounts.None;
        UnreadCount = 0;
        HasItems = false;
    }

    /// <summary>Settings › Notifications: the signed-in account's daily summary setting (on when nothing is stored).</summary>
    public static bool ReadDailySummarySetting(int userId, NotificationStateStore? store = null) =>
        (store ?? NotificationStateStore.Default).Load(userId).DailySummary;

    /// <summary>Saves the account's daily summary setting, keeping its read state; false (logged) when it can't be written.</summary>
    public static bool SaveDailySummarySetting(int userId, bool on, NotificationStateStore? store = null)
    {
        var target = store ?? NotificationStateStore.Default;
        var state = target.Load(userId);
        state.DailySummary = on;
        return target.Save(userId, state);
    }
}
