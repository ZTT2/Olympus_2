using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>
/// Agreements, price lists, quotes, invoices, expenses, work outside an agreement and replacement plans on the sync service (QoL D3): who writes
/// and who receives them, the numbers, the locks, and that an edit on an older version takes no mark back.
/// </summary>
public sealed partial class MoneyWritesTests : IDisposable
{
    private readonly ServiceFixture _s = new();

    public void Dispose() => _s.Dispose();

    private SyncDriver _admin = null!, _second = null!, _phys = null!, _other = null!, _trainee = null!, _client = null!;
    private readonly string _adminUid = NewUid(), _secondUid = NewUid(), _physUid = NewUid(), _otherUid = NewUid(), _traineeUid = NewUid(), _clientUid = NewUid();
    private readonly string _site = NewUid(), _site2 = NewUid(), _unit = NewUid();

    private async Task SetUpAsync()
    {
        _s.AddAccount("admin", AccessLevel.Administrator);
        _admin = new SyncDriver(_s, await _s.SignInAsync("admin"));
        Accepted(await _admin.PushOneAsync(User(_adminUid, "admin", AccessLevel.Administrator)));
        Assert.All((await _admin.PushAsync(Site(_site, "North Clinic"), Site(_site2, "South Clinic"), Unit(_unit, _site, "SN-1"))).Results, Accepted);
        foreach (var (uid, name, level) in new[]
                 {
                     (_secondUid, "second", AccessLevel.Administrator), (_physUid, "phys", AccessLevel.Physicist), (_otherUid, "other", AccessLevel.Physicist),
                     (_traineeUid, "trainee", AccessLevel.Trainee), (_clientUid, "client", AccessLevel.Client)
                 })
        {
            _s.AddAccount(name, level);
            Accepted(await _admin.PushOneAsync(level == AccessLevel.Client ? User(uid, name, level, _site) : User(uid, name, level)));
        }

        _second = new SyncDriver(_s, await _s.SignInAsync("second", device: "second PC"));
        _phys = new SyncDriver(_s, await _s.SignInAsync("phys", device: "phys PC"));
        _other = new SyncDriver(_s, await _s.SignInAsync("other", device: "other PC"));
        _trainee = new SyncDriver(_s, await _s.SignInAsync("trainee", device: "trainee PC"));
        _client = new SyncDriver(_s, await _s.SignInAsync("client", device: "client PC"));
    }

    private static void Accepted(ChangeResult result) => Assert.Equal((ChangeStatus.Accepted, null), (result.Status, result.Reason));

    private static void Refused(string reason, ChangeResult result) => Assert.Equal((ChangeStatus.Rejected, reason), (result.Status, result.Reason));

    private static void Forbidden(ChangeResult result) => Refused(ChangeReason.Forbidden, result);

    private static JsonObject Lines(string child, params JsonObject[] lines) => new() { [child] = new JsonArray([.. lines]) };

    private static JsonObject Line(string price, string quantity = "1", string? site = null, string? day = null, string? amount = null, string tax = "0") =>
        Row(("SortOrder", 0), ("VisitDate", day), ("SiteID", site is null ? null : Link(site)), ("Description", "Annual survey"), ("Quantity", quantity), ("UnitPrice", price),
            ("NoTax", 0), ("Amount", amount ?? price), ("TaxAmount", tax));

    private static PushChange Invoice(string uid, string state, JsonObject[] lines, long? baseSeq = null, int at = 0, string kind = "Invoice", string? credits = null, long? number = null,
        string? sent = null, string? paid = null, string? reference = null, string? voided = null, string? reason = null, string client = "North Clinic", string? taxRate = null) =>
        Up(MoneyTables.Invoices, uid, Row(("Kind", kind), ("Number", number), ("State", state), ("CreditsID", credits is null ? null : Link(credits)), ("AgreementID", null), ("SiteID", null),
                ("ClientName", client), ("Currency", "USD"), ("TaxRate", taxRate), ("InvoiceDate", "2026-11-08"), ("Reason", kind == "Credit" ? "Wrong price" : null), ("SentDate", sent),
                ("PaidDate", paid), ("PaidReference", reference), ("VoidedDate", voided), ("VoidedBy", voided is null ? null : "admin"), ("VoidReason", reason)),
            baseSeq, Clock.At(at), Lines("InvoiceLines", lines));

    private static PushChange Quote(string uid, string state, long? baseSeq = null, int at = 0, string? decided = null) =>
        Up(MoneyTables.Quotes, uid, Row(("Number", null), ("State", state), ("ClientName", "North Clinic"), ("Currency", "USD"), ("QuoteDate", "2026-11-08"), ("DecidedDate", decided)),
            baseSeq, Clock.At(at), Lines("QuoteLines", Line("100")));

    private static PushChange Agreement(string uid, string? site, string title = "Annual testing", long? baseSeq = null, int at = 0) =>
        Up(MoneyTables.Agreements, uid, Row(("Title", title), ("SiteID", site is null ? null : Link(site)), ("StartDate", "2026-01-01"), ("EndDate", "2026-12-31"), ("Renews", 1), ("NoticeDays", 60)),
            baseSeq, Clock.At(at), Lines("ServiceAgreementLines", Row(("LineKey", "a"), ("SortOrder", 0), ("Description", "CT survey"), ("Covers", "Modality"), ("Modality", "CT"), ("Per", "Test"))));

    private static PushChange Prices(string uid, string agreement, string price = "850") =>
        Up(MoneyTables.Prices, uid, Row(("AgreementID", Link(agreement)), ("Currency", "USD")), null, null,
            Lines("AgreementPriceLines", Row(("LineKey", "a"), ("Price", price), ("NoTax", 0))));

    private static PushChange Expense(string uid, string site, string? user, long? baseSeq = null, string amount = "12.50", string name = "Pat", int at = 0) =>
        Up(MoneyTables.Expenses, uid, Row(("SiteID", Link(site)), ("VisitDate", "2026-11-05"), ("UserID", user is null ? null : Link(user)), ("PersonName", name), ("Kind", "Parking"),
            ("Amount", amount), ("Currency", "USD"), ("Note", "Level 2")), baseSeq, Clock.At(at));

    private static PushChange SeesPrices(string value, long? baseSeq = null, int at = 0) =>
        Up("AppSettings", SyncUid.Deterministic("AppSettings", MoneyTables.PhysicistsSeePricesKey), Row(("Value", value)), baseSeq, Clock.At(at));

    private static async Task<PulledChange?> LatestAsync(SyncDriver driver, string uid) => (await driver.PullAllAsync()).LastOrDefault(c => c.Uid == uid);

    // ------------------------------------------------------------------ who

    [Fact]
    public async Task Only_administrators_write_agreements_prices_quotes_and_invoices()
    {
        await SetUpAsync();
        var agreement = NewUid();
        foreach (var who in new[] { _phys, _trainee, _client })
        {
            Forbidden(await who.PushOneAsync(Agreement(NewUid(), _site)));
            Forbidden(await who.PushOneAsync(Quote(NewUid(), "Draft")));
            Forbidden(await who.PushOneAsync(Invoice(NewUid(), "Draft", [Line("100")])));
        }

        Accepted(await _admin.PushOneAsync(Agreement(agreement, _site)));
        Forbidden(await _phys.PushOneAsync(Prices(NewUid(), agreement)));
        Accepted(await _admin.PushOneAsync(Prices(NewUid(), agreement)));
        Forbidden(await _phys.PushOneAsync(SeesPrices("1")));
        var held = await _phys.PushOneAsync(Agreement(agreement, _site, "Changed", baseSeq: 1, at: 5));
        Forbidden(held);
        Assert.Equal("Annual testing", (string?)SyncPayload.Row(held.Payload!)["Title"]);   // the computer puts its copy right
        Forbidden(await _phys.PushOneAsync(Del(MoneyTables.Agreements, agreement, held.Seq)));
    }

    [Fact]
    public async Task A_physicist_gets_the_agreement_but_no_price_until_an_administrator_allows_it()
    {
        await SetUpAsync();
        string agreement = NewUid(), prices = NewUid(), quote = NewUid(), invoice = NewUid(), audit = NewUid();
        Assert.All((await _admin.PushAsync(Agreement(agreement, _site), Prices(prices, agreement, "850.25"), Quote(quote, "Issued"), Invoice(invoice, "Issued", [Line("850.25")]),
            Up("AuditLog", audit, Row(("At", "2026-11-08"), ("UserName", "admin"), ("Entity", "Invoice"), ("EntityUid", invoice), ("Action", "Issued"))))).Results, Accepted);
        var secret = new[] { prices, quote, invoice, audit };

        var seen = await _phys.PullAllAsync();
        Assert.Contains(seen, c => c.Uid == agreement && c.Op == SyncOp.Upsert);
        Assert.DoesNotContain(seen, c => secret.Contains(c.Uid) && (c.Op == SyncOp.Upsert || c.ChangedBy is not null));
        Assert.DoesNotContain(seen, c => (c.Row?.ToJsonString() + c.Children?.ToJsonString()).Contains("850.25", StringComparison.Ordinal));
        var tried = await _phys.PushOneAsync(Invoice(invoice, "Issued", [Line("1")], baseSeq: 1));
        Forbidden(tried);
        Assert.Null(tried.Payload);

        var on = await _admin.PushOneAsync(SeesPrices("1"));
        Accepted(on);
        Assert.All(secret, uid => Assert.Contains(_phys.PullAllAsync().Result, c => c.Uid == uid && c.Op == SyncOp.Upsert));
        foreach (var who in new[] { _trainee, _client })
            Assert.DoesNotContain(await who.PullAllAsync(), c => (secret.Contains(c.Uid) || c.Uid == agreement) && c.Op == SyncOp.Upsert);
        Forbidden(await _phys.PushOneAsync(Quote(NewUid(), "Draft")));   // to see is not to change

        Accepted(await _admin.PushOneAsync(SeesPrices("0", on.Seq, at: 1)));
        Assert.DoesNotContain(await _phys.PullAllAsync(), c => secret.Contains(c.Uid) && c.Op == SyncOp.Upsert);
    }

    [Fact]
    public async Task Clients_and_trainees_receive_none_of_these_tables_and_no_money_setting()
    {
        await SetUpAsync();
        var plan = NewUid();
        var sent = (await _admin.PushAsync(Agreement(NewUid(), _site), Expense(NewUid(), _site, _adminUid),
            Up(MoneyTables.OutsideWork, NewUid(), Row(("Kind", "Visit"), ("SiteID", Link(_site)), ("VisitDate", "2026-11-05"), ("Reason", "Extra room"))),
            Up(MoneyTables.ReplacementPlans, plan, Row(("UnitID", Link(_unit)), ("EndOfSupport", "2028-12-31"))),
            Up("AppSettings", SyncUid.Deterministic("AppSettings", "MoneyPaymentText"), Row(("Value", "Bank details on request"))))).Results;
        Assert.All(sent, Accepted);
        foreach (var who in new[] { _trainee, _client })
        {
            var seen = await who.PullAllAsync();
            Assert.DoesNotContain(seen, c => sent.Any(s => s.Uid == c.Uid) && c.Op == SyncOp.Upsert);
            Forbidden(await who.PushOneAsync(Expense(NewUid(), _site, who == _client ? _clientUid : _traineeUid)));
            Forbidden(await who.PushOneAsync(Up(MoneyTables.OutsideWork, NewUid(), Row(("Kind", "Visit"), ("SiteID", Link(_site)), ("VisitDate", "2026-11-05"), ("Reason", "Extra")))));
            Forbidden(await who.PushOneAsync(Up(MoneyTables.ReplacementPlans, plan, Row(("UnitID", Link(_unit)), ("EndOfSupport", "2030-12-31")))));
        }
    }

    [Fact]
    public async Task An_app_from_before_these_tables_gets_none_of_them()
    {
        await SetUpAsync();
        var agreement = NewUid();
        Accepted(await _admin.PushOneAsync(Agreement(agreement, _site)));
        _second.CatalogueVersion = MoneyTables.FirstCatalogue - 1;
        Assert.DoesNotContain(await _second.PullAllAsync(), c => c.Uid == agreement);
        _second.CatalogueVersion = SyncSchema.Version;
        Assert.Contains(await _second.PullAllAsync(), c => c.Uid == agreement);
    }

    [Fact]
    public async Task An_expense_is_its_own_accounts_and_the_administrators()
    {
        await SetUpAsync();
        var mine = await _phys.PushOneAsync(Expense(NewUid(), _site, _physUid));
        Accepted(mine);
        Forbidden(await _other.PushOneAsync(Expense(NewUid(), _site, _physUid)));
        var tried = await _other.PushOneAsync(Expense(mine.Uid, _site, _physUid, mine.Seq, "99"));
        Forbidden(tried);
        Assert.Null(tried.Payload);
        Forbidden(await _other.PushOneAsync(Expense(mine.Uid, _site, _otherUid, mine.Seq)));
        Forbidden(await _other.PushOneAsync(Del(MoneyTables.Expenses, mine.Uid, mine.Seq)));
        Forbidden(await _phys.PushOneAsync(Expense(NewUid(), _site, null)));
        foreach (var bad in new[] { "-1", "1,5", "lots", "1e9" }) Forbidden(await _phys.PushOneAsync(Expense(NewUid(), _site, _physUid, amount: bad)));
        Assert.DoesNotContain(await _other.PullAllAsync(), c => c.Uid == mine.Uid && c.Op == SyncOp.Upsert);
        Assert.Contains(await _admin.PullAllAsync(), c => c.Uid == mine.Uid && c.Op == SyncOp.Upsert);

        Forbidden(await _admin.PushOneAsync(Expense(mine.Uid, _site, _otherUid, mine.Seq, at: 1)));     // never to another account
        var kept = await _admin.PushOneAsync(Expense(mine.Uid, _site, null, mine.Seq, at: 2));           // its account goes: the cost stays
        Accepted(kept);
        Assert.DoesNotContain(await _phys.PullAllAsync(), c => c.Uid == mine.Uid && c.Op == SyncOp.Upsert);
    }

    // ------------------------------------------------------------------ numbers

    [Fact]
    public async Task Two_computers_never_get_the_same_number_and_a_draft_has_none()
    {
        await SetUpAsync();
        string a = NewUid(), b = NewUid(), c = NewUid(), draft = NewUid(), credit = NewUid(), quote = NewUid();
        Accepted(await _admin.PushOneAsync(Invoice(draft, "Draft", [Line("1")], number: 7)));
        Accepted(await _admin.PushOneAsync(Invoice(a, "Issued", [Line("100")])));
        Accepted(await _second.PushOneAsync(Invoice(b, "Issued", [Line("200")])));
        Accepted(await _second.PushOneAsync(Invoice(credit, "Issued", [Line("50")], kind: "Credit", credits: a)));
        Accepted(await _admin.PushOneAsync(Quote(quote, "Issued")));
        Accepted(await _admin.PushOneAsync(Invoice(c, "Issued", [Line("300")])));
        async Task<long?> Number(string uid) => SyncPayload.Integer((await LatestAsync(_admin, uid))!.Row!, "Number");
        Assert.Equal([null, 1, 2, 3, 1, 1], new[] { await Number(draft), await Number(a), await Number(b), await Number(c), await Number(credit), await Number(quote) });
    }

    [Fact]
    public async Task A_series_starts_at_the_practices_first_number_and_a_sent_number_is_kept_only_when_it_is_free()
    {
        await SetUpAsync();
        Accepted(await _admin.PushOneAsync(Up("AppSettings", SyncUid.Deterministic("AppSettings", MoneyTables.FirstInvoiceNumberKey), Row(("Value", "500")))));
        string a = NewUid(), alone = NewUid(), next = NewUid();
        Accepted(await _admin.PushOneAsync(Invoice(a, "Issued", [Line("100")])));
        (_admin.Founding, _second.Founding) = (true, true);
        Accepted(await _admin.PushOneAsync(Invoice(alone, "Issued", [Line("100")], number: 510)));   // issued on a computer that worked alone
        Refused(ChangeReason.Duplicate, await _second.PushOneAsync(Invoice(NewUid(), "Issued", [Line("100")], number: 500)));
        (_admin.Founding, _second.Founding) = (false, false);
        var last = await _second.PushOneAsync(Invoice(next, "Issued", [Line("100")]));
        Accepted(last);
        Assert.Equal(511, SyncPayload.Integer((await LatestAsync(_admin, next))!.Row!, "Number"));
        Forbidden(await _second.PushOneAsync(Invoice(next, "Issued", [Line("100")], last.Seq, 1, number: 900)));   // nobody changes a given number
        Accepted(await _second.PushOneAsync(Invoice(next, "Issued", [Line("100")], last.Seq, 1, sent: "2026-11-09")));   // a row without it keeps it
        Assert.Equal(511, SyncPayload.Integer((await LatestAsync(_admin, next))!.Row!, "Number"));
    }

    // ------------------------------------------------------------------ locks

    [Fact]
    public async Task An_issued_invoice_is_locked_and_never_deleted()
    {
        await SetUpAsync();
        var uid = NewUid();
        var issued = await _admin.PushOneAsync(Invoice(uid, "Issued", [Line("100")]));
        Accepted(issued);
        foreach (var edit in new[]
                 {
                     Invoice(uid, "Issued", [Line("90")], issued.Seq, 1), Invoice(uid, "Issued", [Line("100")], issued.Seq, 1, client: "Someone else"), Invoice(uid, "Draft", [Line("100")], issued.Seq, 1),
                     Invoice(uid, "Issued", [Line("100"), Line("5")], issued.Seq, 1)
                 })
        {
            var answer = await _second.PushOneAsync(edit);
            Forbidden(answer);
            Assert.Equal("Issued", (string?)SyncPayload.Row(answer.Payload!)["State"]);
        }

        // A draft deleted offline while another computer issued it: refused, and the whole record comes back.
        var delete = await _second.PushOneAsync(Del(MoneyTables.Invoices, uid, issued.Seq));
        Forbidden(delete);
        Assert.NotNull(delete.Payload);
        Assert.Equal(uid, Assert.Single(delete.Restored!).Uid);
    }

    [Fact]
    public async Task An_issued_document_must_be_whole()
    {
        await SetUpAsync();
        Refused(ChangeReason.Invalid, await _admin.PushOneAsync(Invoice(NewUid(), "Issued", [])));
        Refused(ChangeReason.Invalid, await _admin.PushOneAsync(Invoice(NewUid(), "Issued", [Line("100", amount: "90")])));
        Refused(ChangeReason.Invalid, await _admin.PushOneAsync(Invoice(NewUid(), "Issued", [Line("10.005", "3", amount: "30.01", tax: "0")])));
        Accepted(await _admin.PushOneAsync(Invoice(NewUid(), "Issued", [Line("10.005", "3", amount: "30.02", tax: "0")])));
        Refused(ChangeReason.Invalid, await _admin.PushOneAsync(Invoice(NewUid(), "Issued", [Line("100")], taxRate: "8.25")));
        Accepted(await _admin.PushOneAsync(Invoice(NewUid(), "Issued", [Line("100", tax: "8.25")], taxRate: "8.25")));
        Refused(ChangeReason.Invalid, await _admin.PushOneAsync(Invoice(NewUid(), "Void", [Line("100")], voided: "2026-11-09")));   // no reason
        Refused(ChangeReason.Invalid, await _admin.PushOneAsync(Invoice(NewUid(), "Issued", [Line("100")], kind: "Credit")));        // of no invoice
        Refused(ChangeReason.Invalid, await _admin.PushOneAsync(Invoice(NewUid(), "Draft", [Line("100")], paid: "2026-11-09")));
    }

    [Fact]
    public async Task An_edit_on_an_older_version_takes_no_mark_back()
    {
        await SetUpAsync();
        var uid = NewUid();
        var issued = await _admin.PushOneAsync(Invoice(uid, "Issued", [Line("100")]));
        var paid = await _admin.PushOneAsync(Invoice(uid, "Issued", [Line("100")], issued.Seq, 10, paid: "2026-11-10", reference: "BACS 1"));
        Accepted(paid);
        // The other computer marked it sent before it knew: whole row, explicit nulls, older and newer clock.
        Accepted(await _second.PushOneAsync(Invoice(uid, "Issued", [Line("100")], issued.Seq, 5, sent: "2026-11-09")));
        Accepted(await _second.PushOneAsync(Invoice(uid, "Issued", [Line("100")], issued.Seq, 50)));
        var row = (await LatestAsync(_admin, uid))!.Row!;
        Assert.Equal(("Issued", "2026-11-09", "2026-11-10", "BACS 1", 1L), ((string?)row["State"], (string?)row["SentDate"], (string?)row["PaidDate"], (string?)row["PaidReference"], SyncPayload.Integer(row, "Number")));
        // A void made offline of an invoice that was paid meanwhile is refused.
        Refused(ChangeReason.Invalid, await _second.PushOneAsync(Invoice(uid, "Void", [Line("100")], issued.Seq, 60, voided: "2026-11-11", reason: "Twice")));
        // With the latest version in hand an administrator corrects a wrong payment mark.
        var latest = (await LatestAsync(_admin, uid))!.Seq;
        Accepted(await _admin.PushOneAsync(Invoice(uid, "Issued", [Line("100")], latest, 70, sent: "2026-11-09")));
        Assert.Null((await LatestAsync(_admin, uid))!.Row!["PaidDate"]);
    }

    [Fact]
    public async Task A_void_and_a_decision_are_final_also_for_an_older_edit()
    {
        await SetUpAsync();
        string uid = NewUid(), quote = NewUid();
        var issued = await _admin.PushOneAsync(Invoice(uid, "Issued", [Line("100")]));
        var gone = await _admin.PushOneAsync(Invoice(uid, "Void", [Line("100")], issued.Seq, 1, voided: "2026-11-09", reason: "Twice"));
        Accepted(gone);
        await _second.PushOneAsync(Invoice(uid, "Issued", [Line("100")], issued.Seq, 99, sent: "2026-11-09"));
        Forbidden(await _second.PushOneAsync(Invoice(uid, "Issued", [Line("100")], (await LatestAsync(_admin, uid))!.Seq, 100)));
        Assert.Equal("Void", (string?)(await LatestAsync(_admin, uid))!.Row!["State"]);

        var first = await _admin.PushOneAsync(Quote(quote, "Issued"));
        Accepted(await _admin.PushOneAsync(Quote(quote, "Accepted", first.Seq, 1, "2026-11-09")));
        await _second.PushOneAsync(Quote(quote, "Declined", first.Seq, 99, "2026-11-10"));
        var row = (await LatestAsync(_admin, quote))!.Row!;
        Assert.Equal(("Accepted", "2026-11-09"), ((string?)row["State"], (string?)row["DecidedDate"]));
    }

    // ------------------------------------------------------------------ visits and credits

    [Fact]
    public async Task A_visit_is_on_one_invoice_until_it_is_void_or_credited_in_full()
    {
        await SetUpAsync();
        string a = NewUid(), b = NewUid();
        JsonObject Visit(string price = "100") => Line(price, site: _site, day: "2026-11-05");
        var first = await _admin.PushOneAsync(Invoice(a, "Issued", [Visit(), Visit("20")]));
        Accepted(first);
        Accepted(await _second.PushOneAsync(Invoice(NewUid(), "Draft", [Line("100", site: _site2, day: "2026-11-05")])));   // another site, the same day
        var twice = await _second.PushOneAsync(Invoice(b, "Issued", [Visit()]));
        Refused(ChangeReason.Duplicate, twice);
        Assert.Equal(a, twice.OtherUid);
        Refused(ChangeReason.Duplicate, await _second.PushOneAsync(Invoice(b, "Draft", [Visit()])));

        Accepted(await _admin.PushOneAsync(Invoice(NewUid(), "Issued", [Line("50")], kind: "Credit", credits: a)));
        Refused(ChangeReason.Duplicate, await _second.PushOneAsync(Invoice(b, "Issued", [Visit()])));
        Refused(ChangeReason.Invalid, await _admin.PushOneAsync(Invoice(NewUid(), "Issued", [Line("70.01")], kind: "Credit", credits: a)));   // more than is left
        Accepted(await _admin.PushOneAsync(Invoice(NewUid(), "Issued", [Line("70")], kind: "Credit", credits: a)));
        Accepted(await _second.PushOneAsync(Invoice(b, "Issued", [Visit()])));
        Forbidden(await _admin.PushOneAsync(Invoice(a, "Void", [Visit(), Visit("20")], first.Seq, 9, voided: "2026-11-09", reason: "Twice")));   // it has credit notes
    }

    [Fact]
    public async Task A_site_with_an_agreement_or_an_invoice_is_not_deleted()
    {
        await SetUpAsync();
        Accepted(await _admin.PushOneAsync(Agreement(NewUid(), _site2)));
        var site = (await LatestAsync(_admin, _site2))!;
        Refused(ChangeReason.StillLinked, await _admin.PushOneAsync(Del("Sites", _site2, site.Seq)));
    }

    [Fact]
    public async Task The_hello_says_whether_the_account_sees_prices()
    {
        await SetUpAsync();
        async Task<bool> Sees(SyncDriver who) => JsonNode.Parse(await (await _s.GetAsync("/sync/hello", who.Session)).Content.ReadAsStringAsync())!["seesPrices"]!.GetValue<bool>();
        Assert.Equal(new[] { true, false, false, false }, (bool[])[await Sees(_admin), await Sees(_phys), await Sees(_trainee), await Sees(_client)]);
        Accepted(await _admin.PushOneAsync(SeesPrices("1")));
        Assert.Equal(new[] { true, true, false, false }, (bool[])[await Sees(_admin), await Sees(_phys), await Sees(_trainee), await Sees(_client)]);
    }
}
