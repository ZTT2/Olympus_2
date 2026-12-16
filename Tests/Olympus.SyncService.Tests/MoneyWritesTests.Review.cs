using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>The findings of the security review of QoL D3: marks on a document whose links are gone or merged, numbers, page size, audit entries and card numbers.</summary>
public sealed partial class MoneyWritesTests
{
    private static PushChange AcceptedQuote(string uid, string state, JsonNode? agreement, JsonNode? unit, long? baseSeq = null, int at = 0, string? decided = null, string price = "100")
    {
        var line = Line(price);
        line.Remove("VisitDate");
        line["UnitID"] = unit;
        var change = Quote(uid, state, baseSeq, at, decided) with { Children = Lines("QuoteLines", line) };
        change.Row!["AgreementID"] = agreement;
        return change;
    }

    private async Task MergeSitesAsync(string gone, string into)
    {
        var held = (await LatestAsync(_admin, gone))!;
        var merge = Site(gone, "South Clinic", held.Seq, Clock.At(3));
        (merge.Row!["MergedIntoID"], merge.Row["MergedDate"], merge.Row["MergedBy"], merge.Row["MergedValues"]) = (Link(into), "2026-11-08T12:00:00Z", "admin", "{}");
        Accepted(await _admin.PushOneAsync(merge));
    }

    [Fact]
    public async Task A_mark_is_taken_when_the_agreement_and_the_unit_of_the_document_are_gone_and_the_links_stay()
    {
        await SetUpAsync();
        string agreement = NewUid(), quote = NewUid(), invoice = NewUid();
        Accepted(await _admin.PushOneAsync(Agreement(agreement, _site)));
        var offered = await _admin.PushOneAsync(AcceptedQuote(quote, "Issued", Link(agreement), Link(_unit)));
        Accepted(offered);
        var bill = Invoice(invoice, "Issued", [Line("100")]);
        bill.Row!["AgreementID"] = Link(agreement);
        var billed = await _admin.PushOneAsync(bill);
        Accepted(billed);

        // The app sends a link whose record is gone as null: on the latest version and on an older one.
        Forbidden(await _admin.PushOneAsync(AcceptedQuote(quote, "Accepted", null, null, offered.Seq, 1, "2026-11-09", price: "90")));   // the price is still locked
        Accepted(await _admin.PushOneAsync(AcceptedQuote(quote, "Accepted", null, null, offered.Seq, 1, "2026-11-09")));
        var sent = await _admin.PushOneAsync(Invoice(invoice, "Issued", [Line("100")], billed.Seq, 1, sent: "2026-11-09"));
        Accepted(sent);
        Accepted(await _second.PushOneAsync(Invoice(invoice, "Issued", [Line("100")], billed.Seq, 2, paid: "2026-11-10")));

        var kept = (await LatestAsync(_admin, quote))!;
        Assert.Equal(("Accepted", agreement, _unit), ((string?)kept.Row!["State"], SyncPayload.LinkUid(kept.Row, "AgreementID"),
            SyncPayload.LinkUid(kept.Children!["QuoteLines"]![0]!.AsObject(), "UnitID")));
        var row = (await LatestAsync(_admin, invoice))!.Row!;
        Assert.Equal((agreement, "2026-11-09", "2026-11-10"), (SyncPayload.LinkUid(row, "AgreementID"), (string?)row["SentDate"], (string?)row["PaidDate"]));
    }

    [Fact]
    public async Task Invoices_of_merged_sites_are_still_marked_and_each_line_keeps_its_own_site()
    {
        await SetUpAsync();
        string both = NewUid(), other = NewUid(), credit = NewUid(), again = NewUid();
        JsonObject[] Own(string first, string second) => [Line("100", site: first, day: "2026-11-05"), Line("50", site: second, day: "2026-11-05")];
        var issued = await _admin.PushOneAsync(Invoice(both, "Issued", Own(_site, _site2)));
        Accepted(issued);
        var paid = await _admin.PushOneAsync(Invoice(other, "Issued", [Line("70", site: _site2, day: "2026-11-06")]));
        var twin = await _admin.PushOneAsync(Invoice(NewUid(), "Issued", [Line("70", site: _site, day: "2026-11-06")]));
        Accepted(paid);
        Accepted(twin);
        await MergeSitesAsync(_site2, _site);

        Accepted(await _admin.PushOneAsync(Invoice(both, "Issued", Own(_site, _site), issued.Seq, 5, sent: "2026-11-09")));
        Assert.Equal([(_site, "2026-11-05"), (_site2, "2026-11-05")],
            MoneyDocuments.VisitsOf(new JsonObject { ["children"] = (await LatestAsync(_admin, both))!.Children!.DeepClone() }));
        // Two invoices name the same visit only since the merge: each is still marked.
        Accepted(await _admin.PushOneAsync(Invoice(other, "Issued", [Line("70", site: _site, day: "2026-11-06")], paid.Seq, 5, paid: "2026-11-10")));
        Accepted(await _admin.PushOneAsync(Invoice(twin.Uid, "Issued", [Line("70", site: _site, day: "2026-11-06")], twin.Seq, 5, paid: "2026-11-10")));
        Refused(ChangeReason.Duplicate, await _admin.PushOneAsync(Invoice(NewUid(), "Issued", [Line("70", site: _site, day: "2026-11-06")])));   // a new one is refused

        // Credited in full and billed again: the first invoice still gets its mark.
        Accepted(await _admin.PushOneAsync(Invoice(credit, "Issued", [Line("150")], kind: "Credit", credits: both)));
        Accepted(await _admin.PushOneAsync(Invoice(again, "Issued", Own(_site, _site))));
        Accepted(await _admin.PushOneAsync(Invoice(both, "Issued", Own(_site, _site), (await LatestAsync(_admin, both))!.Seq, 9, sent: "2026-11-09", paid: "2026-11-11")));
    }

    [Fact]
    public async Task A_bad_number_is_refused_and_never_stops_the_next_one()
    {
        await SetUpAsync();
        foreach (var bad in new[] { "1e300", "1.5", "0", "-3", "100000000", "\"12\"", "7.0", "true", "{\"uid\":\"x\"}" })
        {
            var change = Invoice(NewUid(), "Issued", [Line("100")]);
            change.Row!["Number"] = JsonNode.Parse(bad);
            Refused(ChangeReason.Invalid, await _admin.PushOneAsync(change));
        }

        foreach (var first in new[] { "0", "100000000", "many" })
            Refused(ChangeReason.Invalid, await _admin.PushOneAsync(Up("AppSettings", SyncUid.Deterministic("AppSettings", MoneyTables.FirstInvoiceNumberKey), Row(("Value", first)))));

        string own = NewUid(), late = NewUid(), draft = NewUid();
        Accepted(await _admin.PushOneAsync(Invoice(own, "Issued", [Line("100")], number: 7)));   // free and near: the client may have it already
        Assert.Equal(7, SyncPayload.Integer((await LatestAsync(_admin, own))!.Row!, "Number"));
        Refused(ChangeReason.NumberTooHigh, await _admin.PushOneAsync(Invoice(late, "Issued", [Line("100")], number: 508)));   // never another number in silence
        Accepted(await _admin.PushOneAsync(Invoice(late, "Issued", [Line("100")])));
        Assert.Equal(8, SyncPayload.Integer((await LatestAsync(_admin, late))!.Row!, "Number"));
        // A draft that the service holds follows the same rule.
        var kept = await _admin.PushOneAsync(Invoice(draft, "Draft", [Line("100")]));
        Accepted(kept);
        var refused = await _admin.PushOneAsync(Invoice(draft, "Issued", [Line("100")], kept.Seq, 1, number: 5000));
        Refused(ChangeReason.NumberTooHigh, refused);
        Assert.Null(refused.Payload);   // the draft would go over the issued document on the computer that sent it
        Accepted(await _admin.PushOneAsync(Invoice(draft, "Issued", [Line("100")], kept.Seq, 1)));
        Assert.Equal(9, SyncPayload.Integer((await LatestAsync(_admin, draft))!.Row!, "Number"));
    }

    [Fact]
    public async Task Only_the_first_computer_founds_the_numbers_and_only_until_it_works_as_any_other()
    {
        _s.AddAccount("admin", AccessLevel.Administrator);
        _s.AddAccount("second", AccessLevel.Administrator);
        _admin = new SyncDriver(_s, await _s.SignInAsync("admin")) { Founding = true };
        string first = NewUid(), next = NewUid();
        Accepted(await _admin.PushOneAsync(User(_adminUid, "admin", AccessLevel.Administrator)));
        Accepted(await _admin.PushOneAsync(User(_secondUid, "second", AccessLevel.Administrator)));
        Accepted(await _admin.PushOneAsync(Invoice(first, "Issued", [Line("100")], number: 99_000)));   // a practice that worked alone for years
        _second = new SyncDriver(_s, await _s.SignInAsync("second", device: "second PC")) { Founding = true };
        Refused(ChangeReason.NumberTooHigh, await _second.PushOneAsync(Invoice(NewUid(), "Issued", [Line("100")], number: 99_999_999)));   // it would close the series for good
        Accepted(await _admin.PushOneAsync(Invoice(NewUid(), "Issued", [Line("100")], number: 99_600)));   // still the founding upload

        _admin.Founding = false;
        Accepted(await _admin.PushOneAsync(Site(_site, "North Clinic")));
        _admin.Founding = true;   // the same computer says it again later
        Refused(ChangeReason.NumberTooHigh, await _admin.PushOneAsync(Invoice(NewUid(), "Issued", [Line("100")], number: 99_999_999)));
        Accepted(await _second.PushOneAsync(Invoice(next, "Issued", [Line("100")])));
        Assert.Equal(99_601, SyncPayload.Integer((await LatestAsync(_admin, next))!.Row!, "Number"));
    }

    [Fact]
    public async Task Another_computers_records_end_the_founding()
    {
        _s.AddAccount("admin", AccessLevel.Administrator);
        _s.AddAccount("second", AccessLevel.Administrator);
        _admin = new SyncDriver(_s, await _s.SignInAsync("admin")) { Founding = true };
        Accepted(await _admin.PushOneAsync(User(_adminUid, "admin", AccessLevel.Administrator)));
        Accepted(await _admin.PushOneAsync(User(_secondUid, "second", AccessLevel.Administrator)));
        _second = new SyncDriver(_s, await _s.SignInAsync("second", device: "second PC")) { Founding = true };
        Accepted(await _second.PushOneAsync(Site(_site, "North Clinic")));
        Refused(ChangeReason.NumberTooHigh, await _second.PushOneAsync(Invoice(NewUid(), "Issued", [Line("100")], number: 99_999_999)));
        Refused(ChangeReason.NumberTooHigh, await _admin.PushOneAsync(Invoice(NewUid(), "Issued", [Line("100")], number: 99_999_999)));
    }

    [Fact]
    public async Task A_page_of_receipts_stops_at_a_size_and_the_next_page_goes_on()
    {
        await SetUpAsync();
        var after = (await _admin.PullAllAsync()).Max(c => c.Seq);
        byte[] picture = [0xFF, 0xD8, 0xFF, 0xDA, 0, 2, .. Enumerable.Repeat((byte)0x11, 900_000), 0xFF, 0xD9];
        var sent = new List<string>();
        for (var i = 0; i < 30; i++)
        {
            var change = Expense(NewUid(), _site, _adminUid);
            change.Row!["Receipt"] = new JsonObject { ["blob"] = Convert.ToBase64String(picture) };
            Accepted(await _admin.PushOneAsync(change));
            sent.Add(change.Uid!);
        }

        var got = new List<string>();
        var pages = 0;
        while (true)
        {
            var page = await _admin.PullAsync(after, 500);
            pages++;
            Assert.NotEmpty(page.Changes);
            Assert.True(page.Changes.Sum(c => (long)c.Row!.ToJsonString().Length) <= 21 * 1024 * 1024, "The page is over its size.");
            got.AddRange(page.Changes.Select(c => c.Uid));
            if (!page.More) break;
            Assert.True(page.LastSeq > after);
            after = page.LastSeq;
        }

        Assert.Equal(sent, got);
        Assert.True(pages > 1);
    }

    [Fact]
    public async Task The_history_of_an_expense_is_its_own_accounts_and_the_administrators()
    {
        await SetUpAsync();
        string expense = NewUid(), own = NewUid(), corrected = NewUid();
        PushChange Audit(string uid, string who) => Up("AuditLog", uid, Row(("At", "2026-11-08"), ("UserName", who), ("Entity", "VisitExpense"), ("EntityUid", expense), ("Action", "Created"), ("NewValue", "Hotel, 2026-11-05")));
        Accepted(await _phys.PushOneAsync(Expense(expense, _site, _physUid)));
        Accepted(await _phys.PushOneAsync(Audit(own, "phys")));
        Accepted(await _admin.PushOneAsync(Audit(corrected, "admin")));
        foreach (var who in new[] { _phys, _second })
        {
            var seen = await who.PullAllAsync();
            Assert.All(new[] { own, corrected }, uid => Assert.Contains(seen, c => c.Uid == uid && c.Op == SyncOp.Upsert));
        }

        var others = await _other.PullAllAsync();
        Assert.DoesNotContain(others, c => (c.Uid == own || c.Uid == corrected) && (c.Op == SyncOp.Upsert || c.ChangedBy is not null));
    }

    [Fact]
    public async Task A_card_number_is_refused_in_every_free_text()
    {
        await SetUpAsync();
        const string card = "paid with 4111 1111 1111 1111";
        var uid = NewUid();
        var issued = await _admin.PushOneAsync(Invoice(uid, "Issued", [Line("100")]));
        Accepted(issued);
        Refused(ChangeReason.Invalid, await _admin.PushOneAsync(Invoice(uid, "Issued", [Line("100")], issued.Seq, 1, paid: "2026-11-09", reference: card)));
        foreach (var column in new[] { "Notes", "PaymentText", "Reason", "BillTo" })
        {
            var draft = Invoice(NewUid(), "Draft", [Line("100")]);
            draft.Row![column] = card;
            Refused(ChangeReason.Invalid, await _admin.PushOneAsync(draft));
        }

        var line = Line("100");
        line["Description"] = card;
        Refused(ChangeReason.Invalid, await _admin.PushOneAsync(Invoice(NewUid(), "Draft", [line])));
        var agreement = Agreement(NewUid(), _site);
        agreement.Row!["Reference"] = card;
        Refused(ChangeReason.Invalid, await _admin.PushOneAsync(agreement));
        agreement = Agreement(NewUid(), _site);
        agreement.Children!["ServiceAgreementLines"]![0]!["Description"] = card;
        Refused(ChangeReason.Invalid, await _admin.PushOneAsync(agreement));

        var quote = await _admin.PushOneAsync(Quote(NewUid(), "Issued"));
        var decided = Quote(quote.Uid, "Accepted", quote.Seq, 1, "2026-11-09");
        decided.Row!["DecisionNote"] = "4111111111111111";
        Refused(ChangeReason.Invalid, await _admin.PushOneAsync(decided));
        Refused(ChangeReason.Invalid, await _admin.PushOneAsync(Up("AppSettings", SyncUid.Deterministic("AppSettings", "MoneyPaymentText"), Row(("Value", card)))));
        var expense = Expense(NewUid(), _site, _physUid);
        expense.Row!["Note"] = card;
        Forbidden(await _phys.PushOneAsync(expense));

        // Days, order numbers and telephone numbers are not cards.
        Accepted(await _admin.PushOneAsync(Invoice(uid, "Issued", [Line("100")], issued.Seq, 1, paid: "2026-11-09", reference: "Transfer 2026-11-08 2026-11-09, order 4471-0021-9, call 907 555 0100")));
    }
}
