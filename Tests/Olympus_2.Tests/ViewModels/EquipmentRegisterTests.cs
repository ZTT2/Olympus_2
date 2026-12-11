using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Xunit;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// The Equipment Manager's unit register (UI/UX unification EQM-01, -02, -03, -05, -09): every unit at every site in one list with
/// the standard filter bar, status words, grouping by site, the hand-off to the Site Workspace and bulk changes.
/// </summary>
public class EquipmentRegisterTests
{
    private static User Physicist() => new()
    {
        Username = "register.test", FirstName = "Register", LastName = "Test", AccessLevel = AccessLevels.Physicist, Role = "Test"
    };

    private static Units AddUnit(Sites site, string serial, string modality, Action<Units>? set = null)
    {
        var unit = new Units { SiteID = site.SiteID, Modality = modality, Make = "GE", Model = "Revolution", SerialNumber = serial, Room = "CT 1" };
        set?.Invoke(unit);
        EquipmentManager.AddUnit(unit);
        return EquipmentManager.GetUnits().Single(u => u.SerialNumber == serial);
    }

    [AvaloniaFact]
    public async Task The_register_lists_every_units_of_every_site_with_status_words_and_hides_retired_units()
    {
        using var db = TestDatabase.Create();
        var (alpha, xray) = db.AddSiteAndUnit("Alpha Clinic", "SN-A");
        var (beta, _) = db.AddSiteAndUnit("Beta Clinic", "SN-B");
        var ct = AddUnit(beta, "SN-CT", Modalities.CT, u => u.LastTested = DateTime.Today.AddMonths(-1));
        var retired = AddUnit(alpha, "SN-OLD", Modalities.CT, u => u.ServiceStatus = UnitServiceStatus.Retired);

        var page = new EquipmentManagerViewModel();
        var register = page.Register!;
        await register.ApplyFilters();

        Assert.True(page.IsRegisterOpen);
        Assert.False(page.IsSitePickerShown);
        Assert.Equal(4, register.AllRows.Count);
        Assert.Equal(["SN-A", "SN-B", "SN-CT"], register.ShownRows.Select(r => r.Serial));   // by site, then modality; no retired unit
        Assert.Equal(UnitStatusWord.NeverTested, register.ShownRows.Single(r => r.UnitId == xray.id).StatusWord);
        Assert.Equal(UnitStatusWord.Current, register.ShownRows.Single(r => r.UnitId == ct.id).StatusWord);
        Assert.Equal("Bad", register.ShownRows.Single(r => r.UnitId == xray.id).StatusTone);
        Assert.Equal("All sites", register.ScopeText);
        Assert.Equal(2, register.Filters.Chip(EquipmentRegisterViewModel.OverdueKey)!.Count);   // the two never-tested units
        Assert.Equal("3 of 3 units", register.Filters.ResultText);

        // The Site chip narrows the list and names the scope; a retired unit shows when Service status asks for it.
        register.Filters.Chip(EquipmentRegisterViewModel.SiteKey)!.Choose("Alpha Clinic");
        await register.ApplyFilters();
        Assert.Equal("Alpha Clinic", register.ScopeText);
        Assert.Equal(["SN-A"], register.ShownRows.Select(r => r.Serial));
        register.Filters.Chip(EquipmentRegisterViewModel.ServiceKey)!.Choose(UnitServiceStatus.Retired);
        await register.ApplyFilters();
        Assert.Equal([retired.id!.Value], register.ShownRows.Select(r => r.UnitId));

        // Clear all, then By site: a heading per site with its units under it.
        register.Filters.ClearAll();
        register.Filters.ViewMode = EquipmentRegisterViewModel.BySiteMode;
        await register.ApplyFilters();
        Assert.Equal(["Alpha Clinic (1) · 1 overdue", "Beta Clinic (2) · 1 overdue"], register.Rows.Select(r => r.Label));   // EQM.09: overdue count per heading

        // Search matches site, unit, room and serial words.
        register.Filters.SearchText = "beta revolution";
        register.Filters.CommitSearch();
        await register.ApplyFilters();
        Assert.Equal(["SN-CT"], register.ShownRows.Select(r => r.Serial));
        Assert.True(alpha.SiteID > 0);
    }

    [AvaloniaFact]
    public async Task Enter_opens_the_unit_in_the_site_workspace_and_its_site_on_request()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit("Alpha Clinic", "SN-A");
        GlobalConfig.currentUser = Physicist();
        var previous = SiteWorkspaceNavigator.OpenHandler;
        try
        {
            (int Site, int? Unit)? opened = null;
            SiteWorkspaceNavigator.OpenHandler = r => opened = (r.SiteId, r.UnitId);
            var page = new EquipmentManagerViewModel();
            var register = page.Register!;
            await register.ApplyFilters();
            Assert.True(register.Select(unit.id!.Value));

            register.OpenCommand.Execute(null);
            Assert.Equal((site.SiteID!.Value, unit.id), opened);
            register.OpenSiteCommand.Execute(null);
            Assert.Equal((site.SiteID!.Value, (int?)null), opened);
            Assert.True(page.IsRegisterOpen);   // the hand-off leaves this page as it was

            // Without a shell the unit opens in this page's own site view (its unit tabs).
            SiteWorkspaceNavigator.OpenHandler = null;
            register.OpenCommand.Execute(null);
            Assert.False(page.IsRegisterOpen);
            Assert.True(page.UnitSelected);
            page.ShowSitePickerCommand.Execute(null);
            Assert.True(page.IsRegisterOpen);
        }
        finally
        {
            SiteWorkspaceNavigator.OpenHandler = previous;
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public async Task Bulk_changes_set_each_selected_unit_once_and_audit_it()
    {
        using var db = TestDatabase.Create();
        var (site, first) = db.AddSiteAndUnit("Alpha Clinic", "SN-A");
        var second = AddUnit(site, "SN-CT", Modalities.CT, u => u.Owner = "Pat Smith");
        GlobalConfig.currentUser = Physicist();
        try
        {
            var page = new EquipmentManagerViewModel();
            var register = page.Register!;
            await register.ApplyFilters();
            register.Source.RowSelection!.Select(new Avalonia.Controls.IndexPath(0));
            register.Source.RowSelection.Select(new Avalonia.Controls.IndexPath(1));
            Assert.Equal(2, register.Filters.SelectedCount);
            Assert.True(register.Filters.IsBulkMode);

            register.SetPhysicist("Pat Smith");
            Assert.All(EquipmentManager.GetUnits(), u => Assert.Equal("Pat Smith", u.Owner));
            Assert.Contains(AuditTrail.For("Unit", first.id!.ToString()!), a => a is { Field: "Owner", NewValue: "Pat Smith" });
            Assert.DoesNotContain(AuditTrail.For("Unit", second.id!.ToString()!), a => a.Field == "Owner");   // already Pat Smith

            register.SetInterval(6);
            Assert.All(EquipmentManager.GetUnits(), u => Assert.Equal(6, u.TestIntervalMonths));
            register.SetServiceStatus(UnitServiceStatus.OutOfService);
            Assert.All(EquipmentManager.GetUnits(), u => Assert.Equal(UnitServiceStatus.OutOfService, u.ServiceStatus));
            Assert.Contains(AuditTrail.For("Unit", second.id!.ToString()!), a => a is { Field: "ServiceStatus", NewValue: UnitServiceStatus.OutOfService });
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Bulk_service_status_leaves_retired_units_alone_and_never_retires()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit("Alpha Clinic", "SN-A");
        var retired = AddUnit(site, "SN-OLD", Modalities.CT, u => u.ServiceStatus = UnitServiceStatus.Retired);

        Assert.Equal(1, EquipmentManager.SetUnitsServiceStatus([unit.id!.Value, retired.id!.Value], UnitServiceStatus.OutOfService));
        Assert.Equal(UnitServiceStatus.Retired, EquipmentManager.GetUnit(retired.id!.Value)!.ServiceStatus);
        Assert.Throws<ArgumentException>(() => EquipmentManager.SetUnitsServiceStatus([unit.id!.Value], UnitServiceStatus.Retired));
        Assert.Equal(0, EquipmentManager.SetUnitsServiceStatus([unit.id!.Value], UnitServiceStatus.OutOfService));   // nothing to change
    }

    [Fact]
    public void Status_words_follow_the_due_state_and_the_service_status()
    {
        var today = DateTime.Today;
        var intervals = new System.Collections.Generic.Dictionary<string, int> { [Modalities.CT] = 12 };
        string Word(Units u) => UnitStatusWord.Of(u, TestSchedule.Evaluate(u, intervals, today)).Word;

        Assert.Equal(UnitStatusWord.NeverTested, Word(new Units { Modality = Modalities.CT }));
        Assert.Equal(UnitStatusWord.Overdue, Word(new Units { Modality = Modalities.CT, LastTested = today.AddMonths(-13) }));
        Assert.Equal(UnitStatusWord.DueSoon, Word(new Units { Modality = Modalities.CT, LastTested = today.AddMonths(-12).AddDays(10) }));
        Assert.Equal(UnitStatusWord.Current, Word(new Units { Modality = Modalities.CT, LastTested = today.AddMonths(-2) }));
        Assert.Equal(UnitStatusWord.NotScheduled, Word(new Units { Modality = Modalities.CT, TestIntervalMonths = 0 }));
        Assert.Equal(UnitStatusWord.OutOfService, Word(new Units { Modality = Modalities.CT, ServiceStatus = UnitServiceStatus.OutOfService }));
        Assert.Equal(UnitStatusWord.Retired, Word(new Units { Modality = Modalities.CT, ServiceStatus = UnitServiceStatus.Retired }));
        Assert.Equal("Due in 30 days", UnitStatusWord.DueSoon);
    }
}
