using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Dashboard;
using Olympus_2.Models.Money;

namespace Olympus_2.Tests.Money;

/// <summary>Quotes (Q92) and invoices (Q93) on a computer that works alone.</summary>
public sealed class InvoiceAndQuoteTests : IDisposable
{
    private readonly MoneyFixture _f = new();
    private static DateTime Today => MoneyFixture.Today;
    public void Dispose() => _f.Dispose();

    [Fact]
    public void Numbers_follow_each_other_from_the_first_number_and_a_deleted_draft_leaves_no_gap()
    {
        (MoneySettings.Load() with { FirstInvoiceNumber = 500 }).Save();
        var gone = Invoices.SaveDraft(_f.Draft());
        Invoices.DeleteDraft(gone);
        var first = Invoices.Issue(Invoices.SaveDraft(_f.Draft()));
        var second = Invoices.Issue(Invoices.SaveDraft(_f.Draft()));
        Assert.Equal(("INV-0500", "INV-0501"), (first.NumberText, second.NumberText));
        Assert.Equal("CN-0001", Invoices.Issue(Invoices.SaveDraft(first.NewCreditNote() with { Reason = "Wrong price" })).NumberText);
    }

    [Fact]
    public void An_issued_invoice_is_locked_and_corrected_with_a_credit_note_or_a_void()
    {
        var invoice = Invoices.Issue(Invoices.SaveDraft(_f.Draft(100m, Today.AddDays(-3))));
        Assert.Throws<InvalidOperationException>(() => Invoices.SaveDraft(invoice));
        Assert.Throws<InvalidOperationException>(() => Invoices.DeleteDraft(invoice.Id));
        Assert.Throws<ArgumentException>(() => Invoices.Void(invoice.Id, " "));
        Assert.Contains("another invoice", Assert.Throws<ArgumentException>(() => Invoices.SaveDraft(_f.Draft(90m, Today.AddDays(-3)))).Message);

        var credit = invoice.NewCreditNote() with { Reason = "Agreed discount", Lines = [new MoneyLine("Discount", 1, 30m)] };
        Invoices.Issue(Invoices.SaveDraft(credit));
        Assert.Equal((70m, 30m), (Invoices.Get(invoice.Id)!.Outstanding, Invoices.Get(invoice.Id)!.Credited));
        Assert.Contains("more than is left", Assert.Throws<ArgumentException>(() => Invoices.Issue(Invoices.SaveDraft(credit with { Lines = [new MoneyLine("Discount", 1, 70.01m)] }))).Message);
        Assert.Throws<ArgumentException>(() => Invoices.Void(invoice.Id, "Twice"));

        var other = Invoices.Issue(Invoices.SaveDraft(_f.Draft(50m, Today.AddDays(-9))));
        Invoices.Void(other.Id, "Wrong client");
        Assert.Equal("Void", Invoices.Get(other.Id)!.StatusOn(Today));
        Invoices.SaveDraft(_f.Draft(55m, Today.AddDays(-9)));   // its visit can be billed again
    }

    [Fact]
    public void Sent_and_paid_are_marks_and_the_outstanding_sum_follows_them()
    {
        var invoice = Invoices.Issue(Invoices.SaveDraft(_f.Draft() with { DueDate = Today.AddDays(-1) }));
        Assert.Equal((100m, "Overdue"), (invoice.Outstanding, invoice.StatusOn(Today)));
        Invoices.MarkSent(invoice.Id, Today);
        Assert.Contains("card number", Assert.Throws<ArgumentException>(() => Invoices.MarkPaid(invoice.Id, Today, "4111 1111 1111 1111")).Message);
        Invoices.MarkPaid(invoice.Id, Today, "Transfer 2026-118");
        var paid = Invoices.Get(invoice.Id)!;
        Assert.Equal((0m, "Paid", "Transfer 2026-118"), (paid.Outstanding, paid.StatusOn(Today), paid.PaidReference));
        Assert.Throws<ArgumentException>(() => Invoices.Void(invoice.Id, "Twice"));
        Invoices.MarkPaid(invoice.Id, null, null);
        Assert.Equal(100m, Invoices.Get(invoice.Id)!.Outstanding);
        Assert.DoesNotContain(AuditTrail.For(Invoices.Entity, invoice.Id.ToString()), e => $"{e.OldValue}{e.NewValue}".Contains("100"));
    }

    [Fact]
    public void Each_line_is_rounded_and_the_total_is_the_sum_of_the_rounded_lines()
    {
        var lines = new[] { new MoneyLine("a", 3, 10.005m), new MoneyLine("b", 1, 0.335m), new MoneyLine("c", 1, 10m, NoTax: true) };
        Assert.Equal((40.36m, 2.51m), (MoneyTotals.Of(lines, 8.25m, "USD").Net, MoneyTotals.Of(lines, 8.25m, "USD").Tax));
        Assert.Equal(40m, MoneyTotals.Of(lines, 0m, "JPY").Net);
        Assert.Equal(40.350m, MoneyTotals.Of(lines, 0m, "KWD").Net);
    }

    [Fact]
    public void A_line_without_tax_is_issued_next_to_one_with_tax()
    {
        var opened = MoneySettings.Load();
        (opened with { TaxLabel = "Sales tax", TaxRate = 10m }).Save(opened);
        var id = Invoices.SaveDraft(_f.Draft() with { TaxLabel = "Sales tax", TaxRate = 10m, Lines = [new MoneyLine("Survey", 1, 100m), new MoneyLine("Parking", 1, 20m, NoTax: true)] });
        Assert.Equal(130m, Invoices.Issue(id).Totals.Total);
    }

    [Fact]
    public void A_draft_takes_its_lines_from_the_visits_and_the_agreement_and_the_visit_is_billable_no_more()
    {
        _f.Agreement(null, _f.Group, 850m);
        _f.Test(_f.NorthUnit, Today.AddDays(-5));
        _f.Test(_f.SouthUnit, Today.AddDays(-4));
        OutsideWork.MarkTest(_f.Test(_f.SouthUnit, Today.AddDays(-4)), "Extra room");
        var client = _f.Client(group: _f.Group);
        var visits = BillableVisits.For(client, [], Today);
        Assert.Equal([_f.NorthId, _f.SouthId], visits.Select(v => v.SiteId));
        var draft = BillableVisits.Draft(client, visits, Today);
        Assert.Equal(3, draft.Lines.Count);
        Assert.Contains("Extra room", draft.Lines[2].Description);
        Assert.Equal(2550m, draft.Totals.Net);
        Assert.All(draft.Lines, l => Assert.True(l.VisitDay is not null && l.SiteId is not null));
        Invoices.SaveDraft(draft);
        Assert.Empty(BillableVisits.For(client, [], Today));
        Assert.Empty(UnbilledVisits.Read(Today));
    }

    [Fact]
    public void Work_without_an_agreement_gets_a_line_without_a_price_and_can_not_be_issued_like_that()
    {
        _f.Test(_f.NorthUnit, Today.AddDays(-5));
        var client = _f.Client(_f.NorthId);
        var id = Invoices.SaveDraft(BillableVisits.Draft(client, BillableVisits.For(client, [], Today), Today));
        Assert.Null(Assert.Single(Invoices.Get(id)!.Lines).UnitPrice);
        Assert.Contains("price", Assert.Throws<ArgumentException>(() => Invoices.Issue(id)).Message);
    }

    [Fact]
    public void An_archived_site_gets_no_new_line()
    {
        Db.Execute("UPDATE Sites SET ArchivedDate = '2026-11-01' WHERE ID = $id", ("$id", _f.NorthId));
        Assert.Contains("archived", Assert.Throws<ArgumentException>(() => Invoices.SaveDraft(_f.Draft(10m, Today))).Message);
        Assert.DoesNotContain(MoneyClient.All(), c => c.SiteId == _f.NorthId);
    }

    [Fact]
    public void A_draft_that_changed_while_the_editor_was_open_is_not_overwritten()
    {
        var id = Invoices.SaveDraft(_f.Draft());
        var opened = Invoices.Get(id)!;
        Db.Execute("UPDATE Invoices SET Notes = 'from the other computer', ModifiedDate = '2099-01-01' WHERE ID = $id", ("$id", id));
        Assert.Contains("changed on another computer", Assert.Throws<InvalidOperationException>(() => Invoices.SaveDraft(opened with { Notes = "mine" })).Message);
    }

    [Fact]
    public void A_quote_from_an_agreement_becomes_planned_work_once_and_without_a_price()
    {
        var agreement = _f.Agreement(_f.NorthId, price: 850m, line: MoneyFixture.Line("a", AgreementScope.Unit, unit: _f.NorthUnit, times: 4, text: "Quarterly CT check"));
        var draft = Quotes.FromAgreement(ServiceAgreements.Get(agreement)!, Today)!;
        Assert.Equal((4m, 850m, _f.NorthUnit), (draft.Lines[0].Quantity, draft.Lines[0].UnitPrice, draft.Lines[0].UnitId));
        var id = Quotes.SaveDraft(draft with { Lines = [.. draft.Lines, new MoneyLine("Yearly fee", 1, 99m)] });
        Assert.Throws<ArgumentException>(() => Quotes.Decide(id, MoneyDocuments.Accepted, null, _f.Admin));
        Assert.Equal("Q-0001", Quotes.Issue(id).NumberText);
        Assert.Equal(4, Quotes.Decide(id, MoneyDocuments.Accepted, "By telephone", _f.Admin));
        Assert.Throws<ArgumentException>(() => Quotes.Decide(id, MoneyDocuments.Accepted, null, _f.Admin));

        var tasks = Db.Query("SELECT Name, Description, UnitID, IsScheduled, Uid FROM CalendarTasks ORDER BY ID", r => (Name: r.Str(0), Text: r.Str(1), Unit: r.Int(2), Dated: r.Bool(3), Uid: r.Str(4)));
        Assert.Equal(["Quarterly CT check (1 of 4)", "Quarterly CT check (2 of 4)", "Quarterly CT check (3 of 4)", "Quarterly CT check (4 of 4)"], tasks.Select(t => t.Name));
        Assert.All(tasks, t => Assert.True(t.Unit == _f.NorthUnit && t.Dated == false && !t.Text!.Contains("850")));
        Assert.Equal(SyncUid.Deterministic("CalendarTasks", $"{Quotes.Get(id)!.Uid}|0|1"), tasks[0].Uid);
        Assert.Equal(Today, Quotes.Get(id)!.PlannedDate);
    }
}
