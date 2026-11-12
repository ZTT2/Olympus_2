using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Services.Reporting;
using Olympus_2.Tests.Infrastructure;
using TestResult = Olympus_2.Models.Testing.TestResult;

namespace Olympus_2.Tests.Reporting;

/// <summary>The report context builder: it prepares only what the layout's blocks need, and a missing picture or unknown test never stops the report.</summary>
public sealed class ReportContextBuilderTests : IDisposable
{
    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private readonly TestDatabase _db;
    private readonly Sites _site;
    private readonly Units _unit;

    public ReportContextBuilderTests()
    {
        _db = TestDatabase.Create(includeSuites: true);
        _db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        (_site, _unit) = _db.AddSiteAndUnit();
    }

    public void Dispose()
    {
        GlobalConfig.currentUser = null;
        _db.Dispose();
    }

    private static ReportLayout Layout(params ReportBlock[] body) => new() { Body = body.ToList() };

    private static ReportBlock Block(string type, string? props, string id = "b1") => ReportTestContext.Block(type, props, id);

    private TestSession Session(DateTime date, int? suiteVersionId = null, string status = TestSession.Complete, bool save = true, double value = 1)
    {
        var session = new TestSession
        {
            UnitId = _unit.id!.Value, UnitType = _unit.Modality!, TestType = "Annual survey", Physicist = "Tester",
            TestDate = date, Status = status, ProtocolName = "Sample", ProtocolVersion = 1, SuiteVersionId = suiteVersionId,
            Results =
            {
                new TestResult { TestId = "t1", TestName = "Test one", Section = "General", ResultValue = value, Status = TestStatus.Pass, SortOrder = 1 }
            }
        };
        if (save) TestManager.SaveSession(session);
        return session;
    }

    /// <summary>A published suite version with one test, "t1", with a formula, on the unit's modality; returns the version id.</summary>
    private int InsertSuiteVersion(string? rawDefinition = null)
    {
        var suiteId = SuiteManager.GetSuiteByModality(_unit.Modality!)!.Id;
        var definition = new SuiteDefinition
        {
            Tests =
            {
                new SuiteTest
                {
                    Id = "t1", Name = "Test one", Section = "General", Formula = "{a} + 1", Decimals = 1,
                    Inputs = { new SuiteInput { Id = "a", Label = "A", Symbol = "a" } }
                }
            }
        };
        var version = new SuiteVersion
        {
            SuiteId = suiteId, State = SuiteStates.Published, VersionNumber = 99, Definition = rawDefinition ?? definition.ToJson(),
            SchemaVersion = SuiteDefinition.CurrentSchemaVersion, CreatedDate = DateTime.UtcNow, PublishedDate = DateTime.UtcNow
        };
        using var c = _db.Open();
        using var t = c.BeginTransaction();
        var id = SuiteManager.InsertVersion(t, version);
        t.Commit();
        return id;
    }

    private Task<ReportContext> Build(TestSession session, ReportLayout layout) =>
        ReportContextBuilder.CreateAsync(_site, _unit, session, layout, CancellationToken.None);

    private static void AssertPng(byte[] bytes) => Assert.Equal(PngSignature, bytes.Take(PngSignature.Length).ToArray());

    [Fact]
    public async Task A_plain_layout_loads_no_images_no_history_and_no_bitmaps()
    {
        var context = await Build(Session(new DateTime(2026, 3, 1)), Layout(Block("text", """{"text":"Hello"}""")));

        Assert.Empty(context.KeyImages);
        Assert.Empty(context.History);
        Assert.Empty(context.Bitmaps);
        Assert.Empty(context.FollowUps);
        Assert.Null(context.Previous);
        Assert.Equal(GlobalConfig.currentUser!.DisplayName, context.UserName);
    }

    [Fact]
    public async Task A_key_images_block_calls_through_and_a_session_with_none_gives_an_empty_list()
    {
        var context = await Build(Session(new DateTime(2026, 3, 1)), Layout(Block("keyImages", null)));

        Assert.Empty(context.KeyImages);
    }

    [AvaloniaFact]
    public async Task A_formula_block_gives_a_png_for_the_formula()
    {
        var session = Session(new DateTime(2026, 3, 1), InsertSuiteVersion());

        var context = await Build(session, Layout(Block("formula", """{"testId":"t1"}""")));

        Assert.NotNull(context.Suite);
        Assert.True(context.Bitmaps.TryGetValue("formula:t1", out var png));
        AssertPng(png!);
        Assert.DoesNotContain("work:t1", context.Bitmaps.Keys);
    }

    [AvaloniaFact]
    public async Task A_formula_block_with_shown_work_also_gives_the_work_picture()
    {
        var session = Session(new DateTime(2026, 3, 1), InsertSuiteVersion());
        session.Results[0].Inputs["a"] = "4";

        var context = await Build(session, Layout(Block("formula", """{"testId":"t1","showWork":true}""")));

        Assert.True(context.Bitmaps.ContainsKey("formula:t1"));
        AssertPng(context.Bitmaps["work:t1"]);
    }

    [AvaloniaFact]
    public async Task A_legacy_session_has_no_suite_and_no_formula_pictures()
    {
        var session = Session(new DateTime(2026, 3, 1), suiteVersionId: null);

        var context = await Build(session, Layout(Block("formula", """{"testId":"t1"}""")));

        Assert.Null(context.Suite);
        Assert.Empty(context.Bitmaps);
    }

    [Fact]
    public async Task A_chart_block_gives_a_history_entry_and_a_png()
    {
        Session(new DateTime(2026, 1, 1), value: 1);
        Session(new DateTime(2026, 2, 1), value: 2);
        var current = Session(new DateTime(2026, 3, 1), value: 3);

        var context = await Build(current, Layout(Block("chart", """{"kind":"history","testId":"t1","sessions":10,"height":160}""", "c1")));

        Assert.Equal(3, context.History["c1"].Count);
        Assert.Equal(new double?[] { 1, 2, 3 }, context.History["c1"].Select(p => p.Value).ToArray());
        AssertPng(context.Bitmaps["chart:c1"]);
    }

    [Fact]
    public async Task A_history_chart_leaves_out_sessions_after_the_reported_one()
    {
        Session(new DateTime(2026, 1, 1), value: 1);
        var reported = Session(new DateTime(2026, 2, 1), value: 2);
        Session(new DateTime(2026, 2, 1), value: 5);      // the same day, saved later
        Session(new DateTime(2026, 3, 1), value: 3);      // a later date

        var context = await Build(reported, Layout(Block("chart", """{"kind":"history","testId":"t1","sessions":2}""", "c4")));

        // Before the fix: 5 and 3 (the newest two of the whole history).
        Assert.Equal(new double?[] { 1, 2 }, context.History["c4"].Select(p => p.Value).ToArray());
    }

    [Fact]
    public async Task A_new_session_sorts_after_saved_sessions_of_its_date()
    {
        Session(new DateTime(2026, 2, 1), value: 1);
        var draft = Session(new DateTime(2026, 2, 1), value: 2, save: false);

        var context = await Build(draft, Layout(Block("chart", """{"kind":"history","testId":"t1"}""", "c5")));

        Assert.Equal(new double?[] { 1, 2 }, context.History["c5"].Select(p => p.Value).ToArray());
    }

    [Fact]
    public async Task A_pass_rate_chart_gives_a_png()
    {
        Session(new DateTime(2026, 2, 1));
        var current = Session(new DateTime(2026, 3, 1));

        var context = await Build(current, Layout(Block("chart", """{"kind":"passRate","sessions":5}""", "c2")));

        Assert.All(context.History["c2"], p => Assert.Equal(100.0, p.Value));
        AssertPng(context.Bitmaps["chart:c2"]);
    }

    [Fact]
    public async Task A_chart_of_an_unknown_test_still_returns_a_context()
    {
        var current = Session(new DateTime(2026, 3, 1));

        var context = await Build(current, Layout(Block("chart", """{"kind":"history","testId":"nope"}""", "c3")));

        Assert.Empty(context.History["c3"]);
        Assert.DoesNotContain("chart:c3", context.Bitmaps.Keys);
        Assert.Equal(_unit.id, context.Unit.id);
    }

    [Fact]
    public async Task A_stale_template_image_path_gives_no_entry()
    {
        var context = await Build(Session(new DateTime(2026, 3, 1)),
            Layout(Block("image", """{"image":"ReportTemplates/images/does-not-exist.png"}""")));

        Assert.DoesNotContain("image:ReportTemplates/images/does-not-exist.png", context.Bitmaps.Keys);
        Assert.Empty(context.Bitmaps);
    }

    [Fact]
    public async Task A_summary_table_showing_previous_fills_the_previous_test_session()
    {
        var earlier = Session(new DateTime(2026, 2, 1));
        var current = Session(new DateTime(2026, 3, 1));

        var context = await Build(current, Layout(Block("summaryTable", """{"columns":["test","result","previous"]}""")));

        Assert.NotNull(context.Previous);
        Assert.Equal(earlier.Id, context.Previous!.Id);
    }

    [Fact]
    public void A_when_that_reads_the_image_count_needs_the_key_images_without_a_key_images_block()
    {
        var counted = Block("text", """{"text":"x"}""");
        counted.When = "{session.imageCount} > 0";
        Assert.True(ReportContextBuilder.NeedsKeyImages(Layout(counted)));
        Assert.True(ReportContextBuilder.NeedsKeyImages(Layout(Block("keyImages", null))));
        Assert.False(ReportContextBuilder.NeedsKeyImages(Layout(Block("text", """{"text":"x"}"""))));
    }

    [Fact]
    public async Task A_suite_version_that_cannot_be_read_still_gives_a_context_from_the_stored_rows()
    {
        var session = Session(new DateTime(2026, 3, 1), InsertSuiteVersion("{ this is not a suite definition"));

        var context = await Build(session, Layout(Block("summaryTable", null)));

        Assert.Null(context.Suite);
        Assert.Single(context.Session.Results);
    }

    [AvaloniaFact]
    public async Task A_formula_block_picture_is_found_by_the_test_id_as_the_block_wrote_it()
    {
        var session = Session(new DateTime(2026, 3, 1), InsertSuiteVersion());

        var context = await Build(session, Layout(Block("formula", """{"testId":"T1"}""")));

        Assert.True(context.Bitmaps.ContainsKey("formula:T1"));
    }

    [Fact]
    public void Shown_work_reads_the_property_of_a_formula_variable_as_the_evaluator_does()
    {
        var input = new SuiteInput { Id = "kvp", Label = "kVp", Readings = "3" };
        var test = new SuiteTest { Id = "t1", Name = "T", Inputs = { input } };
        var suite = new ResolvedSuite { Tests = new[] { new ResolvedTest(test, ResolvedOrigin.Base) } };
        var result = new TestResult { TestId = "t1", TestName = "T" };
        result.Inputs[ReadingKeys.Key("kvp", 1)] = "10";
        result.Inputs[ReadingKeys.Key("kvp", 2)] = "20";
        result.Inputs[ReadingKeys.Key("kvp", 3)] = "30";
        var session = new TestSession { Results = { result } };
        var symbols = new ReportContextBuilder.ReportSymbols(test, suite, session);

        string? Value(string? property) => symbols.ValueTextFor(new ReferencePath(VariableKind.Input, "kvp", property));

        Assert.Equal("20", Value("mean"));
        Assert.Equal("20", Value("2"));
        Assert.Equal("30", Value("last"));
        Assert.Equal("10", Value("first"));
        Assert.Equal("10", Value("min"));
        Assert.Equal("20", Value("range"));
        Assert.Equal("60", Value("sum"));
        Assert.Equal("3", Value("count"));
        Assert.Equal("10", Value("sd"));
        Assert.Null(Value(null));           // a list of readings is not one number
        Assert.Null(Value("9"));            // no such reading
        Assert.Null(Value("nonsense"));
    }

    [Fact]
    public async Task A_summary_table_without_previous_or_change_does_not_load_the_previous_test_session()
    {
        Session(new DateTime(2026, 2, 1));
        var current = Session(new DateTime(2026, 3, 1));

        var context = await Build(current, Layout(Block("summaryTable", """{"columns":["test","result"]}""")));

        Assert.Null(context.Previous);
    }

    [Fact]
    public async Task Blocks_inside_columns_and_the_footer_count()
    {
        Session(new DateTime(2026, 2, 1));
        var current = Session(new DateTime(2026, 3, 1));
        var columns = Block("columns", """{"widths":[1,1]}""", "b9");
        columns.Children = new List<List<ReportBlock>> { new() { Block("summaryTable", """{"columns":["test","change"]}""", "b10") }, new() };
        var layout = new ReportLayout { Footer = { columns } };

        var context = await Build(current, layout);

        Assert.NotNull(context.Previous);
    }
}
