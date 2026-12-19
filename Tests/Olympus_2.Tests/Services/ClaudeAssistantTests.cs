using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;
using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;
using Olympus_2.Models.Documents;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Services.Assistant;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Services;

/// <summary>
/// The Claude assistant block (<see cref="ClaudeClient"/>) and its two users: Fill from Document (RES.06) and Ask Olympus (SHL.20).
/// Every call goes to a fake HTTP handler: no test reaches the real API. All tests that change the client's static store and handler
/// are in this one class, so they never run at the same time.
/// </summary>
[Collection(Olympus_2.Tests.TestSupport.FakeClaude.Collection)]
public class ClaudeAssistantTests
{
    private const string TestKey = "sk-ant-test-key-123";

    /// <summary>A handler that records each request and answers with a fixed status and body.</summary>
    private sealed class FakeHandler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public List<(HttpRequestMessage Request, string Body)> Requests { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add((request, request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken)));
            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }

    /// <summary>A handler that fails like a computer with no network.</summary>
    private sealed class OfflineHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new HttpRequestException("No route to host");
    }

    private static string TextAnswer(string text) =>
        new JsonObject
        {
            ["stop_reason"] = "end_turn",
            ["content"] = new JsonArray(new JsonObject { ["type"] = "thinking", ["thinking"] = "" }, new JsonObject { ["type"] = "text", ["text"] = text })
        }.ToJsonString();

    /// <summary>Runs <paramref name="body"/> with an in-memory store (with a key when <paramref name="withKey"/>) and <paramref name="handler"/>.</summary>
    private static async Task WithClient(bool withKey, HttpMessageHandler? handler, Func<Task> body)
    {
        var store = new InMemorySecrets();
        var previousStore = ClaudeClient.Store;
        var previousHandler = ClaudeClient.Handler;
        ClaudeClient.Store = () => ("install-1", store);
        ClaudeClient.Handler = handler is null ? () => new OfflineHandler() : () => handler;
        try
        {
            if (withKey) ClaudeClient.Save(TestKey, null);
            await body();
        }
        finally
        {
            ClaudeClient.Store = previousStore;
            ClaudeClient.Handler = previousHandler;
        }
    }

    [Fact]
    public async Task The_key_lives_in_the_device_secret_store_and_a_blank_key_keeps_it()
    {
        await WithClient(false, null, () =>
        {
            Assert.False(ClaudeClient.HasKey);
            ClaudeClient.Save("sk-test", null);
            Assert.True(ClaudeClient.HasKey);
            Assert.Equal(ClaudeClient.DefaultModel, ClaudeClient.Model);
            ClaudeClient.Save("", "claude-other");
            Assert.True(ClaudeClient.HasKey);
            Assert.Equal("claude-other", ClaudeClient.Model);
            ClaudeClient.RemoveKey();
            Assert.False(ClaudeClient.HasKey);
            return Task.CompletedTask;
        });
    }

    [Fact]
    public async Task A_call_sends_the_key_in_a_header_only_and_the_text_scrubbed()
    {
        var handler = new FakeHandler(HttpStatusCode.OK, TextAnswer("Hello"));
        await WithClient(true, handler, async () =>
        {
            var answer = await ClaudeClient.AskAsync("Be brief.", "Patient name: Jane Doe, call 555-123-4567 about CT 1", 512,
                TimeSpan.FromSeconds(5), cancel: TestContext.Current.CancellationToken);
            Assert.Equal("Hello", answer);   // the thinking block is left out

            var (request, body) = Assert.Single(handler.Requests);
            Assert.Equal(ClaudeClient.Endpoint, request.RequestUri!.ToString());
            Assert.DoesNotContain(TestKey, request.RequestUri.ToString());
            Assert.Equal(TestKey, Assert.Single(request.Headers.GetValues("x-api-key")));
            Assert.DoesNotContain(TestKey, body);
            Assert.DoesNotContain("Jane", body);
            Assert.DoesNotContain("555-123-4567", body);
            Assert.Contains("CT 1", body);

            var json = JsonNode.Parse(body)!;
            Assert.Equal("claude-opus-5-5", json["model"]!.GetValue<string>());
            Assert.Equal("Be brief.", json["system"]!.GetValue<string>());
            Assert.Equal("default", json["fallbacks"]!.GetValue<string>());
            Assert.Contains("server-side-fallback", Assert.Single(request.Headers.GetValues("anthropic-beta")));
        });
    }

    [Fact]
    public async Task Errors_refusals_and_no_key_become_typed_failures_without_the_key()
    {
        await WithClient(false, new FakeHandler(HttpStatusCode.OK, TextAnswer("x")), async () =>
            await Assert.ThrowsAsync<InvalidOperationException>(() => ClaudeClient.AskAsync(null, "q", 64, TimeSpan.FromSeconds(5), cancel: TestContext.Current.CancellationToken)));

        await WithClient(true, new FakeHandler(HttpStatusCode.Unauthorized, """{"type":"error"}"""), async () =>
        {
            var e = await Assert.ThrowsAsync<ClaudeApiException>(() => ClaudeClient.AskAsync(null, "q", 64, TimeSpan.FromSeconds(5), cancel: TestContext.Current.CancellationToken));
            Assert.Equal(401, e.Status);
            Assert.DoesNotContain(TestKey, e.ToString());
        });

        await WithClient(true, new FakeHandler(HttpStatusCode.OK, """{"stop_reason":"refusal","content":[]}"""), async () =>
            await Assert.ThrowsAsync<ClaudeApiException>(() => ClaudeClient.AskAsync(null, "q", 64, TimeSpan.FromSeconds(5), cancel: TestContext.Current.CancellationToken)));

        await WithClient(true, new OfflineHandler(), async () =>
            await Assert.ThrowsAsync<ClaudeApiException>(() => ClaudeClient.AskAsync(null, "q", 64, TimeSpan.FromSeconds(5), cancel: TestContext.Current.CancellationToken)));
    }

    [Fact]
    public void Patient_identifiers_mail_and_phone_numbers_are_cut_but_spec_values_stay()
    {
        var (text, removed) = AssistantPrivacy.Scrub(
            "Patient: John Smith\nMRN 00123456\nDOB 1950-01-02\nAccession no. A998877\nmail jo@example.org, tel +44 20 7946 0958");
        Assert.Equal(6, removed);
        foreach (var gone in new[] { "John", "00123456", "1950-01-02", "A998877", "jo@example.org", "7946" }) Assert.DoesNotContain(gone, text);

        const string spec = "Tube voltage 40 50 60 70 80 90 kV\nPatient dose index CTDIvol 12.5 mGy\nFocal spot 0.6 / 1.2 mm";
        Assert.Equal((spec, 0), AssistantPrivacy.Scrub(spec));
    }

    [Fact]
    public async Task Fill_from_Document_reads_proposals_through_the_shared_client_marked_AI_made()
    {
        ReferenceField[] fields = [new("maxKvp", "Max tube potential", "Generator", ReferenceFieldKind.Number, Unit: "kV")];
        var answer = """[{"key":"maxKvp","value":"150","page":2,"evidence":"Tube voltage 150 kV"}]""";
        var handler = new FakeHandler(HttpStatusCode.OK, TextAnswer("Here you are:\n```json\n" + answer + "\n```"));
        await WithClient(true, handler, async () =>
        {
            var proposal = Assert.Single(await ClaudeSpecReader.ReadAsync(["Ysio", "Tube voltage 150 kV"], fields, TestContext.Current.CancellationToken));
            Assert.Equal(("maxKvp", "150", 2, SpecProposal.ClaudeReader), (proposal.Key, proposal.Value, proposal.Page!.Value, proposal.Reader));
            var row = new SpecProposalRow(proposal, new CommunityToolkit.Mvvm.Input.RelayCommand(() => { }),
                new CommunityToolkit.Mvvm.Input.RelayCommand(() => { }));
            Assert.True(row.IsAiMade);
            Assert.Contains("AI-made", row.Detail);
            Assert.Contains("Tube voltage 150 kV", Assert.Single(handler.Requests).Body);
        });
    }

    [Fact]
    public void A_question_is_told_apart_from_search_words()
    {
        Assert.True(AskOlympus.LooksLikeQuestion("which CT units are overdue at North Clinic?"));
        Assert.True(AskOlympus.LooksLikeQuestion("show mammo units due soon"));
        Assert.True(AskOlympus.LooksLikeQuestion("CT units overdue at North?"));
        Assert.False(AskOlympus.LooksLikeQuestion("Aquilion North"));
        Assert.False(AskOlympus.LooksLikeQuestion("u: in:north which ct?"));
        Assert.False(AskOlympus.LooksLikeQuestion("what?"));
    }

    private static SearchIndex Index()
    {
        var index = new SearchIndex();
        void Site(int id, string name, string shortcode) =>
            index.Entries.Add((new SearchHit(SearchHit.Site, name, "", id, id), new[] { name.ToLowerInvariant(), shortcode.ToLowerInvariant(), "", "", "" }));
        void Unit(int id, int site, string siteName, string modality, string make, string model, string status)
        {
            var hit = new SearchHit(SearchHit.Unit, $"{make} {model} · {modality}", siteName, id, site, id) { Status = status };
            index.Entries.Add((hit, new[] { make.ToLowerInvariant(), model.ToLowerInvariant(), modality.ToLowerInvariant(), siteName.ToLowerInvariant() }));
            index.Units.Add(new AskUnit(hit, modality, make, model));
        }

        Site(1, "North Clinic", "NC");
        Site(2, "South Hospital", "SH");
        Unit(10, 1, "North Clinic", Modalities.CT, "Canon", "Aquilion", UnitStatusWord.Overdue);
        Unit(11, 1, "North Clinic", Modalities.CT, "GE", "Revolution EVO", UnitStatusWord.Overdue);
        Unit(12, 1, "North Clinic", Modalities.CT, "Siemens", "Somatom", UnitStatusWord.Current);
        Unit(13, 1, "North Clinic", Modalities.MammoRoom, "Hologic", "3Dimensions", UnitStatusWord.Overdue);
        Unit(14, 2, "South Hospital", Modalities.CT, "Siemens", "Force", UnitStatusWord.Overdue);
        return index;
    }

    [Fact]
    public void The_rules_read_the_mock_up_question_into_filters_and_list_only_those_units()
    {
        var index = Index();
        var filter = AskOlympus.ReadByRules("which CT units are overdue at North Clinic?", index);
        Assert.Equal([ModalityGroup.CT], filter.Modalities);
        Assert.Equal([UnitStatusWord.Overdue], filter.Statuses);
        Assert.Equal("North Clinic", filter.Site);
        Assert.False(filter.ReadByAi);

        var answer = AskOlympus.Answer(index, filter);
        Assert.Equal(new[] { 10, 11 }, answer.Select(h => h.Id).Order());
        Assert.Contains("2 units", answer[0].GroupHeader);
        Assert.Contains("read by rules", answer[0].GroupHeader);

        // A shortcode, a make and a site named before the status.
        var siemens = AskOlympus.ReadByRules("show siemens units at south that are overdue", index);
        Assert.Equal("Siemens", siemens.Make);
        Assert.Equal("South Hospital", siemens.Site);
        Assert.Equal([14], AskOlympus.Answer(index, siemens).Select(h => h.Id));

        var none = AskOlympus.Answer(index, AskOlympus.ReadByRules("which dental units are retired?", index));
        Assert.Equal(SearchHit.Ask, Assert.Single(none).Kind);
        Assert.Null(none[0].AskQuestion);
        Assert.Equal("Olympus could not read this question",
            Assert.Single(AskOlympus.Answer(index, AskOlympus.ReadByRules("what is the weather like?", index))).Title);
    }

    [Fact]
    public void A_Claude_answer_keeps_only_allowed_values_and_is_marked_AI_made()
    {
        var filter = AskOlympus.ParseClaude(JsonNode.Parse("""{"modalities":["ct","PET-CT"],"statuses":["overdue","late"],"site":"north","make":null}"""))!;
        Assert.Equal([ModalityGroup.CT], filter.Modalities);
        Assert.Equal([UnitStatusWord.Overdue], filter.Statuses);
        Assert.Equal("north", filter.Site);
        Assert.True(filter.ReadByAi);
        var answer = AskOlympus.Answer(Index(), filter);
        Assert.Equal(2, answer.Count);
        Assert.Contains("AI-made", answer[0].GroupHeader);
        Assert.Null(AskOlympus.ParseClaude(JsonNode.Parse("[1,2]")));
    }

    [Fact]
    public async Task Ask_Olympus_sends_only_the_question_and_falls_back_to_the_rules()
    {
        var index = Index();
        var handler = new FakeHandler(HttpStatusCode.OK, TextAnswer("""{"modalities":["Mammography"],"statuses":[],"site":null,"make":null}"""));
        await WithClient(true, handler, async () =>
        {
            var (filter, note) = await AskOlympusReader.ReadAsync("which mammo units are there?", index, TestContext.Current.CancellationToken);
            Assert.True(filter.ReadByAi);
            Assert.Null(note);
            Assert.Equal([ModalityGroup.Mammography], filter.Modalities);
            var body = Assert.Single(handler.Requests).Body;
            Assert.Contains("which mammo units are there?", body);
            foreach (var local in new[] { "North Clinic", "South Hospital", "Aquilion", "Hologic" }) Assert.DoesNotContain(local, body);
        });

        await WithClient(true, new OfflineHandler(), async () =>
        {
            var (filter, note) = await AskOlympusReader.ReadAsync("which CT units are overdue at North Clinic?", index, TestContext.Current.CancellationToken);
            Assert.False(filter.ReadByAi);
            Assert.Contains("rules", note);
            Assert.Equal(2, AskOlympus.Answer(index, filter, note).Count);
        });

        await WithClient(false, new FakeHandler(HttpStatusCode.OK, TextAnswer("{}")), async () =>
        {
            var (filter, note) = await AskOlympusReader.ReadAsync("which CT units are overdue?", index, TestContext.Current.CancellationToken);
            Assert.False(filter.ReadByAi);
            Assert.Null(note);
        });
    }

    [AvaloniaFact]
    public async Task A_question_in_the_search_box_gets_the_Ask_row_and_opening_it_lists_the_units()
    {
        using var db = TestDatabase.Create();
        db.AddSiteAndUnit("Harbour Clinic", "SN-ASK-1");
        GlobalConfig.currentUser = new User { UserId = 9001, Username = "phys", FirstName = "Test", AccessLevel = AccessLevels.Physicist };
        try
        {
            await WithClient(false, null, async () =>
            {
                var home = new HomeViewModel(new PageFactory(name => new PageViewModel { PageName = name }));
                home.SearchText = "which x-ray units are at Harbour Clinic?";
                var ask = home.SearchResults[0];
                Assert.Equal(SearchHit.Ask, ask.Kind);
                Assert.Contains("no AI", ask.Subtitle);
                Assert.Same(ask, home.SelectedHit);

                home.OpenSearchHit(ask);
                for (var i = 0; i < 50 && home.IsAsking; i++) await Task.Delay(20, TestContext.Current.CancellationToken);
                var unit = Assert.Single(home.SearchResults);
                Assert.Equal(SearchHit.Unit, unit.Kind);
                Assert.Contains("Harbour Clinic", unit.GroupHeader);
                Assert.True(home.IsSearchOpen);
            });
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
