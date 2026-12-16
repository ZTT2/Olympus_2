using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>What the command bar's commands need from the shell's view: the search box, the flyouts, Wall Display and Exit.</summary>
public partial class HomeView
{
    private void HookCommandBar()
    {
        if (ViewModel is not { } home) return;
        home.ShellView = new ShellViewActions(GoToSearchBox, ShowSiteSwitcher, OnNotificationsShowRequested,
            () => OnWallDisplayClick(null, new()), () => Main?.ExitCommand.Execute(null));
    }

    private void GoToSearchBox()
    {
        SearchBox.Focus();
        SearchBox.SelectAll();
    }
}
