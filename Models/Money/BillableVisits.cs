using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Dashboard;

namespace Olympus_2.Models.Money;

/// <summary>A completed visit that is on no invoice yet (Q93).</summary>
/// <param name="InBillingExport">A Billing Export saved on this computer covered its month: it may be billed in other software already.</param>
public sealed record BillableVisit(int SiteId, string SiteName, DateTime Day, int Tests, bool InBillingExport);

/// <summary>
/// Turns completed visits into the lines of a draft invoice (Q93), with the prices of the agreement of that day (Q30). It never invents a price:
/// what no agreement line covers is a line without one, and says why. A visit is billable while no live invoice has it.
/// </summary>
public static class BillableVisits
{
    /// <summary>The months back the list looks, this one included.</summary>
    public const int MonthsBack = 12;

    /// <summary>The visits of the client's sites that can go on an invoice, the oldest first.</summary>
    public static List<BillableVisit> For(MoneyClient client, IReadOnlyList<BilledRange> exported, DateTime today)
    {
        if (!PriceAccess.CanSee()) return [];
        var sites = client.SiteIds();
        return UnbilledVisits.Read(today, MonthsBack).Where(v => sites.Contains(v.SiteId)).OrderBy(v => v.Day).ThenBy(v => v.SiteName, StringComparer.CurrentCultureIgnoreCase)
            .Select(v => new BillableVisit(v.SiteId, v.SiteName, v.Day, v.Tests, exported.Any(r => r.Covers(v.Day)))).ToList();
    }

    /// <summary>A draft invoice for the client with the lines of the chosen visits.</summary>
    public static Invoice Draft(MoneyClient client, IReadOnlyCollection<BillableVisit> visits, DateTime today)
    {
        var settings = MoneySettings.Load();
        var lines = new List<MoneyLine>();
        string? currency = null;
        int? agreementId = null;
        foreach (var visit in visits.OrderBy(v => v.Day).ThenBy(v => v.SiteName, StringComparer.CurrentCultureIgnoreCase))
        {
            var tests = AgreementCoverage.OfVisit(visit.SiteId, visit.Day).Where(t => t.IsComplete).ToList();
            var agreement = tests.Select(t => t.Agreement).FirstOrDefault(a => a is not null);
            var prices = agreement is null ? null : ServiceAgreements.Prices(agreement.Id);
            if (prices is not null) currency ??= prices.Currency;
            agreementId ??= agreement?.Id;
            // One document has one currency: a price in another one is left out for a person to fill in.
            lines.AddRange(LinesOf(visit, tests, prices?.Currency == currency ? prices : null, OutsideWork.OfVisit(visit.SiteId, visit.Day)));
        }

        return new Invoice
        {
            AgreementId = agreementId, SiteId = client.SiteId, HealthSystemId = client.HealthSystemId, ClientName = client.Name, BillTo = client.BillTo, Currency = currency ?? settings.Currency,
            TaxLabel = settings.TaxLabel, TaxRate = settings.TaxRate, InvoiceDate = today.Date, DueDate = today.Date.AddDays(settings.PaymentDays), PaymentText = settings.PaymentText, Lines = lines
        };
    }

    internal static List<MoneyLine> LinesOf(BillableVisit visit, IReadOnlyList<CoveredTest> tests, AgreementPriceList? prices, IReadOnlyList<OutsideWorkMark> marks)
    {
        var lines = new List<MoneyLine>();
        var wholeVisit = marks.FirstOrDefault(m => m.SessionId is null);
        string? OutsideOf(CoveredTest t) => marks.FirstOrDefault(m => m.SessionId == t.SessionId)?.Reason ?? wholeVisit?.Reason ?? (t.Agreement is null ? null : t.Outside);

        MoneyLine Line(string text, decimal? quantity, AgreementPrice? price, AgreementLine? from) =>
            new($"{text}, {visit.SiteName}, {MoneyText.Day(visit.Day)}", quantity, price?.Price, price?.NoTax ?? false, visit.Day, visit.SiteId, null, from?.Modality, from?.Key);

        foreach (var group in tests.Where(t => t.Line is not null && OutsideOf(t) is null).GroupBy(t => t.Line!))
            lines.Add(group.Key.Per switch
            {
                PricePer.Test => Line(group.Key.Description, group.Count(), prices?.For(group.Key.Key), group.Key),
                PricePer.Visit => Line(group.Key.Description, 1, prices?.For(group.Key.Key), group.Key),
                _ => Line($"{group.Key.Description} (in the yearly price)", group.Count(), new AgreementPrice(0m, false), group.Key)
            });

        // Outside the agreement: one line each with the reason. The price is the agreement's when a line covers the unit and is per test.
        foreach (var test in tests)
            if (OutsideOf(test) is { } reason)
                lines.Add(Line($"Outside the agreement: {test.UnitLabel} ({reason.TrimEnd('.')})", 1, test.Line?.Per == PricePer.Test ? prices?.For(test.Line.Key) : null, test.Line));

        var rest = tests.Where(t => t.Line is null && OutsideOf(t) is null).ToList();
        if (rest.Count > 0) lines.Add(Line("Physics tests", rest.Count, null, null));
        if (lines.Count == 0) lines.Add(Line("Site visit", 1, null, null));
        return lines;
    }

    /// <summary>One line for each thing of the client's agreements that has a yearly price, for the agreement year of <paramref name="day"/>.</summary>
    public static List<MoneyLine> YearLines(MoneyClient client, DateTime day)
    {
        var lines = new List<MoneyLine>();
        foreach (var agreement in ServiceAgreements.All().Where(a => a.SiteId == client.SiteId && a.HealthSystemId == client.HealthSystemId && a.IsActiveOn(day)))
        {
            var prices = ServiceAgreements.Prices(agreement.Id);
            var (from, to) = agreement.YearOf(day);
            foreach (var line in agreement.Lines.Where(l => l.Per == PricePer.Year))
                lines.Add(new MoneyLine($"{line.Description}, {MoneyText.Day(from)} to {MoneyText.Day(to)}", 1, prices?.For(line.Key)?.Price, prices?.For(line.Key)?.NoTax ?? false, LineKey: line.Key));
        }

        return lines;
    }
}
