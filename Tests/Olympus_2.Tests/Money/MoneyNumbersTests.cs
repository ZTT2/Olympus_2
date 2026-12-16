using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Money;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Services.Money;
using Olympus_2.Tests.Infrastructure;
using static Olympus_2.Tests.Money.MoneyFixture;

namespace Olympus_2.Tests.Money;

/// <summary>The numbers a client reads, worked out by hand: what an agreement of a site group covers, the capital plan, and the text of each PDF.</summary>
public sealed class MoneyNumbersTests : IDisposable
{
    private readonly MoneyFixture _f = new();

    public void Dispose() => _f.Dispose();

    private static string T(string text) => new(text.Where(c => !char.IsWhiteSpace(c)).ToArray());

    /// <summary>The text of each page without spaces: the reader gives every table cell a line of its own.</summary>
    private static List<string> Pages(byte[] pdf) => PdfText.PageTexts(pdf).Select(T).ToList();

    private static void Contains(string page, params string[] texts) => Assert.All(texts, t => Assert.Contains(T(t), page));

    [Fact]
    public void An_agreement_of_a_group_counts_each_unit_of_the_nested_groups_for_itself_and_bills_its_price()
    {
        // Lakeside Health holds South Hospital, and North Region inside it holds North Clinic. CT twice a year for 480.00, one unit once a year for 900.00.
        ServiceAgreements.Save(new ServiceAgreement(0, "Lakeside", null, _f.Group, Today.AddMonths(-6), Today.AddMonths(6), true, 60, null, null,
            [MoneyFixture.Line("ct", AgreementScope.Modality, "CT", times: 2, text: "CT survey"), MoneyFixture.Line("south", AgreementScope.Unit, unit: _f.SouthUnit, text: "Big scanner")], string.Empty), "USD",
            new Dictionary<string, AgreementPrice> { ["ct"] = new(480m, false), ["south"] = new(900m, true) });
        Db.Execute("UPDATE Units SET Modality = 'CT'");
        foreach (var days in new[] { -60, -40, -20 }) _f.Test(_f.NorthUnit, Today.AddDays(days));
        foreach (var days in new[] { -400, -30, -20 }) _f.Test(_f.SouthUnit, Today.AddDays(days));   // the first is in the year before this agreement

        CoveredTest On(int site, int days) => Assert.Single(AgreementCoverage.OfVisit(site, Today.AddDays(days)));
        Assert.Equal([("ct", null), ("ct", null), ("ct", "The agreement includes 2 a year for this unit. This is number 3.")],
            new[] { -60, -40, -20 }.Select(d => On(_f.NorthId, d)).Select(t => (t.Line!.Key, t.Outside)));
        Assert.Equal([("south", null), ("south", "The agreement includes 1 a year for this unit. This is number 2.")],
            new[] { -30, -20 }.Select(d => On(_f.SouthId, d)).Select(t => (t.Line!.Key, t.Outside)));
        Assert.Null(On(_f.SouthId, -400).Agreement);

        (MoneySettings.Load() with { Currency = "USD", TaxLabel = "Sales tax", TaxRate = 8.25m }).Save();
        var visits = new[] { (_f.NorthId, "North Clinic", -40), (_f.SouthId, "South Hospital", -30) }.Select(v => new BillableVisit(v.Item1, v.Item2, Today.AddDays(v.Item3), 1, false)).ToList();
        var draft = BillableVisits.Draft(_f.Client(group: _f.Group), visits, Today);
        Assert.Equal([(480m, false), (900m, true)], draft.Lines.Select(l => (l.UnitPrice!.Value, l.NoTax)));
        Assert.Equal((1380m, 39.60m, 1419.60m), (draft.Totals.Net, draft.Totals.Tax, draft.Totals.Total));   // 480.00 × 8.25 % = 39.60
    }

    [Fact]
    public void The_capital_plan_counts_ages_years_and_failures_as_by_hand()
    {
        var today = new DateTime(2026, 6, 15);
        void Unit(int id, string? installed, string? made) => Db.Execute("UPDATE Units SET InstallDate = $i, ManufactureDate = $m, ReferenceModelID = NULL WHERE ID = $u", ("$i", installed), ("$m", made), ("$u", id));
        CapitalPlanUnit North() => CapitalPlan.Build("Lakeside Health", [_f.NorthId, _f.SouthId], today).Units.Single(u => u.UnitId == _f.NorthUnit);
        foreach (var (installed, made, years, text) in new[]
                 {
                     ("2016-06-15", "2010-01-01", 10, "10 years (installed 2016)"), ("2016-06-16", null, 9, "9 years (installed 2016)"), (null, "2025-06-15", 1, "1 year (made 2025)"),
                     ("2026-01-02", (string?)null, 0, "Less than 1 year (installed 2026)")
                 })
        {
            Unit(_f.NorthUnit, installed, made);
            Assert.Equal((years, text), (North().AgeYears, North().AgeText));
        }

        // The last 12 months are 2025-06-16 to 2026-06-15, and the 12 before them start on 2024-06-16.
        foreach (var (day, result) in new[]
                 {
                     ("2024-06-15", TestStatus.Fail), ("2024-06-16", TestStatus.Pass), ("2025-01-10", TestStatus.Fail), ("2025-03-10", TestStatus.Pass), ("2025-06-15", TestStatus.Pass),
                     ("2025-06-16", TestStatus.Fail), ("2026-06-15", TestStatus.Pass), ("2026-06-16", TestStatus.Fail)
                 })
            _f.Test(_f.NorthUnit, DateTime.Parse(day, System.Globalization.CultureInfo.InvariantCulture), result);
        foreach (var day in new[] { "2024-06-15", "2024-12-01", "2025-06-16", "2026-06-15" })
            Db.Execute("INSERT INTO ServiceCalls (UnitID, OpenedDate, Vendor, Description, CreatedDate) VALUES ($u, $d, 'Example', 'Example', $d)", ("$u", _f.NorthUnit), ("$d", day));
        var trend = North().Trend;
        Assert.Equal((new FailureYear(4, 1, 1), new FailureYear(2, 1, 2), "More failures"), (trend.Before, trend.Last, trend.Text));   // 1 of 4 before, 1 of 2 now

        Unit(_f.NorthUnit, "2016-06-15", null);
        Unit(_f.SouthUnit, null, null);
        ReplacementPlans.Save(new ReplacementPlan(_f.NorthUnit, new DateTime(2025, 12, 31), "Letter of the maker", null, null));
        var plan = CapitalPlan.Build("Lakeside Health", [_f.NorthId, _f.SouthId], today);
        Assert.Equal((1, 1, 0), (plan.DueBy(2025), plan.DueBy(2026), plan.DueBy(2024)));
        ReplacementPlans.Save(new ReplacementPlan(_f.SouthUnit, null, null, 2029, "Budget of the hospital"));
        plan = CapitalPlan.Build("Lakeside Health", [_f.NorthId, _f.SouthId], today);
        Assert.Equal((1, 2), (plan.DueBy(2028), plan.DueBy(2029)));

        var page = Assert.Single(Pages(CapitalPlanPdf.Generate(plan, ReportLetterhead.None)));
        Contains(page, "Lakeside Health", "2 units in use", "Units2", "Replace by 20261", "Replace in 2027 to 20291", "After 20290", "Year not known0", "North Clinic", "10 years", "installed 2016",
            MoneyText.Day(new DateTime(2025, 12, 31)), "Letter of the maker", "More failures", "Failed tests: 1 of 2, before 1 of 4", "2025The year the maker's support ends", "South Hospital", "Not known",
            "Failed tests: no tests, before no tests", "Not enough tests", "2029Set by staff: Budget of the hospital");
    }

    [Fact]
    public void Each_pdf_of_a_document_holds_its_number_lines_tax_and_total()
    {
        var invoice = new Invoice
        {
            Number = 42, State = MoneyDocuments.Issued, ClientName = "North Clinic", BillTo = "1 Example Street", Currency = "USD", TaxLabel = "Sales tax", TaxRate = 8.25m,
            InvoiceDate = new DateTime(2026, 6, 15), DueDate = new DateTime(2026, 7, 15), PaymentText = "Pay to Example Bank", Notes = "Thank you",
            Lines = [new MoneyLine("CT survey", 2, 480m), new MoneyLine("Report", 1, 150.555m), new MoneyLine("Training", 1.5m, 100m, NoTax: true)]
        };
        // 960.00 + 150.56 + 150.00 = 1,260.56; tax 79.20 + 12.42 + 0 = 91.62; total 1,352.18.
        var page = Assert.Single(Pages(MoneyDocumentPdf.Generate(invoice, ReportLetterhead.None)));
        string N(decimal n) => MoneyText.Number(n, "USD");
        Contains(page, "INVOICE", "INV-0042", "North Clinic", "1 Example Street", MoneyText.Day(invoice.InvoiceDate), MoneyText.Day(invoice.DueDate), "Sales tax 8.25%", "Pay to Example Bank", "Thank you",
            $"CT survey2{N(480m)}{N(79.20m)}{N(960m)}", $"{N(12.42m)}{N(150.56m)}", $"Training{MoneyText.Plain(1.5m)}{N(100m)}No tax{N(150m)}",
            $"Subtotal{MoneyText.Amount(1260.56m, "USD")}", MoneyText.Amount(91.62m, "USD"), $"Total{MoneyText.Amount(1352.18m, "USD")}");
        Assert.DoesNotContain("DRAFT", page);

        var draft = Pages(MoneyDocumentPdf.Generate(invoice with { Number = null, State = MoneyDocuments.Draft }, ReportLetterhead.None))[0];
        Contains(draft, "DRAFT, NOT FOR THE CLIENT");
        Assert.DoesNotContain("INV-", draft);
        Contains(Pages(MoneyDocumentPdf.Generate(invoice with { State = MoneyDocuments.Void, VoidedDate = new DateTime(2026, 6, 20), VoidReason = "Wrong client" }, ReportLetterhead.None))[0],
            "VOID", $"Void since {MoneyText.Day(new DateTime(2026, 6, 20))}: Wrong client");
        var credit = invoice.NewCreditNote() with { Number = 3, State = MoneyDocuments.Issued, Reason = "Wrong price", InvoiceDate = invoice.InvoiceDate, Lines = [new MoneyLine("CT survey", 1, 480m)] };
        Contains(Pages(MoneyDocumentPdf.Generate(credit, ReportLetterhead.None))[0], "CN-0003", "For invoiceINV-0042", "Reason: Wrong price", $"Total credit{MoneyText.Amount(519.60m, "USD")}");
        var quote = new Quote { Number = 7, State = MoneyDocuments.Issued, ClientName = "South Hospital", Currency = "JPY", QuoteDate = invoice.InvoiceDate, ValidUntil = invoice.DueDate, Lines = [new MoneyLine("CT survey", 3, 48000m)] };
        var offer = Pages(MoneyDocumentPdf.Generate(quote, ReportLetterhead.None))[0];
        Contains(offer, quote.NumberText, "South Hospital", "Valid until" + MoneyText.Day(invoice.DueDate), $"Total{MoneyText.Amount(144000m, "JPY")}");
        Assert.DoesNotContain("Subtotal", offer);

        // Every line of a long one is there once, whatever page it is on.
        var pages = Pages(MoneyDocumentPdf.Generate(invoice with { Lines = Enumerable.Range(1, 90).Select(i => new MoneyLine($"Item {i:000}", 1, i)).ToList() }, ReportLetterhead.None));
        Assert.True(pages.Count > 1);
        var whole = string.Concat(pages);
        Assert.All(Enumerable.Range(1, 90), i => Assert.Equal(2, whole.Split($"Item{i:000}1{N(i)}").Length));
        Assert.Contains(T($"Subtotal{MoneyText.Amount(4095m, "USD")}"), pages[^1]);
        Assert.All(pages, p => Assert.Contains("INV-0042", p));
    }

    [Theory]
    [InlineData("4111 1111 1111 1111", true)]
    [InlineData("visa4111-1111-1111-1111 ok", true)]
    [InlineData("378282246310005", true)]
    [InlineData("5555555555554444", true)]
    [InlineData("4111 1111 1111 1112", false)]   // a wrong check digit
    [InlineData("GB29 NWBK 6016 1331 9268 19", false)]   // an international bank account number (the published example)
    [InlineData("DE89 3704 0044 0532 0130 00", false)]
    [InlineData("Order 2026-06-15 2026-07-15, tel 907 555 0100", false)]
    [InlineData(null, false)]
    public void A_card_number_is_known_and_other_numbers_are_not(string? text, bool card) => Assert.Equal(card, CardNumbers.IsIn(text));

    [Fact]
    public void No_money_text_takes_a_card_number()
    {
        const string card = "4111 1111 1111 1111";
        void Refused(Action save) => Assert.Contains("card number", Assert.Throws<ArgumentException>(save).Message);
        Refused(() => Invoices.SaveDraft(_f.Draft() with { Notes = card }));
        Refused(() => Invoices.SaveDraft(_f.Draft() with { PaymentText = card }));
        Refused(() => Invoices.SaveDraft(_f.Draft() with { BillTo = card }));
        Refused(() => Invoices.SaveDraft(_f.Draft() with { Lines = [new MoneyLine(card, 1, 10m)] }));
        ServiceAgreement Plan(string? reference, string line) => new(0, "Annual testing", _f.NorthId, null, Today, Today.AddYears(1), true, 60, reference, null,
            [new AgreementLine("a", line, AgreementScope.Modality, "CT", null, 1, PricePer.Test)], "");
        Assert.Null(ServiceAgreements.Problem(Plan("LH-2026-014", "CT survey")));
        Refused(() => ServiceAgreements.Save(Plan(card, "CT survey"), "USD", null));
        Refused(() => ServiceAgreements.Save(Plan(null, card), "USD", null));
        Refused(() => (MoneySettings.Load() with { PaymentText = card }).Save());
        Refused(() => VisitExpenses.Save(0, _f.NorthId, Today, ExpenseKind.Hotel, 10m, "USD", card, null));
        var invoice = Invoices.Issue(Invoices.SaveDraft(_f.Draft()));
        Refused(() => Invoices.Void(invoice.Id, card));
        var quote = Quotes.Issue(Quotes.SaveDraft(new Quote { ClientName = "North Clinic", SiteId = _f.NorthId, Currency = "USD", Lines = [new MoneyLine("CT survey", 1, 10m)] }));
        Refused(() => Quotes.Decide(quote.Id, MoneyDocuments.Declined, card, _f.Admin));
        Assert.Throws<ArgumentException>(() => (MoneySettings.Load() with { FirstInvoiceNumber = 100_000_000 }).Save());
    }
}
