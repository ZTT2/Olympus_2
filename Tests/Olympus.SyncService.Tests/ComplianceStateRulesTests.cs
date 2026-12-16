using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;

namespace Olympus.SyncService.Tests;

/// <summary>The rule for the state and done columns, also used by Use This Version on the desktop: one test for each state column.</summary>
public sealed class ComplianceStateRulesTests
{
    public static TheoryData<string, string, string?, string?, string?> Cases() => new()
    {
        // table, column, stored, incoming, kept
        { ComplianceWrites.NoticeUnits, "ActionState", "Done", "Open", "Done" },
        { ComplianceWrites.NoticeUnits, "ActionState", "Open", "Done", "Done" },
        { ComplianceWrites.NoticeUnits, "MatchState", "Excluded", "Confirmed", "Excluded" },
        { ComplianceWrites.Badges, "ReviewState", "Reviewed", "", "Reviewed" },
        { ComplianceWrites.Badges, "ReviewState", "", "Reviewed", "Reviewed" },
        { ComplianceWrites.ReviewItems, "State", "NoChange", "Open", "NoChange" },
        { ComplianceWrites.Citations, "Status", "Closed", "Open", "Closed" },
        { ComplianceWrites.Citations, "ClosedDate", "2026-12-01", null, "2026-12-01" },
        { ComplianceWrites.Notices, "ClosedDate", "2026-12-01", null, "2026-12-01" },
        { ComplianceWrites.Notices, "ClosedDate", null, "2026-12-02", "2026-12-02" },
        { ComplianceWrites.ApronItems, "RetiredDate", "2026-12-01", null, "2026-12-01" },
        { ComplianceWrites.ApronItems, "RetiredReason", "Cracked", "", "Cracked" },
        { ComplianceWrites.ApronItems, "RetiredReason", null, "Worn", "Worn" },
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public void Each_state_column_only_moves_forward_and_an_empty_one_takes_the_senders_value(string table, string column, string? stored, string? incoming, string? kept)
    {
        var (s, i) = (new JsonObject { [column] = stored }, new JsonObject { [column] = incoming });
        ComplianceStateRules.Merge(table, i, s);
        Assert.Equal(kept, i[column]?.GetValue<string>());
    }

    [Fact]
    public void The_companions_of_a_state_that_moved_forward_follow_it()
    {
        var stored = new JsonObject { ["ActionState"] = "InProgress", ["ActionDate"] = "2026-12-01", ["ActionBy"] = "a" };
        var incoming = new JsonObject { ["ActionState"] = "Done", ["ActionDate"] = "2026-12-03", ["ActionBy"] = "b" };
        ComplianceStateRules.Merge(ComplianceWrites.NoticeUnits, incoming, stored);
        Assert.Equal(["Done", "2026-12-03", "b"], [incoming["ActionState"]!.GetValue<string>(), incoming["ActionDate"]!.GetValue<string>(), incoming["ActionBy"]!.GetValue<string>()]);
    }

    [Fact]
    public void An_earlier_state_keeps_the_stored_companions()
    {
        var stored = new JsonObject { ["ActionState"] = "Done", ["ActionDate"] = "2026-12-01", ["ActionBy"] = "a" };
        var incoming = new JsonObject { ["ActionState"] = "Open", ["ActionDate"] = null, ["ActionBy"] = null };
        ComplianceStateRules.Merge(ComplianceWrites.NoticeUnits, incoming, stored);
        Assert.Equal(["Done", "2026-12-01", "a"], [incoming["ActionState"]!.GetValue<string>(), incoming["ActionDate"]!.GetValue<string>(), incoming["ActionBy"]!.GetValue<string>()]);
    }
}
