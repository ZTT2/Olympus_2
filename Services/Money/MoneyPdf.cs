using System;
using System.Globalization;
using System.IO;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Money;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Olympus_2.Services.Money;

/// <summary>The look the money PDFs share (QoL D3): the one of the annual summary, with the practice's letterhead on the first page.</summary>
internal static class MoneyPdf
{
    internal const string Ink = "#111113";
    internal const string Muted = "#5F5F66";
    internal const string Rule = "#D4D4D8";
    internal const string HeaderFill = "#F4F4F5";
    internal const string Warn = "#B42318";

    internal static byte[] Draw(string title, ReportLetterhead letterhead, PageSize size, string footer, Action<ColumnDescriptor> heading, Action<ColumnDescriptor> content)
    {
        TestReportService.Configure();
        using var output = new MemoryStream();
        Document.Create(document => document.Page(page =>
            {
                page.Size(size);
                page.Margin(0.6f, Unit.Inch);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(s => s.FontFamily("Lato").FontSize(9f).FontColor(Ink));
                page.Header().Column(header =>
                {
                    header.Item().ShowOnce().Element(c => ReportLetterhead.Compose(c, letterhead));
                    header.Item().BorderBottom(0.75f).BorderColor(Rule).PaddingBottom(6).Column(heading);
                });
                page.Content().PaddingVertical(12).Column(col =>
                {
                    col.Spacing(12);
                    content(col);
                });
                page.Footer().BorderTop(0.75f).BorderColor(Rule).PaddingTop(5).Row(row =>
                {
                    row.RelativeItem().Text(footer).FontSize(7).FontColor(Muted);
                    row.ConstantItem(80).AlignRight().Text(t =>
                    {
                        t.DefaultTextStyle(s => s.FontSize(7).FontColor(Muted));
                        t.CurrentPageNumber();
                        t.Span(" / ");
                        t.TotalPages();
                    });
                });
            }))
            .WithMetadata(new DocumentMetadata { Title = title, Creator = letterhead.CreatorName, Producer = "Olympus (QuestPDF)" })
            .GeneratePdf(output);
        return output.ToArray();
    }

    internal static void Label(this ColumnDescriptor col, string text) => col.Item().Text(text.ToUpperInvariant()).FontSize(7.5f).SemiBold().FontColor(Muted).LetterSpacing(0.08f);
    internal static IContainer HeaderCell(IContainer c) => c.Background(HeaderFill).BorderBottom(0.75f).BorderColor(Rule).Padding(5);
    internal static IContainer Cell(IContainer c) => c.BorderBottom(0.5f).BorderColor(Rule).Padding(5);
}

/// <summary>
/// The PDF of a quote (Q92), an invoice or a credit note (Q93). Olympus sends it to nobody: a person saves it. A document without its final number
/// reads "Draft" on every page, and a void one "Void".
/// </summary>
public static class MoneyDocumentPdf
{
    public static string TitleOf(MoneyDocument document) => document is Invoice i ? i.KindText : "Quote";

    /// <summary>e.g. "Invoice INV-0042 North Clinic.pdf".</summary>
    public static string FileName(MoneyDocument document) => $"{TitleOf(document)} {document.NumberText} {GlobalConfig.SafeFileName(document.ClientName, "Client")}.pdf";

    public static byte[] Generate(MoneyDocument document, ReportLetterhead letterhead)
    {
        var invoice = document as Invoice;
        var quote = document as Quote;
        var title = TitleOf(document);
        var mark = invoice?.IsVoid == true ? "Void" : document.Number is null ? "Draft, not for the client" : null;
        var footer = document.Number is null ? $"{title}, draft" : $"{title} {document.NumberText}";
        return MoneyPdf.Draw($"{title} {document.NumberText}", letterhead, PageSizes.Letter, footer, heading => heading.Item().Row(row =>
        {
            row.RelativeItem().Column(col =>
            {
                col.Label(title);
                col.Item().Text(document.NumberText).FontSize(16).SemiBold();
            });
            if (mark is not null) row.AutoItem().AlignMiddle().Border(1).BorderColor(MoneyPdf.Warn).PaddingVertical(3).PaddingHorizontal(8).Text(mark.ToUpperInvariant()).FontSize(9).SemiBold().FontColor(MoneyPdf.Warn);
        }), col =>
        {
            col.Item().Row(row =>
            {
                row.Spacing(24);
                row.RelativeItem(3).Column(to =>
                {
                    to.Label(quote is null ? "Bill to" : "For");
                    to.Item().PaddingTop(3).Text(document.ClientName).SemiBold();
                    if (document.BillTo.NullIfBlank() is { } address) to.Item().Text(address);
                });
                row.RelativeItem(2).Column(facts =>
                {
                    void Fact(string name, string value) => facts.Item().PaddingBottom(2).Row(r =>
                    {
                        r.RelativeItem().Text(name).FontColor(MoneyPdf.Muted);
                        r.RelativeItem().AlignRight().Text(value);
                    });
                    Fact("Date", MoneyText.Day(invoice?.InvoiceDate ?? quote!.QuoteDate));
                    if (invoice is { IsCredit: false, DueDate: { } due }) Fact("Due", MoneyText.Day(due));
                    if (invoice is { IsCredit: true, CreditsNumber: not null }) Fact("For invoice", invoice.CreditsText);
                    if (quote?.ValidUntil is { } until) Fact("Valid until", MoneyText.Day(until));
                    Fact("Currency", document.Currency);
                });
            });

            if (invoice is { IsCredit: true } && invoice.Reason.NullIfBlank() is { } reason) col.Item().Text($"Reason: {reason}");
            if (invoice is { IsVoid: true }) col.Item().Text($"Void since {MoneyText.Day(invoice.VoidedDate)}: {invoice.VoidReason}").FontColor(MoneyPdf.Warn);
            col.Item().Element(c => Lines(c, document));
            col.Item().ShowEntire().Element(c => Sums(c, document));
            if (document.Notes.NullIfBlank() is { } notes) col.Item().Column(c =>
            {
                c.Label("Notes");
                c.Item().PaddingTop(3).Text(notes);
            });
            if (invoice is { IsCredit: false, IsVoid: false } && invoice.PaymentText.NullIfBlank() is { } payment) col.Item().ShowEntire().Column(c =>
            {
                c.Label("Payment");
                c.Item().PaddingTop(3).Text(payment);
            });
        });
    }

    private static void Lines(IContainer container, MoneyDocument document)
    {
        var showTax = document.TaxRate > 0;
        container.Table(table =>
        {
            table.ColumnsDefinition(c =>
            {
                c.RelativeColumn(6); c.RelativeColumn(1); c.RelativeColumn(1.6f);
                if (showTax) c.RelativeColumn(1.3f);
                c.RelativeColumn(1.6f);
            });
            table.Header(h =>
            {
                h.Cell().Element(MoneyPdf.HeaderCell).Text("Description").SemiBold();
                foreach (var name in showTax ? new[] { "Quantity", "Price", document.TaxLabel ?? "Tax", "Amount" } : new[] { "Quantity", "Price", "Amount" })
                    h.Cell().Element(MoneyPdf.HeaderCell).AlignRight().Text(name).SemiBold();
            });
            foreach (var line in document.Lines)
            {
                var amounts = line.Amounts(document.TaxRate, document.Currency);
                table.Cell().Element(MoneyPdf.Cell).Text(line.Description);
                table.Cell().Element(MoneyPdf.Cell).AlignRight().Text(line.Quantity is { } q ? MoneyText.Plain(q) : "—");
                table.Cell().Element(MoneyPdf.Cell).AlignRight().Text(line.UnitPrice is { } p ? UnitPrice(p, document.Currency) : "—");
                if (showTax) table.Cell().Element(MoneyPdf.Cell).AlignRight().Text(line.NoTax ? "No tax" : amounts is { } a ? MoneyText.Number(a.Tax, document.Currency) : "—");
                table.Cell().Element(MoneyPdf.Cell).AlignRight().Text(amounts is { } sum ? MoneyText.Number(sum.Amount, document.Currency) : "—");
            }
        });
    }

    /// <summary>A price with more digits than the currency has (12.505 for each) is shown whole, so the line can be checked.</summary>
    private static string UnitPrice(decimal price, string currency) =>
        MoneyText.Number(price, currency) is var shown && Math.Round(price, Olympus.Sync.Contracts.MoneyMath.DigitsOf(currency)) == price ? shown : price.ToString("#,##0.00##", CultureInfo.CurrentCulture);

    private static void Sums(IContainer container, MoneyDocument document)
    {
        var totals = document.Totals;
        container.AlignRight().Width(230).Column(col =>
        {
            void Sum(string name, string value, bool strong = false) => col.Item().BorderBottom(strong ? 0 : 0.5f).BorderColor(MoneyPdf.Rule).PaddingVertical(4).Row(r =>
            {
                var left = r.RelativeItem().Text(name);
                var right = r.RelativeItem().AlignRight().Text(value);
                if (!strong) return;
                left.SemiBold().FontSize(11);
                right.SemiBold().FontSize(11);
            });
            if (document.TaxRate > 0)
            {
                Sum("Subtotal", MoneyText.Amount(totals.Net, document.Currency));
                Sum($"{document.TaxLabel} {MoneyText.Plain(document.TaxRate)}%", MoneyText.Amount(totals.Tax, document.Currency));
            }

            Sum(document is Invoice { IsCredit: true } ? "Total credit" : "Total", MoneyText.Amount(totals.Total, document.Currency), strong: true);
        });
    }
}

/// <summary>The capital planning report as a PDF (Q94): for a site, or a site group with each of its sites under its own heading.</summary>
public static class CapitalPlanPdf
{
    public const string Title = "Capital planning report";

    public static string FileName(CapitalPlan plan) => $"{GlobalConfig.SafeFileName(plan.Name, "Site")}_Capital Plan_{plan.Today.Year}.pdf";

    public static byte[] Generate(CapitalPlan plan, ReportLetterhead letterhead) =>
        MoneyPdf.Draw($"{Title} · {plan.Name}", letterhead, PageSizes.Letter.Landscape(), $"{Title}, {MoneyText.Day(plan.Today)}", heading =>
        {
            heading.Label(Title);
            heading.Item().Text(plan.Name).FontSize(14).SemiBold();
            heading.Item().Text($"{plan.Units.Count.Plural("unit")} in use on {MoneyText.Day(plan.Today)}").FontColor(MoneyPdf.Muted);
        }, col =>
        {
            if (plan.Units.Count == 0)
            {
                col.Item().Text("No units in use.").FontColor(MoneyPdf.Muted);
                return;
            }

            col.Item().Element(c => Summary(c, plan));
            foreach (var site in plan.Units.GroupBy(u => u.SiteId))
                col.Item().Column(c =>
                {
                    c.Item().EnsureSpace(70).Text(site.First().SiteName).SemiBold().FontSize(10.5f);
                    c.Item().PaddingTop(4).Element(t => Units(t, [.. site], plan.Today));
                });
            col.Item().ShowEntire().Column(c =>
            {
                c.Label("How to read this report");
                c.Item().PaddingTop(3).Text("Age counts from the installation date, or from the date of manufacture when no installation date is recorded. End of support is what the maker or the practice recorded, with the source. " +
                    "Replace by is the year the maker's support ends, unless the practice set another year and gave the reason. " +
                    "The failure trend compares the share of failed tests in the last 12 months with the 12 months before. \"Not known\" means that nobody has recorded the value.").FontSize(8).FontColor(MoneyPdf.Muted);
            });
        });

    private static void Summary(IContainer container, CapitalPlan plan) => container.Row(row =>
    {
        row.Spacing(8);
        var year = plan.Today.Year;
        Tile("Units", plan.Units.Count, null);
        Tile($"Replace by {year}", plan.DueBy(year), plan.DueBy(year) > 0 ? MoneyPdf.Warn : null);
        Tile($"Replace in {year + 1} to {year + 3}", plan.DueBy(year + 3) - plan.DueBy(year), null);
        Tile($"After {year + 3}", plan.Units.Count(u => u.ReplaceByYear > year + 3), null);
        Tile("Year not known", plan.Units.Count(u => u.ReplaceByYear is null), null);

        void Tile(string label, int count, string? color) => row.RelativeItem().Border(0.75f).BorderColor(MoneyPdf.Rule).Padding(6).Column(c =>
        {
            c.Item().Text(label).FontSize(7.5f).FontColor(MoneyPdf.Muted);
            var text = c.Item().Text(count.ToString(CultureInfo.CurrentCulture)).FontSize(14).SemiBold();
            if (color is not null) text.FontColor(color);
        });
    });

    private static void Units(IContainer container, CapitalPlanUnit[] units, DateTime today) => container.Table(table =>
    {
        table.ColumnsDefinition(c =>
        {
            c.RelativeColumn(2.6f); c.RelativeColumn(1.7f); c.RelativeColumn(2.4f); c.RelativeColumn(2f); c.RelativeColumn(1.1f); c.RelativeColumn(2.9f);
        });
        table.Header(h =>
        {
            foreach (var title in new[] { "Unit", "Age", "End of support", "Failure trend", "Service calls", "Replace by" }) h.Cell().Element(MoneyPdf.HeaderCell).Text(title).SemiBold();
        });
        foreach (var u in units)
        {
            Two(u.MakeModel.NullIfBlank() ?? u.Modality, string.Join(" · ", new[] { u.Modality, u.Room, u.SerialNumber is { Length: > 0 } s ? $"S/N {s}" : null }.Where(p => !string.IsNullOrWhiteSpace(p))));
            Two(u.AgeYears is null ? CapitalPlanUnit.NotKnown : u.AgeText[..u.AgeText.IndexOf(" (", StringComparison.Ordinal)], u.AgeYears is null ? null : $"{u.AgeSource} {u.Since!.Value.Year}");
            Two(u.SupportText, u.Support?.Source, u.Support is { } end && (end.Day ?? new DateTime(end.Year, 12, 31)) < today.Date);
            Two(u.Trend.Text, $"Failed tests: {u.Trend.Detail}");
            Two(u.Trend.Last.ServiceCalls.ToString(CultureInfo.CurrentCulture), $"before {u.Trend.Before.ServiceCalls}");
            Two(u.ReplaceByText, u.ReplaceByRule, u.ReplaceByYear <= today.Year);
        }

        void Two(string main, string? small, bool warn = false) => table.Cell().Element(MoneyPdf.Cell).ShowEntire().Column(c =>
        {
            var text = c.Item().Text(main);
            if (warn) text.FontColor(MoneyPdf.Warn);
            if (small.NullIfBlank() is { } line) c.Item().Text(line).FontSize(7.5f).FontColor(MoneyPdf.Muted);
        });
    });
}
