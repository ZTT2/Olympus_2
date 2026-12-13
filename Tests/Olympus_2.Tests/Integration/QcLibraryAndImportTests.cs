using System;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Qc;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Integration;

/// <summary>QC.13 procedure cards, QC.06 checklist library with versions, QC.10 QC history import.</summary>
public class QcLibraryAndImportTests
{
    private static readonly DateTime Today = new(2026, 12, 10);

    // ------------------------------------------------------------------ QC.13

    [Fact]
    public void Procedure_steps_drop_numbers_and_bullets_and_blank_lines()
    {
        Assert.Equal(new[] { "Centre the phantom", "Axial 120 kV, 5 mm", "ROI 200 mm2 at centre" },
            QcProcedure.Steps("1. Centre the phantom\r\n\n2) Axial 120 kV, 5 mm\n - ROI 200 mm2 at centre\n"));
        Assert.Empty(QcProcedure.Steps("  "));
        Assert.Null(QcProcedure.Clean("\n \n"));
        Assert.Equal("a\nb", QcProcedure.Clean("\r\na\r\nb\r\n\r\n"));
        Assert.Throws<ArgumentException>(() => QcProcedure.Clean(new string('x', QcProcedure.MaxLength + 1)));
    }

    [Fact]
    public void A_check_keeps_its_procedure_and_the_change_is_audited()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var u = unit.id!.Value;
        var id = QualityControl.AddCheck(new QcCheck { UnitId = u, Name = "Water CT number", Procedure = "1. Centre\n2. Scan" });
        var check = Assert.Single(QualityControl.ChecksFor(u));
        Assert.Equal("1. Centre\n2. Scan", check.Procedure);
        Assert.Equal(2, check.ProcedureSteps.Count);

        check.Procedure = "Centre the phantom";
        QualityControl.UpdateCheck(check);
        Assert.Equal("Centre the phantom", QualityControl.ChecksFor(u).Single().Procedure);
        Assert.Contains(Olympus_2.Models.Audit.AuditTrail.For("QcCheck", id.ToString()), e => e.Field == "Procedure");
        Assert.Null(QcProcedure.Photo(id));
    }

    // ------------------------------------------------------------------ QC.06

    private static QcChecklistItem Item(string name, double? low = null, double? high = null) => new(QcCheck.Daily, name, low, high, "HU");

    [Fact]
    public void A_checklist_saves_a_new_version_only_when_its_checks_change()
    {
        using var db = TestDatabase.Create();
        var id = QcChecklistLibrary.Create("CT daily", "CT", [Item("Water CT number", -7, 7), Item("Noise")], Today);
        var list = Assert.Single(QcChecklistLibrary.List());
        Assert.Equal(1, list.CurrentVersionNumber);
        Assert.Equal(2, list.ItemCount);

        Assert.Null(QcChecklistLibrary.SaveVersion(id, "CT daily QC", "CT", [Item("Water CT number", -7, 7), Item("Noise")], null, Today));
        Assert.Equal("CT daily QC", QcChecklistLibrary.List().Single().Name);
        Assert.Equal(2, QcChecklistLibrary.SaveVersion(id, "CT daily QC", "CT", [Item("Water CT number", -4, 4), Item("Noise")], "Tighter", Today));

        var versions = QcChecklistLibrary.Versions(id);
        Assert.Equal(new[] { 2, 1 }, versions.Select(v => v.VersionNumber));
        Assert.Equal(QcChecklistLibrary.Published, versions[0].State);
        Assert.Equal(QcChecklistLibrary.Retired, versions[1].State);
        Assert.Equal("Tighter", versions[0].ChangeNote);
        Assert.Throws<ArgumentException>(() => QcChecklistLibrary.Create(" ", null, [Item("A")], Today));
        Assert.Throws<ArgumentException>(() => QcChecklistLibrary.Create("Twice", null, [Item("A"), Item("a")], Today));
    }

    [Fact]
    public void Applying_a_version_updates_same_name_checks_in_place_and_lists_units_on_an_old_version()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var u = unit.id!.Value;
        var ownId = QualityControl.AddCheck(new QcCheck { UnitId = u, Name = "water ct number", LowLimit = -10, HighLimit = 10 });
        QualityControl.Record(ownId, Today, 1, "Tech");

        var listId = QcChecklistLibrary.Create("CT daily", "CT", [Item("Water CT number", -7, 7), Item("Noise")], Today);
        var v1 = QcChecklistLibrary.List().Single().CurrentVersionId!.Value;
        var plan = QcChecklistLibrary.PlanFor(v1, u);
        Assert.Single(plan.Add);
        Assert.Single(plan.Update);
        Assert.Empty(plan.Retire);
        Assert.Equal(2, QcChecklistLibrary.Apply(plan, Today));

        var checks = QualityControl.ChecksFor(u);
        var water = checks.Single(c => c.Id == ownId);   // updated in place: its history stays one trend
        Assert.Equal((-7.0, 7.0), (water.LowLimit!.Value, water.HighLimit!.Value));
        Assert.All(checks, c => Assert.Equal(v1, c.ChecklistVersionId));
        Assert.Single(QualityControl.History(ownId));
        Assert.True(QcChecklistLibrary.PlanFor(v1, u).IsEmpty);
        Assert.Empty(QcChecklistLibrary.Uses(oldOnly: true));

        // Version 2 drops Noise: the unit runs an old version until it is updated, then Noise is retired.
        QcChecklistLibrary.SaveVersion(listId, "CT daily", "CT", [Item("Water CT number", -7, 7)], "Noise dropped", Today);
        var old = Assert.Single(QcChecklistLibrary.Uses(oldOnly: true));
        Assert.Equal((1, 2), (old.VersionNumber, old.CurrentVersionNumber));
        var v2 = QcChecklistLibrary.List().Single().CurrentVersionId!.Value;
        var update = QcChecklistLibrary.PlanFor(v2, u);
        Assert.Equal("Noise", Assert.Single(update.Retire).Name);
        QcChecklistLibrary.Apply(update, Today);
        Assert.Equal(ownId, Assert.Single(QualityControl.ChecksFor(u)).Id);
        Assert.Empty(QcChecklistLibrary.Uses(oldOnly: true));
    }

    // ------------------------------------------------------------------ QC.10

    [Fact]
    public void A_qc_log_is_mapped_checked_and_imported_once()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var u = unit.id!.Value;
        var waterId = QualityControl.AddCheck(new QcCheck { UnitId = u, Name = "Water CT number", LowLimit = -7, HighLimit = 7 });
        var table = CsvReader.Read("""
                                   Date,Test,Result,Tech
                                   2020-01-06,Water CT number,1.5,JL
                                   2020-01-07,water ct number,9,JL
                                   2020-01-07,Water CT number,9,JL
                                   2020-01-08,Uniformity,3,JL
                                   2030-01-01,Water CT number,1,JL
                                   2020-01-09,Water CT number,abc,JL
                                   """);
        var mapping = QcHistoryImport.GuessMapping(table.Headers);
        Assert.Equal(new[] { QcHistoryField.Date, QcHistoryField.Check, QcHistoryField.Value, QcHistoryField.PerformedBy }, mapping);
        Assert.Null(QcHistoryImport.MappingProblem(mapping));
        Assert.NotNull(QcHistoryImport.MappingProblem([QcHistoryField.Check, QcHistoryField.Value]));

        var (checks, stored) = QcHistoryImport.ReadUnit(u);
        var plan = QcHistoryImport.Plan(u, table, mapping, checks, stored, addMissingChecks: false, Today);
        Assert.Equal(2, plan.Ready.Count);
        Assert.Equal(4, plan.Skipped);   // twice in the file, unknown check, future date, not a number
        Assert.Equal(QualityControl.Fail, plan.Ready[1].Status);
        Assert.Equal("2020-01-06 to 2020-01-07", plan.Span);

        var withNew = QcHistoryImport.Plan(u, table, mapping, checks, stored, addMissingChecks: true, Today);
        Assert.Equal("Uniformity", Assert.Single(withNew.NewChecks));
        Assert.Equal(3, QcHistoryImport.Import(withNew, "log.csv", Today, "Dr Who"));
        Assert.Equal(2, QualityControl.History(waterId).Count);

        // Every imported record carries the import marker; a record entered in Olympus has none.
        var markers = Db.Query("SELECT ImportedDate, ImportedBy FROM QcRecords WHERE UnitID = $u", r => (r.Date(0), r.Str(1)), ("$u", u));
        Assert.Equal(3, markers.Count);
        Assert.All(markers, m => Assert.Equal((Today, "Dr Who"), (m.Item1.GetValueOrDefault().Date, m.Item2)));
        Assert.Equal("JL", QualityControl.History(waterId)[0].PerformedBy);
        Assert.Equal(2, QualityControl.ChecksFor(u).Count);

        // A second import of the same file adds nothing.
        var (checks2, stored2) = QcHistoryImport.ReadUnit(u);
        Assert.Empty(QcHistoryImport.Plan(u, table, mapping, checks2, stored2, addMissingChecks: true, Today).Ready);
    }

    // ------------------------------------------------------------------ QC.15

    [Fact]
    public void A_test_finds_its_qc_twin_and_the_trend_of_the_year_before_it()
    {
        Assert.Equal("water", QcTwins.GroupOf("CT number accuracy (water)"));
        Assert.Equal("uniformity", QcTwins.GroupOf("Uniformity (water)"));
        Assert.Equal("noise", QcTwins.GroupOf("Water phantom: noise (SD)"));
        Assert.Null(QcTwins.GroupOf("kVp accuracy"));
        Assert.Equal(new[] { 1.5, 3.5 }, QcTwins.Thin([1, 2, 3, 4], 2));

        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var u = unit.id!.Value;
        var water = QualityControl.AddCheck(new QcCheck { UnitId = u, Name = "Water phantom: mean CT number", LowLimit = -7, HighLimit = 7, Units = "HU" });
        QualityControl.AddCheck(new QcCheck { UnitId = u, Name = "Water phantom: noise (SD)" });
        foreach (var (day, value) in new[] { (Today.AddMonths(-13), 50.0), (Today.AddDays(-30), 1.0), (Today.AddDays(-20), 2.0), (Today.AddDays(-10), 9.0) })
            QualityControl.Record(water, day, value, "Tech");

        var twins = QcTwins.For(u, [("ctWater", "CT number of water"), ("kvp", "kVp accuracy"), ("noise", "Noise")], Today);
        var trend = Assert.Single(twins).Value;
        Assert.Equal("ctWater", twins.Keys.Single());   // noise has no values, kVp no twin
        Assert.Equal(new[] { 1.0, 2.0, 9.0 }, trend.Values);   // the value of 13 months ago is left out
        Assert.Equal(1, trend.FailCount);
        Assert.Contains("1 out of limit", trend.Text);
    }
}
