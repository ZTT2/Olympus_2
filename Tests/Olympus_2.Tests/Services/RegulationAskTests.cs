using System.Net;
using Olympus_2.Models.Compliance;
using Olympus_2.Services.Assistant;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Services;

/// <summary>Ask the regulations (B4.16): keyword search over the stored rows, the Claude path with its checks, and the question box.</summary>
[Collection(FakeClaude.Collection)]
public class RegulationAskTests
{
    private static RegulationPassage P(string id, string place, string modality, string title, string text, string citation = "10 CFR 1", string? limit = null, string? how = null) =>
        new(id, place, modality, "Requirement", title, text, limit, how, citation, "https://example.test/" + id);

    private static readonly IReadOnlyList<RegulationPassage> Rows =
    [
        P("R1", "Federal", "General", "Dose limits", "Occupational dose limit for adults, whole body", "10 CFR 20.1201", "5 rem (0.05 Sv)", "Per year"),
        P("R2", "Texas", "X-Ray", "Testing and QC", "Radiographic units are tested by a medical physicist", "25 TAC 289.227", null, "Every 12 months"),
        P("R3", "Texas", "Fluoroscopy", "Testing and QC", "Fluoroscopic equipment is surveyed annually by a qualified physicist", "25 TAC 289.227(p)", null, "Annually"),
        P("R4", "Ohio", "Dental", "Equipment", "Intraoral dental units must have a leaded apron available", "OAC 3701"),
    ];

    [Fact]
    public void Terms_drop_stop_words_and_plurals_and_matching_ranks_title_over_body()
    {
        Assert.Equal(new[] { "fluoroscopy", "unit", "test" }, RegulationAsk.Terms("How often must a fluoroscopy unit be tested?").Select(t => t == "tested" ? "test" : t));
        var found = RegulationAsk.Match("how often are fluoroscopy units surveyed by a physicist", Rows);
        Assert.Equal("R3", found[0].Passage.Ref);
        Assert.DoesNotContain(found, m => m.Passage.Ref == "R4" && m.Score >= found[0].Score);
        Assert.Empty(RegulationAsk.Match("tattoo parlour licensing", Rows));
        Assert.Empty(RegulationAsk.Match("   ", Rows));
    }

    [Fact]
    public void A_prefix_matches_so_annual_finds_annually_and_the_number_of_rows_is_capped()
    {
        Assert.Contains(RegulationAsk.Match("annual", Rows), m => m.Passage.Ref == "R3");
        var many = Enumerable.Range(1, 20).Select(i => P("R" + i, "Federal", "General", "Dose", "dose rule " + i)).ToList();
        Assert.Equal(RegulationAsk.MaxMatches, RegulationAsk.Match("dose", many).Count);
    }

    [Theory]
    [InlineData("Your unit complies with 25 TAC 289.227 [R2].", true)]
    [InlineData("The practice is in compliance [R2].", true)]
    [InlineData("This unit is not compliant [R2].", true)]
    [InlineData("It is legal to operate it [R2].", true)]
    [InlineData("Radiographic units are tested by a medical physicist every 12 months [R2].", false)]
    [InlineData("The rows require annual surveys [R3]; compliance is for the physicist to judge.", false)]
    [InlineData("A survey every year meets the requirement [R3].", true)]
    [InlineData("An annual survey satisfies the rule [R3].", true)]
    [InlineData("A 12-month interval is acceptable [R3].", true)]
    [InlineData("The unit passes if it was surveyed this year [R3].", true)]
    [InlineData("Operating without a survey is permitted for 30 days [R3].", true)]
    [InlineData("The practice complies [R3].", true)]
    public void An_answer_that_states_a_ruling_is_caught(string answer, bool ruling) => Assert.Equal(ruling, RegulationAsk.MakesRuling(answer));

    [Fact]
    public void Passages_read_the_built_in_requirements_and_regulations_of_the_chosen_places_only()
    {
        using var db = TestDatabase.Create();
        var federal = RegulationAsk.Passages(new HashSet<string> { RegulationLibrary.Federal });
        Assert.NotEmpty(federal);
        Assert.All(federal, p => Assert.Equal(RegulationLibrary.Federal, p.Jurisdiction));
        Assert.All(federal, p => Assert.False(string.IsNullOrWhiteSpace(p.Citation)));
        Assert.True(RegulationAsk.Passages(null).Count > federal.Count);
        Assert.Equal(federal.Count, federal.Select(p => p.Ref).Distinct().Count());
    }

    [Fact]
    public async Task Without_a_key_the_rows_answer_and_never_claim_to_be_AI()
    {
        var answer = await RegulationAskReader.AskAsync("how often are fluoroscopy units surveyed", Rows, TestContext.Current.CancellationToken);
        Assert.False(answer.AiMade);
        Assert.Equal("R3", answer.Cited[0].Passage.Ref);
        Assert.Contains("stored row", answer.Text);
        Assert.DoesNotContain("compl", answer.Text, StringComparison.OrdinalIgnoreCase);
        var none = await RegulationAskReader.AskAsync("tattoo parlour licensing", Rows, TestContext.Current.CancellationToken);
        Assert.Empty(none.Cited);
        Assert.StartsWith("No stored row", none.Text);
    }

    [Fact]
    public async Task Claude_answers_from_the_rows_sent_and_the_answer_must_cite_a_sent_row()
    {
        var handler = new FakeClaude.Handler(HttpStatusCode.OK, FakeClaude.Answer("Fluoroscopic equipment is surveyed annually by a qualified physicist [R3]."));
        await FakeClaude.With(true, handler, async () =>
        {
            var answer = await RegulationAskReader.AskAsync("how often are fluoroscopy units surveyed", Rows, TestContext.Current.CancellationToken);
            Assert.True(answer.AiMade);
            Assert.Equal("R3", answer.Cited.Single().Passage.Ref);
            Assert.Contains("25 TAC 289.227(p)", handler.Bodies[0]);
            Assert.DoesNotContain("Occupational dose", handler.Bodies[0]);   // R1 does not match the question, so it is not sent
        });
    }

    [Theory]
    [InlineData("It is surveyed annually.")]                                         // cites nothing
    [InlineData("It is surveyed annually [R9].")]                                    // cites a row that was not sent
    [InlineData("Your unit complies with the annual survey rule [R3].")]             // a ruling
    [InlineData("It is surveyed annually [R3]. Most inspectors also want a written report.")]   // a sentence without a citation
    public async Task A_Claude_answer_that_fails_the_checks_is_replaced_by_the_rows(string bad)
    {
        await FakeClaude.With(true, new FakeClaude.Handler(HttpStatusCode.OK, FakeClaude.Answer(bad)), async () =>
        {
            var answer = await RegulationAskReader.AskAsync("how often are fluoroscopy units surveyed", Rows, TestContext.Current.CancellationToken);
            Assert.False(answer.AiMade);
            Assert.NotNull(answer.Note);
            Assert.Equal("R3", answer.Cited[0].Passage.Ref);
        });
    }

    [Fact]
    public async Task When_the_call_fails_the_rows_answer_with_a_note()
    {
        await FakeClaude.With(true, null, async () =>
        {
            var answer = await RegulationAskReader.AskAsync("how often are fluoroscopy units surveyed", Rows, TestContext.Current.CancellationToken);
            Assert.False(answer.AiMade);
            Assert.Contains("could not be reached", answer.Note);
        });
    }

    [Fact]
    public async Task The_question_box_scopes_to_the_page_and_federal_unless_every_jurisdiction_is_asked()
    {
        IReadOnlySet<string>? seen = null;
        var opened = new List<string?>();
        var vm = new RegulationAskViewModel(() => "Texas", opened.Add, scope => { seen = scope; return Rows; });
        Assert.False(vm.AskCommand.CanExecute(null));
        vm.Question = "how often are fluoroscopy units surveyed";
        Assert.True(vm.AskCommand.CanExecute(null));
        Assert.Equal("Texas and Federal", vm.ScopeText);
        await vm.AskCommand.ExecuteAsync(null);
        Assert.Contains("Texas", seen!);
        Assert.Contains("Federal", seen!);
        Assert.True(vm.HasAnswer);
        Assert.Equal("R3", vm.Rows[0].Ref);
        Assert.Contains("not legal advice", vm.Disclaimer);
        vm.OpenLinkCommand.Execute(vm.Rows[0].Url);
        Assert.Equal(["https://example.test/R3"], opened);

        vm.AllJurisdictions = true;
        await vm.AskCommand.ExecuteAsync(null);
        Assert.Null(seen);
        vm.ClearCommand.Execute(null);
        Assert.False(vm.HasAnswer);
        Assert.Empty(vm.Question);
    }

    [Fact]
    public void Every_sentence_must_cite_a_row_that_was_sent()
    {
        var sent = RegulationAsk.Match("how often are fluoroscopy units surveyed", Rows);
        Assert.NotNull(RegulationAskReader.CitedRows("Fluoroscopy units are surveyed annually [R3]. The survey is done by a physicist. [R3]", sent));
        Assert.Null(RegulationAskReader.CitedRows("Fluoroscopy units are surveyed annually [R3]. The survey is done by a physicist.", sent));
        Assert.Null(RegulationAskReader.CitedRows("Fluoroscopy units are surveyed annually [R3].\nAsk your inspector.", sent));
    }
}
