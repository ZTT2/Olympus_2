using System.Linq;
using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Xunit;

namespace Olympus_2.Tests.ViewModels;

/// <summary>A25-09: the shell opens a Dashboard worklist row's destination itself; the Dashboard view has no navigation code.</summary>
public class HomeDashboardNavigationTests
{
    [AvaloniaFact]
    public void A_worklist_row_opens_its_page_through_the_shell_without_a_view()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        CalendarTaskRepository.EnsureTables();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        try
        {
            var factory = new PageFactory(name => name == ApplicationPageNames.Dashboard
                ? new DashboardViewModel()
                : new PageViewModel { PageName = name });
            var home = new HomeViewModel(factory);
            home.GoToDashboardCommand.Execute(null);
            var dashboard = Assert.IsType<DashboardViewModel>(home.CurrentView);

            dashboard.RunWorkActionCommand.Execute(new WorkItem(AttentionKind.FollowUp, "Follow-up", "", "", false, null));
            Assert.Equal(ApplicationPageNames.FollowUps, home.CurrentPageName);

            home.GoToDashboardCommand.Execute(null);
            dashboard = Assert.IsType<DashboardViewModel>(home.CurrentView);
            dashboard.RunWorkActionCommand.Execute(new WorkItem(AttentionKind.CalibrationExpired, "Meter", "", "", true, null));
            Assert.Equal(ApplicationPageNames.TestEquipment, home.CurrentPageName);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
