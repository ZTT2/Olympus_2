using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Integration.StoredBytes;

/// <summary>
/// WP-62 characterisation: the unit report and client site writes in ClientAccess.cs store the same bytes after the move
/// to the Db helpers, and the reads give the same values. The expected text was recorded on the code before the move.
/// </summary>
public class UnitReportStoredBytesTests
{
    /// <summary>Recorded on the code before WP-62 (the old write path).</summary>
    private const string AddingAReportStored = """
        -- UnitReports
        ID=integer:1
        UnitID=integer:1
        Title=text:'Annual survey 2026'
        ReportType=text:'Annual survey'
        ReportDate=text:'2026-02-03'
        FilePath=text:'xxxxxxxxxxxxxx_xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx.xxx'
        Notes=null:NULL
        AddedBy=text:'Tester'
        AddedDate=text:'9999-99-99T99:99:99.9999999Z'
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- ClientSites
        UserID=integer:2
        SiteID=integer:1
        -- AuditLog
        ID=integer:3
        At=text:'9999-99-99T99:99:99.9999999Z'
        UserName=text:'(not signed in)'
        Entity=text:'UnitReport'
        EntityID=text:'1'
        Action=text:'Created'
        Field=text:'Title'
        OldValue=null:NULL
        NewValue=text:'Annual survey 2026'
        EntityUid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Hash=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'

        """;

    [Fact]
    public void Adding_a_report_and_assigning_sites_store_the_same_bytes_and_read_back()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var file = Path.Combine(TestEnvironment.Root, $"wp62_{Guid.NewGuid():N}.pdf");
        File.WriteAllBytes(file, [37, 80, 68, 70]);
        var report = new UnitReport
        {
            UnitID = unit.id, Title = " Annual survey 2026 ", ReportType = "Annual survey", ReportDate = new DateTime(2026, 2, 3, 15, 0, 0),
            Notes = "  ", AddedBy = "Tester"
        };
        var id = UnitReportManager.AddReport(report, file);
        var client = TestUsers.AddAccount("wp62.client", AccessLevels.Client);
        ClientAccess.SetSites(client.UserId, [site.SiteID!.Value]);

        StoredRows.Same(AddingAReportStored, StoredRows.Dump("UnitReports", $"ID = {id}", clock: ["AddedDate"], opaque: ["FilePath"])
                            + StoredRows.Dump("ClientSites", $"UserID = {client.UserId}")
                            + StoredRows.Audit("UnitReport", id));

        var read = Assert.Single(UnitReportManager.GetReports(unit.id));
        Assert.Equal((id, "Annual survey 2026", new DateTime(2026, 2, 3), (string?)null, "Tester"), (read.Id!.Value, read.Title, read.ReportDate!.Value, read.Notes, read.AddedBy));
        Assert.Equal(report.AddedDate, read.AddedDate);
        Assert.Equal([site.SiteID!.Value], ClientAccess.GetSiteIds(client.UserId));
        Assert.Equal(1, ClientAccess.CountSitesByUser()[client.UserId!.Value]);
        Assert.StartsWith($"Reports/{unit.id}/wp62_", read.FilePath);   // masked above: the file name is new each run
        UnitReportManager.DeleteReport(report);
    }
}
