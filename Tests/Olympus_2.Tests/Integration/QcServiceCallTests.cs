using System;
using System.Linq;
using Olympus_2.Models;
using Olympus_2.Models.Qc;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Integration;

/// <summary>QC.19: a failed QC value opens a service call linked through its follow-up; closing the call resolves the follow-up.</summary>
public class QcServiceCallTests
{
    [Fact]
    public void A_failed_value_opens_a_linked_call_and_closing_it_resolves_the_follow_up()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var u = unit.id!.Value;
        var checkId = QualityControl.AddCheck(new QcCheck { UnitId = u, Name = "Water CT number", Frequency = QcCheck.Daily, LowLimit = -4, HighLimit = 4, Units = "HU" });
        var fail = QualityControl.Record(checkId, new DateTime(2026, 12, 8), 7.2, "Tech").Id;

        var (issueId, callId) = QcServiceCalls.OpenForRecord(fail, "GE Service", new DateTime(2026, 12, 9));
        Assert.Equal((issueId, callId), QcServiceCalls.OpenForRecord(fail, null, new DateTime(2026, 12, 9)));   // once per value

        var call = Assert.Single(ServiceCalls.Get(u));
        Assert.Equal(callId, call.Id);
        Assert.True(call.IsOpen);
        Assert.Equal("GE Service", call.Vendor);
        Assert.StartsWith("QC fail: Water CT number", call.Description);
        Assert.Equal(callId, QcServiceCalls.CallsOfIssues([issueId])[issueId]);

        ServiceCalls.Update(callId, call.OpenedDate, new DateTime(2026, 12, 11), call.Vendor, call.Description);
        var issue = Assert.Single(TestIssues.Get(u, includeResolved: true));
        Assert.NotNull(issue.ResolvedDate);
        Assert.Equal(QcServiceCalls.ClosedResolution, issue.Resolution);
    }
}
