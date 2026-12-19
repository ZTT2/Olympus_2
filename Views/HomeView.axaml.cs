using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

public partial class HomeView : UserControl
{
    public HomeView()
    {
        InitializeComponent();
        // Ctrl+K (Cmd+K on macOS) jumps to the search box from anywhere on the page.
        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
        if (AccountButton.Flyout is MenuFlyout accountMenu) accountMenu.Opening += OnAccountMenuOpening;
        // Files and folders dropped anywhere on the shell open Import DICOM; the viewer's own drop targets handle theirs first.
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragOverEvent, OnFileDragOver);
        AddHandler(DragDrop.DropEvent, OnFileDrop);
        DataContextChanged += OnDataContextChanged;
        if (NotificationButton.Flyout is { } bell) bell.Opened += OnBellOpened;
        // Opening the site switcher reads the pinned units' status (SHL-01).
        if (SiteSwitcherButton.Flyout is { } switcher) switcher.Opened += (_, _) => _ = ViewModel?.Places.RefreshPinnedStatusAsync();
    }

    private Olympus_2.ViewModels.Notifications.NotificationCentreViewModel? _notificationCentre;

    /// <summary>The view model this view listens to now: set only while the view is in a window.</summary>
    private HomeViewModel? _connected;

    private Func<byte[]?>? _takePicture;

    private readonly DispatcherDraftTimer _clockTimer = new();
    private readonly DispatcherDraftTimer _refreshTimer = new();

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        Disconnect();
        // The account's sidebar pages, order and start folded (SET.15).
        if (ViewModel is not null) ApplySidebarLayout(startOfSession: true);
        if (this.IsAttachedToVisualTree()) Connect();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Connect();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        Disconnect();
        base.OnDetachedFromVisualTree(e);
    }

    /// <summary>
    /// Wires the notification centre to this view: its timer (every few minutes), Open closing the flyout, the sync conflicts row
    /// opening the sync status flyout, the daily summary's Open opening the bell's flyout, and the taskbar flash; also the header
    /// clock and the saved sidebar layout. Only while the view is in a window: the static events and the running timers would
    /// otherwise keep the shell of every sign-in alive.
    /// </summary>
    private void Connect()
    {
        if (_connected is not null || ViewModel is not { } home) return;
        _connected = home;
        home.TakeWindowPicture = _takePicture ??= () => Olympus_2.Services.WindowPicture.Take(this);   // Report a Problem (Q23)
        ConnectCommandBar(home);
        Services.SidebarLayoutStore.Changed += OnSidebarLayoutChanged;
        // The header clock reads the time again on each whole minute.
        home.Clock.AttachTimer(_clockTimer);
        var centre = _notificationCentre = home.NotificationCentre;
        centre.OpenRequested += OnNotificationOpened;
        centre.SyncStatusRequested += OnSyncStatusRequested;
        centre.ShowRequested += OnNotificationsShowRequested;
        centre.DailySummaryShown += OnDailySummaryShown;
        centre.AttentionRequested += OnDailySummaryShown;
        centre.AttachTimer(_refreshTimer, afterSave: new DispatcherDraftTimer());
        Olympus_2.Models.Audit.AuditTrail.EntryWritten += OnAuditEntryWritten;
        // The search box waits for a pause in typing and searches in the background (SHL-04).
        home.UseSearchTimer(new DispatcherDraftTimer());
    }

    /// <summary>Lets go of everything <see cref="Connect"/> took (the view left the window, or got another view model).</summary>
    private void Disconnect()
    {
        if (_connected is not { } home) return;
        _connected = null;
        if (ReferenceEquals(home.TakeWindowPicture, _takePicture)) home.TakeWindowPicture = static () => null;
        DisconnectCommandBar(home);
        _notificationCentre = null;
        Services.SidebarLayoutStore.Changed -= OnSidebarLayoutChanged;
        home.Clock.DetachTimer(_clockTimer);
        var centre = home.NotificationCentre;
        centre.OpenRequested -= OnNotificationOpened;
        centre.SyncStatusRequested -= OnSyncStatusRequested;
        centre.ShowRequested -= OnNotificationsShowRequested;
        centre.DailySummaryShown -= OnDailySummaryShown;
        centre.AttentionRequested -= OnDailySummaryShown;
        centre.DetachTimer(_refreshTimer);
        Olympus_2.Models.Audit.AuditTrail.EntryWritten -= OnAuditEntryWritten;
    }

    private int _savePosted;

    /// <summary>
    /// An audit entry was written (any thread, SHL-03): tells the bell on the UI thread, once per burst of entries (a bulk import
    /// writes thousands), so it reads again a few seconds after the save.
    /// </summary>
    private void OnAuditEntryWritten()
    {
        if (System.Threading.Interlocked.Exchange(ref _savePosted, 1) == 1) return;
        Dispatcher.UIThread.Post(() =>
        {
            System.Threading.Interlocked.Exchange(ref _savePosted, 0);
            _notificationCentre?.Saved();
        });
    }

    /// <summary>Opening the bell reads the notifications again (SHL-03): a page change no longer does.</summary>
    private void OnBellOpened(object? sender, EventArgs e) => _ = ViewModel?.NotificationCentre.RefreshAsync();

    /// <summary>Ctrl+Shift+S: the site switcher's menu (the sidebar opens first when it is folded).</summary>
    private void ShowSiteSwitcher()
    {
        if (Main?.CanUsePhysicistApplications != true) return;
        Toggler.IsChecked = true;
        var target = SiteSwitcherButton.IsVisible ? (Control)SiteSwitcherButton : SidebarSiteWorkspace;
        Avalonia.Threading.Dispatcher.UIThread.Post(() => SiteSwitcherButton.Flyout?.ShowAt(target),
            Avalonia.Threading.DispatcherPriority.Loaded);
    }

    private void OnNotificationOpened(Olympus_2.ViewModels.DashboardDestination destination) => NotificationButton.Flyout?.Hide();

    private void OnSyncStatusRequested()
    {
        NotificationButton.Flyout?.Hide();
        if (!SyncStatusButton.IsVisible) return;
        ViewModel?.SyncStatus.ShowDetailsCommand.Execute(null);
        SyncStatusButton.Flyout?.ShowAt(SyncStatusButton);
    }

    private void OnNotificationsShowRequested()
    {
        if (NotificationButton.IsVisible) NotificationButton.Flyout?.ShowAt(NotificationButton);
    }

    private void OnDailySummaryShown() => Olympus_2.Services.TaskbarFlash.Flash(this.FindAncestorOfType<Window>());

    /// <summary>A drag that carries files is offered a copy; other drags (series, board cards) are left to their targets.</summary>
    private static void OnFileDragOver(object? sender, DragEventArgs e)
    {
        if (SeriesDrag.TryGet(e.DataTransfer) is not null) return;
        if (e.DataTransfer.TryGetFiles() is { Length: > 0 }) e.DragEffects = DragDropEffects.Copy;
    }

    /// <summary>Dropped files or folders that no page handled go to <see cref="HomeViewModel.DropFiles"/>.</summary>
    private async void OnFileDrop(object? sender, DragEventArgs e)
    {
        if (ViewModel is not { } vm || SeriesDrag.TryGet(e.DataTransfer) is not null) return;
        if (e.DataTransfer.TryGetFiles() is not { Length: > 0 } items) return;
        e.Handled = true;
        await vm.DropFiles(items.Select(i => i.TryGetLocalPath()).OfType<string>().ToList());
    }

    private HomeViewModel? ViewModel => DataContext as HomeViewModel;

    // The account menu lives in a popup, outside the window's visual tree, so its items reach the
    // window's view model from here rather than through bindings.
    private MainViewModel? Main => this.FindAncestorOfType<Window>()?.DataContext as MainViewModel;

    /// <summary>Administration is listed for administrators only; decided each time the account menu opens.</summary>
    private void OnAccountMenuOpening(object? sender, EventArgs e)
    {
        if (sender is not MenuFlyout menu) return;
        var isAdministrator = Main?.IsAdministrator == true;
        var canPreviewClient = Main?.CanUsePhysicistApplications == true;
        foreach (var item in menu.Items.OfType<MenuItem>().Where(i => i.Name == "AdministrationMenuItem"))
            item.IsVisible = isAdministrator;
        foreach (var item in menu.Items.OfType<MenuItem>().Where(i => i.Name == "PreviewClientMenuItem"))
            item.IsVisible = canPreviewClient;
        foreach (var item in menu.Items.OfType<MenuItem>().Where(i => i.Name == "SwitchPracticeMenuItem"))
        {
            item.ItemsSource = PracticeSwitcher.Items(Main);
            item.IsVisible = Main?.HasSeveralPractices == true;
        }
    }

    private void OnLogoutClick(object? sender, RoutedEventArgs e) => Main?.LogoutCommand.Execute(null);

    private Services.WallDisplayController? _wall;
    private WallDisplayWindow? _wallWindow;

    /// <summary>Wall Display (Q84): locks the main window, then shows the full-screen lists; Esc leaves to the lock screen.</summary>
    private void OnWallDisplayClick(object? sender, RoutedEventArgs e)
    {
        if (Main is not { } main || TopLevel.GetTopLevel(this) is not Window owner) return;
        _wall ??= new Services.WallDisplayController(main.IdleLock.Lock, () =>
        {
            _wallWindow = new WallDisplayWindow { DataContext = new WallDisplayViewModel() };
            _wallWindow.LeaveRequested += (_, _) => _wall?.Leave();
            _wallWindow.Closed += (_, _) => _wall?.Leave();
            _wallWindow.Show(owner);
        }, () =>
        {
            var window = _wallWindow;
            _wallWindow = null;
            window?.Close();
        });
        _wall.Open();
    }

    /// <summary>Exit Olympus…: asks first (<see cref="MainViewModel.ExitCommand"/>).</summary>
    private void OnExitClick(object? sender, RoutedEventArgs e) => Main?.ExitCommand.Execute(null);

    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        // The shell's keys come from the key map (KeyMap, Everywhere). Ctrl+Shift+Q (Cmd+Shift+Q on macOS) signs out: the same
        // command as the account menu's Sign out.
        if (KeyMap.SignOut.Matches(e.Key, e.KeyModifiers))
        {
            Main?.LogoutCommand.Execute(null);
            e.Handled = true;
            return;
        }
        // Ctrl+, (Cmd+, on macOS) opens Settings: the same command as the account menu's Settings (SET-10).
        if (KeyMap.OpenSettings.Matches(e.Key, e.KeyModifiers))
        {
            ViewModel?.GoToSettingsCommand.Execute(null);
            e.Handled = true;
            return;
        }
        // F1 opens the user guide of the page, or of the open dialog that has a section (the testing dialog); Ctrl+/ the keyboard shortcuts.
        if (KeyMap.UserGuide.Matches(e.Key, e.KeyModifiers))
        {
            ViewModel?.ShowUserGuide(DialogsAround(e.Source));
            e.Handled = true;
            return;
        }
        // Ctrl+/ with Shift too (some layouts need Shift for "/"), or the keypad's "/".
        if (KeyMap.ShowShortcuts.Matches(e.Key is Key.Divide ? Key.OemQuestion : e.Key, e.KeyModifiers & ~KeyModifiers.Shift))
        {
            ViewModel?.ShowKeyboardShortcuts();
            e.Handled = true;
            return;
        }
        // Ctrl+Shift+O (Cmd+Shift+O on macOS) pops the page out: the same command as the header's Pop out button.
        if (KeyMap.PopOut.Matches(e.Key, e.KeyModifiers))
        {
            if (ViewModel is { CanPopOut: true } vm) vm.PopOutCommand.Execute(null);
            e.Handled = true;
            return;
        }
        // Ctrl+Shift+W opens the Site Workspace (the Dashboard's primary, DSH-01), from any page that may open it.
        if (KeyMap.OpenSiteWorkspace.Matches(e.Key, e.KeyModifiers))
        {
            ViewModel?.GoToSiteWorkspaceCommand.Execute(null);
            e.Handled = true;
            return;
        }
        if (KeyMap.SwitchSite.Matches(e.Key, e.KeyModifiers))
        {
            ShowSiteSwitcher();
            e.Handled = true;
            return;
        }
        if (HandleShellIdeaKeys(e)) return;
        var tabIdx = KeyMap.TabIndex(e.Key, e.KeyModifiers);
        if (tabIdx >= 0 && ViewModel?.CurrentView is ITabShortcutPage tabPage && tabPage.SelectTab(tabIdx))
        {
            e.Handled = true;
            return;
        }
        if (!KeyMap.Search.Matches(e.Key, e.KeyModifiers)) return;
        GoToSearchBox();
        e.Handled = true;
    }

    /// <summary>The type names of the view models around the focused control, innermost first (where F1 looks for a dialog's guide section).</summary>
    internal static List<string> DialogsAround(object? source) =>
        source is Visual visual
            ? visual.GetSelfAndVisualAncestors().OfType<Control>().Select(c => c.DataContext?.GetType().Name)
                .OfType<string>().Distinct().ToList()
            : [];

    private void OnSearchGotFocus(object? sender, FocusChangedEventArgs e) => ViewModel?.OnSearchFocused();

    /// <summary>Arrow keys move through the results, Enter opens the highlighted one, Escape closes the list.</summary>
    private void OnSearchKeyDown(object? sender, KeyEventArgs e)
    {
        if (ViewModel is not { } vm) return;
        switch (e.Key)
        {
            case Key.Down:
                vm.MoveSearchSelection(1);
                e.Handled = true;
                break;
            case Key.Up:
                vm.MoveSearchSelection(-1);
                e.Handled = true;
                break;
            case Key.Enter:
                vm.OpenSearchHit(null);
                e.Handled = true;
                break;
            case Key.Escape:
                vm.CloseSearch();
                e.Handled = true;
                break;
        }
    }

    private void OnSearchListTapped(object? sender, TappedEventArgs e) => ViewModel?.OpenSearchHit(null);
}
