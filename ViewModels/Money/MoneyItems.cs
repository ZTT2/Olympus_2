using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Controls;
using Olympus_2.Models;
using Olympus_2.Data;
using Olympus_2.Models.Money;

namespace Olympus_2.ViewModels.Money;

/// <summary>One thing an agreement includes, as the page shows it. The price is empty for an account that may not see prices.</summary>
public sealed record AgreementLineRow(string Description, string Detail, string Price);

/// <summary>An agreement in the list of the Agreements page.</summary>
public sealed record AgreementItem(ServiceAgreement Agreement, AgreementPriceList? Prices, IReadOnlyDictionary<int, string> UnitNames, DateTime Today)
{
    public int Id => Agreement.Id;
    public string Title => Agreement.ClientName;
    public string Caption => $"{Agreement.Title} · {Agreement.RenewalText(Today)}";
    public bool IsWarning => Agreement.StateOn(Today) is AgreementState.RenewsSoon;
    public bool IsEnded => Agreement.StateOn(Today) is AgreementState.Ended;

    /// <summary>The state as a badge of the Site Workspace's Overview.</summary>
    public static WorkspaceBadge BadgeOf(ServiceAgreement agreement, DateTime today)
    {
        var item = new AgreementItem(agreement, null, new Dictionary<int, string>(), today);
        return WorkspaceBadge.Of(item.IsWarning ? StatusBadgeCell.Warn : item.IsEnded ? StatusBadgeCell.Bad : agreement.IsActiveOn(today) ? StatusBadgeCell.Ok : StatusBadgeCell.Neutral, item.StateText);
    }

    public string StateText => Agreement.StateOn(Today) switch
    {
        AgreementState.NotStarted => $"Starts on {MoneyText.Day(Agreement.Start)}",
        AgreementState.Ended => "Ended",
        AgreementState.RenewsSoon => Agreement.Renews ? "Renews soon" : "Ends soon",
        _ => "Active"
    };

    public string Period => $"{MoneyText.Day(Agreement.Start)} to {MoneyText.Day(Agreement.End)} · {Agreement.RenewalText(Today)}";
    public string Notice => $"Notice period {Agreement.NoticeDays.Plural("day")}" + (Agreement.Reference is { Length: > 0 } r ? $" · reference {r}" : "");
    public string? Notes => Agreement.Notes;

    public IReadOnlyList<AgreementLineRow> Lines => Agreement.Lines.Select(l => new AgreementLineRow(l.Description,
        $"{Covers(l)} · {l.FrequencyText}",
        Prices is null ? string.Empty : Prices.For(l.Key) is { } p ? $"{MoneyText.Amount(p.Price, Prices.Currency)} {PerChoice.All.First(c => c.Per == l.Per).Label}" : "No price")).ToList();

    private string Covers(AgreementLine l) => l.Scope switch
    {
        AgreementScope.Unit => l.UnitId is { } id && UnitNames.TryGetValue(id, out var name) ? name : "A unit that is no longer in use",
        AgreementScope.Modality => $"All {l.Modality} units",
        _ => "Every unit"
    };

    public string AccessibleName => $"{Title}: {Caption}";
}

/// <summary>A line of a quote or an invoice in the panel on the right.</summary>
public sealed record DocumentLineRow(string Description, string Detail, string Amount);

/// <summary>A quote or an invoice in its list.</summary>
public sealed record DocumentItem(MoneyDocument Document, DateTime Today)
{
    public int Id => Document.Id;
    private Invoice? Invoice => Document as Invoice;
    private Quote? Quote => Document as Quote;
    public string Title => $"{Document.NumberText} · {Document.ClientName}";
    public string Status => Invoice?.StatusOn(Today) ?? Quote!.StatusOn(Today);
    public DateTime Day => Invoice?.InvoiceDate ?? Quote!.QuoteDate;
    public string Caption => $"{MoneyText.Day(Day)} · {Status}" + (Invoice is { IsCredit: true } ? $" · for {Invoice.CreditsText}" : "");
    public string Amount => MoneyText.Amount(Invoice is { IsCredit: true } ? -Document.Totals.Total : Document.Totals.Total, Document.Currency);
    public bool IsOverdue => Invoice?.IsOverdueOn(Today) == true;
    public bool IsMuted => Invoice is { IsVoid: true } || Quote?.State is Olympus.Sync.Contracts.MoneyDocuments.Declined or Olympus.Sync.Contracts.MoneyDocuments.Withdrawn;
    public string AccessibleName => $"{Title}: {Caption}, {Amount}";

    public string Heading => Document.Number is null ? $"{Invoice?.KindText ?? "Quote"}, draft" : $"{Invoice?.KindText ?? "Quote"} {Document.NumberText}";

    public IReadOnlyList<DocumentLineRow> Lines => Document.Lines.Select(l => new DocumentLineRow(l.Description,
        l is { Quantity: { } q, UnitPrice: { } p } ? $"{MoneyText.Plain(q)} × {MoneyText.Price(p, Document.Currency)}{(l.NoTax && Document.TaxRate > 0 ? " · no tax" : "")}" : "No price yet",
        l.Amounts(Document.TaxRate, Document.Currency) is { } a ? MoneyText.Number(a.Amount, Document.Currency) : "—")).ToList();

    public string TotalText => $"Total {MoneyText.Amount(Document.Totals.Total, Document.Currency)}" +
        (Document.TaxRate > 0 ? $", with {MoneyText.Amount(Document.Totals.Tax, Document.Currency)} {Document.TaxLabel}" : "");

    /// <summary>What happened to it, one fact for each line.</summary>
    public string Facts => string.Join('\n', new[]
    {
        Document.IsWaitingForNumber ? "Issued here. It gets its number at the next sync; until then it reads \"Draft\"." : null,
        Document.IssuedDate is { } issued && !Document.IsWaitingForNumber ? $"Issued on {MoneyText.Day(issued)}{By(Document.IssuedBy)}" : null,
        Invoice is { IsCredit: false, DueDate: { } due } ? $"Due on {MoneyText.Day(due)}" : null,
        Quote?.ValidUntil is { } until ? $"Valid until {MoneyText.Day(until)}" : null,
        Invoice?.SentDate is { } sent ? $"Sent on {MoneyText.Day(sent)}" : null,
        Invoice?.PaidDate is { } paid ? $"Paid on {MoneyText.Day(paid)}{(Invoice.PaidReference is { Length: > 0 } r ? $", reference {r}" : "")}" : null,
        Invoice is { Credited: > 0 } ? $"Credited {MoneyText.Amount(Invoice.Credited, Invoice.Currency)}, outstanding {MoneyText.Amount(Invoice.Outstanding, Invoice.Currency)}" : null,
        Invoice is { IsCredit: true, Reason: { Length: > 0 } reason } ? $"Reason: {reason}" : null,
        Invoice is { IsVoid: true } ? $"Void since {MoneyText.Day(Invoice.VoidedDate)}{By(Invoice.VoidedBy)}: {Invoice.VoidReason}" : null,
        Quote?.DecidedDate is { } decided ? $"{Quote.State} on {MoneyText.Day(decided)}{By(Quote.DecidedBy)}{(Quote.DecisionNote is { Length: > 0 } n ? $": {n}" : "")}" : null,
        Quote?.PlannedDate is not null ? "Its work is on the planning board, without a date." : null,
        Document.Notes
    }.Where(t => !string.IsNullOrWhiteSpace(t)));

    private static string By(string? name) => name is { Length: > 0 } ? $" by {name}" : "";
}
