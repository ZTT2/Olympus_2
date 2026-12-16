using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Compliance;
using Olympus_2.Services.Sync;
using Olympus_2.Tests.Infrastructure;
using static Olympus_2.Tests.VisitPlanning.PlanningTestData;

namespace Olympus_2.Tests.Compliance;

/// <summary>Two computers pressing Find Units make the same notice-unit row twice (QoL D4): the copy here takes the service row's Uid and is sent again with the action it carries, so the done mark is not lost.</summary>
public class DuplicateNoticeUnitTests
{
    [Fact]
    public void A_notice_unit_the_service_already_holds_is_adopted_with_its_action_state_and_sent_again()
    {
        using var db = TestDatabase.Create();
        GlobalConfig.currentUser = Admin;
        var (_, unit) = db.AddSiteAndUnit();
        var notice = SafetyNotices.Save(0, "SN-1", "Recall", "Vendor", DateTime.Today, "Advisory", "Acme", null, null, "Replace the cable", null);
        var line = SafetyNotices.AddUnit(notice, unit.id!.Value);
        SafetyNotices.SetAction(line, "Done", "Cable replaced");
        string copyUid;
        using (var connection = Db.Open()) copyUid = Db.Query(connection, "SELECT Uid FROM SafetyNoticeUnits WHERE ID = $i", r => r.GetString(0), ("$i", line))[0];
        var serviceUid = SyncUid.New();

        using (var connection = Db.Open())
        using (var transaction = connection.BeginTransaction())
        {
            var translator = new SyncTranslator(transaction, "Assets");
            PrivateRowReader.Adopt(transaction, translator, SyncSchema.Find("SafetyNoticeUnits")!, copyUid, serviceUid);
            transaction.Commit();
        }

        using var check = Db.Open();
        Assert.Equal(serviceUid, Db.Query(check, "SELECT Uid FROM SafetyNoticeUnits WHERE ID = $i", r => r.GetString(0), ("$i", line))[0]);
        Assert.Equal("Done", Db.Query(check, "SELECT ActionState FROM SafetyNoticeUnits WHERE ID = $i", r => r.GetString(0), ("$i", line))[0]);
        Assert.Equal(0, Db.ScalarLong(check, "SELECT COUNT(*) FROM SyncOutbox WHERE TableName = 'SafetyNoticeUnits' AND RowUid = $u", ("$u", copyUid)));
        Assert.Equal(1, Db.ScalarLong(check, "SELECT COUNT(*) FROM SyncOutbox WHERE TableName = 'SafetyNoticeUnits' AND RowUid = $u AND BaseSeq IS NULL", ("$u", serviceUid)));
    }

    [Fact]
    public void A_state_set_on_the_copy_that_goes_moves_forward_on_the_service_row_that_is_here()
    {
        var wanted = new System.Text.Json.Nodes.JsonObject { ["ActionState"] = "Done", ["MatchState"] = "Confirmed" };
        var current = new System.Text.Json.Nodes.JsonObject { ["ActionState"] = "Open", ["MatchState"] = "Matched" };
        ComplianceStateRules.Merge("SafetyNoticeUnits", wanted, current);
        Assert.Equal("Done", wanted["ActionState"]!.GetValue<string>());
        var older = new System.Text.Json.Nodes.JsonObject { ["ActionState"] = "Open", ["MatchState"] = "Matched" };
        var newer = new System.Text.Json.Nodes.JsonObject { ["ActionState"] = "Done", ["MatchState"] = "Confirmed" };
        ComplianceStateRules.Merge("SafetyNoticeUnits", older, newer);
        Assert.Equal("Done", older["ActionState"]!.GetValue<string>());   // a copy that did not move never undoes the service row
    }
}
