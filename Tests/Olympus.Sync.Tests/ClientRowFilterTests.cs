using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Imaging;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;

namespace Olympus.Sync.Tests;

/// <summary>
/// The catalogue's client row filters (D147, §10.2) are copies of the app's own client rules: the Client Report Viewer's test
/// sessions (<see cref="TestSession.IsComplete"/>), shielding designs (<see cref="ShieldingManager.IsVisibleTo"/>) and image
/// series (<see cref="ImageSeriesManager"/>'s visibility). A change to either side without the other fails here.
/// </summary>
public sealed class ClientRowFilterTests
{
    private static readonly User Client = new() { UserId = 99, Username = "cli", FirstName = "Clara", AccessLevel = AccessLevels.Client };

    [Theory]
    [InlineData(TestSession.Draft)]
    [InlineData(TestSession.Complete)]
    [InlineData("")]
    public void Test_sessions_a_client_sees_are_the_complete_ones(string status) =>
        Assert.Equal(new TestSession { Status = status }.IsComplete,
            SyncSchema.Find("TestSessions")!.ClientFilter!.Matches(new JsonObject { ["Status"] = status }));

    [Theory]
    [InlineData("Draft")]
    [InlineData("Approved")]
    [InlineData("Archived")]
    [InlineData("Superseded")]
    public void Shielding_designs_a_client_sees_are_the_Approved_ones(string status) =>
        Assert.Equal(ShieldingManager.IsVisibleTo(Client, status),
            SyncSchema.Find("ShieldingDesigns")!.ClientFilter!.Matches(new JsonObject { ["Status"] = status }));

    [Fact]
    public void Image_series_a_client_sees_are_those_of_no_session_or_a_complete_one()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var client = new User { Username = "cli", FirstName = "Clara", AccessLevel = AccessLevels.Client };
        client.UserId = UserManager.AddUser(client, "secret1");
        using var c = db.Open();
        Db.Execute(c, "INSERT INTO ClientSites (UserID, SiteID) VALUES ($u, $s)", ("$u", client.UserId), ("$s", site.SiteID));

        var sessions = SyncSchema.Find("TestSessions")!;
        var series = SyncSchema.Find("ImageSeries")!;
        var draft = SyncRows.Insert(c, sessions, new Dictionary<string, object?> { ["UnitID"] = unit.id, ["Status"] = TestSession.Draft });
        var complete = SyncRows.Insert(c, sessions, new Dictionary<string, object?> { ["UnitID"] = unit.id, ["Status"] = TestSession.Complete });
        var cases = new Dictionary<string, long?> { ["none"] = null, ["draft"] = draft, ["complete"] = complete };
        var uidOf = cases.ToDictionary(k => k.Key, k =>
        {
            var id = SyncRows.Insert(c, series, new Dictionary<string, object?>
            {
                ["UnitID"] = unit.id, ["Kind"] = SeriesKinds.Test, ["TestSessionID"] = k.Value, ["ScanSetting"] = k.Key
            });
            return SyncRows.Uid(c, "ImageSeries", id);
        });

        HashSet<string> appSees;
        var previous = GlobalConfig.currentUser;
        GlobalConfig.currentUser = UserManager.GetUser(client.UserId);
        try
        {
            appSees = ImageSeriesManager.ForUnit(unit.id!.Value).Select(s => s.Uid).ToHashSet();
        }
        finally
        {
            GlobalConfig.currentUser = previous;
        }

        var sessionComplete = new Dictionary<string, bool>
        {
            [SyncRows.Uid(c, "TestSessions", draft)] = false, [SyncRows.Uid(c, "TestSessions", complete)] = true
        };
        foreach (var (name, sessionId) in cases)
        {
            var row = new JsonObject();
            if (sessionId is { } id) row["TestSessionID"] = new JsonObject { ["uid"] = SyncRows.Uid(c, "TestSessions", id) };
            var catalogue = series.ClientFilter!.Matches(row, (table, uid) => table == "TestSessions" && sessionComplete[uid]);
            Assert.True(appSees.Contains(uidOf[name]) == catalogue, $"series linked to {name}: app {appSees.Contains(uidOf[name])}, catalogue {catalogue}");
        }
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public void Calendar_tasks_a_client_sees_are_the_planned_visits(bool scheduled, bool completed) =>
        Assert.Equal(ClientDashboard.IsPlannedVisit(scheduled, completed),
            SyncSchema.Find("CalendarTasks")!.ClientFilter!.Matches(new JsonObject { ["IsScheduled"] = scheduled ? 1 : 0, ["IsCompleted"] = completed ? 1 : 0 }));

    [Theory]
    [InlineData(true, TestSession.Complete)]
    [InlineData(true, TestSession.Draft)]
    [InlineData(false, TestSession.Complete)]
    [InlineData(true, null)]
    public void Follow_ups_a_client_sees_are_those_the_site_was_told_of_from_a_complete_session(bool notified, string? sessionStatus)
    {
        var row = new JsonObject { ["NotifiedDate"] = notified ? "2026-12-01" : null };
        if (sessionStatus is not null) row["SessionID"] = new JsonObject { ["uid"] = "s1" };
        var catalogue = SyncSchema.Find("TestIssues")!.ClientFilter!.Matches(row,
            (table, uid) => table == "TestSessions" && uid == "s1" && sessionStatus == TestSession.Complete);
        Assert.Equal(ClientDashboard.IsToldFollowUp(notified ? new DateTime(2026, 12, 1) : null, sessionStatus), catalogue);
    }
}
