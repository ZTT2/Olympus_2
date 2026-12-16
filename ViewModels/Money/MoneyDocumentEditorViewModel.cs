using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Data;
using Olympus_2.Models.Money;
using Olympus_2.Views.Money;
using ShadUI;

namespace Olympus_2.ViewModels.Money;

/// <summary>One line of a draft in its editor. It keeps the visit, the site and the agreement line of the line it came from.</summary>
public sealed partial class MoneyLineItem : ObservableObject
{
    private readonly MoneyLine _line;
    private readonly Func<(decimal TaxRate, string Currency)> _terms;

    public MoneyLineItem(MoneyLine line, Func<(decimal, string)> terms)
    {
        (_line, _terms) = (line, terms);
        (_description, _noTax, _isWork) = (line.Description, line.NoTax, line.IsWork);
        _quantity = line.Quantity is { } q ? MoneyText.Plain(q) : string.Empty;
        _price = line.UnitPrice is { } p ? MoneyText.Plain(p) : string.Empty;
    }

    [ObservableProperty] private string _description;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(AmountText))] private string _quantity;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(AmountText))] private string _price;
    [ObservableProperty] private bool _noTax;
    [ObservableProperty] private bool _isWork;

    public bool IsVisit => _line.VisitDay is not null;

    /// <summary>The line as it is typed; what is not a number is left out here and refused by <see cref="Read"/>.</summary>
    public MoneyLine Typed => _line with { Description = Description.Trim(), Quantity = MoneyText.Read(Quantity), UnitPrice = MoneyText.Read(Price), NoTax = NoTax, IsWork = IsWork };

    public string AmountText => Typed.Amounts(_terms().TaxRate, _terms().Currency) is { } amounts ? MoneyText.Number(amounts.Amount, _terms().Currency) : "—";

    internal void Refresh() => OnPropertyChanged(nameof(AmountText));

    /// <summary>The line to save. An empty price stays empty in a draft.</summary>
    public MoneyLine Read(int number)
    {
        if (Quantity.NullIfBlank() is not null && MoneyText.Read(Quantity) is null) throw new ArgumentException($"Line {number}: type the quantity as a number.");
        if (Price.NullIfBlank() is not null && MoneyText.Read(Price) is null) throw new ArgumentException($"Line {number}: type the price as a number with at most 4 decimals.");
        return Typed;
    }
}

/// <summary>The editor of a draft quote, invoice or credit note (Q92, Q93). It saves over the version it opened only; an issued document never opens here.</summary>
public sealed partial class MoneyDocumentEditorViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly MoneyDocument _document;

    public MoneyDocumentEditorViewModel(DialogManager dialog, MoneyDocument document)
    {
        (_dialog, _document) = (dialog, document);
        var (invoice, quote) = (document as Invoice, document as Quote);
        (_clientName, _billTo, _currency, _notes) = (document.ClientName, document.BillTo ?? string.Empty, document.Currency, document.Notes ?? string.Empty);
        (_date, _lastDay) = (invoice?.InvoiceDate ?? quote!.QuoteDate, invoice?.DueDate ?? quote?.ValidUntil);
        (_paymentText, _reason) = (invoice?.PaymentText ?? string.Empty, invoice?.Reason ?? string.Empty);
        foreach (var line in document.Lines) Add(line);
        Lines.CollectionChanged += (_, _) => ShowTotal();
    }

    public bool IsQuote => _document is Quote;
    public bool IsCredit => _document is Invoice { IsCredit: true };
    public bool IsInvoice => !IsQuote && !IsCredit;
    public bool HasLastDay => !IsCredit;
    public bool HasTax => _document.TaxRate > 0;
    private string Noun => IsQuote ? "Quote" : IsCredit ? "Credit Note" : "Invoice";
    public string Title => _document.Id == 0 ? $"New {Noun}" : $"Edit {Noun}";

    public string Lead => IsCredit ? $"A correction of {((Invoice)_document).CreditsText}. Change or delete lines to credit a part only."
        : $"A draft. {(IsQuote ? "The quote" : "The invoice")} gets its number when you issue it, and is locked from then on.";

    public string LastDayLabel => IsQuote ? "Valid until" : "Due date";
    public string TaxText => HasTax ? $"{_document.TaxLabel} {MoneyText.Plain(_document.TaxRate)}%" : "No tax is set";
    public IReadOnlyList<string> Currencies => MoneySettings.Currencies.Append(_document.Currency).Distinct().ToList();

    public ObservableCollection<MoneyLineItem> Lines { get; } = [];

    [ObservableProperty] private string _clientName;
    [ObservableProperty] private string _billTo;
    [ObservableProperty] private string? _currency;
    [ObservableProperty] private DateTime? _date;
    [ObservableProperty] private DateTime? _lastDay;
    [ObservableProperty] private string _notes;
    [ObservableProperty] private string _paymentText;
    [ObservableProperty] private string _reason;
    [ObservableProperty] private string? _validationMessage;

    /// <summary>The saved draft; null until then.</summary>
    public int? SavedId { get; private set; }

    private string Code => Currency ?? _document.Currency;

    public string TotalText
    {
        get
        {
            var totals = MoneyTotals.Of(Lines.Select(l => l.Typed), _document.TaxRate, Code);
            var open = Lines.Count(l => l.Typed.Amounts(0m, Code) is null);
            return $"Total {MoneyText.Amount(totals.Total, Code)}" + (HasTax ? $", with {MoneyText.Amount(totals.Tax, Code)} {_document.TaxLabel}" : "") + (open > 0 ? $". {open.Plural("line")} without a price" : "");
        }
    }

    partial void OnCurrencyChanged(string? value)
    {
        foreach (var line in Lines) line.Refresh();
        ShowTotal();
    }

    private void ShowTotal() => OnPropertyChanged(nameof(TotalText));

    private void Add(MoneyLine line)
    {
        var item = new MoneyLineItem(line, () => (_document.TaxRate, Code));
        item.PropertyChanged += (_, _) => ShowTotal();
        Lines.Add(item);
    }

    [RelayCommand]
    private void AddLine() => Add(new MoneyLine(string.Empty, 1, null));

    [RelayCommand]
    private void RemoveLine(MoneyLineItem? line)
    {
        if (line is not null) Lines.Remove(line);
    }

    /// <summary>The draft as it is typed. Lines that are wholly empty are left out.</summary>
    internal MoneyDocument Read()
    {
        if (Date is not { } date) throw new ArgumentException("Choose the date.");
        var lines = Lines.Where(l => l.Description.NullIfBlank() is not null || l.Price.NullIfBlank() is not null).Select((l, i) => l.Read(i + 1)).ToList();
        return _document switch
        {
            Quote q => q with { ClientName = ClientName.Trim(), BillTo = BillTo.NullIfBlank(), Currency = Code, Notes = Notes.NullIfBlank(), QuoteDate = date, ValidUntil = LastDay, Lines = lines },
            Invoice i => i with
            {
                ClientName = ClientName.Trim(), BillTo = BillTo.NullIfBlank(), Currency = Code, Notes = Notes.NullIfBlank(), InvoiceDate = date, DueDate = IsCredit ? null : LastDay,
                PaymentText = PaymentText.NullIfBlank(), Reason = Reason.NullIfBlank(), Lines = lines
            },
            _ => throw new InvalidOperationException()
        };
    }

    [RelayCommand]
    private void Save()
    {
        ValidationMessage = Attempt(() => SavedId = Read() is var read && read is Quote quote ? Quotes.SaveDraft(quote) : Invoices.SaveDraft((Invoice)read), "Could not save the draft.");
        if (ValidationMessage is null) _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);

    public static void Open(DialogManager dialog, MoneyDocument document, Action<int> saved)
    {
        UnitTabDialogs.Ensure<MoneyDocumentEditorView, MoneyDocumentEditorViewModel>(dialog);
        var editor = new MoneyDocumentEditorViewModel(dialog, document);
        dialog.CreateDialog(editor).WithSuccessCallback(_ => saved(editor.SavedId!.Value)).Show();
    }
}
