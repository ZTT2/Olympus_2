using Olympus_2.Data;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Integration;

/// <summary>The indexes <see cref="DatabaseSchema.EnsureCreated"/> adds for lookups that had none.</summary>
public class SchemaIndexTests
{
    /// <summary>
    /// Each lookup as its manager writes it (parameters bound), and the index it should use. Follow-ups, test session
    /// instruments and client sites by session or account need no index of their own: their table's key starts with
    /// that column.
    /// </summary>
    public static TheoryData<string, string> HotQueries => new()
    {
        {
            "IX_UnitReports_Unit",
            """
            SELECT ID, UnitID, Title, ReportType, ReportDate, FilePath, Notes, AddedBy, AddedDate
            FROM UnitReports WHERE UnitID = $id
            ORDER BY COALESCE(ReportDate, AddedDate) DESC, ID DESC
            """
        },
        {
            "IX_CalendarTasks_Start",
            """
            SELECT t.StartAt, t.EndAt
            FROM CalendarTasks t
            WHERE t.StartAt < $rangeEnd
              AND t.EndAt > $rangeStart
              AND ($viewerId IS NULL OR t.AssignedUserID = $viewerId)
            """
        },
    };

    [Theory]
    [MemberData(nameof(HotQueries))]
    public void Hot_queries_use_their_indexes(string index, string sql)
    {
        using var db = TestDatabase.Create();

        using var c = db.Open();
        var parameters = new (string Name, object? Value)[]
        {
            ("$id", 1), ("$rangeStart", "2026-11-01T00:00:00"), ("$rangeEnd", "2026-12-01T00:00:00"), ("$viewerId", null)
        }.Where(p => sql.Contains(p.Name, StringComparison.Ordinal)).ToArray();
        var plan = string.Join("; ", Db.Query(c, "EXPLAIN QUERY PLAN " + sql, r => r.Str(3), parameters));

        Assert.Contains(index, plan, StringComparison.Ordinal);
    }

    [Fact]
    public void A_second_start_recreates_a_dropped_index()
    {
        using var db = TestDatabase.Create();
        using (var c = db.Open()) Db.Execute(c, "DROP INDEX IX_UnitReports_Unit");

        DatabaseSchema.EnsureCreated();

        using var check = db.Open();
        Assert.Equal(1, Db.ScalarLong(check, "SELECT COUNT(*) FROM sqlite_master WHERE type = 'index' AND name = 'IX_UnitReports_Unit'"));
    }
}
