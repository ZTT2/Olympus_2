using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Money;
using Olympus_2.Services.Imaging;
using Olympus_2.Views.Money;
using ShadUI;

namespace Olympus_2.ViewModels.Money;

/// <summary>An expense in the dialog's list.</summary>
public sealed record ExpenseItem(VisitExpense Expense, bool ShowsPerson)
{
    public string Title => Expense.Note is { Length: > 0 } note ? $"{Expense.Kind}: {note}" : Expense.Kind.ToString();
    public string Caption => string.Join(" · ", new[] { ShowsPerson ? Expense.PersonName : null, Expense.HasReceipt ? "with receipt" : "no receipt" }.Where(t => !string.IsNullOrWhiteSpace(t)));
    public string Amount => Expense.AmountText;
    public string AccessibleName => $"{Title}, {Amount}, {Caption}";
}

/// <summary>
/// Visit Expenses (Q47): what a visit cost, each with a photo of the receipt. An account sees and changes its own; an administrator sees all. The
/// photo is made smaller and loses its location data before it is kept.
/// </summary>
public sealed partial class VisitExpensesViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly int _siteId;
    private ReceiptFile? _newReceipt;
    private bool _removeReceipt;

    public VisitExpensesViewModel(DialogManager dialog, int siteId, string siteName, DateTime day)
    {
        (_dialog, _siteId, SiteName, _day) = (dialog, siteId, siteName, day.Date);
        _currency = MoneySettings.Load().Currency;
        Read(null);
    }

    public string SiteName { get; }
    public string Lead => $"{SiteName}. The expenses go into the Mileage Export as their own lines.";
    public IReadOnlyList<ExpenseKind> Kinds { get; } = Enum.GetValues<ExpenseKind>();
    public IReadOnlyList<string> Currencies => MoneySettings.Currencies.Append(Currency ?? "USD").Distinct().ToList();
    public ObservableCollection<ExpenseItem> Items { get; } = [];
    public bool HasItems => Items.Count > 0;
    public bool HasNoItems => Items.Count == 0;

    [ObservableProperty] private DateTime? _day;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsEditing), nameof(SaveText), nameof(FormTitle))] private ExpenseItem? _selected;
    [ObservableProperty] private ExpenseKind _kind;
    [ObservableProperty] private string _amount = string.Empty;
    [ObservableProperty] private string? _currency;
    [ObservableProperty] private string _note = string.Empty;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasReceipt))] private Bitmap? _receiptPicture;
    [ObservableProperty] private string _receiptText = "No receipt photo";
    [ObservableProperty] private string? _validationMessage;

    public bool HasReceipt => ReceiptPicture is not null;
    public bool IsEditing => Selected is not null;
    public string SaveText => IsEditing ? "Save Expense" : "Add Expense";
    public string FormTitle => IsEditing ? "CHANGE THIS EXPENSE" : "NEW EXPENSE";

    public string TotalText => string.Join(" · ", Items.GroupBy(i => i.Expense.Currency).OrderBy(g => g.Key).Select(g => MoneyText.Amount(g.Sum(i => i.Expense.Amount), g.Key)));

    partial void OnDayChanged(DateTime? value) => Read(null);

    private void Read(int? select)
    {
        Items.Clear();
        if (Day is { } day)
            ValidationMessage = Attempt(() =>
            {
                var all = GlobalConfig.currentUser is { IsAdministrator: true };
                foreach (var expense in VisitExpenses.OfVisit(_siteId, day)) Items.Add(new ExpenseItem(expense, all));
            }, "Could not read the expenses.");
        Selected = Items.FirstOrDefault(i => i.Expense.Id == select);
        if (Selected is null) Clear();
        foreach (var name in new[] { nameof(HasItems), nameof(HasNoItems), nameof(TotalText) }) OnPropertyChanged(name);
    }

    partial void OnSelectedChanged(ExpenseItem? value)
    {
        Clear();
        if (value?.Expense is not { } e) return;
        (Kind, Amount, Currency, Note) = (e.Kind, MoneyText.Number(e.Amount, e.Currency), e.Currency, e.Note ?? string.Empty);
        if (e.HasReceipt) ValidationMessage = Attempt(() => ShowReceipt(VisitExpenses.Receipt(e.Id)), "Could not read the receipt photo.");
    }

    private void Clear()
    {
        (Kind, Amount, Note, _newReceipt, _removeReceipt) = (ExpenseKind.Parking, string.Empty, string.Empty, null, false);
        ShowReceipt(null);
    }

    private void ShowReceipt(ReceiptFile? receipt)
    {
        var old = ReceiptPicture;
        ReceiptPicture = receipt is null ? null : new Bitmap(new MemoryStream(receipt.Jpeg));
        ReceiptText = receipt is null ? "No receipt photo" : receipt.Name;
        old?.Dispose();
    }

    /// <summary>The form for a new expense again.</summary>
    [RelayCommand]
    private void NewExpense() => Selected = null;

    /// <summary>Takes a picture as the receipt: smaller, and without its location. False when it is no picture.</summary>
    internal async Task<bool> UsePictureAsync(byte[] bytes, string name)
    {
        var receipt = await Task.Run(() => ReceiptPhoto.From(bytes, name));
        if (receipt is null)
        {
            ValidationMessage = "Olympus can't read this file as a picture. Choose a photo (JPEG or PNG).";
            return false;
        }

        (_newReceipt, _removeReceipt, ValidationMessage) = (receipt, false, null);
        ShowReceipt(receipt);
        return true;
    }

    [RelayCommand]
    private async Task ChooseReceiptAsync()
    {
        if (ImageSeriesPicker.MainTopLevel()?.StorageProvider is not { } storage) return;
        ValidationMessage = await AttemptAsync(async () =>
        {
            var picked = await storage.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Choose the Receipt Photo", AllowMultiple = false, FileTypeFilter = [FilePickerFileTypes.ImageAll] });
            if (picked is not [var file, ..]) return;
            await using var stream = await file.OpenReadAsync();
            using var bytes = new MemoryStream();
            await stream.CopyToAsync(bytes);
            await UsePictureAsync(bytes.ToArray(), file.Name);
        }, "Could not read the picture.") ?? ValidationMessage;
    }

    [RelayCommand]
    private void RemoveReceipt()
    {
        (_newReceipt, _removeReceipt) = (null, true);
        ShowReceipt(null);
    }

    [RelayCommand]
    private void Save()
    {
        if (Day is not { } day)
        {
            ValidationMessage = "Choose the day of the visit.";
            return;
        }

        var saved = 0;
        ValidationMessage = MoneyText.Read(Amount) is null ? "Type the amount as a number."
            : Attempt(() => saved = VisitExpenses.Save(Selected?.Expense.Id ?? 0, _siteId, day, Kind, MoneyText.Read(Amount), Currency ?? "USD", Note, _newReceipt, _removeReceipt), "Could not save the expense.");
        if (ValidationMessage is null) Read(null);   // the form is empty for the next one
    }

    [RelayCommand]
    private void Delete()
    {
        if (Selected is not { } item) return;
        ValidationMessage = Attempt(() => VisitExpenses.Delete(item.Expense.Id), "Could not delete the expense.");
        if (ValidationMessage is null) Read(null);
    }

    [RelayCommand]
    private void Close()
    {
        ReceiptPicture?.Dispose();
        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    public static void Open(DialogManager dialog, int siteId, string siteName, DateTime day, Action? closed = null)
    {
        UnitTabDialogs.Ensure<VisitExpensesView, VisitExpensesViewModel>(dialog);
        dialog.CreateDialog(new VisitExpensesViewModel(dialog, siteId, siteName, day)).WithSuccessCallback(_ => closed?.Invoke()).Show();
    }
}
