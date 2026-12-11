using System.Collections;
using System.Reflection;
using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// Every page that hosts a unit's tabs has a view for each dialog those tabs open. Regression: Add Component on the Site
/// Workspace's Components tab threw "Custom dialog with UnitComponentEditorViewModel is not registered", and the Annual
/// Protocol Review threw the same on both pages.
/// </summary>
public class UnitTabDialogsTests
{
    /// <summary>The view model types a dialog manager has a view for (ShadUI keeps them in a private dictionary).</summary>
    private static IReadOnlyCollection<Type> Registered(DialogManager dialog)
    {
        var field = typeof(DialogManager).GetField("CustomDialogs", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
                    ?? throw new InvalidOperationException("ShadUI's DialogManager no longer has CustomDialogs: update this test.");
        var map = Assert.IsAssignableFrom<IDictionary>(field.GetValue(dialog));
        return map.Keys.Cast<Type>().ToList();
    }

    [AvaloniaFact]
    public void The_Site_Workspace_and_Equipment_Manager_register_every_unit_tab_dialog()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        try
        {
            var hosts = new (string Page, DialogManager Dialog)[]
            {
                ("Site Workspace", new SiteWorkspaceViewModel().Dialog),
                ("Equipment Manager", new EquipmentManagerViewModel().Dialog)
            };
            foreach (var (page, dialog) in hosts)
            {
                var registered = Registered(dialog);
                foreach (var type in UnitTabDialogs.ViewModels)
                    Assert.True(registered.Contains(type), $"{page} has no view for {type.Name}.");
            }
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Add_Component_on_the_Site_Workspace_opens_the_component_editor()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        try
        {
            var (_, unit) = db.AddSiteAndUnit();
            var page = new SiteWorkspaceViewModel();
            var editor = new UnitComponentEditorViewModel(page.Dialog, unit, ReferenceComponentKind.XrayDetector, new List<ReferenceComponent>(), null);

            var error = Record.Exception(() => page.Dialog.CreateDialog(editor));

            Assert.Null(error);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Registering_the_unit_tab_dialogs_twice_is_harmless()
    {
        var dialog = new DialogManager();
        UnitTabDialogs.Register(dialog);
        UnitTabDialogs.Register(dialog);
        Assert.Equal(UnitTabDialogs.ViewModels.Count, Registered(dialog).Count);
    }
}
