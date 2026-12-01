using Olympus_2.Data;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;

namespace Olympus_2.Tests.SuiteFormulas;

/// <summary>WP-50 sweep of review slice A07: the fixes that needed a reproducing test.</summary>
public class Wp50A07Tests
{
    private static SuitePage Columns(string a, string b) => new()
    {
        Id = "p",
        Tables = { new() { Id = "t", Columns = { new() { Id = "a", Kind = PageColumn.Calculated, Formula = a }, new() { Id = "b", Kind = PageColumn.Calculated, Formula = b } } } }
    };

    // A07-04: count({data...}) reads only row positions, so it is not a value edge in the page graph.
    [Fact]
    public void A_row_count_of_another_column_is_not_a_value_cycle()
    {
        var graph = SuiteDependencyGraph.Build(Array.Empty<SuiteTest>(), new[] { Columns("count({data.p.t.b})", "{a}") }).PageGraph!;
        Assert.Empty(graph.Cycles);
    }

    // A07-07: the evaluator's page statistics on an empty list must give an error, never an IndexOutOfRangeException.
    [Theory]
    [InlineData("{data.p.t.x.min}")]
    [InlineData("{data.p.t.x.max}")]
    [InlineData("{data.p.t.x.range}")]
    public void A_page_statistic_over_no_rows_is_an_error_not_a_crash(string formula)
    {
        var scope = new FormulaScope();
        scope.Pages["p"] = PageSlots.From(PageEvaluatorTests.Page(), new PageEntries());
        var result = FormulaEvaluator.Evaluate(formula, scope);
        Assert.NotNull(result.Error);
    }

    // A07-17: "$" matches before a final newline; an id with a trailing newline is not an id.
    [Fact]
    public void A_legacy_test_id_with_a_trailing_newline_is_refused()
    {
        var protocol = new TestProtocol
        {
            UnitType = Modalities.CT, Name = "Sample", Version = 1,
            Tests = { new TestDefinition { Id = "kv80\n", Name = "kV", Method = "value", Inputs = { new TestInput { Id = "a", Label = "A" } } } }
        };
        Assert.NotNull(LegacyProtocolMapper.Map(protocol).FailureReason);
    }

    // A07-12 and A07-13: report deliveries.
    [Fact]
    public void A_database_error_reading_deliveries_is_not_reported_as_nothing_sent()
    {
        using var db = TestDatabase.Create();
        using (var connection = Db.Open()) Olympus_2.Tests.TestSupport.TestSchema.Alter(connection, "ALTER TABLE ReportDeliveries DROP COLUMN AcknowledgedDate");
        Assert.Throws<Microsoft.Data.Sqlite.SqliteException>(() => ReportDeliveries.All());
    }

    [Fact]
    public void A_missing_deliveries_table_still_reads_as_nothing_sent()
    {
        using var db = TestDatabase.Create();
        using (var connection = Db.Open()) Db.Execute(connection, "DROP TABLE ReportDeliveries");
        Assert.Empty(ReportDeliveries.All());
    }

    [Fact]
    public void The_sent_date_cannot_move_after_the_acknowledged_date()
    {
        using var db = TestDatabase.Create();
        var unit = TestingTestData.AddUnit(TestingTestData.AddSite("Delivery Site"), Modalities.XRayRoom, "Siemens", "Ysio", "SN-DEL", null);
        var id = TestingTestData.CompleteSession(unit, new DateTime(2026, 10, 1)).Id!.Value;
        TestManager.Sign(id, "Tester", "PhD");
        ReportDeliveries.MarkSent(id, new DateTime(2026, 10, 3));
        ReportDeliveries.MarkAcknowledged(id, new DateTime(2026, 10, 9));

        Assert.Throws<ArgumentException>(() => ReportDeliveries.MarkSent(id, new DateTime(2026, 10, 12)));
        Assert.Equal(new DateTime(2026, 10, 3), ReportDeliveries.All()[id].SentDate);
        ReportDeliveries.MarkSent(id, new DateTime(2026, 10, 5));   // still on or before the acknowledgement: allowed
        Assert.Equal(new DateTime(2026, 10, 5), ReportDeliveries.All()[id].SentDate);
    }

    // A07-14: saving an instrument another client deleted must say so.
    [Fact]
    public void Saving_an_instrument_that_no_longer_exists_is_refused()
    {
        using var db = TestDatabase.Create();
        var instrument = new TestInstrument { Name = "Gone" };
        InstrumentManager.Save(instrument);
        var id = instrument.Id!.Value;
        InstrumentManager.Delete(id);
        Assert.Throws<InvalidOperationException>(() => InstrumentManager.Save(instrument));
        Assert.Null(InstrumentManager.GetInstrument(id));
    }
}
