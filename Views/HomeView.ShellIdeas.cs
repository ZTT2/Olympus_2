using Avalonia.Input;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>The shell keys of the shell ideas: Back and Forward (SHL.05, Alt+Left / Alt+Right) and quick capture (SHL.01).</summary>
public partial class HomeView
{
    /// <summary>Handles one of the shell ideas' keys; true when the key was one of them.</summary>
    private bool HandleShellIdeaKeys(KeyEventArgs e)
    {
        if (DataContext is not HomeViewModel home) return false;
        if (KeyMap.GoBack.Matches(e.Key, e.KeyModifiers))
        {
            if (SiteWorkspaceView.TakesAltLeft(e.Source)) return false;   // the list of sites goes up one site group
            if (home.GoBackCommand.CanExecute(null)) home.GoBackCommand.Execute(null);
            e.Handled = true;
            return true;
        }
        if (KeyMap.GoForward.Matches(e.Key, e.KeyModifiers))
        {
            if (home.GoForwardCommand.CanExecute(null)) home.GoForwardCommand.Execute(null);
            e.Handled = true;
            return true;
        }
        if (KeyMap.QuickCapture.Matches(e.Key, e.KeyModifiers))
        {
            home.QuickCapture.OpenCommand.Execute(null);
            e.Handled = true;
            return true;
        }
        return false;
    }
}
