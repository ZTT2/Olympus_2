using System.Runtime.CompilerServices;
using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Qc;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// QC-08 and DQC-03: Record (and Mark Reviewed) write off the UI thread and read only the unit written to again. The page
/// keeps its unit and check rows (so the value box keeps the focus) and updates their counts, the totals and the grid.
/// </summary>
public class QcRecordInPlaceTests
{
    private static void SignIn(int level) =>
        GlobalConfig.currentUser = new User { UserId = 95, Username = "phys.inplace", FirstName = "Pat", AccessLevel = level };

    private static int AddCheck(int unitId, string name, double? low = null, double? high = null) =>
        QualityControl.AddCheck(new QcCheck
        {
            UnitId = unitId, Name = name, Frequency = QcCheck.Daily, CreatedDate = DateTime.Today /* added today: no earlier day is missed (missed wins over due) */, LowLimit = low, HighLimit = high,
            WorkingDays = QcWorkingDays.EveryDay
        });

    private static int AddUnit(Sites site, string serial, string room)
    {
        EquipmentManager.AddUnit(new Units
        {
            SiteID = site.SiteID, Modality = Modalities.CT, Make = "GE", Model = "Revolution", SerialNumber = serial, Room = room,
            Department = "Radiology"
        });
        return EquipmentManager.GetUnits().Single(u => u.SerialNumber == serial).id!.Value;
    }

    private static int Statements(Action action)
    {
        var count = new StrongBox<int>();
        Db.TestStatementCount.Value = count;
        try { action(); }
        finally { Db.TestStatementCount.Value = null; }
        return count.Value;
    }

    [AvaloniaFact]
    public void Record_keeps_the_rows_and_updates_the_unit_in_place()
    {
        using var db = TestDatabase.Create();
        try
        {
            SignIn(AccessLevels.Physicist);
            var (site, unit) = db.AddSiteAndUnit();
            var unitId = unit.id!.Value;
            AddCheck(unitId, "Water CT number", -7, 7);
            AddCheck(unitId, "Noise", 0, 10);
            var page = new QualityControlViewModel();
            page.SelectedSite = page.Sites.Single(s => s.SiteID == site.SiteID);

            var unitRow = page.SelectedUnit!;
            var checkRow = page.SelectedCheck!;
            var due = page.SiteDue;
            Assert.True(checkRow.IsDue);

            checkRow.Value = "2";
            checkRow.RecordCommand.Execute(null);

            Assert.Same(unitRow, page.SelectedUnit);
            Assert.Same(checkRow, page.SelectedCheck);
            Assert.True(checkRow.IsDone);
            Assert.Null(checkRow.Value);
            Assert.Equal(due - 1, page.SiteDue);
            Assert.Equal(due - 1, unitRow.Due);
            Assert.Contains(page.GridUnits.Single(u => u.Unit.Unit.id == unitId).Rows.Single(r => r.CheckId == checkRow.Check.Id).Cells,
                c => c.Day == DateTime.Today && c.Mark == QcMark.Pass);
            Assert.Single(page.History);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Record_reads_one_unit_whatever_the_number_of_units_at_the_site()
    {
        using var db = TestDatabase.Create();
        try
        {
            SignIn(AccessLevels.Physicist);
            var (site, unit) = db.AddSiteAndUnit();
            AddCheck(unit.id!.Value, "Water CT number", -7, 7);
            for (var i = 2; i <= 6; i++) AddCheck(AddUnit(site, $"SN-IP-{i}", $"{i}"), "Water CT number", -7, 7);
            var (solo, soloUnit) = db.AddSiteAndUnit("Solo Clinic", "SN-SOLO");
            AddCheck(soloUnit.id!.Value, "Water CT number", -7, 7);
            var page = new QualityControlViewModel();
            page.SelectedSite = page.Sites.Single(s => s.SiteID == site.SiteID);
            page.SelectedUnit = page.Units.Single(u => u.Unit.id == unit.id);
            var row = page.SelectedCheck!;

            var siteRead = Statements(() => QualityControlViewModel.ReadUnits(site.SiteID!.Value, DateTime.Today));
            var unitRead = Statements(() => QualityControlViewModel.ReadUnit(unit, DateTime.Today));
            Assert.True(unitRead < siteRead, $"one unit {unitRead}, the site {siteRead}");

            row.Value = "1";
            var record = Statements(() => row.RecordCommand.Execute(null));
            Assert.True(row.IsDone);

            // The same Record at a site with one unit takes as many statements: nothing in it grows with the site's units.
            page.SelectedSite = page.Sites.Single(s => s.SiteID == solo.SiteID);
            page.SelectedUnit = page.Units.Single(u => u.Unit.id == soloUnit.id);
            var soloRow = page.SelectedCheck!;
            soloRow.Value = "1";
            var soloRecord = Statements(() => soloRow.RecordCommand.Execute(null));
            Assert.True(soloRow.IsDone);
            Assert.True(record == soloRecord, $"Record took {record} statements at a site of six units, {soloRecord} at a site of one");
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void An_out_of_limit_value_turns_the_unit_and_the_band_total_in_place()
    {
        using var db = TestDatabase.Create();
        try
        {
            SignIn(AccessLevels.Physicist);
            var (site, unit) = db.AddSiteAndUnit();
            AddCheck(unit.id!.Value, "Water CT number", -7, 7);
            var page = new QualityControlViewModel();
            page.SelectedSite = page.Sites.Single(s => s.SiteID == site.SiteID);
            var unitRow = page.SelectedUnit!;
            var row = page.SelectedCheck!;

            row.Value = "12";
            Assert.Equal("Fail", row.LiveResult);
            row.RecordCommand.Execute(null);

            Assert.True(row.IsDoneOutOfLimit);
            Assert.Equal(1, unitRow.Failed);
            Assert.Equal(1, page.SiteFailed);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Fact]
    public void The_live_result_follows_the_typed_value()
    {
        var judged = new QcCheck { Name = "CT number", LowLimit = -7, HighLimit = 7 };
        var logged = new QcCheck { Name = "Artifacts" };
        Assert.Null(QcWords.LiveResult(judged, ""));
        Assert.Null(QcWords.LiveResult(judged, "abc"));
        Assert.Equal("Pass", QcWords.LiveResult(judged, "3"));
        Assert.Equal("Fail", QcWords.LiveResult(judged, "8"));
        Assert.Equal("Logged", QcWords.LiveResult(logged, "1"));
        Assert.Equal(Olympus_2.Controls.StatusBadgeCell.Bad, QcWords.LiveTone(judged, "-9"));
    }
}
