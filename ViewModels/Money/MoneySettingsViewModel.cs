using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Data;
using Olympus_2.Models.Money;
using Olympus_2.Views.Money;
using ShadUI;

namespace Olympus_2.ViewModels.Money;

/// <summary>Money Settings (QoL D3), administrators only: the currency, one tax, the payment text, the first numbers and who sees prices.</summary>
public sealed partial class MoneySettingsViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly MoneySettings _opened;

    public MoneySettingsViewModel(DialogManager dialog)
    {
        _dialog = dialog;
        _opened = MoneySettings.Load();
        (_currency, _taxLabel, _paymentText, _physicistsSeePrices) = (_opened.Currency, _opened.TaxLabel ?? string.Empty, _opened.PaymentText ?? string.Empty, _opened.PhysicistsSeePrices);
        _taxRate = _opened.HasTax ? MoneyText.Plain(_opened.TaxRate) : string.Empty;
        (_paymentDays, _firstInvoice, _firstCredit, _firstQuote) = (N(_opened.PaymentDays), N(_opened.FirstInvoiceNumber), N(_opened.FirstCreditNumber), N(_opened.FirstQuoteNumber));
    }

    public IReadOnlyList<string> Currencies => MoneySettings.Currencies.Append(_opened.Currency).Distinct().ToList();

    [ObservableProperty] private string? _currency;
    [ObservableProperty] private string _taxLabel;
    [ObservableProperty] private string _taxRate;
    [ObservableProperty] private string _paymentText;
    [ObservableProperty] private string _paymentDays;
    [ObservableProperty] private bool _physicistsSeePrices;
    [ObservableProperty] private string _firstInvoice;
    [ObservableProperty] private string _firstCredit;
    [ObservableProperty] private string _firstQuote;
    [ObservableProperty] private string? _validationMessage;

    [RelayCommand]
    private void Save()
    {
        ValidationMessage = Attempt(() =>
        {
            var rate = TaxRate.NullIfBlank() is { } typed ? MoneyText.Read(typed) ?? throw new ArgumentException("Type the tax rate as a number, for example 8.25.") : 0m;
            new MoneySettings(Currency?.Trim().ToUpperInvariant() ?? string.Empty, TaxLabel.NullIfBlank()?.Trim(), rate, PaymentText.NullIfBlank(), Whole(PaymentDays, "the days to pay"), PhysicistsSeePrices,
                Whole(FirstInvoice, "the first invoice number"), Whole(FirstCredit, "the first credit note number"), Whole(FirstQuote, "the first quote number")).Save(_opened);
        }, "Could not save the money settings.");
        if (ValidationMessage is null) _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);

    private static string N(int value) => value.ToString(CultureInfo.CurrentCulture);

    private static int Whole(string text, string what) =>
        int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.CurrentCulture, out var n) ? n : throw new ArgumentException($"Type {what} as a whole number.");

    public static void Open(DialogManager dialog, Action saved)
    {
        UnitTabDialogs.Ensure<MoneySettingsView, MoneySettingsViewModel>(dialog);
        dialog.CreateDialog(new MoneySettingsViewModel(dialog)).Dismissible().WithSuccessCallback(_ => saved()).Show();
    }
}
