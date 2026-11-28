using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Models.Qc;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Integration;

/// <summary>WP-50 sweep of review slice A04: the P3 findings that a test reproduced (dose reports, worksheet messages, QC writes, trend labels).</summary>
public class P3SweepA04Tests
{
    private static List<AuditEntry> For(string entity, int id) => AuditTrail.For(entity, id.ToString());

    [Fact]
    public void A04_04_saving_a_dose_report_that_no_longer_exists_writes_nothing()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var report = new DoseReport { SiteId = site.SiteID!.Value, PatientMrn = "MRN-1", ExamDate = new DateTime(2026, 3, 2), UnitIds = { unit.id!.Value } };
        var id = DoseReports.Save(report);
        Db.Execute($"DELETE FROM DoseReportUnits WHERE ReportID = {id}");
        Db.Execute($"DELETE FROM DoseReports WHERE ID = {id}");   // removed on another installation

        var refused = Assert.Throws<InvalidOperationException>(() => DoseReports.Save(report));

        Assert.Equal("That report no longer exists.", refused.Message);
        using var c = Db.Open();
        Assert.Equal(0L, Db.ScalarLong(c, "SELECT COUNT(*) FROM DoseReportUnits"));
    }

    [Fact]
    public void A04_07_a_worksheet_error_names_the_field_even_when_the_key_is_not_in_the_parameter_name()
    {
        var inputs = new Dictionary<string, string?>
        {
            ["output"] = "0.05", ["refDistance"] = "100", ["mas"] = "10", ["fsd"] = "0", ["bsf"] = "1.3"
        };

        var calc = DoseWorksheet.Calculate(DoseReport.Radiography, DoseWorksheet.RadiographOutput, inputs);

        Assert.StartsWith("Focus-to-skin distance: ", calc.Problem);
        inputs["fsd"] = "80";
        inputs["bsf"] = "0.5";
        Assert.StartsWith("Backscatter factor: ", DoseWorksheet.Calculate(DoseReport.Radiography, DoseWorksheet.RadiographOutput, inputs).Problem);
        inputs["bsf"] = "1.3";
        inputs["refDistance"] = "-1";
        Assert.StartsWith("Reference distance: ", DoseWorksheet.Calculate(DoseReport.Radiography, DoseWorksheet.RadiographOutput, inputs).Problem);
    }

    [Fact]
    public void A04_14_retiring_a_missing_or_retired_check_is_not_audited_and_a_retired_check_takes_no_record()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var checkId = QualityControl.AddCheck(new QcCheck { UnitId = unit.id!.Value, Name = "Daily output", Frequency = QcCheck.Daily });

        QualityControl.Retire(checkId);
        QualityControl.Retire(checkId);
        QualityControl.Retire(checkId + 100);

        Assert.Single(For("QcCheck", checkId), e => e.Field == "Active");
        Assert.Empty(For("QcCheck", checkId + 100));
        Assert.Throws<InvalidOperationException>(() => QualityControl.Record(checkId, DateTime.Today, 1.0, "Tech"));
    }

    [Fact]
    public void A04_14_a_value_cannot_be_recorded_for_a_future_date()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var checkId = QualityControl.AddCheck(new QcCheck { UnitId = unit.id!.Value, Name = "Daily output", Frequency = QcCheck.Daily });

        Assert.Throws<ArgumentException>(() => QualityControl.Record(checkId, DateTime.Today.AddDays(3), 1.0, "Tech"));
        Assert.NotNull(QualityControl.Record(checkId, DateTime.Today, 1.0, "Tech"));
    }

    [Fact]
    public void A04_15_trend_labels_of_a_narrow_range_are_all_different()
    {
        TestEnvironment.UseInvariantNumbers();
        QcRecord Rec(int day, double value) => new(day + 1, 1, 7, new DateTime(2026, 10, 1).AddDays(day), "Tech", value, QualityControl.Pass, null);

        foreach (var (low, high) in new[] { (0.012, 0.018), (0.40, 0.45), (5.0, 5.2) })
        {
            var scale = QcTrend.Scale(new[] { Rec(0, low), Rec(1, high) }, null, null)!;
            Assert.Equal(3, scale.Ticks.Select(scale.Format).Distinct().Count());
        }
    }
}
