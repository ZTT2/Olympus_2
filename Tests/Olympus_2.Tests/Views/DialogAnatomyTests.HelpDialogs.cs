using Olympus_2.Models.Help;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.Tests.Views;

public partial class DialogAnatomyTests
{
    /// <summary>The shell's help dialogs: the user guide viewer (F1) and the keyboard shortcuts list (Ctrl+/).</summary>
    private static readonly Dictionary<Type, Func<TestDatabase, object>> BatchHelpDialogs = new()
    {
        [typeof(UserGuideView)] = _ => new UserGuideViewModel(new DialogManager(), new UserGuideLink("dashboard.md")),
        [typeof(KeyboardShortcutsView)] = _ => new KeyboardShortcutsViewModel(new DialogManager()),
        [typeof(ReportProblemView)] = _ => new ReportProblemViewModel(new DialogManager(),
            new Olympus_2.Models.User { UserId = 1, Username = "dana", AccessLevel = Olympus_2.Models.AccessLevels.Physicist }, Olympus_2.Data.ApplicationPageNames.Dashboard, null),
    };
}
