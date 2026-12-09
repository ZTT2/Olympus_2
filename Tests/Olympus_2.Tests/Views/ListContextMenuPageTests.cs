using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Views;

/// <summary>
///     The list context menus of the pages run the same commands as the page's buttons, enabled and shown by the same rules
///     (Controls/ListContextMenu.cs).
/// </summary>
public class ListContextMenuPageTests
{
    private static ContextMenu OpenMenu(Control owner)
    {
        var menu = owner.ContextMenu!;
        menu.Open(owner);
        Dispatcher.UIThread.RunJobs();
        return menu;
    }

    private static MenuItem Item(ContextMenu menu, string header) =>
        menu.Items.OfType<MenuItem>().Single(i => i.Header as string == header);

    private static TreeDataGrid GridOf(Control root, object source) =>
        root.GetVisualDescendants().OfType<TreeDataGrid>().Single(g => ReferenceEquals(g.Source, source));

    [AvaloniaFact]
    public void Units_and_test_results_menus_run_the_toolbar_commands_with_the_same_rules()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        db.SkipAdminPasswordChange();
        var (_, unit) = db.AddSiteAndUnit();
        TestingTestData.CompleteSession(unit, new DateTime(2026, 6, 1));
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        var manager = new EquipmentManagerViewModel();
        var window = new Window { Width = 1600, Height = 1000, Content = new EquipmentManagerView { DataContext = manager } };
        window.Show();
        try
        {
            // The unit register (EQM-01): the row menu runs the register's commands; the unit actions need a row.
            var register = manager.Register!;
            for (var i = 0; i < 200 && !register.ShownRows.Any(); i++)
            {
                Dispatcher.UIThread.RunJobs();
                System.Threading.Thread.Sleep(10);
            }

            Dispatcher.UIThread.RunJobs();
            Assert.True(manager.IsRegisterOpen);
            var registerGrid = GridOf(window, register.Source);
            Assert.True(ListContextMenu.GetSelectsRow(registerGrid));
            var registerMenu = OpenMenu(registerGrid);
            Assert.Same(register.OpenCommand, Item(registerMenu, "Open in Site Workspace").Command);
            Assert.False(Item(registerMenu, "Open in Site Workspace").IsEnabled);
            Assert.False(Item(registerMenu, "Show Unit Tabs").IsEnabled);
            Assert.False(Item(registerMenu, "Edit Unit").IsEnabled);
            Assert.Same(register.AddUnitCommand, Item(registerMenu, "Add Unit").Command);
            registerMenu.Close();

            // A right click on the unit's row selects it; "Show Unit Tabs" opens the page's own site view on that unit.
            var registerRow = registerGrid.GetVisualDescendants().OfType<TreeDataGridRow>()
                .First(r => r.DataContext is GroupRow<EquipmentRegisterRow> { IsHeader: false });
            Assert.True(ListContextMenu.SelectRowAt(registerGrid, registerRow));
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(unit.id, register.SelectedRow?.UnitId);
            registerMenu = OpenMenu(registerGrid);
            Assert.True(Item(registerMenu, "Open in Site Workspace").IsEnabled);
            var registerEdit = Item(registerMenu, "Edit Unit");
            Assert.Same(register.EditCommand, registerEdit.Command);
            Assert.Equal(new KeyGesture(Key.F2), registerEdit.InputGesture);
            Assert.True(registerEdit.IsEnabled);
            var showTabs = Item(registerMenu, "Show Unit Tabs");
            Assert.Same(register.ShowInUnitTabsCommand, showTabs.Command);
            Assert.True(showTabs.IsEnabled);
            registerMenu.Close();
            showTabs.Command!.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.False(manager.IsRegisterOpen);
            Assert.True(manager.UnitSelected);
            manager.SourceUnit.RowSelection!.Clear();
            Dispatcher.UIThread.RunJobs();
            Assert.False(manager.UnitSelected);

            // Units: Edit and Delete need a unit, Add only the open site.
            var units = GridOf(window, manager.SourceUnit);
            Assert.True(ListContextMenu.GetSelectsRow(units));
            var menu = OpenMenu(units);
            var edit = Item(menu, "Edit Unit");
            Assert.Same(manager.EditSelectedUnitCommand, edit.Command);
            Assert.Equal(new KeyGesture(Key.F2), edit.InputGesture);
            Assert.False(edit.IsEnabled);
            Assert.False(Item(menu, "Delete Unit").IsEnabled);
            Assert.Same(manager.AddNewUnitCommand, Item(menu, "Add Unit").Command);
            Assert.True(Item(menu, "Add Unit").IsEnabled);
            menu.Close();

            // A right click on the unit's row selects it, and the menu's unit actions follow.
            var row = units.GetVisualDescendants().OfType<TreeDataGridRow>().First(r => r.DataContext is GroupRow<Units> { IsHeader: false });
            Assert.True(ListContextMenu.SelectRowAt(units, row));
            Dispatcher.UIThread.RunJobs();
            Assert.True(manager.UnitSelected);
            menu = OpenMenu(units);
            Assert.True(Item(menu, "Edit Unit").IsEnabled);
            Assert.Same(manager.DeleteSelectedUnitCommand, Item(menu, "Delete Unit").Command);
            Assert.True(Item(menu, "Delete Unit").IsEnabled);
            menu.Close();

            // Test Results: the selected test's actions, as in the toolbar and its "..." menu.
            manager.SelectedUnitTabIndex = 1;
            Dispatcher.UIThread.RunJobs();
            var testing = manager.Testing;
            var sessions = GridOf(window, testing.SessionSource);
            menu = OpenMenu(sessions);
            Assert.False(Item(menu, testing.OpenText).IsEnabled);
            menu.Close();

            testing.SessionSource.RowSelection!.SelectedIndex = new IndexPath(0);
            Dispatcher.UIThread.RunJobs();
            Assert.True(testing.HasSelectedSession);
            menu = OpenMenu(sessions);
            Assert.Same(testing.OpenTestCommand, Item(menu, testing.OpenText).Command);
            Assert.True(Item(menu, testing.OpenText).IsEnabled);
            Assert.Same(testing.SignCommand, Item(menu, "Sign").Command);
            Assert.Equal(testing.CanSign, Item(menu, "Sign").IsEnabled);
            Assert.Same(testing.MarkSentCommand, Item(menu, "Mark report sent").Command);
            Assert.Equal(testing.CanMarkSent, Item(menu, "Mark report sent").IsEnabled);
            Assert.Same(testing.ViewReportCommand, Item(menu, "View report").Command);
            var export = Item(menu, "Export PDF…");
            Assert.Same(testing.ExportReportCommand, export.Command);
            Assert.IsType<Button>(export.CommandParameter);                              // the anchor, as the "..." menu passes
            Assert.Same(testing.DeleteSessionCommand, Item(menu, "Delete test…").Command);
            Assert.Equal(testing.CanDeleteSession, Item(menu, "Delete test…").IsEnabled);
            Assert.True(Item(menu, "Delete test…").IsVisible);                           // an administrator can edit
            menu.Close();
        }
        finally
        {
            window.Close();
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void The_needs_attention_menu_runs_the_rows_action_on_that_row()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        CalendarTaskRepository.EnsureTables();
        TestingTestData.AddUnit(TestingTestData.AddSite("Menu Site"), Modalities.CT, "GE", "Revolution", "SN-M", null);
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        var dashboard = new DashboardViewModel();
        var window = new Window { Width = 1600, Height = 1000, Content = new DashboardView { DataContext = dashboard } };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            var row = window.GetVisualDescendants().OfType<Border>().First(b => b.Classes.Contains("WorkRow"));
            var item = Assert.IsType<WorkItem>(row.DataContext);
            var menu = OpenMenu(row);
            var action = menu.Items.OfType<MenuItem>().First();
            Assert.Equal(item.ActionLabel, action.Header);
            Assert.Same(dashboard.RunWorkActionCommand, action.Command);                 // found through the page, from the popup
            Assert.Same(item, action.CommandParameter);
            menu.Close();
        }
        finally
        {
            window.Close();
            GlobalConfig.currentUser = null;
        }
    }
}
