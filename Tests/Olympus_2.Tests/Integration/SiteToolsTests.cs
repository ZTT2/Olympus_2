using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Records;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;
using Xunit;

namespace Olympus_2.Tests.Integration;

/// <summary>Health systems (Q31), tags (Q70), survey labels (Q26) and the unit inventory of a visit (Q27), as the user meets them.</summary>
public sealed class SiteToolsTests : IDisposable
{
    private static readonly DateTime Today = DateTime.Today;
    private readonly TestDatabase _db;
    private readonly User _admin;
    private readonly Sites _north;
    private readonly Units _unit;
    private readonly string _folder = Directory.CreateTempSubdirectory("olympus-site-tools").FullName;

    public SiteToolsTests()
    {
        _db = TestDatabase.Create(includeSuites: true);
        _db.SkipAdminPasswordChange();
        CalendarTaskRepository.EnsureTables();
        _admin = UserManager.GetUsers().Single(u => u.Username == "Admin");
        GlobalConfig.currentUser = _admin;
        (_north, _unit) = _db.AddSiteAndUnit("North Clinic", "SN-1");
    }

    public void Dispose()
    {
        _db.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    private static User Account(int access) => new() { UserId = 900, Username = "other", AccessLevel = access };

    private static void Session(int unit, string status, int daysAgo, bool signed, string result = "Pass") => Db.Execute("""
        INSERT INTO TestSessions (UnitID, UnitType, TestDate, Status, OverallResult, SignedDate, SignedBy, SignedCredentials, Physicist)
        VALUES ($u, 'CT', $d, $s, $r, $signed, $by, $cred, 'A. Example')
        """, ("$u", unit), ("$d", Today.AddDays(-daysAgo).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)), ("$s", status), ("$r", result),
        ("$signed", signed ? Today.AddDays(-daysAgo).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : null), ("$by", signed ? "A. Example" : null), ("$cred", signed ? "DABR" : null));

    private Units AddUnit(int siteId, string serial, string room = "2")
    {
        Assert.True(EquipmentManager.AddUnit(new Units { SiteID = siteId, Modality = Modalities.CT, Make = "GE", Model = "Revolution", SerialNumber = serial, Room = room }));
        return EquipmentManager.GetUnits().Single(u => u.SerialNumber == serial);
    }

    private static void Tested(int unitId, int daysAgo) =>
        Db.Execute("UPDATE Units SET LastTested = $d WHERE ID = $id", ("$d", Today.AddDays(-daysAgo).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)), ("$id", unitId));

    // ------------------------------------------------------------------ Q31

    [Fact]
    public void A_health_system_shows_each_site_and_never_rounds_up_to_a_hundred()
    {
        var (south, southUnit) = _db.AddSiteAndUnit("South Hospital", "SN-2");
        _db.AddSiteAndUnit("Elsewhere", "SN-3");
        var overdue = AddUnit(_north.SiteID!.Value, "SN-4");
        Tested(_unit.id!.Value, 10);
        Tested(southUnit.id!.Value, 10);
        Tested(overdue.id!.Value, 900);

        var id = HealthSystems.Save(null, "Lakeside Health", null, [_north.SiteID!.Value, south.SiteID!.Value]);
        var read = Assert.Single(HealthSystemCompliance.ReadAll(Today));

        Assert.Equal(id, read.System.Id);
        Assert.Equal(new[] { "North Clinic", "South Hospital" }, read.Sites.Select(s => s.Name).Order());
        Assert.Equal(50, read.Sites.Single(s => s.Name == "North Clinic").Percent);
        Assert.Equal(100, read.Sites.Single(s => s.Name == "South Hospital").Percent);
        Assert.Equal((3, 2, 1, 66), (read.Scheduled, read.UpToDate, read.Overdue, read.Percent));
        Assert.Equal(99, HealthSystemCompliance.PercentOf(399, 400));
        Assert.Contains("South Hospital", HealthSystemCompliance.Csv(read));
        Assert.DoesNotContain("Elsewhere", HealthSystemCompliance.Csv(read));

        var summary = HealthSystemSummary.Read(id, AnnualPeriod.LastTwelveMonths(Today), DateTime.Now)!;
        Assert.Equal(2, summary.Sites.Count);
        Assert.Equal(3, summary.Total.Units);
        Assert.StartsWith("%PDF", Encoding.ASCII.GetString(summary.ToPdf(), 0, 4));

        HealthSystems.Delete(id);
        Assert.Empty(HealthSystems.All());
        Assert.All(EquipmentManager.GetSites(), s => Assert.Null(s.HealthSystemID));
    }

    [Fact]
    public void Only_staff_who_may_edit_group_sites_and_a_client_reads_no_health_system()
    {
        var id = HealthSystems.Save(null, "Lakeside Health", null, [_north.SiteID!.Value]);
        foreach (var access in new[] { AccessLevels.Client, AccessLevels.Trainee })
        {
            GlobalConfig.currentUser = Account(access);
            Assert.ThrowsAny<Exception>(() => HealthSystems.Save(id, "Mine", null, []));
            Assert.ThrowsAny<Exception>(() => HealthSystems.Delete(id));
        }

        GlobalConfig.currentUser = Account(AccessLevels.Client);
        Assert.Empty(HealthSystems.All());
        Assert.ThrowsAny<Exception>(() => HealthSystemCompliance.ReadAll(Today));
    }

    // ------------------------------------------------------------------ Q70

    [Fact]
    public void A_site_tag_reaches_its_units_the_search_the_filters_and_not_a_client()
    {
        var (south, _) = _db.AddSiteAndUnit("South Hospital", "SN-2");
        SiteUnitTags.Save(SiteUnitTags.SiteEntity, _north.SiteID!.Value, [new TagDefinition("Rural", StatusBadgeCellTone)]);
        SiteUnitTags.Save(SiteUnitTags.UnitEntity, _unit.id!.Value, [new TagDefinition("Mobile", "Accent")]);

        var index = TagIndex.Read();
        Assert.Equal(new[] { "Mobile", "Rural" }, index.OfUnit(_unit.id, _north.SiteID).Order());
        Assert.Equal(new[] { "Rural" }, index.OfSite(_north.SiteID));
        Assert.Contains(AuditTrail.For("Site", _north.SiteID!.Value.ToString(CultureInfo.InvariantCulture)), e => (e.NewValue ?? "").Contains("Rural", StringComparison.Ordinal));

        var hits = GlobalSearch.Find("rural");
        Assert.Contains(hits, h => h.Kind == SearchHit.Site && h.SiteId == _north.SiteID);
        Assert.Contains(hits, h => h.Kind == SearchHit.Unit && h.UnitId == _unit.id);
        Assert.DoesNotContain(hits, h => h.SiteId == south.SiteID);

        var bar = new FilterBarState();
        var chip = new TagFilter(bar);
        chip.Refresh();
        Assert.Equal(new[] { "Mobile", "Rural" }, bar.Chip(TagFilter.Key)!.Options.Order());
        bar.Chip(TagFilter.Key)!.Value = "Rural";
        Assert.True(chip.Keep(bar.Query, _north.SiteID, _unit.id));
        Assert.False(chip.Keep(bar.Query, south.SiteID, null));

        Assert.DoesNotContain(SiteUnitTags.SettingKey, Olympus.Sync.Contracts.AppSettingScope.ClientKeys);
        GlobalConfig.currentUser = Account(AccessLevels.Client);
        Assert.Empty(TagIndex.Read().Names);
        Assert.ThrowsAny<Exception>(() => SiteUnitTags.Save(SiteUnitTags.SiteEntity, _north.SiteID!.Value, []));
    }

    private const string StatusBadgeCellTone = "Pass";

    [Fact]
    public void Deleting_a_unit_removes_its_tags()
    {
        SiteUnitTags.Save(SiteUnitTags.UnitEntity, _unit.id!.Value, [new TagDefinition("Mobile", "Accent")]);
        EquipmentManager.DeleteUnit(_unit.id);
        Assert.Empty(TagIndex.Read().Names);
    }

    // ------------------------------------------------------------------ Q26

    [Fact]
    public void A_survey_label_comes_from_the_last_signed_test_only()
    {
        var id = _unit.id!.Value;
        var neverSigned = AddUnit(_north.SiteID!.Value, "SN-5");
        Session(id, TestSession.Complete, 40, signed: true);
        Session(id, TestSession.Complete, 5, signed: false, result: "Fail");
        Session(id, TestSession.Draft, 1, signed: false);
        Session(neverSigned.id!.Value, TestSession.Complete, 3, signed: false);

        var read = SurveyLabels.Read([_unit, neverSigned]);

        var label = read[0].Label!;
        Assert.Equal(Today.AddDays(-40), label.Tested);
        Assert.Equal("Pass", label.Result);
        Assert.Equal("A. Example, DABR", label.Physicist);
        Assert.Equal(Today.AddDays(-40).AddMonths(12), label.NextDue);
        Assert.Contains("not signed", read[0].Remark);
        Assert.Null(read[1].Label);
        Assert.Contains("not signed", read[1].Remark);
    }

    [Fact]
    public void Every_label_stock_fits_its_page_and_prints_one_page_per_sheet()
    {
        var label = new SurveyLabel(1, "olympus:unit:0123456789abcdef0123456789abcdef", "A Manufacturer With A Long Name Somatom Definition Edge Plus", "Saint Example Regional Medical Center, North Campus · Room 1.204B",
            Today, "Pass", Today.AddYears(1), "Alexandria Example-Lastname, PhD, DABR");
        foreach (var stock in LabelStock.All.Where(s => !s.IsRoll))
        {
            var (x, y) = stock.PlaceOf(stock.PerPage - 1);
            Assert.True(x + stock.Width <= stock.PageWidth && y + stock.Height <= stock.PageHeight, stock.Name + " runs off the sheet");
            Assert.True(stock.StepX >= stock.Width - 0.01f && stock.StepY >= stock.Height - 0.01f, stock.Name + " labels overlap");
        }

        foreach (var stock in LabelStock.All)
        {
            var pdf = LabelSheetService.GenerateSurveyPdf([label, label, label], stock, first: stock.PerPage);
            // From the last free label on: one on the first sheet, two on the next. A roll has one page per label.
            Assert.Equal(stock.IsRoll ? 3 : 2, PdfPages(pdf));
        }
    }

    private static int PdfPages(byte[] pdf) => Olympus_2.Services.PdfDrawingImporter.PageCount(pdf);

    [AvaloniaFact]
    public async Task Printing_a_visit_ticks_the_units_signed_that_day_and_remembers_the_stock()
    {
        var other = AddUnit(_north.SiteID!.Value, "SN-5");
        Session(_unit.id!.Value, TestSession.Complete, 0, signed: true);
        Session(other.id!.Value, TestSession.Complete, 30, signed: true);
        var store = new LabelStockStore(() => Path.Combine(_folder, "label-stock.json"));
        var vm = new SurveyLabelsViewModel(new DialogManager(), "North Clinic", SurveyLabels.Read([_unit, other]), Today, store);

        Assert.Equal(new[] { true, false }, vm.Rows.Select(r => r.IsTicked));
        Assert.Equal("Print 1 Label for This Visit", vm.PrintText);
        byte[]? saved = null;
        string? opened = null;
        vm.Save = async (_, name, make) => { saved = await make(); return name; };
        vm.OpenPdf = (_, path) => { opened = path; return Task.CompletedTask; };
        vm.Stock = LabelStock.Find("DK1209");
        await vm.PrintCommand.ExecuteAsync(null);

        Assert.Equal(1, PdfPages(saved!));
        Assert.Contains("Survey labels", opened);
        Assert.Equal("DK1209", new SurveyLabelsViewModel(new DialogManager(), "North Clinic", [], null, store).Stock.Key);
    }

    // ------------------------------------------------------------------ Q27

    private UnitInventoryStore Store() => new(() => Path.Combine(_folder, "unit-inventory.json"));

    [AvaloniaFact]
    public void The_register_changes_only_when_the_inventory_is_finished()
    {
        var gone = AddUnit(_north.SiteID!.Value, "SN-5", "5");
        var here = AddUnit(_north.SiteID!.Value, "SN-6", "6");
        var (south, portable) = _db.AddSiteAndUnit("South Hospital", "SN-9");
        Session(gone.id!.Value, TestSession.Complete, 30, signed: true);
        UnitInventoryResult? result = null;
        var vm = new UnitInventoryViewModel(new DialogManager(), _north, Today, r => result = r, Store());
        UnitInventoryRow Row(Units unit) => vm.Rows.Single(r => r.Unit.id == unit.id);

        Assert.Equal("0 of 3", vm.ProgressText);
        Row(_unit).IsMoved = true;
        vm.FinishCommand.Execute(null);
        Assert.Contains("Enter the room", vm.ValidationMessage);
        Row(_unit).Room = "12";
        Row(gone).IsGone = true;
        Assert.Equal("2 of 3", vm.ProgressText);

        vm.StartAddingCommand.Execute(null);
        (vm.NewSerial, vm.NewModality, vm.NewMake, vm.NewModel, vm.NewRoom) = ("SN-NEW", Modalities.CT, "Canon", "Aquilion", "14");
        vm.AddFoundCommand.Execute(null);
        vm.StartAddingCommand.Execute(null);
        (vm.NewSerial, vm.NewRoom) = ("sn-9", "15");
        vm.AddFoundCommand.Execute(null);
        Assert.Equal(2, vm.Found.Count);
        Assert.Contains("Moves here from South Hospital", vm.Found[1].Detail);
        vm.StartAddingCommand.Execute(null);
        vm.NewSerial = "SN-6";
        vm.AddFoundCommand.Execute(null);
        Assert.Contains("in the list above", vm.AddMessage);
        vm.StopAddingCommand.Execute(null);

        // Nothing is written yet, and a visit that is closed and opened again goes on here.
        Assert.Equal(_unit.Room, EquipmentManager.GetUnit(_unit.id!.Value)!.Room);
        Assert.False(EquipmentManager.GetUnit(gone.id!.Value)!.IsRetired);
        Assert.Equal("2 of 3", new UnitInventoryViewModel(new DialogManager(), _north, Today, _ => { }, Store()).ProgressText);

        vm.FinishCommand.Execute(null);

        Assert.Null(vm.ValidationMessage);
        Assert.Equal("1 moved, 1 gone, 2 new", result!.Text);
        Assert.Equal("12", EquipmentManager.GetUnit(_unit.id!.Value)!.Room);
        Assert.Equal("6", EquipmentManager.GetUnit(here.id!.Value)!.Room);
        var retired = EquipmentManager.GetUnit(gone.id!.Value)!;
        Assert.True(retired.IsRetired);
        Assert.Equal(Today, retired.RetiredDate);
        Assert.True(TestManager.GetSessions(gone.id!.Value).Single().IsSigned);
        Assert.Equal(_north.SiteID, EquipmentManager.GetUnit(portable.id!.Value)!.SiteID);
        Assert.Equal("14", EquipmentManager.GetUnits().Single(u => u.SerialNumber == "SN-NEW").Room);
        Assert.Contains(AuditTrail.For("Site", _north.SiteID!.Value.ToString(CultureInfo.InvariantCulture)), e => e.Field == "UnitInventory");
        Assert.Null(Store().Find(_admin.UserId!.Value, _north.SiteID!.Value, Today));
        Assert.NotNull(south);
    }

    [Fact]
    public void An_inventory_that_fails_changes_nothing_and_a_client_or_trainee_cannot_finish_one()
    {
        var answers = new[] { new UnitInventoryAnswer { UnitId = _unit.id!.Value, Found = UnitFound.Moved, Room = "77" } };
        var clash = new[] { new FoundUnit { Modality = Modalities.CT, SerialNumber = "SN-1" } };
        Assert.Throws<InvalidOperationException>(() => UnitInventory.Finish(_north.SiteID!.Value, Today, answers, clash));
        Assert.Equal(_unit.Room, EquipmentManager.GetUnit(_unit.id!.Value)!.Room);

        foreach (var access in new[] { AccessLevels.Client, AccessLevels.Trainee })
        {
            GlobalConfig.currentUser = Account(access);
            Assert.ThrowsAny<Exception>(() => UnitInventory.Finish(_north.SiteID!.Value, Today, answers, []));
        }
    }
}
