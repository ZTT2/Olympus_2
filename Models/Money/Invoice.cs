using System;
using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus_2.Data;

namespace Olympus_2.Models.Money;

/// <summary>An invoice, or a credit note that corrects one (Q93).</summary>
public sealed record Invoice : MoneyDocument
{
    public string Kind { get; init; } = MoneyDocuments.InvoiceKind;

    /// <summary>The invoice a credit note corrects.</summary>
    public int? CreditsId { get; init; }

    /// <summary>That invoice's number, for the credit note's heading.</summary>
    public int? CreditsNumber { get; init; }

    public DateTime InvoiceDate { get; init; } = DateTime.Today;
    public DateTime? DueDate { get; init; }
    public string? PaymentText { get; init; }

    /// <summary>Why a credit note was made.</summary>
    public string? Reason { get; init; }

    public DateTime? SentDate { get; init; }
    public DateTime? PaidDate { get; init; }
    public string? PaidReference { get; init; }
    public DateTime? VoidedDate { get; init; }
    public string? VoidedBy { get; init; }
    public string? VoidReason { get; init; }

    /// <summary>What issued credit notes took off this invoice, tax included.</summary>
    public decimal Credited { get; init; }

    public override string Table => MoneyTables.Invoices;
    protected override string Prefix => IsCredit ? "CN-" : "INV-";
    public bool IsCredit => Kind == MoneyDocuments.CreditKind;
    public bool IsVoid => State == MoneyDocuments.Void;
    public bool IsPaid => PaidDate is not null;

    public string KindText => IsCredit ? "Credit note" : "Invoice";

    /// <summary>"INV-0012", the invoice of a credit note.</summary>
    public string CreditsText => CreditsNumber is { } n ? new Invoice { Number = n }.NumberText : string.Empty;

    /// <summary>What the client still owes: an issued invoice that is not paid, less its credit notes.</summary>
    public decimal Outstanding => IsCredit || State != MoneyDocuments.Issued || IsPaid ? 0m : Math.Max(0m, Totals.Total - Credited);

    public bool IsOverdueOn(DateTime day) => Outstanding > 0 && DueDate is { } due && due.Date < day.Date;

    /// <summary>The state in a word or two.</summary>
    public string StatusOn(DateTime day) =>
        IsDraft ? "Draft"
        : IsVoid ? "Void"
        : IsWaitingForNumber ? "Waiting for its number"
        : IsCredit ? SentDate is null ? "To send" : "Sent"
        : IsPaid ? "Paid"
        : Outstanding == 0 ? "Credited"
        : IsOverdueOn(day) ? "Overdue"
        : SentDate is null ? "To send" : "Sent";

    protected override void AddTo(JsonObject row)
    {
        row["Kind"] = Kind;
        row["CreditsID"] = Link(CreditsId);
        row["InvoiceDate"] = InvoiceDate.ToIsoDay();
        row["DueDate"] = DueDate?.ToIsoDay();
        row["Reason"] = Reason.NullIfBlank();
        row["PaymentText"] = PaymentText.NullIfBlank();
        row["SentDate"] = SentDate?.ToIsoDay();
        row["PaidDate"] = PaidDate?.ToIsoDay();
        row["VoidedDate"] = VoidedDate?.ToIsoDay();
        row["VoidReason"] = VoidReason.NullIfBlank();
    }

    /// <summary>A draft credit note for an issued invoice, with its lines without their visits. Change the lines to credit a part only.</summary>
    public Invoice NewCreditNote() =>
        new()
        {
            Kind = MoneyDocuments.CreditKind, CreditsId = Id, CreditsNumber = Number, AgreementId = AgreementId, SiteId = SiteId, HealthSystemId = HealthSystemId, ClientName = ClientName, BillTo = BillTo,
            Currency = Currency, TaxLabel = TaxLabel, TaxRate = TaxRate, Lines = [.. System.Linq.Enumerable.Select(Lines, l => l with { VisitDay = null, SiteId = null })]
        };
}
