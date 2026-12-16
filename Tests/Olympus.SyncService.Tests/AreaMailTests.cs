using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;
using Olympus.SyncService.Mail;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>
/// Emails of a site with a limited contact (Q77): an address is the account's own to change, so a message outside the limit goes only to an address
/// that surely belongs to an account that may see it, and only such an address may answer.
/// </summary>
public sealed class AreaMailTests : IDisposable
{
    private readonly FakeMailTransport _mail = new();
    private readonly ServiceFixture _s;

    public AreaMailTests() =>
        _s = new ServiceFixture(settings => settings["Sync:MailPollSeconds"] = "0", services => services.AddSingleton<IMailTransport>(_mail));

    public void Dispose() => _s.Dispose();

    private SyncDriver _admin = null!;
    private readonly string _adminUid = NewUid(), _site = NewUid(), _whole = NewUid(), _ct = NewUid();

    private MailBridgeService Bridge => _s.Get<MailBridgeService>();
    private IRowStore Store => _s.Get<IRowStore>();

    private async Task SetUpAsync()
    {
        _s.AddAccount("admin", AccessLevel.Administrator);
        var session = await _s.SignInAsync("admin");
        _admin = new SyncDriver(_s, session);
        PushChange Contact(string name, string receives) =>
            Up("SiteContacts", NewUid(), Row(("SiteID", Link(_site)), ("Name", name), ("Email", name + "@site.test"), ("Receives", receives), ("IsPrimary", 0)));
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(User(_adminUid, "admin", AccessLevel.Administrator))).Status);
        var r = await _admin.PushAsync(Site(_site, "Harbor"), Contact("jo", "Messages"), Contact("kim", "Messages"),
            Conversation(_whole, null), Conversation(_ct, "CT"));
        Assert.All(r.Results, x => Assert.Equal(ChangeStatus.Accepted, x.Status));
        var settings = new MailServerUpdate("smtp.practice.test", 587, MailSecurity.StartTls, "olympus", "smtp-secret-1", "olympus@practice.test", "Olympus",
            "imap.practice.test", 993, MailSecurity.Tls, "olympus", "imap-secret-2", "olympus@practice.test", 60);
        Assert.True((await _s.SendAsync(HttpMethod.Put, "/admin/mail", session, JsonContent.Create(settings))).IsSuccessStatusCode);
    }

    private PushChange Conversation(string uid, string? modality) => Up("Conversations", uid, Row(("SiteID", Link(_site)), ("Subject", "Plan"), ("Kind", ClientWrites.MessageConversation),
        ("Modality", modality), ("StartedByUserID", Link(_adminUid)), ("StartedByName", "admin"), ("StartedDate", "2026-11-08 10:00:00")));

    private async Task<(SyncDriver Driver, string Uid)> AccountAsync(string name, params string[] area)
    {
        _s.AddAccount(name, AccessLevel.Client);
        var user = User(NewUid(), name, AccessLevel.Client, _site);
        user.Row!["Email"] = name + "@site.test";
        user.Row[ClientAreas.Column] = ClientArea.Store(area);
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(user)).Status);
        return (new SyncDriver(_s, await _s.SignInAsync(name, device: name + " PC")), user.Uid!);
    }

    private async Task<string[]> SentForAsync(string conversation)
    {
        _mail.Sent.Clear();
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(Up("Messages", NewUid(), Row(("ConversationID", Link(conversation)), ("Side", ClientWrites.PracticeSide),
            ("Body", "The MRI room closes."), ("SentByUserID", Link(_adminUid)), ("SentByName", "admin"), ("SentDate", "2026-11-08 10:05:00"))))).Status);
        await Bridge.SendPendingAsync(CancellationToken.None);
        return _mail.Sent.Select(m => m.To).Order().ToArray();
    }

    [Fact]
    public async Task A_limited_contact_that_changes_its_address_gets_no_message_outside_its_limit()
    {
        await SetUpAsync();
        var (jo, joUid) = await AccountAsync("jo", "CT");
        Assert.Equal(["jo@site.test", "kim@site.test"], await SentForAsync(_ct));   // inside the limit: every contact, with or without an account
        Assert.Empty(await SentForAsync(_whole));                                    // kim has no account: nobody knows whose address it is

        var profile = Up("Users", joUid, Row(("Email", "other@site.test")), Store.Find(joUid)!.Seq, Clock.At(3));
        Assert.Equal(ChangeStatus.Accepted, (await jo.PushOneAsync(profile)).Status);
        Assert.Empty(await SentForAsync(_whole));

        // Kim's account sees the whole site. Jo takes Kim's address: then it is not surely Kim's any more.
        await AccountAsync("kim");
        Assert.Equal(["kim@site.test"], await SentForAsync(_whole));
        Assert.Equal(ChangeStatus.Accepted, (await jo.PushOneAsync(Up("Users", joUid, Row(("Email", "kim@site.test")), Store.Find(joUid)!.Seq, Clock.At(4)))).Status);
        Assert.Empty(await SentForAsync(_whole));
    }

    /// <summary>Anybody can type any address as its own: the limited contact of another site must not stop this site's mail.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_account_of_another_site_that_takes_a_contacts_address_stops_no_mail_here(bool thisSiteHasALimit)
    {
        await SetUpAsync();
        var elsewhere = NewUid();
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(Site(elsewhere, "Lakeside"))).Status);
        await AccountAsync("kim");
        if (thisSiteHasALimit) await AccountAsync("jo", "CT");
        _s.AddAccount("eve", AccessLevel.Client);
        var eve = User(NewUid(), "eve", AccessLevel.Client, elsewhere);
        eve.Row![ClientAreas.Column] = ClientArea.Store(["CT"]);
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(eve)).Status);
        var driver = new SyncDriver(_s, await _s.SignInAsync("eve", device: "eve PC"));
        Assert.Equal(ChangeStatus.Accepted, (await driver.PushOneAsync(Up("Users", eve.Uid!, Row(("Email", "kim@site.test")), Store.Find(eve.Uid!)!.Seq, Clock.At(3)))).Status);

        Assert.Equal(thisSiteHasALimit ? ["kim@site.test"] : ["jo@site.test", "kim@site.test"], await SentForAsync(_whole));
    }

    [Fact]
    public async Task A_site_without_a_limited_contact_gets_its_messages_as_before()
    {
        await SetUpAsync();
        await AccountAsync("jo");
        Assert.Equal(["jo@site.test", "kim@site.test"], await SentForAsync(_whole));
    }

    [Fact]
    public async Task An_answer_to_a_conversation_outside_the_limit_waits_for_staff()
    {
        await SetUpAsync();
        Assert.Equal(2, (await SentForAsync(_whole)).Length);
        var code = MailBridge.FindToken([], _mail.Sent[0].Subject);
        Assert.NotNull(code);
        var (jo, joUid) = await AccountAsync("jo", "CT");
        Assert.Equal(ChangeStatus.Accepted, (await jo.PushOneAsync(Up("Users", joUid, Row(("Email", "other@site.test")), Store.Find(joUid)!.Seq, Clock.At(3)))).Status);
        var before = Store.LiveRows("Messages").Count;
        _mail.Inbox.Enqueue(new IncomingMail("jo@site.test", "Jo", ["olympus@practice.test"], "Re: " + _mail.Sent[0].Subject, "And the MRI?", false) { MessageId = "<1@site.test>", SenderVerified = true });
        await Bridge.ReceiveAsync(CancellationToken.None);
        Assert.Equal(before, Store.LiveRows("Messages").Count);
        Assert.Single(Bridge.Held());
    }

    /// <summary>An agreement, a quote or an invoice is the practice's own record (QoL D3): Olympus sends none of them to a contact.</summary>
    [Fact]
    public async Task An_agreement_a_quote_and_an_invoice_send_a_contact_nothing()
    {
        await SetUpAsync();
        JsonObject Lines(string child, params (string, JsonNode?)[] line) => new() { [child] = new JsonArray(Row(line)) };
        (string, JsonNode?)[] Price() =>
            [("SortOrder", 0), ("SiteID", Link(_site)), ("Description", "Annual survey"), ("Quantity", "1"), ("UnitPrice", "100"), ("NoTax", 0), ("Amount", "100"), ("TaxAmount", "0")];
        var r = await _admin.PushAsync(
            Up(MoneyTables.Agreements, NewUid(), Row(("Title", "Annual testing"), ("SiteID", Link(_site)), ("StartDate", "2026-01-01"), ("EndDate", "2026-11-30"), ("Renews", 1), ("NoticeDays", 60)), children:
                Lines("ServiceAgreementLines", ("LineKey", "a"), ("SortOrder", 0), ("Description", "CT survey"), ("Covers", "Modality"), ("Modality", "CT"), ("Per", "Test"))),
            Up(MoneyTables.Quotes, NewUid(), Row(("State", "Issued"), ("ClientName", "Harbor"), ("Currency", "USD"), ("QuoteDate", "2026-11-08")), children: Lines("QuoteLines", Price())),
            Up(MoneyTables.Invoices, NewUid(), Row(("Kind", "Invoice"), ("State", "Issued"), ("SiteID", Link(_site)), ("ClientName", "Harbor"), ("Currency", "USD"), ("InvoiceDate", "2026-11-08"),
                ("SentDate", "2026-11-08")), children: Lines("InvoiceLines", Price())));
        Assert.All(r.Results, x => Assert.Equal((ChangeStatus.Accepted, null), (x.Status, x.Reason)));
        await Bridge.SendPendingAsync(CancellationToken.None);
        Assert.Empty(_mail.Sent);
        Assert.Equal(2, (await SentForAsync(_whole)).Length);   // the bridge itself works: a message goes to both contacts
    }
}
