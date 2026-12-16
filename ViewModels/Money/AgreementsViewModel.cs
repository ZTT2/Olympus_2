using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Money;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels.Money;

/// <summary>
/// Agreements (Q30, Q92, Q93): what each client's agreement includes and when it renews, the quotes, and the invoices with what is outstanding.
/// Staff only. An account without <see cref="PriceAccess"/> has only the first tab, without prices; only an administrator changes anything.
/// </summary>
public sealed partial class AgreementsViewModel : PageViewModel, IKeptPage
{
    private const string Page = "Agreements";
    public const string Lead = "What each client's agreement includes, quotes and invoices";

    private sealed record PageData(List<ServiceAgreement> Agreements, Dictionary<int, AgreementPriceList?> Prices, Dictionary<int, string> Units, List<Quote> Quotes, List<Invoice> Invoices, HealthSystemTree Groups,
        bool SeesPrices, bool CanChange);

    private PageData? _data;
    private bool _showing;

    public AgreementsViewModel()
    {
        GroupChoice.Changed += Show;
        Refresh();
    }

    public DialogManager Dialog { get; } = new();
    public ToastManager Toast { get; } = new();
    protected override ToastManager? Toasts => Toast;

    /// <summary>The site group the three lists show: its own documents, and the ones of the groups and sites below it.</summary>
    public SiteGroupChoice GroupChoice { get; } = new();

    public ObservableCollection<AgreementItem> Agreements { get; } = [];
    public ObservableCollection<DocumentItem> Quotes { get; } = [];
    public ObservableCollection<DocumentItem> Invoices { get; } = [];

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(PrimaryText), nameof(PrimaryTip))] private int _selectedTab;
    [ObservableProperty] private string _search = string.Empty;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanAdd))] private bool _canChange;
    [ObservableProperty] private bool _seesPrices;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasAgreement), nameof(CanQuoteAgreement))] private AgreementItem? _selectedAgreement;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasQuote), nameof(QuoteIsDraft), nameof(QuoteIsOpen), nameof(QuoteWaits))]
    private DocumentItem? _selectedQuote;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasInvoice), nameof(InvoiceIsDraft), nameof(InvoiceWaits), nameof(CanMarkSent), nameof(CanMarkPaid), nameof(CanClearPaid), nameof(CanCredit), nameof(CanVoid), nameof(CanCorrect))]
    private DocumentItem? _selectedInvoice;

    /// <summary>0 all, 1 outstanding, 2 drafts.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowsAll), nameof(ShowsOutstanding), nameof(ShowsDrafts))] private int _invoiceFilter;

    public bool ShowsAll { get => InvoiceFilter == 0; set { if (value) InvoiceFilter = 0; } }
    public bool ShowsOutstanding { get => InvoiceFilter == 1; set { if (value) InvoiceFilter = 1; } }
    public bool ShowsDrafts { get => InvoiceFilter == 2; set { if (value) InvoiceFilter = 2; } }

    public bool CanAdd => CanChange;
    public string? PrimaryText => !CanChange ? null : SelectedTab switch { 1 => "New Quote…", 2 => "New Invoice…", _ => "Add Agreement…" };
    public System.Windows.Input.ICommand? PrimaryCommand => CanChange ? AddCommand : null;
    public string PrimaryTip => SelectedTab switch { 1 => "Make a quote from an agreement's prices, or an empty one", 2 => "Make a draft invoice from completed visits", _ => "Add a client's service agreement" };

    public bool HasAgreement => SelectedAgreement is not null;
    public bool HasNoAgreements => Loading.HasLoaded && Agreements.Count == 0;
    public bool HasQuote => SelectedQuote is not null;
    public bool HasNoQuotes => Loading.HasLoaded && Quotes.Count == 0;
    public bool HasInvoice => SelectedInvoice is not null;
    public bool HasNoInvoices => Loading.HasLoaded && Invoices.Count == 0;
    public bool CanQuoteAgreement => CanChange && SelectedAgreement?.Prices is not null;

    private Quote? Quote => SelectedQuote?.Document as Quote;
    private Invoice? Invoice => SelectedInvoice?.Document as Invoice;
    public bool QuoteIsDraft => CanChange && Quote is { IsDraft: true };
    public bool QuoteIsOpen => CanChange && Quote is { IsOpen: true, IsWaitingForNumber: false };
    public bool QuoteWaits => CanChange && Quote is { IsOpen: true } q && (q.IsWaitingForNumber || Models.Money.Quotes.IsRefused(q.Id));
    public bool InvoiceIsDraft => CanChange && Invoice is { IsDraft: true };
    public bool InvoiceWaits => CanChange && Invoice is { IsDraft: false, IsVoid: false } i && (i.IsWaitingForNumber || Models.Money.Invoices.IsRefused(i.Id));
    private bool IsFinal => CanChange && Invoice is { IsDraft: false, IsWaitingForNumber: false, IsVoid: false };
    public bool CanMarkSent => IsFinal && Invoice!.SentDate is null;
    public bool CanMarkPaid => IsFinal && Invoice is { IsCredit: false, IsPaid: false, Outstanding: > 0 };
    public bool CanClearPaid => IsFinal && Invoice!.IsPaid;
    public bool CanCredit => IsFinal && !Invoice!.IsCredit;
    public bool CanVoid => IsFinal && Invoice is { IsPaid: false, Credited: 0 };
    public bool CanCorrect => CanCredit || CanVoid || CanClearPaid;

    /// <summary>"Outstanding: 2,550.00 USD, of which 850.00 USD is overdue", one line for each currency.</summary>
    [ObservableProperty] private string _outstandingText = string.Empty;

    partial void OnSearchChanged(string value) => Show();
    partial void OnInvoiceFilterChanged(int value) => Show();

    [RelayCommand]
    private void Refresh() => _ = Loading.Run("the agreements", () =>
    {
        var sees = PriceAccess.CanSee();
        var agreements = ServiceAgreements.All();
        return new PageData(agreements, agreements.ToDictionary(a => a.Id, a => sees ? ServiceAgreements.Prices(a.Id) : null),
            EquipmentManager.GetUnits().Where(u => u.id is not null).ToDictionary(u => u.id!.Value, u => string.Join(" · ", new[] { Units.MakeModelLabel(u), u.Room }.Where(t => !string.IsNullOrWhiteSpace(t)))),
            Models.Money.Quotes.All(), Models.Money.Invoices.All(), HealthSystemTree.Read(), sees, PriceAccess.CanChange);
    }, read =>
    {
        _data = read;
        (SeesPrices, CanChange) = (read.SeesPrices, read.CanChange);
        if (!SeesPrices) SelectedTab = 0;
        GroupChoice.Use(read.Groups);
        Show();
        OnPropertyChanged(nameof(PrimaryText));
        OnPropertyChanged(nameof(PrimaryCommand));
    });

    /// <inheritdoc />
    public void RefreshOnReturn() => Refresh();

    /// <summary>Opens the page on one client's agreement (the bell, the Site Workspace).</summary>
    public void ShowAgreement(int id)
    {
        SelectedTab = 0;
        _wanted = id;
        Refresh();
    }

    private int? _wanted;

    private bool Keep(int? siteId, int? groupId, string name)
    {
        if (Search.Trim() is { Length: > 0 } words && !name.Contains(words, StringComparison.CurrentCultureIgnoreCase)) return false;
        if (!GroupChoice.IsActive) return true;
        if (groupId is { } id) return _data!.Groups.Find(id)?.Trail.Any(n => n.Key == GroupChoice.Key) == true;
        return GroupChoice.Keep(siteId);
    }

    private void Show()
    {
        if (_data is not { } data || _showing) return;
        _showing = true;
        var today = DateTime.Today;
        var (agreement, quote, invoice) = (_wanted ?? SelectedAgreement?.Id, SelectedQuote?.Id, SelectedInvoice?.Id);
        _wanted = null;
        Agreements.Clear();
        foreach (var a in data.Agreements.Where(a => Keep(a.SiteId, a.HealthSystemId, $"{a.ClientName} {a.Title} {a.Reference}")).OrderBy(a => a.StateOn(today) == AgreementState.Ended).ThenBy(a => a.End))
            Agreements.Add(new AgreementItem(a, data.Prices[a.Id], data.Units, today));
        SelectedAgreement = Agreements.FirstOrDefault(a => a.Id == agreement) ?? Agreements.FirstOrDefault();

        Quotes.Clear();
        foreach (var q in data.Quotes.Where(q => Keep(q.SiteId, q.HealthSystemId, $"{q.NumberText} {q.ClientName}"))) Quotes.Add(new DocumentItem(q, today));
        SelectedQuote = Quotes.FirstOrDefault(q => q.Id == quote) ?? Quotes.FirstOrDefault();

        Invoices.Clear();
        var kept = data.Invoices.Where(i => Keep(i.SiteId, i.HealthSystemId, $"{i.NumberText} {i.ClientName}")).ToList();
        foreach (var i in kept.Where(i => InvoiceFilter == 0 || (InvoiceFilter == 1 && i.Outstanding > 0) || (InvoiceFilter == 2 && i.IsDraft))) Invoices.Add(new DocumentItem(i, today));
        SelectedInvoice = Invoices.FirstOrDefault(i => i.Id == invoice) ?? Invoices.FirstOrDefault();

        var open = kept.Where(i => i.Outstanding > 0).GroupBy(i => i.Currency).OrderBy(g => g.Key).Select(g =>
        {
            var late = g.Where(i => i.IsOverdueOn(today)).Sum(i => i.Outstanding);
            return MoneyText.Amount(g.Sum(i => i.Outstanding), g.Key) + (late > 0 ? $", of which {MoneyText.Amount(late, g.Key)} is overdue" : "");
        }).ToList();
        OutstandingText = open.Count == 0 ? "Nothing is outstanding" : $"Outstanding: {string.Join(" · ", open)}";
        _showing = false;
        foreach (var name in new[] { nameof(HasNoAgreements), nameof(HasNoQuotes), nameof(HasNoInvoices) }) OnPropertyChanged(name);
    }

    [RelayCommand]
    private void Add()
    {
        if (!CanChange) return;
        Try(Page, () =>
        {
            if (MoneyClient.All().Count == 0) throw new InvalidOperationException("Add a site first. An agreement, a quote or an invoice is for a site or a site group.");
            if (SelectedTab == 0) ServiceAgreementEditorViewModel.Open(Dialog, null, id => Saved("Agreement added", agreement: id));
            else if (SelectedTab == 1) NewMoneyDocumentViewModel.Open(Dialog, quote: true, id => Saved("Draft quote saved", quote: id));
            else NewMoneyDocumentViewModel.Open(Dialog, quote: false, id => Saved("Draft invoice saved", invoice: id));
        }, failure: "Could not read the clients.");
    }

    private void Saved(string message, int? agreement = null, int? quote = null, int? invoice = null)
    {
        NotifyUser(Page, message);
        // The new one is chosen when the page reads again: the list keeps the selection by ID.
        if (agreement is { } a) _wanted = a;
        if (quote is { } q && _data is not null) SelectedQuote = new DocumentItem(Models.Money.Quotes.Get(q)!, DateTime.Today);
        if (invoice is { } i && _data is not null) SelectedInvoice = new DocumentItem(Models.Money.Invoices.Get(i)!, DateTime.Today);
        Refresh();
    }

    [RelayCommand]
    private void OpenSettings()
    {
        if (CanChange) Try(Page, () => MoneySettingsViewModel.Open(Dialog, () => Saved("Money settings saved")), failure: "Could not read the money settings.");
    }

    // ------------------------------------------------------------------ agreements

    [RelayCommand]
    private void EditAgreement()
    {
        if (CanChange && SelectedAgreement is { } a) Try(Page, () => ServiceAgreementEditorViewModel.Open(Dialog, ServiceAgreements.Get(a.Id) ?? a.Agreement, id => Saved("Agreement saved", agreement: id)), failure: "Could not read the agreement.");
    }

    [RelayCommand]
    private void RenewAgreement()
    {
        if (!CanChange || SelectedAgreement is not { } a) return;
        MoneyMarkViewModel.Open(Dialog, new MoneyMarkViewModel(Dialog, "Renew Agreement", $"{a.Title}: {a.Agreement.RenewalText(DateTime.Today)}. The prices stay as they are; edit the agreement to change them.", "Renew",
            (day, _) => ServiceAgreements.Renew(a.Id, day!.Value)) { DateLabel = "New last day", Date = a.Agreement.End.AddYears(1) }, () => Saved("Agreement renewed"));
    }

    [RelayCommand]
    private void DeleteAgreement()
    {
        if (CanChange && SelectedAgreement is { } a)
            Confirm($"Delete the agreement of {a.Title}?", "Its lines and prices are deleted. Quotes and invoices made from it stay.", "Delete Agreement", () => ServiceAgreements.Delete(a.Id), "Agreement deleted");
    }

    [RelayCommand]
    private void QuoteAgreement()
    {
        if (!CanQuoteAgreement || SelectedAgreement is not { } a) return;
        Try(Page, () => MoneyDocumentEditorViewModel.Open(Dialog, Models.Money.Quotes.FromAgreement(a.Agreement, DateTime.Today)!, id =>
        {
            SelectedTab = 1;
            Saved("Draft quote saved", quote: id);
        }), failure: "Could not make the quote.");
    }

    private void Confirm(string title, string text, string button, Action action, string done, bool destructive = true) =>
        Dialog.CreateDialog(title, text).WithPrimaryButton(button, () =>
        {
            Dialog.Close(true);
            if (Try(Page, action, done)) Refresh();
        }, destructive ? DialogButtonStyle.Destructive : DialogButtonStyle.Primary).WithCancelButton("Cancel", () => Dialog.Close(false)).Dismissible().Show();

    /// <summary>Test seam: where a file is saved.</summary>
    internal Func<string, string, Func<Task<byte[]>>, Task<string?>> SaveFile { get; set; } =
        (title, name, produce) => ExportService.SaveAsync(null, title, name, ExportService.PdfFile, produce);

    /// <summary>Saves the chosen quote or invoice as a PDF. Olympus sends it to nobody.</summary>
    [RelayCommand]
    private Task SavePdf(DocumentItem? item) => item is null || !SeesPrices ? Task.CompletedTask : TryAsync("Save PDF", async () =>
    {
        var saved = await SaveFile($"Save {Services.Money.MoneyDocumentPdf.TitleOf(item.Document)}", Services.Money.MoneyDocumentPdf.FileName(item.Document),
            () => Task.Run(() => Services.Money.MoneyDocumentPdf.Generate(item.Document, PracticeBrandManager.LoadLetterhead())));
        if (saved is not null) NotifyUser("Save PDF", $"Saved {saved}");
    }, failure: "Could not save the PDF.");
}
