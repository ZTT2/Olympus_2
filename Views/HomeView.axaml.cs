using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

public partial class HomeView : UserControl
{
    public HomeView()
    {
        InitializeComponent();
    }

    // The exit menu lives in a popup, outside the window's visual tree, so its items reach the
    // window's view model from here rather than through bindings.
    private MainViewModel? Main => this.FindAncestorOfType<Window>()?.DataContext as MainViewModel;

    private void OnLogoutClick(object? sender, RoutedEventArgs e) => Main?.LogoutCommand.Execute(null);

    private void OnExitClick(object? sender, RoutedEventArgs e) => Main?.ExitCommand.Execute(null);
}
