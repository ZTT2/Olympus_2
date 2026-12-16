using System;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Data;
using Olympus_2.Views.Money;
using ShadUI;

namespace Olympus_2.ViewModels.Money;

/// <summary>
/// One small dialog for every mark of agreements and money (QoL D3) that needs a date, a text or both: sent, paid, void, the client's answer to a
/// quote, a renewal, and the reason for work outside the agreement.
/// </summary>
public sealed partial class MoneyMarkViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly Action<DateTime?, string?> _save;

    /// <param name="save">Writes the mark; an exception with a message keeps the dialog open and shows it.</param>
    public MoneyMarkViewModel(DialogManager dialog, string title, string lead, string primary, Action<DateTime?, string?> save)
    {
        (_dialog, Title, Lead, PrimaryText, _save) = (dialog, title, lead, primary, save);
    }

    public string Title { get; }
    public string Lead { get; }
    public string PrimaryText { get; }

    /// <summary>The label of the date; null when the mark has none.</summary>
    public string? DateLabel { get; init; }

    /// <summary>The label of the text; null when the mark has none.</summary>
    public string? TextLabel { get; init; }

    public bool TextRequired { get; init; }
    public bool HasDate => DateLabel is not null;
    public bool HasText => TextLabel is not null;

    [ObservableProperty] private DateTime? _date = DateTime.Today;
    [ObservableProperty] private string _text = string.Empty;
    [ObservableProperty] private string? _validationMessage;

    [RelayCommand]
    private void Save()
    {
        ValidationMessage = HasDate && Date is null ? "Choose the date."
            : HasText && TextRequired && Text.NullIfBlank() is null ? "Type the reason."
            : Attempt(() => _save(HasDate ? Date : null, HasText ? Text.NullIfBlank() : null), "Could not save it.");
        if (ValidationMessage is null) _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);

    /// <param name="done">Runs after the mark is written.</param>
    public static void Open(DialogManager dialog, MoneyMarkViewModel mark, Action done)
    {
        UnitTabDialogs.Ensure<MoneyMarkView, MoneyMarkViewModel>(dialog);
        dialog.CreateDialog(mark).Dismissible().WithSuccessCallback(_ => done()).Show();
    }
}
