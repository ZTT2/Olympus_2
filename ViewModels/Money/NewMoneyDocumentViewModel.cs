using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Dashboard;
using Olympus_2.Models.Money;
using Olympus_2.Services;
using Olympus_2.Views.Money;
using ShadUI;

namespace Olympus_2.ViewModels.Money;

/// <summary>A completed visit to tick for an invoice.</summary>
public sealed partial class BillableVisitItem(BillableVisit visit) : ObservableObject
{
    public BillableVisit Visit { get; } = visit;
    public string Title => $"{MoneyText.Day(Visit.Day)} · {Visit.SiteName}";
    public string Detail => Visit.Tests.Plural("completed test") + (Visit.InBillingExport ? " · in a Billing Export saved on this computer" : "");

    /// <summary>Not ticked when a Billing Export covered it: it may be billed in other software already.</summary>
    [ObservableProperty] private bool _isTicked = !visit.InBillingExport;
}

/// <summary>An agreement as the start of a quote; null for an empty one.</summary>
public sealed record QuoteSource(ServiceAgreement? Agreement)
{
    public override string ToString() => Agreement is { } a ? $"Prices of {a.Title}" : "Empty quote";
}

/// <summary>New Invoice and New Quote: who it is for, and what goes in. It only prepares the draft; the editor opens next.</summary>
public sealed partial class NewMoneyDocumentViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly DateTime _today;
    private readonly IReadOnlyList<BilledRange> _exported;
    private readonly List<ServiceAgreement> _agreements;

    public NewMoneyDocumentViewModel(DialogManager dialog, bool quote, DateTime today, IReadOnlyList<BilledRange> exported)
    {
        (_dialog, IsQuote, _today, _exported) = (dialog, quote, today, exported);
        _agreements = ServiceAgreements.All();
        Clients = MoneyClient.All();
        _client = Clients.FirstOrDefault();
        ReadClient();
    }

    public bool IsQuote { get; }
    public bool IsInvoice => !IsQuote;
    public string Title => IsQuote ? "New Quote" : "New Invoice";
    public string Lead => IsQuote ? "Start with the prices of an agreement, or with an empty quote." : "Choose the client and the completed visits to bill. A visit can be on one invoice only.";
    public IReadOnlyList<MoneyClient> Clients { get; }
    public ObservableCollection<BillableVisitItem> Visits { get; } = [];

    [ObservableProperty] private MoneyClient? _client;
    [ObservableProperty] private IReadOnlyList<QuoteSource> _sources = [];
    [ObservableProperty] private QuoteSource? _source;
    [ObservableProperty] private bool _addYearlyPrices;
    [ObservableProperty] private bool _hasYearlyPrices;
    [ObservableProperty] private string? _validationMessage;

    public bool HasVisits => IsInvoice && Visits.Count > 0;
    public bool HasNoVisits => IsInvoice && Visits.Count == 0;
    public string NoVisitsText => $"No completed visits in the last {BillableVisits.MonthsBack} months that are not on an invoice. You can still make an invoice and type its lines.";

    /// <summary>The prepared draft, not saved yet.</summary>
    public MoneyDocument? Result { get; private set; }

    partial void OnClientChanged(MoneyClient? value) => ReadClient();

    private void ReadClient()
    {
        Visits.Clear();
        Sources = [];
        HasYearlyPrices = false;
        AddYearlyPrices = false;
        if (Client is { } client)
            ValidationMessage = Attempt(() =>
            {
                if (IsQuote)
                {
                    Sources = [.. _agreements.Where(a => a.SiteId == client.SiteId && a.HealthSystemId == client.HealthSystemId && a.End >= _today.AddYears(-1)).Select(a => new QuoteSource(a)), new QuoteSource(null)];
                    Source = Sources[0];
                    return;
                }

                foreach (var visit in BillableVisits.For(client, _exported, _today)) Visits.Add(new BillableVisitItem(visit));
                HasYearlyPrices = BillableVisits.YearLines(client, _today).Count > 0;
            }, "Could not read the visits.");
        OnPropertyChanged(nameof(HasVisits));
        OnPropertyChanged(nameof(HasNoVisits));
    }

    [RelayCommand]
    private void Create()
    {
        if (Client is not { } client)
        {
            ValidationMessage = "Choose the client.";
            return;
        }

        ValidationMessage = Attempt(() =>
        {
            if (IsQuote)
            {
                Result = Source?.Agreement is { } agreement ? Quotes.FromAgreement(agreement, _today) ?? throw new UnauthorizedAccessException("This account may not see prices.") : Quotes.Empty(client, _today);
                return;
            }

            var draft = BillableVisits.Draft(client, Visits.Where(v => v.IsTicked).Select(v => v.Visit).ToList(), _today);
            Result = AddYearlyPrices ? draft with { Lines = [.. draft.Lines, .. BillableVisits.YearLines(client, _today)] } : draft;
        }, "Could not prepare the draft.");
        if (ValidationMessage is null) _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);

    public static void Open(DialogManager dialog, bool quote, Action<int> saved)
    {
        UnitTabDialogs.Ensure<NewMoneyDocumentView, NewMoneyDocumentViewModel>(dialog);
        var start = new NewMoneyDocumentViewModel(dialog, quote, DateTime.Today, BillingExportLog.Default.Ranges());
        dialog.CreateDialog(start).Dismissible().WithSuccessCallback(_ => MoneyDocumentEditorViewModel.Open(dialog, start.Result!, saved)).Show();
    }
}
