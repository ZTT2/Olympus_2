using System.Reflection;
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

/// <summary>A17-20: a closed visit plan stays closed; it comes back only after a test started from it.</summary>
public class EquipmentManagerSiteVisitTests
{
    private static (Window Window, DialogHost Host) ShowDialogs(EquipmentManagerViewModel page)
    {
        var host = new DialogHost { Manager = page.Dialog };
        return (TestWindows.Show(new Grid { Children = { host } }, 1600, 1000), host);
    }

    /// <summary>The visit plans the host holds (a closed one can stay in the tree for a while: tests compare instances).</summary>
    private static List<SiteVisitViewModel> Plans(DialogHost host)
    {
        Dispatcher.UIThread.RunJobs();
        return host.GetVisualDescendants().OfType<Control>().Select(c => c.DataContext).OfType<SiteVisitViewModel>().Distinct().ToList();
    }

    /// <summary>What a saved draft or a deleted session does: the unit's testing tab re-reads and raises Changed.</summary>
    private static void SessionsChanged(EquipmentManagerViewModel page) =>
        typeof(UnitTestingViewModel).GetMethod("Refresh", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(page.Testing, null);

    /// <summary>What Cancel in the testing dialog does: the unit's testing tab raises EditorCancelled (a suite assignment is out of scope here).</summary>
    private static void TestingDialogCancelled(EquipmentManagerViewModel page) =>
        ((Action?)typeof(UnitTestingViewModel).GetField(nameof(UnitTestingViewModel.EditorCancelled), BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(page.Testing))!.Invoke();

    [AvaloniaFact]
    public void A_closed_visit_plan_does_not_come_back_after_a_later_session_change()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        try
        {
            var (site, unit) = db.AddSiteAndUnit();
            Assert.NotEmpty(SiteVisit.Plan(site.SiteID!.Value, DateTime.Today));   // the plan has work left
            var page = new EquipmentManagerViewModel();
            var (window, host) = ShowDialogs(page);
            page.SelectSite(site.SiteID);
            page.SelectUnit(unit.id);

            page.PlanSiteVisitCommand.Execute(null);
            var plan = Assert.Single(Plans(host));
            plan.CloseCommand.Execute(null);

            SessionsChanged(page);
            Assert.All(Plans(host), p => Assert.Same(plan, p));   // no new plan opened
            window.Close();
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void A_test_started_from_the_plan_and_cancelled_ends_the_visit()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        try
        {
            var (site, _) = db.AddSiteAndUnit();
            var page = new EquipmentManagerViewModel();
            var (window, host) = ShowDialogs(page);
            page.SelectSite(site.SiteID);

            page.PlanSiteVisitCommand.Execute(null);
            var plan = Assert.Single(Plans(host));
            plan.StartTestCommand.Execute(plan.Items[0]);
            Dispatcher.UIThread.RunJobs();
            TestingDialogCancelled(page);   // the testing dialog closed without saving (its cancel callback)

            SessionsChanged(page);   // a later change, e.g. a draft saved on another unit
            Assert.All(Plans(host), p => Assert.Same(plan, p));
            window.Close();
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void The_plan_comes_back_after_a_test_started_from_it()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        try
        {
            var (site, _) = db.AddSiteAndUnit();
            var page = new EquipmentManagerViewModel();
            var (window, host) = ShowDialogs(page);
            page.SelectSite(site.SiteID);

            page.PlanSiteVisitCommand.Execute(null);
            var plan = Assert.Single(Plans(host));
            plan.StartTestCommand.Execute(plan.Items[0]);
            Dispatcher.UIThread.RunJobs();

            SessionsChanged(page);
            Assert.Contains(Plans(host), p => !ReferenceEquals(p, plan));   // the plan came back with what is left
            window.Close();
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
