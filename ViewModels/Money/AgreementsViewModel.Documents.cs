using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.Input;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Money;

namespace Olympus_2.ViewModels.Money;

// The actions of the Quotes and Invoices tabs (Q92, Q93). Each writes one mark through Quotes or Invoices, which hold the rules.
public sealed partial class AgreementsViewModel
{
    private const string LockText = "It is locked from then on: a correction is a credit note, or a void with a reason.";

    [RelayCommand]
    private void EditQuote()
    {
        if (QuoteIsDraft) Try(Page, () => MoneyDocumentEditorViewModel.Open(Dialog, Models.Money.Quotes.Get(Quote!.Id)!, id => Saved("Draft quote saved", quote: id)), failure: "Could not read the quote.");
    }

    [RelayCommand]
    private void IssueQuote()
    {
        if (!QuoteIsDraft) return;
        var id = Quote!.Id;
        Confirm($"Issue the quote for {Quote.ClientName}?", "It gets its number and is locked from then on. Olympus sends it to nobody: save the PDF and send it yourself.", "Issue Quote",
            () => Models.Money.Quotes.Issue(id), "Quote issued", destructive: false);
    }

    [RelayCommand]
    private void ReopenQuote()
    {
        if (QuoteWaits) BackToDraft(Quote!, Models.Money.Quotes.BackToDraft, "The quote is a draft again");
    }

    [RelayCommand]
    private void DeleteQuote()
    {
        if (!QuoteIsDraft) return;
        var id = Quote!.Id;
        Confirm($"Delete the draft quote for {Quote.ClientName}?", "A draft has no number, so no number is lost.", "Delete Draft", () => Models.Money.Quotes.DeleteDraft(id), "Draft deleted");
    }

    /// <summary>The client's answer. An accepted quote puts its work on the planning board for the account that records it.</summary>
    [RelayCommand]
    private void AnswerQuote(string? state)
    {
        if (!QuoteIsOpen || Quote is not { } quote || GlobalConfig.currentUser is not { } user || state is null) return;
        var work = quote.Lines.Count(l => l.IsWork);
        var (title, lead) = state switch
        {
            MoneyDocuments.Accepted => ("Quote Accepted", work == 0 ? $"{quote.NumberText}, {quote.ClientName}. It has no line that is work, so nothing is planned."
                : $"{quote.NumberText}, {quote.ClientName}. Its {work.Plural("line")} of work {(work == 1 ? "becomes" : "become")} tasks without a date on the planning board, without prices."),
            MoneyDocuments.Declined => ("Quote Declined", $"{quote.NumberText}, {quote.ClientName}. Nothing is planned."),
            _ => ("Withdraw Quote", $"{quote.NumberText}, {quote.ClientName}. The quote keeps its number and is not valid any more.")
        };
        var planned = 0;
        MoneyMarkViewModel.Open(Dialog, new MoneyMarkViewModel(Dialog, title, lead, state == MoneyDocuments.Withdrawn ? "Withdraw" : state, (_, note) => planned = Models.Money.Quotes.Decide(quote.Id, state, note, user))
        {
            TextLabel = "Note (optional)"
        }, () => Saved(planned > 0 ? $"{planned.Plural("task")} added to the planning board" : "Answer saved"));
    }

    [RelayCommand]
    private void EditInvoice()
    {
        if (InvoiceIsDraft) Try(Page, () => MoneyDocumentEditorViewModel.Open(Dialog, Models.Money.Invoices.Get(Invoice!.Id)!, id => Saved("Draft saved", invoice: id)), failure: "Could not read the draft.");
    }

    [RelayCommand]
    private void IssueInvoice()
    {
        if (!InvoiceIsDraft) return;
        var (id, what) = (Invoice!.Id, Invoice.KindText.ToLowerInvariant());
        Confirm($"Issue the {what} for {Invoice.ClientName}?", $"{MoneyText.Amount(Invoice.Totals.Total, Invoice.Currency)}. {LockText}", Invoice.IsCredit ? "Issue Credit Note" : "Issue Invoice",
            () => Models.Money.Invoices.Issue(id), Invoice.IsCredit ? "Credit note issued" : "Invoice issued", destructive: false);
    }

    [RelayCommand]
    private void ReopenInvoice()
    {
        if (InvoiceWaits) BackToDraft(Invoice!, Models.Money.Invoices.BackToDraft, "It is a draft again");
    }

    /// <summary>A document without a number goes back at once. One with a number, which the sync service refused, may be with the client already: the user is told first.</summary>
    private void BackToDraft(MoneyDocument document, Action<int> back, string done)
    {
        if (document.Number is null)
        {
            if (Try(Page, () => back(document.Id), done)) Refresh();
            return;
        }

        Confirm($"Take {document.NumberText} back to a draft?",
            $"The sync service did not accept this document. It gets a new number when you issue it again. A copy that the client already has keeps the old one, {document.NumberText}: look at the number on that copy first, and send the new document to the client.",
            "Back to Draft", () => back(document.Id), done);
    }

    [RelayCommand]
    private void DeleteInvoice()
    {
        if (!InvoiceIsDraft) return;
        var id = Invoice!.Id;
        Confirm($"Delete the draft for {Invoice.ClientName}?", "A draft has no number, so no number is lost. Its visits can be billed again.", "Delete Draft", () => Models.Money.Invoices.DeleteDraft(id), "Draft deleted");
    }

    private void Mark(string title, string lead, string primary, string done, Action<Invoice, DateTime?, string?> save, string? date = null, string? text = null, bool required = false)
    {
        if (Invoice is not { } invoice) return;
        MoneyMarkViewModel.Open(Dialog, new MoneyMarkViewModel(Dialog, title, $"{invoice.NumberText}, {invoice.ClientName}, {MoneyText.Amount(invoice.Totals.Total, invoice.Currency)}. {lead}".Trim(), primary, (day, note) => save(invoice, day, note))
        {
            DateLabel = date, TextLabel = text, TextRequired = required
        }, () => Saved(done));
    }

    [RelayCommand]
    private void MarkSent()
    {
        if (CanMarkSent) Mark("Mark as Sent", "Olympus sends nothing: this is only a mark.", "Mark as Sent", "Marked as sent", (i, day, _) => Models.Money.Invoices.MarkSent(i.Id, day), "Sent on");
    }

    [RelayCommand]
    private void MarkPaid()
    {
        if (CanMarkPaid) Mark("Mark as Paid", "Type a reference such as a transfer number, never a card or an account number.", "Mark as Paid", "Marked as paid", (i, day, text) => Models.Money.Invoices.MarkPaid(i.Id, day, text), "Paid on", "Reference (optional)");
    }

    [RelayCommand]
    private void ClearPaid()
    {
        if (CanClearPaid && Invoice is { } i) Confirm($"Is {i.NumberText} not paid?", "The mark with its date and reference is taken off, and the amount is outstanding again.", "Take Mark Off", () => Models.Money.Invoices.MarkPaid(i.Id, null, null), "Marked as not paid");
    }

    [RelayCommand]
    private void VoidInvoice()
    {
        if (CanVoid) Mark($"Void {Invoice!.KindText}", "It keeps its number and stays in the list. A void can't be undone.", "Void", "Marked as void", (i, _, text) => Models.Money.Invoices.Void(i.Id, text), text: "Reason *", required: true);
    }

    [RelayCommand]
    private void CreditInvoice()
    {
        if (CanCredit) Try(Page, () => MoneyDocumentEditorViewModel.Open(Dialog, Models.Money.Invoices.Get(Invoice!.Id)!.NewCreditNote(), id => Saved("Draft credit note saved", invoice: id)), failure: "Could not make the credit note.");
    }
}
