using Olympus.Sync.Contracts;

namespace Olympus_2.Tests.Sync;

/// <summary>TestSessions.FormulaRules (WP-69) is a synced column of the catalogue, which went to version 8 with it.</summary>
public sealed class FormulaRulesSyncSchemaTests
{
    [Fact]
    public void The_catalogue_syncs_the_formula_rules_of_a_test_session()
    {
        var column = SyncSchema.Find("TestSessions")!.Column("FormulaRules");
        Assert.NotNull(column);
        Assert.Equal(ColumnKind.Synced, column!.Kind);
        Assert.True(SyncSchema.Version >= 8);   // 8 added the column; later versions keep it
    }
}
