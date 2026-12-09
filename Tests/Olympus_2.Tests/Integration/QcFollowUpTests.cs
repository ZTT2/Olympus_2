using System;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Qc;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Integration;

/// <summary>QC-05: Log follow-up from an out-of-range QC value opens one follow-up linked to the record, listed with its unit.</summary>
public class QcFollowUpTests
{
    private static (int UnitId, int Fail, int Pass) Seed(TestDatabase db)
    {
        var (_, unit) = db.AddSiteAndUnit();
        var u = unit.id!.Value;
        var checkId = QualityControl.AddCheck(new QcCheck { UnitId = u, Name = "Water CT number", Frequency = QcCheck.Daily, LowLimit = -4, HighLimit = 4, Units = "HU" });
        var fail = QualityControl.Record(checkId, new DateTime(2026, 12, 8), 7.2, "Tech").Id;
        var pass = QualityControl.Record(checkId, new DateTime(2026, 12, 7), 1.0, "Tech").Id;
        return (u, fail, pass);
    }

    [Fact]
    public void Logging_a_follow_up_links_it_to_the_record_once_and_lists_it_with_the_unit()
    {
        using var db = TestDatabase.Create();
        var (unitId, fail, _) = Seed(db);

        var id = TestIssues.OpenForQcRecord(fail, new DateTime(2026, 12, 9));
        Assert.Equal(id, TestIssues.OpenForQcRecord(fail, new DateTime(2026, 12, 9)));   // once per record

        var issue = Assert.Single(TestIssues.Get(unitId));
        Assert.Equal(id, issue.Id);
        Assert.Equal(0, issue.SessionId);
        Assert.Equal(unitId, issue.UnitId);
        Assert.Equal("QC · Water CT number", issue.TestName);
        Assert.StartsWith(TestIssues.QcTestIdPrefix, issue.TestId);
        Assert.Equal(id, TestIssues.ForQcRecords(new[] { fail })[fail]);

        var source = TestIssues.QcSources(new[] { id })[id];
        Assert.Equal(fail, source.RecordId);
        Assert.Equal($"From QC: Water CT number {7.2.ToString("G", System.Globalization.CultureInfo.CurrentCulture)} HU on 2026-12-08", source.Text);
    }

    [Fact]
    public void A_value_inside_its_range_opens_no_follow_up()
    {
        using var db = TestDatabase.Create();
        var (unitId, _, pass) = Seed(db);
        Assert.Throws<InvalidOperationException>(() => TestIssues.OpenForQcRecord(pass, DateTime.Now));
        Assert.Empty(TestIssues.Get(unitId));
    }

    [Fact]
    public void The_follow_up_goes_with_its_unit()
    {
        using var db = TestDatabase.Create();
        var (unitId, fail, _) = Seed(db);
        TestIssues.OpenForQcRecord(fail, DateTime.Now);

        using (var connection = Db.Open())
        using (var transaction = Db.BeginWrite(connection))
        {
            QualityControl.DeleteForUnit(transaction, unitId);
            transaction.Commit();
        }

        Assert.Equal(0L, Db.Query("SELECT COUNT(*) FROM TestIssues WHERE QcRecordID IS NOT NULL", r => r.GetInt64(0)).Single());
    }
}
