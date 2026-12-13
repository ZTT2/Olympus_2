using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>
/// The client Messages endpoints (<c>/client/conversations…</c>): a client account reads and writes only its own sites'
/// conversations; another site's conversation looks missing for every call. Writes go through the push checks, so a client sends
/// Site messages and marks only its own reads. The fixture's clock reads 8 Nov 2026 12:00 UTC.
/// </summary>
public sealed class ClientMessagesTests : IDisposable
{
    private readonly ServiceFixture _s = new();

    public void Dispose() => _s.Dispose();

    private SyncDriver _admin = null!;
    private readonly string _adminUid = NewUid();
    private readonly string _siteA = NewUid(), _siteB = NewUid();
    private readonly string _talkA = NewUid(), _talkB = NewUid(), _practiceA1 = NewUid(), _practiceA2 = NewUid(), _practiceB = NewUid();

    private IRowStore Store => _s.Get<IRowStore>();

    private async Task SetUpAsync()
    {
        _s.AddAccount("admin", AccessLevel.Administrator);
        _admin = new SyncDriver(_s, await _s.SignInAsync("admin"));
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(User(_adminUid, "admin", AccessLevel.Administrator))).Status);
        var response = await _admin.PushAsync(Site(_siteA, "Alpha"), Site(_siteB, "Bravo"),
            Conversation(_talkA, _siteA, "Room 2 door"), Conversation(_talkB, _siteB, "Bravo only"),
            Message(_practiceA1, _talkA, "First", "2026-11-08 09:00:00"), Message(_practiceA2, _talkA, "Second", "2026-11-08 09:30:00"),
            Message(_practiceB, _talkB, "Secret of Bravo", "2026-11-08 09:00:00"));
        Assert.All(response.Results, r => Assert.Equal(ChangeStatus.Accepted, r.Status));
    }

    private async Task<(SyncDriver Driver, string UserUid)> ClientAsync(string name, params string[] sites)
    {
        _s.AddAccount(name, AccessLevel.Client);
        var uid = NewUid();
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(User(uid, name, AccessLevel.Client, sites))).Status);
        return (new SyncDriver(_s, await _s.SignInAsync(name, device: name + " PC")), uid);
    }

    private PushChange Conversation(string uid, string site, string subject) =>
        Up("Conversations", uid, Row(("SiteID", Link(site)), ("Subject", subject), ("Kind", ClientWrites.MessageConversation), ("RequestID", null),
            ("TestIssueID", null), ("StartedByUserID", Link(_adminUid)), ("StartedByName", "Admin"), ("StartedDate", "2026-11-08 08:00:00"),
            ("AssignedUserID", null)));

    private PushChange Message(string uid, string conversation, string body, string sent) =>
        Up("Messages", uid, Row(("ConversationID", Link(conversation)), ("Side", ClientWrites.PracticeSide), ("Body", body),
            ("SentByUserID", Link(_adminUid)), ("SentByName", "Admin"), ("SentDate", sent), ("UnitID", null), ("TestSessionID", null),
            ("ReportDeliveryID", null), ("TestIssueID", null)));

    private async Task<T> GetAsync<T>(SyncDriver driver, string url)
    {
        var response = await _s.GetAsync(url, driver.Session);
        Assert.True(response.IsSuccessStatusCode, $"{url}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync<T>(Json))!;
    }

    private Task<HttpResponseMessage> PostAsync(SyncDriver driver, string url, object body) =>
        _s.SendAsync(HttpMethod.Post, url, driver.Session, JsonContent.Create(body, options: Json));

    private async Task<ClientWriteAnswer> PostOkAsync(SyncDriver driver, string url, object body)
    {
        var response = await PostAsync(driver, url, body);
        Assert.True(response.IsSuccessStatusCode, $"{url}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync<ClientWriteAnswer>(Json))!;
    }

    private static async Task ErrorAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal(code, (await response.Content.ReadFromJsonAsync<JsonObject>())!["error"]!.GetValue<string>());
    }

    private string StoredText(string uid, string column) =>
        SyncPayload.Row(JsonNode.Parse(Store.Find(uid)!.Payload)!.AsObject())[column] is JsonValue v ? v.GetValue<string>() : "";

    private string? StoredLink(string uid, string column) => SyncPayload.LinkUid(SyncPayload.Row(JsonNode.Parse(Store.Find(uid)!.Payload)!.AsObject()), column);

    [Fact]
    public async Task A_client_lists_only_its_own_sites_conversations_with_unread_counts()
    {
        await SetUpAsync();
        var (client, _) = await ClientAsync("cli", _siteA);

        var list = await GetAsync<ClientConversationsResponse>(client, "/client/conversations");

        var only = Assert.Single(list.Conversations);
        Assert.Equal((_talkA, "Alpha", "Room 2 door", 2, 2, "Second"), (only.ConversationUid, only.SiteName, only.Subject, only.MessageCount, only.Unread,
            only.LastPreview));
        Assert.Equal("2026-11-08 09:30:00", only.LastActivity);
        Assert.Equal(2, list.Unread);

        var staff = await GetAsync<ClientConversationsResponse>(_admin, "/client/conversations");
        Assert.Equal(new[] { _talkA, _talkB }.Order(), staff.Conversations.Select(c => c.ConversationUid).Order());
        Assert.Equal(0, staff.Unread);   // its own messages are never unread
    }

    [Fact]
    public async Task Another_sites_conversation_looks_missing_to_every_call_and_nothing_is_written()
    {
        await SetUpAsync();
        var (client, _) = await ClientAsync("cli", _siteA);
        var before = Store.ReadAfter(0, 10_000, null).Count;

        await ErrorAsync(await _s.GetAsync($"/client/conversations/{_talkB}", client.Session), HttpStatusCode.NotFound, "not_found");
        await ErrorAsync(await PostAsync(client, $"/client/conversations/{_talkB}/messages", new ClientSendMessage("Let me in")),
            HttpStatusCode.NotFound, "not_found");
        await ErrorAsync(await PostAsync(client, $"/client/conversations/{_talkB}/read", new ClientMarkRead()), HttpStatusCode.NotFound, "not_found");
        await ErrorAsync(await PostAsync(client, "/client/conversations", new ClientStartConversation(_siteB, "Hi", "Hello")),
            HttpStatusCode.NotFound, "not_found");
        await ErrorAsync(await _s.GetAsync($"/client/conversations/{NewUid()}", client.Session), HttpStatusCode.NotFound, "not_found");

        Assert.Equal(before, Store.ReadAfter(0, 10_000, null).Count);
    }

    [Fact]
    public async Task Two_clients_of_different_sites_never_see_each_others_conversations()
    {
        await SetUpAsync();
        var (alpha, _) = await ClientAsync("alpha", _siteA);
        var (bravo, _) = await ClientAsync("bravo", _siteB);
        var started = await PostOkAsync(alpha, "/client/conversations", new ClientStartConversation(_siteA, "Alpha's question", "Is room 2 safe?"));

        var bravoList = await GetAsync<ClientConversationsResponse>(bravo, "/client/conversations");

        Assert.Equal(new[] { _talkB }, bravoList.Conversations.Select(c => c.ConversationUid));
        await ErrorAsync(await _s.GetAsync($"/client/conversations/{started.Uid}", bravo.Session), HttpStatusCode.NotFound, "not_found");
        await ErrorAsync(await PostAsync(bravo, $"/client/conversations/{started.Uid}/messages", new ClientSendMessage("Me too")),
            HttpStatusCode.NotFound, "not_found");
    }

    [Fact]
    public async Task A_client_sends_a_site_message_in_its_own_sites_conversation_through_the_push_checks()
    {
        await SetUpAsync();
        var (client, me) = await ClientAsync("cli", _siteA);

        var sent = await PostOkAsync(client, $"/client/conversations/{_talkA}/messages", new ClientSendMessage("  Door fixed  ", "2026-11-08 14:15:00"));

        Assert.Equal(ClientWrites.SiteSide, StoredText(sent.Uid!, "Side"));
        Assert.Equal("Door fixed", StoredText(sent.Uid!, "Body"));
        Assert.Equal("2026-11-08 14:15:00", StoredText(sent.Uid!, "SentDate"));   // the sender's own clock
        Assert.Equal(me, StoredLink(sent.Uid!, "SentByUserID"));
        Assert.Equal(_talkA, StoredLink(sent.Uid!, "ConversationID"));

        var detail = await GetAsync<ClientConversationDetail>(client, $"/client/conversations/{_talkA}");
        Assert.Equal(new[] { _practiceA1, _practiceA2, sent.Uid }, detail.Messages.Select(m => m.MessageUid));
        Assert.Equal(new[] { false, false, true }, detail.Messages.Select(m => m.Mine));
        Assert.Equal(new[] { ClientWrites.PracticeSide, ClientWrites.PracticeSide, ClientWrites.SiteSide }, detail.Messages.Select(m => m.Side));
        Assert.Equal(2, detail.Conversation.Unread);   // its own message is never unread

        // The staff side sees it as an unread site message, and answers with a practice message through the same endpoint.
        var staffList = await GetAsync<ClientConversationsResponse>(_admin, "/client/conversations");
        Assert.Equal(1, staffList.Conversations.Single(c => c.ConversationUid == _talkA).Unread);
        var answer = await PostOkAsync(_admin, $"/client/conversations/{_talkA}/messages", new ClientSendMessage("Thanks"));
        Assert.Equal(ClientWrites.PracticeSide, StoredText(answer.Uid!, "Side"));
    }

    [Fact]
    public async Task A_client_starts_a_conversation_on_its_own_site_with_its_first_message()
    {
        await SetUpAsync();
        var (client, me) = await ClientAsync("cli", _siteA);

        var started = await PostOkAsync(client, "/client/conversations", new ClientStartConversation(_siteA, "New CT", "When can you test it?"));

        Assert.Equal((_siteA, me, ClientWrites.MessageConversation), (StoredLink(started.Uid!, "SiteID"), StoredLink(started.Uid!, "StartedByUserID"),
            StoredText(started.Uid!, "Kind")));
        var detail = await GetAsync<ClientConversationDetail>(client, $"/client/conversations/{started.Uid}");
        Assert.Equal("New CT", detail.Conversation.Subject);
        var first = Assert.Single(detail.Messages);
        Assert.Equal(("When can you test it?", true, ClientWrites.SiteSide), (first.Body, first.Mine, first.Side));
    }

    [Fact]
    public async Task Mark_read_adds_only_the_accounts_own_read_marks_once()
    {
        await SetUpAsync();
        var (client, me) = await ClientAsync("cli", _siteA);
        var (colleague, _) = await ClientAsync("colleague", _siteA);

        var marked = await PostOkAsync(client, $"/client/conversations/{_talkA}/read", new ClientMarkRead("2026-11-08 13:00:00"));
        var again = await PostOkAsync(client, $"/client/conversations/{_talkA}/read", new ClientMarkRead());

        Assert.Equal((2, 0), (marked.Marked, again.Marked));
        var reads = Store.ReadAfter(0, 10_000, null).Where(r => r.Table == "MessageReads" && !r.Deleted).ToList();
        Assert.Equal(2, reads.Count);
        Assert.All(reads, r => Assert.Equal(me, StoredLink(r.Uid, "UserID")));
        Assert.Equal(0, (await GetAsync<ClientConversationsResponse>(client, "/client/conversations")).Unread);
        Assert.Equal(2, (await GetAsync<ClientConversationsResponse>(colleague, "/client/conversations")).Unread);   // read marks are per person

        // The staff side sees who read its messages.
        var detail = await GetAsync<ClientConversationDetail>(_admin, $"/client/conversations/{_talkA}");
        Assert.All(detail.Messages, m => Assert.Equal(new[] { "cli" }, m.ReadBy));
    }

    [Theory]
    [InlineData("", null, "invalid_request")]
    [InlineData("   ", null, "invalid_request")]
    [InlineData("Hello", "8 Nov 2026 14:00", "invalid_time")]
    [InlineData("Hello", "2026-11-09 06:00:00", "invalid_time")]   // 18 hours ahead of UTC
    public async Task A_send_with_no_text_or_a_bad_local_time_is_refused(string body, string? localTime, string error)
    {
        await SetUpAsync();
        var (client, _) = await ClientAsync("cli", _siteA);

        await ErrorAsync(await PostAsync(client, $"/client/conversations/{_talkA}/messages", new ClientSendMessage(body, localTime)),
            HttpStatusCode.BadRequest, error);
    }

    [Fact]
    public async Task A_send_the_push_checks_refuse_is_refused_and_not_stored()
    {
        await SetUpAsync();
        var (client, _) = await ClientAsync("cli", _siteA);
        var before = Store.ReadAfter(0, 10_000, null).Count;

        // The endpoint itself takes any text; the client-writes check allows at most 10,000 characters in a message.
        var response = await PostAsync(client, $"/client/conversations/{_talkA}/messages", new ClientSendMessage(new string('x', 10_001)));

        await ErrorAsync(response, HttpStatusCode.Forbidden, "forbidden");
        Assert.Equal(before, Store.ReadAfter(0, 10_000, null).Count);
    }

    [Fact]
    public async Task A_trainee_with_no_site_sees_no_conversations_and_cannot_send()
    {
        await SetUpAsync();
        _s.AddAccount("trainee", AccessLevel.Trainee);
        var traineeUid = NewUid();
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(User(traineeUid, "trainee", AccessLevel.Trainee))).Status);
        var trainee = new SyncDriver(_s, await _s.SignInAsync("trainee", device: "Trainee PC"));

        Assert.Empty((await GetAsync<ClientConversationsResponse>(trainee, "/client/conversations")).Conversations);
        await ErrorAsync(await PostAsync(trainee, $"/client/conversations/{_talkA}/messages", new ClientSendMessage("Hi")),
            HttpStatusCode.NotFound, "not_found");
    }

    [Theory]
    [InlineData("GET", "/client/conversations")]
    [InlineData("GET", "/client/conversations/x")]
    [InlineData("POST", "/client/conversations")]
    [InlineData("POST", "/client/conversations/x/messages")]
    [InlineData("POST", "/client/conversations/x/read")]
    public async Task The_messages_endpoints_need_a_token(string method, string url)
    {
        var response = await _s.SendAsync(new HttpMethod(method), url, null, method == "POST" ? JsonContent.Create(new { }) : null);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
