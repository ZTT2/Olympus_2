using System;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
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
    }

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
        foreach (var item in menu.Items.OfType<MenuItem>().Where(i => i.Name == "AdministrationMenuItem"))
            item.IsVisible = isAdministrator;
    }

    private void OnLogoutClick(object? sender, RoutedEventArgs e) => Main?.LogoutCommand.Execute(null);

    /// <summary>Exit Olympus…: asks first (<see cref="MainViewModel.ExitCommand"/>).</summary>
    private void OnExitClick(object? sender, RoutedEventArgs e) => Main?.ExitCommand.Execute(null);

    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        // Ctrl+Shift+Q (Cmd+Shift+Q on macOS) signs out: the same command as the account menu's Sign out.
        if (e.Key == Key.Q && (e.KeyModifiers & KeyModifiers.Shift) != 0 && (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0)
        {
            Main?.LogoutCommand.Execute(null);
            e.Handled = true;
            return;
        }
        if (e.Key != Key.K || (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) == 0) return;
        SearchBox.Focus();
        SearchBox.SelectAll();
        e.Handled = true;
    }

    private void OnSearchGotFocus(object? sender, FocusChangedEventArgs e) => ViewModel?.RefreshSearchIndex();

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
