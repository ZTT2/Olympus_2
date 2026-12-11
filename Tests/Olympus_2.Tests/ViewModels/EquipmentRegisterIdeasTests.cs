using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Xunit;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// The unit register's ideas (EQM.01 to EQM.18): view options saved with the view, select all shown, bulk Undo, Check Data's
/// Merge, warranty and contract dates, Move to Site and Compare Units.
/// </summary>
public class EquipmentRegisterIdeasTests
{
    private static User Physicist() => new()
    {
        Username = "register.ideas", FirstName = "Register", LastName = "Ideas", AccessLevel = AccessLevels.Physicist, Role = "Test"
    };

    private static Units AddUnit(Sites site, string serial, Action<Units>? set = null)
    {
        var unit = new Units { SiteID = site.SiteID, Modality = Modalities.CT, Make = "GE", Model = "Revolution", SerialNumber = serial, Room = "CT 1" };
        set?.Invoke(unit);
        EquipmentManager.AddUnit(unit);
        return EquipmentManager.GetUnits().Single(u => u.SerialNumber == serial);
    }

    [AvaloniaFact]
    public async Task View_options_go_with_the_saved_view_and_an_old_by_site_view_reads_as_grouped_by_site()
    {
        using var db = TestDatabase.Create();
        db.AddSiteAndUnit("Alpha Clinic", "SN-A");
        var register = new EquipmentManagerViewModel().Register!;
        await register.ApplyFilters();

        register.Columns.Single(c => c.Key == "Serial").IsVisible = false;
        register.Columns.Single(c => c.Key == "Software").IsVisible = true;
        register.HeatShading = false;
        register.ShowForecast = true;
        register.GroupBy = EquipmentRegisterViewModel.GroupByModality;
        Assert.Equal(EquipmentRegisterViewModel.GroupedMode, register.Filters.ViewMode);
        var saved = register.CaptureOptions(new ListViewState());

        var other = new EquipmentManagerViewModel().Register!;
        other.ApplyOptions(saved);
        Assert.DoesNotContain("Serial", other.VisibleColumns);
        Assert.Contains("Software", other.VisibleColumns);
        Assert.False(other.HeatShading);
        Assert.True(other.ShowForecast);
        Assert.Equal(EquipmentRegisterViewModel.GroupByModality, other.GroupBy);

        var old = EquipmentRegisterViewModel.Upgrade(new ListViewState().With("View", EquipmentRegisterViewModel.LegacyBySiteMode));
        Assert.Equal((EquipmentRegisterViewModel.GroupedMode, EquipmentRegisterViewModel.GroupBySite), (old.Text("View"), old.Text("GroupBy")));
    }

    [AvaloniaFact]
    public async Task Select_all_shown_selects_every_unit_in_every_group_and_a_bulk_change_undoes_in_one_step()
    {
        using var db = TestDatabase.Create();
        var (alpha, first) = db.AddSiteAndUnit("Alpha Clinic", "SN-A");
        var (beta, _) = db.AddSiteAndUnit("Beta Clinic", "SN-B");
        AddUnit(beta, "SN-C", u => u.Owner = "Sam Lee");
        GlobalConfig.currentUser = Physicist();
        try
        {
            var page = new EquipmentManagerViewModel();
            var register = page.Register!;
            register.Filters.ViewMode = EquipmentRegisterViewModel.GroupedMode;
            await register.ApplyFilters();
            Assert.True(register.Select(first.id!.Value));
            Assert.True(register.CanSelectAllShown);
            Assert.Equal("Select all 3 shown", register.SelectAllShownText);

            register.SelectAllShownCommand.Execute(null);
            Assert.Equal(3, register.SelectedRows.Count);
            Assert.False(register.CanSelectAllShown);

            register.SetPhysicist("Pat Smith");
            Assert.All(EquipmentManager.GetUnits(), u => Assert.Equal("Pat Smith", u.Owner));
            Assert.Equal(3, register.LastEdit!.Count);
            Assert.Same(register.LastEdit, register.LastEdit);

            // Undo puts each unit's own earlier physicist back, with an audit row.
            Assert.Equal(3, register.LastEdit.Restore());
            var owners = EquipmentManager.GetUnits().ToDictionary(u => u.SerialNumber!, u => u.Owner);
            Assert.Equal("Sam Lee", owners["SN-C"]);
            Assert.True(string.IsNullOrEmpty(owners["SN-A"]));
            Assert.Contains(AuditTrail.For("Unit", first.id!.ToString()!), a => a is { Field: "Owner", OldValue: "Pat Smith" });
            Assert.True(alpha.SiteID > 0);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public async Task Check_data_merges_a_room_spelled_two_ways_and_shows_the_units_of_a_problem()
    {
        using var db = TestDatabase.Create();
        var (site, first) = db.AddSiteAndUnit("Alpha Clinic", "SN-A");
        EquipmentManager.SetUnitsRoom([first.id!.Value], "Room 4");
        AddUnit(site, "SN-B", u => u.Room = "Room 4");
        AddUnit(site, "SN-C", u => u.Room = "rm 4");
        GlobalConfig.currentUser = Physicist();
        try
        {
            var register = new EquipmentManagerViewModel().Register!;
            await register.ApplyFilters();
            register.CheckDataCommand.Execute(null);
            Assert.True(register.ShowDataCheck);
            var rooms = register.DataProblems.Single(p => p.Problem.Kind == UnitDataProblemKind.RoomSpelledTwoWays);
            Assert.True(rooms.CanMerge);

            rooms.Show.Execute(null);
            await register.ApplyFilters();
            Assert.Equal(3, register.SelectedRows.Count);

            rooms.Merge!.Execute(null);
            Assert.All(EquipmentManager.GetUnits(), u => Assert.Equal("Room 4", u.Room));
            Assert.Equal(1, register.LastEdit!.Count);   // only the unit spelled the other way changed
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public async Task Warranty_and_contract_end_dates_are_saved_audited_and_filtered()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit("Alpha Clinic", "SN-A");
        var edited = unit.Clone();
        edited.WarrantyEndDate = DateTime.Today.AddDays(40);
        edited.ServiceContractEndDate = DateTime.Today.AddYears(2);
        Assert.True(EquipmentManager.EditUnit(edited));

        var read = EquipmentManager.GetUnit(unit.id!.Value)!;
        Assert.Equal(DateTime.Today.AddDays(40), read.WarrantyEndDate);
        Assert.Equal(DateTime.Today.AddYears(2), read.ServiceContractEndDate);
        Assert.Contains(AuditTrail.For("Unit", unit.id!.ToString()!), a => a.Field == "WarrantyEndDate");
        using (var connection = Db.Open()) Assert.True(Db.HasColumn(connection, "Units", "ServiceContractEndDate"));

        Assert.True(RegisterFleetFilters.CoverMatches(read, RegisterFleetFilters.EndsSoon, DateTime.Today));
        Assert.True(RegisterFleetFilters.CoverMatches(read, RegisterFleetFilters.UnderContract, DateTime.Today));
        Assert.False(RegisterFleetFilters.CoverMatches(read, RegisterFleetFilters.WarrantyEnded, DateTime.Today));

        var register = new EquipmentManagerViewModel().Register!;
        await register.ApplyFilters();
        Assert.NotNull(register.Filters.Chip(EquipmentRegisterViewModel.CoverKey));
    }

    [AvaloniaFact]
    public void Move_to_site_moves_the_unit_and_its_room_and_asks_for_a_site()
    {
        using var db = TestDatabase.Create();
        var (alpha, unit) = db.AddSiteAndUnit("Alpha Clinic", "SN-A");
        var (beta, _) = db.AddSiteAndUnit("Beta Clinic", "SN-B");
        var move = new MoveUnitViewModel(new ShadUI.DialogManager(), unit, EquipmentManager.GetSites());
        Assert.DoesNotContain(move.SiteOptions, s => s.SiteID == alpha.SiteID);

        move.MoveUnitCommand.Execute(null);
        Assert.NotNull(move.ValidationMessage);

        move.Site = move.SiteOptions.Single(s => s.SiteID == beta.SiteID);
        move.Room = " Room 9 ";
        move.MoveUnitCommand.Execute(null);
        var moved = EquipmentManager.GetUnit(unit.id!.Value)!;
        Assert.Equal((beta.SiteID, "Room 9"), (moved.SiteID, moved.Room));
    }

    [AvaloniaFact]
    public async Task Compare_is_on_for_two_to_four_units_and_the_table_marks_what_differs()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit("Alpha Clinic", "SN-A");
        AddUnit(site, "SN-B", u => u.Room = "CT 2");
        var register = new EquipmentManagerViewModel().Register!;
        await register.ApplyFilters();
        Assert.False(register.CanCompare);
        register.Source.RowSelection!.Select(new Avalonia.Controls.IndexPath(0));
        register.Source.RowSelection.Select(new Avalonia.Controls.IndexPath(1));
        Assert.True(register.CanCompare);

        var (items, fields) = CompareUnitsViewModel.Build(register.SelectedRows, new System.Collections.Generic.Dictionary<int, Models.Testing.TestSession?>());
        var table = new CompareTableViewModel(items, fields) { OnlyDifferences = true };
        Assert.Contains(table.Rows, r => r.Label == "Room");
        Assert.Contains(table.Rows, r => r.Label == "Serial number");
        Assert.DoesNotContain(table.Rows, r => r.Label == "Site");   // the same site: hidden with Only differences
    }
    [Fact]
    public void An_import_update_lists_each_changed_field_from_the_stored_value_to_the_new_one()
    {
        var unit = new Units { Modality = Modalities.CT, Make = "GE", Model = "Revolution", Room = "Room 4", TestIntervalMonths = 12 };
        var values = new ImportUnitValues("SN-1", null, null, "GE", null, "Room 6", null, 6, null);
        Assert.Equal(["Room: Room 4 to Room 6", "Test interval: 12 months to 6 months"], EquipmentImport.UnitChangeList(unit, values));
        Assert.Empty(EquipmentImport.UnitChangeList(unit, values with { Room = "room 4", TestIntervalMonths = null }));
    }

    [AvaloniaFact]
    public async Task The_inventory_has_a_section_per_site_with_its_units_in_use_and_makes_a_pdf()
    {
        using var db = TestDatabase.Create();
        var (alpha, _) = db.AddSiteAndUnit("Alpha Clinic", "SN-A");
        db.AddSiteAndUnit("Beta Clinic", "SN-B");
        AddUnit(alpha, "SN-OLD", u => u.ServiceStatus = UnitServiceStatus.Retired);
        var register = new EquipmentManagerViewModel().Register!;
        await register.ApplyFilters();

        var sites = EquipmentManagerViewModel.InventorySites(register.AllRows, EquipmentManager.GetSites());
        Assert.Equal(["Alpha Clinic", "Beta Clinic"], sites.Select(s => s.Name));
        Assert.Equal(["SN-A"], sites[0].Units.Select(u => u.Serial));
        var pdf = EquipmentInventoryService.GeneratePdf(new EquipmentInventory(ReportLetterhead.None, sites, DateTime.Now));
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
        Assert.Equal("Equipment Inventory_2026-12-11.pdf", EquipmentInventoryService.FileName(sites, new DateTime(2026, 12, 11)));
    }
}
