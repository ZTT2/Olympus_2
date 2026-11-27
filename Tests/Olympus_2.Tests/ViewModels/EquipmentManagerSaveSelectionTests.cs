using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using ShadUI;
using static Olympus_2.Tests.TestSupport.TestUsers;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.ViewModels;

/// <summary>A17-21: saving the selected unit or its site keeps that unit selected (its workspace and tabs stay open).</summary>
public class EquipmentManagerSaveSelectionTests
{
    private static (Window Window, DialogHost Host) ShowDialogs(EquipmentManagerViewModel page)
    {
        var host = new DialogHost { Manager = page.Dialog };
        return (TestWindows.Show(new Grid { Children = { host } }, 1600, 1000), host);
    }

    private static T OpenDialog<T>(DialogHost host) where T : class
    {
        Dispatcher.UIThread.RunJobs();
        return host.GetVisualDescendants().OfType<Control>().Select(c => c.DataContext).OfType<T>().First();
    }

    [AvaloniaFact]
    public void Saving_the_selected_unit_keeps_it_selected_and_shows_the_saved_values()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        try
        {
            var (site, unit) = db.AddSiteAndUnit();
            var page = new EquipmentManagerViewModel();
            var (window, host) = ShowDialogs(page);
            page.SelectSite(site.SiteID);
            Assert.True(page.SelectUnit(unit.id));

            page.EditSelectedUnitCommand.Execute(null);
            var editor = OpenDialog<UnitEditorViewModel>(host);
            editor.Room = "Suite 9";
            editor.SaveCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();

            Assert.True(page.UnitSelected);
            Assert.Equal("Suite 9", page.SelectedUnit?.RoomNumber);   // the workspace shows the saved unit, not the old copy
            window.Close();
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Saving_the_selected_site_keeps_its_selected_unit()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        try
        {
            var (site, unit) = db.AddSiteAndUnit();
            var page = new EquipmentManagerViewModel();
            var (window, host) = ShowDialogs(page);
            page.SelectSite(site.SiteID);
            Assert.True(page.SelectUnit(unit.id));

            page.EditSelectedSiteCommand.Execute(null);
            var editor = OpenDialog<SiteEditorViewModel>(host);
            editor.Owner = "New owner";
            editor.SaveCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();

            Assert.Equal("New owner", EquipmentManager.GetSites().Single(s => s.SiteID == site.SiteID).Owner);
            Assert.True(page.UnitSelected);
            window.Close();
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
