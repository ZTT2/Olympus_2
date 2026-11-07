using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

public partial class HomeView : UserControl
{
    public HomeView()
    {
        InitializeComponent();
        // Ctrl+K (Cmd+K on macOS) jumps to the search box from anywhere on the page.
        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
    }

    private HomeViewModel? ViewModel => DataContext as HomeViewModel;

    // The exit menu lives in a popup, outside the window's visual tree, so its items reach the
    // window's view model from here rather than through bindings.
    private MainViewModel? Main => this.FindAncestorOfType<Window>()?.DataContext as MainViewModel;

    private void OnLogoutClick(object? sender, RoutedEventArgs e) => Main?.LogoutCommand.Execute(null);

    private void OnExitClick(object? sender, RoutedEventArgs e) => Main?.ExitCommand.Execute(null);

    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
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
