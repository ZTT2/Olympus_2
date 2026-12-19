using System.Net;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services.Assistant;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Services;

/// <summary>Draft a suite from a standards PDF (B4.15): the rules read tolerance lines; a limit never stays without a page and its words.</summary>
[Collection(FakeClaude.Collection)]
public class StandardDraftTests
{
    private static readonly string[] Pages =
    [
        "Title page of a made-up standard",
        "3.1 CT number accuracy\nWater CT number shall be within ± 4 HU of zero\nImage noise shall not exceed 10 HU\nSlice thickness constancy within ±10 %\nAnnual dose output at least 5 mGy\nBetween 0.5 and 1.5 mm for the thinnest slice"
    ];

    [Fact]
    public void Rules_read_tolerance_lines_with_page_and_section()
    {
        var tests = StandardDraft.Verify(StandardDraft.RulesPass(Pages), Pages);
        Assert.Equal(5, tests.Count);
        Assert.All(tests, t => Assert.Equal(2, t.Page));
        Assert.All(tests, t => Assert.Equal("CT number accuracy", t.Section));
        var water = tests.First(t => t.Name.StartsWith("Water"));
        Assert.Equal("-4", water.Min);
        Assert.Equal("4", water.Max);
        var noise = tests.First(t => t.Name.StartsWith("Image noise"));
        Assert.Null(noise.Min);
        Assert.Equal("10", noise.Max);
        var pct = tests.First(t => t.Name.StartsWith("Slice"));
        Assert.Equal("percenterror({x}, {reference})", pct.Formula);
        Assert.Equal(2, pct.Inputs.Count);
        Assert.Contains("0.5", tests.First(t => t.Name.StartsWith("Thinnest")).Min);
    }

    [Fact]
    public void A_limit_without_a_page_or_without_its_words_on_the_page_is_dropped()
    {
        var noPage = new StandardDraftTest { Name = "A", Kind = SuiteTest.Numeric, Max = "5", Evidence = "x", Reader = StandardDraftTest.ClaudeReader };
        var wrongWords = new StandardDraftTest { Name = "B", Kind = SuiteTest.Numeric, Max = "5", Page = 2, Evidence = "words that are not there", Reader = StandardDraftTest.ClaudeReader };
        var good = new StandardDraftTest { Name = "C", Kind = SuiteTest.Numeric, Max = "10", Page = 2, Evidence = "Image noise shall not exceed 10 HU", Reader = StandardDraftTest.ClaudeReader };
        var result = StandardDraft.Verify([noPage, wrongWords, good], Pages);
        Assert.False(result[0].HasLimit);
        Assert.Equal(SuiteTest.Informational, result[0].Kind);
        Assert.False(result[1].HasLimit);
        Assert.NotNull(result[1].Note);
        Assert.True(result[2].HasLimit);
        Assert.Equal(SuiteTest.Numeric, result[2].Kind);
    }

    [Fact]
    public void A_bad_formula_falls_back_to_the_plain_value_and_ids_stay_unique()
    {
        var bad = new StandardDraftTest
        {
            Name = "Noise", Kind = SuiteTest.Numeric, Max = "10", Page = 2, Evidence = "Image noise shall not exceed 10 HU",
            Formula = "{y} +", Inputs = { new SuiteInput { Id = "x", Label = "v" } }, Reader = StandardDraftTest.ClaudeReader
        };
        var v = StandardDraft.Verify([bad], Pages).Single();
        Assert.Equal("{x}", v.Formula);
        var taken = new HashSet<string> { "noise" };
        var tests = StandardDraft.ToSuiteTests([v, v], "Made-up standard", taken);
        Assert.Equal(["noise2", "noise3"], tests.Select(t => t.Id));
        Assert.Equal("Made-up standard, p. 2", tests[0].Reference);
        Assert.Equal("10", tests[0].Limits!.Max);
    }

    [Fact]
    public async Task Claude_answer_is_read_verified_and_marked_AI_made()
    {
        const string json = """
            [{"name":"Image noise","section":"CT","kind":"numeric","requirement":"Keep noise low.","inputs":[{"id":"x","label":"Noise","unit":"HU"}],
              "formula":"{x}","resultUnit":"HU","min":null,"max":10,"page":2,"evidence":"Image noise shall not exceed 10 HU"}]
            """;
        var handler = new FakeClaude.Handler(HttpStatusCode.OK, FakeClaude.Answer(json));
        await FakeClaude.With(true, handler, async () =>
        {
            var (tests, note) = await StandardDraftReader.ReadAsync(Pages, TestContext.Current.CancellationToken);
            var t = Assert.Single(tests);
            Assert.True(t.IsAiMade);
            Assert.Equal("10", t.Max);
            Assert.Contains("AI-made", note);
            Assert.Contains("Page 2", handler.Bodies.Single());
        });
    }

    [Fact]
    public async Task Without_a_key_or_when_offline_the_rules_read()
    {
        await FakeClaude.With(false, null, async () =>
        {
            var (tests, note) = await StandardDraftReader.ReadAsync(Pages, TestContext.Current.CancellationToken);
            Assert.Equal(5, tests.Count);
            Assert.Contains("No Claude key", note);
        });
        await FakeClaude.With(true, new FakeClaude.Offline(), async () =>
        {
            var (tests, note) = await StandardDraftReader.ReadAsync(Pages, TestContext.Current.CancellationToken);
            Assert.Equal(5, tests.Count);
            Assert.Contains("could not be reached", note);
        });
    }

    [Fact]
    public void A_limit_whose_numbers_are_not_in_its_words_is_dropped_and_marked_unverified()
    {
        var made = new StandardDraftTest { Name = "Noise", Kind = SuiteTest.Numeric, Max = "12", Page = 2, Evidence = "Image noise shall not exceed 10 HU", Reader = StandardDraftTest.ClaudeReader };
        var range = new StandardDraftTest { Name = "Water", Kind = SuiteTest.Numeric, Min = "-4", Max = "4", Page = 2, Evidence = "Water CT number shall be within ± 4 HU of zero", Reader = StandardDraftTest.ClaudeReader };
        var result = StandardDraft.Verify([made, range], Pages);
        Assert.Equal("Noise", result[0].Name);
        Assert.False(result[0].HasLimit);
        Assert.Equal(SuiteTest.Informational, result[0].Kind);
        Assert.Contains("Unverified", result[0].Note);
        Assert.Equal(("-4", "4"), (result[1].Min, result[1].Max));   // ±4 holds both signs
    }

    [Fact]
    public void A_thousands_comma_a_decimal_comma_and_whole_units_are_read()
    {
        string[] pages =
        [
            "Tube current shall not exceed 1,000 mA\nFocal spot size at most 1,5 mm\nExposure time at most 5 seconds\nDose length product at most 25 mGy·cm\nKerma length product at most 30 mGy.cm"
        ];
        var tests = StandardDraft.Verify(StandardDraft.RulesPass(pages), pages);
        Assert.Equal(5, tests.Count);
        Assert.Equal(("1000", "mA"), (tests[0].Max, tests[0].Unit));
        Assert.Equal(("1.5", "mm"), (tests[1].Max, tests[1].Unit));
        Assert.Equal("5", tests[2].Max);
        Assert.Null(tests[2].Unit);   // "s" is not read from "seconds"
        Assert.Equal("mGy·cm", tests[3].Unit);
        Assert.Equal("mGy.cm", tests[4].Unit);
        var answer = StandardDraft.ParseAnswer("""[{"name":"Tube current","max":"1,000","page":1,"evidence":"Tube current shall not exceed 1,000 mA"}]""");
        Assert.Equal("1000", StandardDraft.Verify(answer, pages).Single().Max);
    }

    /// <summary>Never answers, so the client's timeout ends the call.</summary>
    private sealed class Silent : System.Net.Http.HttpMessageHandler
    {
        protected override async Task<System.Net.Http.HttpResponseMessage> SendAsync(System.Net.Http.HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            throw new InvalidOperationException("not reached");
        }
    }

    [Fact]
    public async Task A_timeout_falls_back_to_the_rules()
    {
        var previous = StandardDraftReader.Timeout;
        StandardDraftReader.Timeout = TimeSpan.FromMilliseconds(50);
        try
        {
            await FakeClaude.With(true, new Silent(), async () =>
            {
                var (tests, note) = await StandardDraftReader.ReadAsync(Pages, TestContext.Current.CancellationToken);
                Assert.Equal(5, tests.Count);
                Assert.Contains("did not answer in time", note);
            });
        }
        finally
        {
            StandardDraftReader.Timeout = previous;
        }
    }
}
