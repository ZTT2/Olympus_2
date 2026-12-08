using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.Integration;

/// <summary>Import Sites and Units… (item 42): the CSV reader, the column guess, the row checks, the write and the export round trip.</summary>
public class EquipmentImportTests
{
    private static void SignIn() => GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");

    private static ImportExisting FromDatabase() =>
        new(EquipmentManager.GetSites(), EquipmentManager.GetUnits(), id => SiteContacts.ForSite(id).Select(c => c.Name).ToList());

    private static ImportPlan PlanOf(string csv, ImportExisting existing)
    {
        var table = CsvReader.Read(csv);
        return EquipmentImport.Plan(table, EquipmentImport.GuessMapping(table.Headers), existing);
    }

    // ------------------------------------------------------------------ reading and mapping (pure)

    [Fact]
    public void The_reader_takes_quotes_line_breaks_a_byte_order_mark_semicolons_and_the_formula_apostrophe()
    {
        var table = CsvReader.Read("﻿Site;Notes;Serial\r\n\"Mercy; North\";\"Line one\nline \"\"two\"\"\";'-SN7\r\n\r\nOther;;X1\n");

        Assert.Equal(new[] { "Site", "Notes", "Serial" }, table.Headers);
        Assert.Equal(2, table.Rows.Count);
        Assert.Equal("Mercy; North", table.Rows[0][0]);
        Assert.Equal("Line one\nline \"two\"", table.Rows[0][1]);
        Assert.Equal("-SN7", table.Rows[0][2]);
        Assert.Equal("", table.Rows[1][1]);
    }

    [Fact]
    public void The_columns_are_guessed_from_their_header_names()
    {
        var mapping = EquipmentImport.GuessMapping(new[]
        {
            "Site", "Facility", "Code", "Street", "City", "Province", "Postal code", "Point of contact", "E-mail", "Manufacturer", "Model", "S/N",
            "Room #", "Installed", "Test interval", "Last test date", "Modality", "Asset tag", "Serial", "Comments"
        });

        Assert.Equal(new[]
        {
            ImportField.SiteName, ImportField.Facility, ImportField.Shortcode, ImportField.Address, ImportField.City, ImportField.State, ImportField.Zip, ImportField.ContactName,
            ImportField.ContactEmail, ImportField.Make, ImportField.Model, ImportField.SerialNumber, ImportField.Room, ImportField.InstallDate,
            ImportField.TestInterval, ImportField.LastTested, ImportField.Modality, ImportField.LocalId,
            ImportField.Ignore,   // a second serial-number column is left for the user to choose
            ImportField.Ignore
        }, mapping);
    }

    [Fact]
    public void The_units_export_header_maps_on_its_own()
    {
        var headers = CsvReader.Read(CsvWriter.UnitList(Array.Empty<Units>())).Headers;
        var mapping = EquipmentImport.GuessMapping(headers);

        Assert.Equal(new[]
        {
            ImportField.SiteId, ImportField.Ignore, ImportField.Modality, ImportField.Make, ImportField.Model, ImportField.SerialNumber,
            ImportField.Room, ImportField.LocalId, ImportField.LastTested, ImportField.Ignore, ImportField.TestInterval
        }, mapping);
        Assert.Null(EquipmentImport.MappingProblem(mapping));
    }

    [Fact]
    public void A_mapping_needs_a_site_column_and_each_field_once()
    {
        Assert.Equal("Choose the column with the site name (or the Site ID).",
            EquipmentImport.MappingProblem(new[] { ImportField.SerialNumber, ImportField.Modality }));
        Assert.Equal("Serial number is chosen for more than one column.",
            EquipmentImport.MappingProblem(new[] { ImportField.SiteName, ImportField.SerialNumber, ImportField.SerialNumber }));
    }

    // ------------------------------------------------------------------ row checks (pure)

    private static ImportExisting OneSite() => new(
        new[] { new Sites { SiteID = 1, Name = "Mercy", City = "Anchorage" }, new Sites { SiteID = 2, Name = "Valley" } },
        new[] { new Units { id = 10, SiteID = 1, SerialNumber = "SN-1", Modality = Modalities.CT, Make = "GE", Model = "Revolution", Room = "1" },
                new Units { id = 11, SiteID = 2, SerialNumber = "SN-V", Modality = Modalities.MRI } },
        _ => new[] { "Pat Lee" });

    [Fact]
    public void Each_row_says_what_it_creates_updates_or_why_it_is_skipped()
    {
        var plan = PlanOf("""
                          Site name,City,Modality,Make,Model,Serial number,Room,Install date,Test interval,Contact name,Contact email
                          Mercy,Anchorage,,,,,,,,,
                          Mercy,,CT,GE,Revolution,SN-1b,2,2024-05-01,12,,
                          mercy,Juneau,,,,SN-1,4,,,Pat Lee,
                          New Clinic,Kenai,X-Ray (Room),Canon,CXDI,SN-2,,,6 months,Sam Ray,sam@clinic.org
                          New Clinic,,Gamma Camera,Siemens,Symbia,SN-3,,,,,
                          ,,CT,GE,Optima,SN-4,,,,,
                          Mercy,,Laser,Acme,Z,SN-5,,,,,
                          Mercy,,CT,GE,Optima,SN-1b,,,,,
                          Mercy,,CT,GE,Optima,SN-V,,,,,
                          Mercy,,CT,GE,Optima,SN-6,,31/31/2020,,,
                          Mercy,,CT,GE,Optima,SN-7,,,400,,
                          Mercy,,,GE,Optima,SN-8,,,,,
                          Mercy,,,,,,,,,Bad Email,not-an-email
                          """, OneSite());
        var rows = plan.Rows;

        Assert.Equal("No change", rows[0].ActionText);
        Assert.Equal("New unit", rows[1].ActionText);
        Assert.Equal("Update site, update unit", rows[2].ActionText);      // city and room; the contact is already there
        Assert.Null(rows[2].Contact);
        Assert.Equal("New site, new unit", rows[3].ActionText);
        Assert.NotNull(rows[3].Contact);
        Assert.Equal(6, rows[3].Unit!.TestIntervalMonths);
        Assert.Equal("New unit", rows[4].ActionText);                     // the site the row above creates
        Assert.Equal(Modalities.NMGammaCamera, rows[4].Unit!.Modality);    // a legacy spelling is read as today's name
        Assert.Equal("No site name.", Assert.Single(rows[5].Problems));
        Assert.Equal("Unknown modality \"Laser\".", Assert.Single(rows[6].Problems));
        Assert.Equal("Serial number SN-1b is also on row 3.", Assert.Single(rows[7].Problems));
        Assert.Equal("Serial number SN-V belongs to a unit at Valley.", Assert.Single(rows[8].Problems));
        Assert.Equal("Install date \"31/31/2020\" is not a date.", Assert.Single(rows[9].Problems));
        Assert.Contains("not a number of months", Assert.Single(rows[10].Problems));
        Assert.Equal("No modality.", Assert.Single(rows[11].Problems));
        Assert.Equal("That email address doesn't look valid.", Assert.Single(rows[12].Problems));
        Assert.All(rows.Skip(5), r => Assert.Equal("Skip", r.ActionText));

        Assert.Equal(1, plan.NewSites);
        Assert.Equal(3, plan.NewUnits);
        Assert.Equal(1, plan.UpdatedUnits);
        Assert.Equal(8, plan.Skipped);
        Assert.Equal("1 new site · 1 site updated · 3 new units · 1 unit updated · 1 unchanged · 8 skipped", plan.Summary);
    }

    [Fact]
    public void A_site_id_that_is_not_here_needs_a_site_name()
    {
        var plan = PlanOf("Site ID,Serial number,Modality,Make,Model\n99,SN-9,CT,GE,Optima\n1,SN-9b,CT,GE,Optima\n", OneSite());

        Assert.Equal("Site ID 99 is not a site here, and the row has no site name.", Assert.Single(plan.Rows[0].Problems));
        Assert.Equal(1, plan.Rows[1].ExistingSiteId);
        Assert.Equal("New unit", plan.Rows[1].ActionText);
    }

    // ------------------------------------------------------------------ writing and the round trip (database)

    [Fact]
    public void The_units_export_imports_back_unchanged()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        SignIn();
        EquipmentManager.AddUnit(new Units
        {
            SiteID = site.SiteID, Modality = "Mammography", Make = "Hologic", Model = "3Dimensions", SerialNumber = "=SN-2",
            Room = "Mammo, 2", LocalID = "M-2", TestIntervalMonths = 12, LastTested = new DateTime(2026, 2, 3)
        });
        var csv = CsvWriter.UnitList(EquipmentManager.GetUnits());

        var plan = PlanOf(csv, FromDatabase());

        Assert.Equal(2, plan.Rows.Count);
        Assert.All(plan.Rows, r => Assert.Empty(r.Problems));
        Assert.All(plan.Rows, r => Assert.Equal("No change", r.ActionText));
        Assert.False(plan.HasChanges);

        // The same file after a room is changed and the unit with the formula-like serial is deleted here.
        var edited = csv.Replace(",3,", ",3B,", StringComparison.Ordinal);
        EquipmentManager.DeleteUnit(EquipmentManager.GetUnits().Single(u => u.SerialNumber == "=SN-2").id);
        plan = PlanOf(edited, FromDatabase());
        Assert.Equal("Update unit", plan.Rows.Single(r => r.Unit!.SerialNumber == unit.SerialNumber).ActionText);
        Assert.Equal("New unit", plan.Rows.Single(r => r.Unit!.SerialNumber == "=SN-2").ActionText);

        var result = EquipmentManager.Import(plan);

        Assert.Equal((0, 1, 1), (result.SitesCreated, result.UnitsCreated, result.UnitsUpdated));
        Assert.Equal("3B", EquipmentManager.GetUnit(unit.id!.Value)!.Room);
        var back = EquipmentManager.GetUnits().Single(u => u.SerialNumber == "=SN-2");
        Assert.Equal((Modalities.MammoRoom, "Mammo, 2", "M-2", 12, new DateTime(2026, 2, 3)),
            (back.Modality, back.Room, back.LocalID, back.TestIntervalMonths, back.LastTested?.Date));
        Assert.Contains(AuditTrail.For("Unit", unit.id!.Value.ToString()), e => e.Field == "Room" && e.NewValue == "3B");
        Assert.Contains(AuditTrail.For("Unit", back.id!.Value.ToString()), e => e.Action == AuditTrail.Created);
        Assert.False(PlanOf(edited, FromDatabase()).HasChanges);
    }

    [Fact]
    public void An_import_creates_sites_contacts_and_units_in_one_go_and_fills_only_blanks_it_may()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        SignIn();
        var plan = PlanOf($"""
                           Site,City,Contact,Email,Modality,Make,Model,Serial number,Last tested
                           {site.Name},,,,,,,{unit.SerialNumber},2025-01-02
                           North Clinic,Nome,Ana Ruiz,ana@north.org,CT,GE,Revolution,CT-1,
                           North Clinic,,,,MRI,Siemens,Vida,MR-1,
                           """, FromDatabase());

        var result = EquipmentManager.Import(plan);

        Assert.Equal("Imported: 1 new site, 2 new units, 1 unit updated, 1 contact added.", result.Text);
        var north = EquipmentManager.GetSites().Single(s => s.Name == "North Clinic");
        Assert.Equal(("Nome", "North Clinic", "NC", ""), (north.City, north.FacilityName, north.Shortcode, north.ZIP));
        var contact = Assert.Single(SiteContacts.ForSite(north.SiteID!.Value));
        Assert.True(contact.IsPrimary);
        Assert.Equal(2, EquipmentManager.GetUnits().Count(u => u.SiteID == north.SiteID));
        Assert.Equal(new DateTime(2025, 1, 2), EquipmentManager.GetUnit(unit.id!.Value)!.LastTested?.Date);
        Assert.Contains(AuditTrail.For("Site", north.SiteID!.Value.ToString()), e => e.Action == AuditTrail.Created);

        // Last tested is never written over a date the unit already has.
        var again = PlanOf($"Site,Serial number,Last tested\n{site.Name},{unit.SerialNumber},2026-06-30\n", FromDatabase());
        Assert.Equal("No change", Assert.Single(again.Rows).ActionText);
    }

    [Fact]
    public void A_client_account_cannot_import()
    {
        using var db = TestDatabase.Create();
        var plan = PlanOf("Site,Serial number,Modality\nNorth,SN-9,CT\n", FromDatabase());
        GlobalConfig.currentUser = new User { Username = "client", AccessLevel = AccessLevels.Client };

        Assert.Throws<UnauthorizedAccessException>(() => EquipmentManager.Import(plan));
        GlobalConfig.currentUser = null;
        Assert.DoesNotContain(EquipmentManager.GetSites(), s => s.Name == "North");
    }

    // ------------------------------------------------------------------ the dialog

    [AvaloniaFact]
    public void The_dialog_goes_from_columns_to_preview_to_import()
    {
        var table = CsvReader.Read("Hospital,Serial,Kind,Make,Model\nMercy,SN-1,CT,GE,Revolution\nNorth,SN-2,CT,GE,Optima\n");
        ImportPlan? imported = null;
        var vm = new ImportSitesAndUnitsViewModel(new DialogManager(), "units.csv", table, OneSite,
            plan => { imported = plan; return new ImportResult(1, 0, 1, 0, 0, 0); });

        Assert.Equal(new[] { ImportField.SiteName, ImportField.SerialNumber, ImportField.Ignore, ImportField.Make, ImportField.Model }, vm.Mapping);
        Assert.Equal("e.g. Mercy, North", vm.Columns[0].Sample);
        vm.NextCommand.Execute(null);
        Assert.True(vm.IsPreview);
        Assert.Contains("No modality.", vm.Rows[1].ProblemsText);

        vm.BackCommand.Execute(null);
        vm.Columns[2].Field = EquipmentImport.Info(ImportField.Modality);
        vm.NextCommand.Execute(null);
        Assert.Equal("New site, new unit", vm.Rows[1].ActionText);
        Assert.Equal("Import", vm.PrimaryText);

        vm.NextCommand.Execute(null);
        Assert.NotNull(imported);
        Assert.Equal("Imported: 1 new site, 1 new unit.", vm.Result!.Text);
    }
}
