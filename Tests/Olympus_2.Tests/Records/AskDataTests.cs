using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Ask;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Records;

/// <summary>B5.29: a question becomes one read-only query over the whitelisted views, and the query is shown.</summary>
public class AskDataTests
{
    private static void Seed()
    {
        Assert.True(EquipmentManager.AddSite(new Sites
        {
            Name = "North Clinic", FacilityName = "North Health", AddressLine1 = "1 Main St", City = "Anchorage", State = "Alaska", ZIP = "99501", Shortcode = "NOR"
        }));
        var site = EquipmentManager.GetSites().Single(s => s.Name == "North Clinic").SiteID!.Value;
        foreach (var (serial, modality) in new[] { ("CT-1", Modalities.CT), ("CT-2", Modalities.CT), ("XR-1", Modalities.XRayRoom) })
            Assert.True(EquipmentManager.AddUnit(new Units { SiteID = site, Modality = modality, Make = "Acme", Model = "M", SerialNumber = serial, Room = "1", Department = "Radiology" }));
    }

    [Fact]
    public void A_count_question_is_answered_from_the_units_view()
    {
        using var db = TestDatabase.Create();
        Seed();
        var query = AskData.ByRules("how many CT units at North Clinic")!;

        var table = AskData.Run(GlobalConfig.ConnectionString, AccessLevels.Physicist, query.Sql);

        Assert.StartsWith("SELECT COUNT(*)", query.Sql);
        Assert.Equal("2", table.Rows[0][0]);
    }

    [Fact]
    public void A_grouping_question_counts_per_site()
    {
        using var db = TestDatabase.Create();
        Seed();
        var query = AskData.ByRules("units by modality")!;
        var table = AskData.Run(GlobalConfig.ConnectionString, AccessLevels.Administrator, query.Sql);
        Assert.Equal(2, table.Rows.Count);
        Assert.Equal(["Modality", "Count"], table.Columns);
    }

    [Theory]
    [InlineData("DELETE FROM Units")]
    [InlineData("SELECT * FROM Units; DROP TABLE Units")]
    [InlineData("SELECT 1 -- comment")]
    [InlineData("PRAGMA query_only = OFF")]
    [InlineData("ATTACH DATABASE 'x.db' AS x")]
    [InlineData("INSERT INTO Units VALUES (1)")]
    [InlineData("WITH x AS (SELECT 1) UPDATE Units SET Room = 'x'")]
    [InlineData("SELECT load_extension('x')")]
    [InlineData("")]
    public void A_query_that_is_not_one_plain_read_is_refused(string sql) => Assert.NotNull(AskData.Check(sql));

    [Fact]
    public void A_plain_read_passes_the_check_and_a_word_inside_a_string_is_fine()
    {
        Assert.Null(AskData.Check("SELECT Site FROM Units WHERE Room = 'update desk'"));
        Assert.Null(AskData.Check("select * from Units;"));
    }

    [Fact]
    public void The_real_tables_are_not_there_to_read()
    {
        using var db = TestDatabase.Create();
        Seed();
        foreach (var raw in new[] { "SELECT * FROM Users", "SELECT Password FROM Users", "SELECT * FROM AppSettings", "SELECT * FROM sqlite_master" })
        {
            var e = Assert.ThrowsAny<InvalidOperationException>(() => AskData.Run(GlobalConfig.ConnectionString, AccessLevels.Administrator, raw));
            Assert.NotEmpty(e.Message);
        }
    }

    [Fact]
    public void The_copy_refuses_every_write_even_past_the_check()
    {
        using var db = TestDatabase.Create();
        Seed();
        using var source = Db.Open();
        using var copy = AskData.OpenReadOnlyCopy(source, AccessLevels.Administrator);
        using var write = copy.CreateCommand();
        write.CommandText = "DELETE FROM Units";
        Assert.Throws<SqliteException>(() => write.ExecuteNonQuery());
        write.CommandText = "CREATE TABLE Extra (x)";
        Assert.Throws<SqliteException>(() => write.ExecuteNonQuery());
        Assert.Equal("3", AskData.Run(copy, "SELECT COUNT(*) FROM Units").Rows[0][0]);
    }

    [Theory]
    [InlineData(AccessLevels.Client)]
    [InlineData(AccessLevels.Trainee)]
    public void Only_staff_get_the_views(int level)
    {
        using var db = TestDatabase.Create();
        Assert.Throws<UnauthorizedAccessException>(() => AskData.Run(GlobalConfig.ConnectionString, level, "SELECT 1"));
        Assert.False(AskData.MayAsk(level));
        Assert.False(AskData.MayAsk(null));
    }

    [Fact]
    public void The_views_hold_no_account_or_price_columns()
    {
        var all = string.Join(' ', AskData.Views.SelectMany(v => v.Columns.Append(v.Name))).ToLowerInvariant();
        foreach (var banned in new[] { "password", "token", "secret", "price", "invoice", "quote", "hash" }) Assert.DoesNotContain(banned, all);
    }

    [Fact]
    public void A_large_result_is_cut_and_says_so()
    {
        using var db = TestDatabase.Create();
        using var source = Db.Open();
        using var copy = AskData.OpenReadOnlyCopy(source, AccessLevels.Administrator);
        var table = AskData.Run(copy, "WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 900) SELECT i FROM n");
        Assert.True(table.Truncated);
        Assert.Equal(AskData.MaxResultRows, table.Rows.Count);
    }

    [Fact]
    public void A_runaway_query_is_stopped()
    {
        using var db = TestDatabase.Create();
        using var source = Db.Open();
        using var copy = AskData.OpenReadOnlyCopy(source, AccessLevels.Administrator);
        var before = AskData.QueryTimeout;
        AskData.QueryTimeout = TimeSpan.FromMilliseconds(400);
        try
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var e = Assert.Throws<InvalidOperationException>(() =>
                AskData.Run(copy, "WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n) SELECT i FROM n WHERE i < 0"));
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(8), "the query ran far past its limit");
            Assert.Contains("was stopped", e.Message);
        }
        finally
        {
            AskData.QueryTimeout = before;
        }

        Assert.Equal("1", AskData.Run(copy, "SELECT 1").Rows[0][0]);   // the copy still answers afterwards
    }

    [Theory]
    [InlineData("SELECT * FROM pragma_table_info('Units')")]
    [InlineData("SELECT name FROM pragma_database_list")]
    [InlineData("PRAGMA table_info(Units)")]
    public void Pragmas_and_pragma_table_functions_are_refused(string sql)
    {
        Assert.NotNull(AskData.Check(sql));
    }

    [Fact]
    public void Rules_leave_an_unreadable_question_to_the_person()
    {
        Assert.Null(AskData.ByRules("what is the meaning of life"));
        var q = AskData.ByRules("open follow-ups per site")!;
        Assert.Contains("FROM FollowUps WHERE IsOpen = 1", q.Sql);
        Assert.Contains("GROUP BY", q.Sql);
        Assert.False(q.WrittenByAi);
        Assert.Null(AskData.Check(q.Sql));
    }

    [Fact]
    public void A_site_name_with_a_quote_cannot_break_out_of_the_query()
    {
        var q = AskData.ByRules("list units at o'brien clinic")!;
        Assert.Null(AskData.Check(q.Sql));
        Assert.Contains("'%o''brien clinic%'", q.Sql);
    }

    [Fact]
    public async Task The_dialog_shows_the_query_marks_ai_made_ones_and_refuses_a_writing_query_from_any_reader()
    {
        using var db = TestDatabase.Create();
        Seed();
        var ai = new Olympus_2.ViewModels.AskDataViewModel(null, () => AccessLevels.Physicist, () => GlobalConfig.ConnectionString,
            (_, _) => Task.FromResult<AskQuery?>(new AskQuery("SELECT SerialNumber FROM Units ORDER BY SerialNumber", true, null))) { Question = "serials" };
        await ai.AskCommand.ExecuteAsync(null);

        Assert.Equal("SELECT SerialNumber FROM Units ORDER BY SerialNumber", ai.Sql);
        Assert.Contains("AI-made", ai.Origin);
        Assert.Equal(3, ai.Rows.Count);

        var bad = new Olympus_2.ViewModels.AskDataViewModel(null, () => AccessLevels.Physicist, () => GlobalConfig.ConnectionString,
            (_, _) => Task.FromResult<AskQuery?>(new AskQuery("DELETE FROM Units", true, null))) { Question = "wipe it" };
        await bad.AskCommand.ExecuteAsync(null);

        Assert.NotNull(bad.Message);
        Assert.Empty(bad.Rows);
        Assert.Equal(3, EquipmentManager.GetUnits().Count);

        var client = new Olympus_2.ViewModels.AskDataViewModel(null, () => AccessLevels.Client, () => GlobalConfig.ConnectionString,
            (_, _) => Task.FromResult<AskQuery?>(new AskQuery("SELECT 1", false, null))) { Question = "anything" };
        await client.AskCommand.ExecuteAsync(null);
        Assert.Empty(client.Rows);
    }
}
