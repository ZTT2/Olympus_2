using System.Linq;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>What the command bar's commands need from the shell's view: the search box, the flyouts, Wall Display, Exit and the other practices.</summary>
public partial class HomeView
{
    private ShellViewActions? _shellActions;

    private void ConnectCommandBar(HomeViewModel home) =>
        home.ShellView = _shellActions ??= new ShellViewActions(GoToSearchBox, ShowSiteSwitcher, OnNotificationsShowRequested,
            () => OnWallDisplayClick(null, new()), () => Main?.ExitCommand.Execute(null))
        {
            OtherPractices = () => Main is not { } main ? [] : main.OtherPractices
                .Select(p => new ShellPractice(p.Id, p.Name, () => main.SwitchPracticeCommand.Execute(p))).ToList()
        };

    /// <summary>The shell's view model outlives this view (one for the whole run), so it lets go of the view's actions and of every command made from them.</summary>
    private void DisconnectCommandBar(HomeViewModel home)
    {
        if (!ReferenceEquals(home.ShellView, _shellActions)) return;
        home.ShellView = null;
        home.CommandBar.Forget();
    }

    private void GoToSearchBox()
    {
        SearchBox.Focus();
        SearchBox.SelectAll();
    }
}
