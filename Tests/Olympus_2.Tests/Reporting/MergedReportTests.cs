using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing;
using Olympus_2.Services.Reporting;
using Olympus_2.Tests.Infrastructure;
using TestResult = Olympus_2.Models.Testing.TestResult;

namespace Olympus_2.Tests.Reporting;

/// <summary>
/// The report of a test is the same document before a merge, after it and after its undo (Q72): the previous values, the trend, the
/// follow-up counts and the site contact come from the records of the unit and site that the test names.
/// </summary>
public sealed class MergedReportTests : IDisposable
{
    private static readonly ReportLayout Layout = new()
    {
        Body =
        [
            ReportTestContext.Block("sinceLastVisit", null, "s1"), ReportTestContext.Block("followUps", null, "f1"),
            ReportTestContext.Block("chart", """{"kind":"history","testId":"t1","sessions":10}""", "c1"),
            ReportTestContext.Block("chart", """{"kind":"passRate","sessions":10}""", "c2"), ReportTestContext.Block("text", """{"text":"{site.contact}"}""", "t1")
        ]
    };

    private readonly TestDatabase _db;

    public MergedReportTests()
    {
        _db = TestDatabase.Create(includeSuites: true);
        _db.SkipAdminPasswordChange();
        CalendarTaskRepository.EnsureTables();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
    }

    public void Dispose()
    {
        GlobalConfig.currentUser = null;
        _db.Dispose();
    }

    private static int Test(int unitId, DateTime date, double value, bool signed = true)
    {
        var session = new TestSession
        {
            UnitId = unitId, UnitType = "CT", TestType = "Annual survey", Physicist = "Tester", TestDate = date, Status = TestSession.Complete, ProtocolName = "Sample", ProtocolVersion = 1,
            Results = { new TestResult { TestId = "t1", TestName = "Test one", Section = "General", ResultValue = value, Status = TestStatus.Fail, SortOrder = 1 } }
        };
        TestManager.SaveSession(session);
        Db.Execute("UPDATE TestIssues SET OpenedDate = $d WHERE ID = $i", ("$d", date), ("$i", TestIssues.OpenForTest(session.Id!.Value, "t1", "Test one", "Minor", date)));
        if (signed) TestManager.Sign(session.Id.Value, "Dr Test", "PhD", date.AddHours(12));
        return session.Id.Value;
    }

    /// <summary>What the report of the test prints, read as every export reads it: from the stored test, its unit and its site.</summary>
    private static async Task<string> Printed(int sessionId)
    {
        var session = TestManager.GetSession(sessionId)!;
        var unit = EquipmentManager.GetUnit(session.UnitId)!;
        var c = await ReportContextBuilder.CreateAsync(EquipmentManager.GetSite(unit.SiteID!.Value)!, unit, session, Layout, CancellationToken.None);
        string Trend(string id) => string.Join(",", c.History[id].Select(p => $"{p.Date:yyyy-MM-dd}={p.Value}"));
        return $"""
                unit {c.Unit.SerialNumber} at {c.Site.Name}, contact {c.SiteContact?.Name}
                previous {c.Previous?.Id} {c.Previous?.Results.Single().ResultValue}
                trend {Trend("c1")} pass rate {Trend("c2")}
                since {c.SinceLastVisit}
                follow-ups {c.FollowUps.Count}
                chart {Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(c.Bitmaps["chart:c1"]))}
                """;
    }

    private static async Task SameThroughout(MergeKind kind, int kept, int other, params int[] tests)
    {
        var before = new List<string>();
        foreach (var test in tests) before.Add(await Printed(test));
        Assert.All(before, text => Assert.DoesNotContain("FollowUpsOpened = 0", text));   // the test's own numbers, not empty ones

        RecordMerges.Merge(kind, kept, other, new Dictionary<string, MergeTake>());
        for (var i = 0; i < tests.Length; i++) Assert.Equal(before[i], await Printed(tests[i]));
        RecordMerges.Undo(kind, other);
        for (var i = 0; i < tests.Length; i++) Assert.Equal(before[i], await Printed(tests[i]));
    }

    [Fact]
    public async Task A_unit_merge_changes_no_report_of_a_test_of_either_unit()
    {
        var (_, kept) = _db.AddSiteAndUnit("North Clinic", "CT-1");
        var (site, _) = (EquipmentManager.GetSite(kept.SiteID!.Value)!, 0);
        var other = new Units { SiteID = site.SiteID, Modality = kept.Modality, Make = kept.Make, Model = kept.Model, SerialNumber = "CT-01" };
        Assert.True(EquipmentManager.AddUnit(other));
        var otherId = EquipmentManager.GetUnits().Single(u => u.SerialNumber == "CT-01").id!.Value;
        Test(kept.id!.Value, new DateTime(2025, 1, 10), 1);
        Test(otherId, new DateTime(2025, 2, 10), 20);
        Test(otherId, new DateTime(2025, 11, 10), 30);
        Test(kept.id.Value, new DateTime(2025, 12, 10), 4);
        var ofKept = Test(kept.id.Value, new DateTime(2026, 1, 10), 5);
        var ofOther = Test(otherId, new DateTime(2026, 1, 20), 60);
        var draft = Test(otherId, new DateTime(2026, 2, 20), 70, signed: false);

        Assert.Contains("previous 4 4", (await Printed(ofKept)).Replace("\r", ""));
        await SameThroughout(MergeKind.Unit, kept.id.Value, otherId, ofKept, ofOther, draft);
    }

    [Fact]
    public async Task A_site_merge_changes_no_report_of_a_test_at_either_site()
    {
        var (north, kept) = _db.AddSiteAndUnit("North Clinic", "CT-1");
        var (clinic, other) = _db.AddSiteAndUnit("N. Clinic", "CT-2");
        SiteContacts.Save(new SiteContact { SiteId = north.SiteID!.Value, Name = "Zoe North", IsPrimary = true });
        SiteContacts.Save(new SiteContact { SiteId = clinic.SiteID!.Value, Name = "Ann Clinic", IsPrimary = true });
        foreach (var unit in new[] { kept, other })
            Db.Execute($"UPDATE Units SET InstallDate = '2025-12-20' WHERE ID = {unit.id}");
        Test(kept.id!.Value, new DateTime(2025, 12, 10), 4);
        Test(other.id!.Value, new DateTime(2025, 12, 11), 40);
        var ofKept = Test(kept.id.Value, new DateTime(2026, 1, 10), 5);
        var ofOther = Test(other.id.Value, new DateTime(2026, 1, 20), 60);

        Assert.Contains("contact Ann Clinic", await Printed(ofOther));
        Assert.Contains("UnitsAdded = 1", await Printed(ofOther));
        await SameThroughout(MergeKind.Site, north.SiteID.Value, clinic.SiteID.Value, ofKept, ofOther);
    }
}
