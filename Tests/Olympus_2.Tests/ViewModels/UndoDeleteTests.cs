using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using ShadUI;
using Window = Avalonia.Controls.Window;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// Undo for deletes on the pages (<see cref="PendingDeletes"/>): a confirmed delete hides the record at once, a reload keeps
/// it hidden, Undo brings it back, and the record is deleted only after the Undo time. A refused delete is said at once.
/// </summary>
public class UndoDeleteTests
{
    /// <summary>The Equipment Manager with the toasts it shows recorded.</summary>
    private sealed class RecordingPage : EquipmentManagerViewModel
    {
        public List<(string Title, string Message, bool Success)> Messages { get; } = new();

        protected override void NotifyUser(string title, string message, bool success = true) =>
            Messages.Add((title, message, success));
    }

    private static string ButtonText(Button b) =>
        b.Content as string ?? string.Join(" ", b.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text));

    /// <summary>Clicks the open dialog's button with this text.</summary>
    private static void Press(DialogHost host, string text)
    {
        Dispatcher.UIThread.RunJobs();
        var button = host.GetVisualDescendants().OfType<Button>().First(b => ButtonText(b).Trim() == text);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }

    private static (RecordingPage Page, Window Window, DialogHost Host) OpenManager(Sites site, Units? unit)
    {
        var page = new RecordingPage();
        var (window, host) = DialogProbe.Show(page.Dialog);
        page.SelectSite(site.SiteID);
        if (unit is not null) Assert.True(page.SelectUnit(unit.id));
        return (page, window, host);
    }

    [AvaloniaFact]
    public void A_deleted_unit_is_hidden_through_a_reload_and_undo_brings_it_back()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        try
        {
            using var deletes = new PendingDeletesScope();
            var (site, unit) = db.AddSiteAndUnit();
            var (page, window, host) = OpenManager(site, unit);

            page.DeleteSelectedUnitCommand.Execute(null);
            Press(host, "Delete");

            Assert.DoesNotContain(page.UnitList, u => u.id == unit.id);   // gone from the page at once, so it can't be edited
            Assert.NotNull(EquipmentManager.GetUnit(unit.id!.Value));     // but not deleted yet
            var toast = Assert.Single(deletes.Toasts);
            Assert.Equal("unit Siemens Ysio (S/N SN-1)", toast.Name);

            page.LoadSource();                                            // a reload during the Undo time
            Assert.DoesNotContain(page.UnitList, u => u.id == unit.id);

            Assert.True(toast.Undo());
            Assert.Contains(page.UnitList, u => u.id == unit.id);
            deletes.Advance(TimeSpan.FromMinutes(1));
            Assert.NotNull(EquipmentManager.GetUnit(unit.id!.Value));
            Assert.Empty(page.Messages);
            window.Close();
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void A_site_that_still_has_units_is_refused_at_once_and_stays_listed()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        try
        {
            using var deletes = new PendingDeletesScope();
            var (site, _) = db.AddSiteAndUnit();
            var (page, window, host) = OpenManager(site, null);

            page.DeleteSelectedSiteCommand.Execute(null);
            Press(host, "Delete");

            Assert.Equal(0, deletes.Deletes.Count);
            Assert.Empty(deletes.Toasts);
            Assert.Contains(page.Messages, m => !m.Success && m.Message.Contains("still has 1 unit", StringComparison.Ordinal));
            Assert.Contains(page.SiteList, s => s.SiteID == site.SiteID);
            window.Close();
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void A_deleted_site_is_deleted_once_the_undo_time_has_passed()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        try
        {
            using var deletes = new PendingDeletesScope();
            EquipmentManager.AddSite(new Sites
            {
                Name = "Empty Clinic", FacilityName = "Test Health", AddressLine1 = "2 Main St", City = "Anchorage",
                State = "Alaska", ZIP = "99501", Shortcode = "EC"
            });
            var site = EquipmentManager.GetSites().Single(s => s.Name == "Empty Clinic");
            var (page, window, host) = OpenManager(site, null);

            page.DeleteSelectedSiteCommand.Execute(null);
            Press(host, "Delete");
            Assert.DoesNotContain(page.SiteList, s => s.SiteID == site.SiteID);
            Assert.Contains(EquipmentManager.GetSites(), s => s.SiteID == site.SiteID);

            deletes.Advance(PendingDeletes.UndoWindow);
            Assert.DoesNotContain(EquipmentManager.GetSites(), s => s.SiteID == site.SiteID);
            Assert.DoesNotContain(page.SiteList, s => s.SiteID == site.SiteID);
            Assert.False(deletes.Toasts.Single().Undo());   // too late
            window.Close();
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void A_deleted_dose_report_waits_for_the_undo_time()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        try
        {
            using var deletes = new PendingDeletesScope();
            var (site, _) = db.AddSiteAndUnit();
            DoseReports.Save(new DoseReport { SiteId = site.SiteID!.Value, PatientMrn = "MRN-UNDO" });
            var page = new DosimetryViewModel();
            var (window, host) = DialogProbe.Show(page.Dialog, page.Toast);
            page.Selected = page.Items.Single();

            page.DeleteCommand.Execute(null);
            Press(host, "Delete");
            Assert.Empty(page.Items);
            Assert.Single(DoseReports.ForSites(null));

            page.Refresh();
            Assert.Empty(page.Items);
            deletes.Advance(PendingDeletes.UndoWindow);
            Assert.Empty(DoseReports.ForSites(null));
            window.Close();
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
