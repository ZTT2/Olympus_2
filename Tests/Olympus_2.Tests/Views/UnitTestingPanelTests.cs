using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;
using Xunit;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Views;

/// <summary>The Testing panel opens a test on a double-click on a row only (A03-12).</summary>
public class UnitTestingPanelTests
{
    [AvaloniaFact]
    public void A_double_click_outside_the_rows_does_not_open_the_selected_test()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = new User
        {
            Username = "layout.test", FirstName = "Layout", LastName = "Test", AccessLevel = AccessLevels.Physicist, Role = "Test"
        };
        try
        {
            var vm = new UnitTestingViewModel(new DialogManager(), readOnly: false, (_, _, _) => { })
            {
                SelectedSession = new TestSession()
            };
            var panel = new UnitTestingPanel { DataContext = vm };
            var window = new Window { Width = 1200, Height = 700, Content = panel };
            window.Show();
            try
            {
                Dispatcher.UIThread.RunJobs();
                // The empty area of the grid (or the panel itself) is not a row, whatever is selected.
                Assert.False(panel.OpenFromTap(panel));
                Assert.False(panel.OpenFromTap(null));
            }
            finally
            {
                window.Close();
            }
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
