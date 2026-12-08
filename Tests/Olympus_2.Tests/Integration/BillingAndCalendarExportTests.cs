using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Integration;

/// <summary>Billing Export (the query and its CSV) and Export to Calendar read from a database.</summary>
public class BillingAndCalendarExportTests
{
    private static TestSession Retest(Units unit, DateTime date, int original)
    {
        var session = new TestSession
        {
            UnitId = unit.id!.Value, UnitType = "Radiographic", ProtocolName = "Retest protocol", TestDate = date, TestType = "Post-repair",
            Physicist = "Retester", Status = TestSession.Complete, RetestOfSessionId = original
        };
        TestManager.SaveSession(session);
        return session;
    }

    [Fact]
    public void Billing_rows_are_the_complete_sessions_tested_in_the_months_signed_only_by_default()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit("Billing Hospital", "SN-B");
        var signed = TestingTestData.CompleteSession(unit, new DateTime(2026, 10, 3)).Id!.Value;
        TestManager.Sign(signed, "Tester", "PhD", new DateTime(2026, 10, 5));
        var retest = Retest(unit, new DateTime(2026, 11, 20), signed).Id!.Value;
        TestManager.Sign(retest, "Retester", "MS", new DateTime(2026, 11, 21));
        TestingTestData.CompleteSession(unit, new DateTime(2026, 11, 2));                                  // not signed
        TestingTestData.CompleteSession(unit, new DateTime(2026, 11, 3), status: TestSession.Draft);       // a draft: never billed
        TestingTestData.CompleteSession(unit, new DateTime(2026, 9, 30));                                  // before the range
        TestingTestData.CompleteSession(unit, new DateTime(2026, 12, 1));                                  // after the range

        var signedOnly = BillingRecords.Read(new DateTime(2026, 10, 1), new DateTime(2026, 11, 1), signedOnly: true);
        var all = BillingRecords.Read(new DateTime(2026, 10, 15), new DateTime(2026, 11, 30), signedOnly: false);

        Assert.Equal(2, signedOnly.Count);
        var first = signedOnly[0];
        Assert.Equal("Billing Hospital", first.Site);
        Assert.Equal("Siemens Ysio (S/N SN-B)", first.Unit);
        Assert.Equal(unit.Modality, first.Modality);
        Assert.Equal("Annual survey", first.TestType);
        Assert.Equal(new DateTime(2026, 10, 3), first.TestDate);
        Assert.Equal(new DateTime(2026, 10, 5), first.SignedDate?.Date);
        Assert.Equal("Tester", first.Physicist);
        Assert.False(first.IsRetest);
        Assert.True(signedOnly[1].IsRetest);

        Assert.Equal(3, all.Count);   // October and November, signed or not, no draft
        Assert.Contains(all, r => r.SignedDate is null);
        Assert.Empty(BillingRecords.Read(new DateTime(2026, 11, 1), new DateTime(2026, 10, 1), signedOnly: false));   // backwards
        Assert.Equal(site.Name, all[0].Site);
    }

    [Fact]
    public void The_billing_csv_lists_each_session_then_counts_per_month_site_and_modality()
    {
        var rows = new[]
        {
            new BillingRow("B Site", "Ysio, left", "X-Ray", "Annual survey", "X-Ray (Room)", new DateTime(2026, 10, 3), new DateTime(2026, 10, 5), "=Tester", false),
            new BillingRow("A Site", "Unit 2", "CT", "Annual survey", null, new DateTime(2026, 10, 9), null, "Pat", true),
            new BillingRow("A Site", "Unit 3", "CT", "Acceptance test", null, new DateTime(2026, 10, 20), null, "Pat", false),
            new BillingRow("A Site", "Unit 3", "CT", "Annual survey", null, new DateTime(2026, 11, 2), null, "Pat", false),
        };

        var csv = BillingCsv.Build(rows);
        var lines = csv.Split(Environment.NewLine);

        Assert.Equal(string.Join(",", BillingCsv.Headers), lines[0]);
        Assert.Equal("B Site,\"Ysio, left\",X-Ray,Annual survey,X-Ray (Room),2026-10-03,2026-10-05,'=Tester,No", lines[1]);
        Assert.Equal("A Site,Unit 2,CT,Annual survey,,2026-10-09,,Pat,Yes", lines[2]);
        Assert.Equal("", lines[5]);
        Assert.Equal("\"" + BillingCsv.SummaryTitle + "\"", lines[6]);   // its commas quote it
        Assert.Equal(string.Join(",", BillingCsv.SummaryHeaders), lines[7]);
        Assert.Equal("2026-10,A Site,CT,2", lines[8]);
        Assert.Equal("2026-10,B Site,X-Ray,1", lines[9]);
        Assert.Equal("2026-11,A Site,CT,1", lines[10]);

        var bytes = BillingCsv.Bytes(csv);
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes.Take(3));
        Assert.Equal("Billing 2026-10 to 2026-11.csv", BillingCsv.FileName(new DateTime(2026, 10, 1), new DateTime(2026, 11, 1)));
        Assert.Equal("Billing 2026-10.csv", BillingCsv.FileName(new DateTime(2026, 10, 1), new DateTime(2026, 10, 1)));
    }

    [Fact]
    public void The_calendar_file_holds_the_viewers_tasks_and_the_due_dates_of_units_without_a_task()
    {
        var (db, site, unit) = TestUsers.Setup();
        using (db)
        {
            CalendarTaskRepository.EnsureTables();
            var admin = GlobalConfig.currentUser!;
            var today = DateTime.Today;
            var id = CalendarTaskRepository.SaveTask(new CalendarTask
            {
                Name = "Survey; room 3", StartAt = today.AddDays(3).AddHours(9), EndAt = today.AddDays(3).AddHours(10), IsScheduled = true,
                AssignedUserId = admin.UserId!.Value, SiteId = site.SiteID
            }, [], [], admin);
            CalendarTaskRepository.SaveTask(new CalendarTask
            {
                Name = "Far away", StartAt = today.AddDays(200), EndAt = today.AddDays(201), IsScheduled = true, AssignedUserId = admin.UserId!.Value
            }, [], [], admin);
            var (_, other) = db.AddSiteAndUnit("Due Hospital", "SN-D");
            TestingTestData.CompleteSession(other, today.AddYears(-1).AddDays(10));   // due in ten days

            var options = new CalendarExportOptions(CalendarExportRange.Next30Days, OnlyMyTasks: false, IncludeDueUnits: true);
            var ics = CalendarExport.Build(admin, options, DateTime.UtcNow);
            var unfolded = ics.Replace("\r\n ", "", StringComparison.Ordinal);

            Assert.Contains($"UID:{CalendarExport.TaskUid(id)}\r\n", unfolded);
            Assert.Contains(@"SUMMARY:Survey\; room 3", unfolded);
            Assert.Contains("LOCATION:Test Hospital\\, 1 Main St\\, Anchorage\\, Alaska 99501", unfolded);
            Assert.DoesNotContain("Far away", unfolded);
            Assert.Contains($"UID:{CalendarExport.DueUid(other.id!.Value)}\r\n", unfolded);
            Assert.Contains("SUMMARY:Test due: Siemens Ysio (S/N SN-D)", unfolded);
            Assert.Contains($"DTSTART;VALUE=DATE:{today.AddDays(10):yyyyMMdd}", unfolded);
            Assert.DoesNotContain($"UID:{CalendarExport.DueUid(unit.id!.Value)}", unfolded);   // never tested: no date to put in

            var all = CalendarExport.Build(admin, options with { Range = CalendarExportRange.AllFuture }, DateTime.UtcNow);
            Assert.Contains("Far away", all);
        }
    }
}
