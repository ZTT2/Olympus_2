using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;

namespace Olympus_2.Tests.Compliance;

/// <summary>The one rule for state and done columns (service and Use This Version), checked for every column of every table with a base copy.</summary>
public class ComplianceStateRulesTests
{
    private static (string First, string Second) Values(string table, string column) =>
        ComplianceWrites.Values.TryGetValue($"{table}.{column}", out var list) ? (list.First(v => v.Length > 0), list.Last()) : ("2026-01-01", "2026-02-02");

    public static IEnumerable<object[]> Columns() =>
        ComplianceWrites.StateColumns.SelectMany(t => t.Value.Select(c => new object[] { t.Key, c }));

    [Theory]
    [MemberData(nameof(Columns))]
    public void A_copy_that_did_not_change_a_column_never_undoes_the_stored_value_even_an_empty_one(string table, string column)
    {
        var (value, _) = Values(table, column);
        // Stored is empty (reopened), the old copy still carries the value it had in its own base.
        var stale = new JsonObject { [column] = value };
        var stored = new JsonObject { [column] = "" };
        var baseCopy = new JsonObject { [column] = value };
        Assert.True(ComplianceStateRules.Merge(table, stale, stored, baseCopy));
        Assert.True(string.IsNullOrEmpty(stale[column]?.GetValue<string>()));
    }

    [Theory]
    [MemberData(nameof(Columns))]
    public void A_column_the_sender_changed_on_purpose_is_kept_a_deliberate_reopening_wins(string table, string column)
    {
        var (first, second) = Values(table, column);
        var ranked = ComplianceWrites.Values.ContainsKey($"{table}.{column}");
        // The base held the later value; the stored row moved on to the later one too; the sender sets the earlier one (ranked) or clears it (a date or a name).
        var incoming = new JsonObject { [column] = ranked ? first : "" };
        var stored = new JsonObject { [column] = second };
        var baseCopy = new JsonObject { [column] = second == first ? "x" : second };
        if (!ranked) stored[column] = "2026-02-02";
        Assert.False(ComplianceStateRules.Merge(table, incoming, stored, baseCopy));
        Assert.Equal(ranked ? first : "", incoming[column]!.GetValue<string>());
    }

    [Theory]
    [MemberData(nameof(Columns))]
    public void Without_a_base_the_value_only_moves_forward_and_an_empty_stored_value_takes_the_first(string table, string column)
    {
        var (first, _) = Values(table, column);
        var incoming = new JsonObject { [column] = first };
        var stored = new JsonObject { [column] = "" };
        Assert.False(ComplianceStateRules.Merge(table, incoming, stored));
        Assert.Equal(first, incoming[column]!.GetValue<string>());
    }
}
