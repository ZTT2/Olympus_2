using System;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Money;
using Olympus_2.Views.Money;
using ShadUI;

namespace Olympus_2.ViewModels.Money;

/// <summary>The whole visit, or one of its tests, with its mark for work outside the agreement.</summary>
public sealed record VisitWorkItem(int? SessionId, string Title, string Detail, OutsideWorkMark? Mark, bool IsOutside)
{
    public bool IsMarked => Mark is not null;
    public bool IsNotMarked => Mark is null;
    public string MarkText => Mark is { } m ? $"Outside the agreement: {m.Reason}" + (m.MarkedBy is { Length: > 0 } by ? $" ({by})" : "") : string.Empty;
    public string AccessibleName => $"{Title}: {(IsMarked ? MarkText : Detail)}";
}

/// <summary>
/// The agreement of a visit (Q30): which tests the agreement includes, and the marks for work outside it, each with a reason. A mark never blocks
/// work; it shows on the draft invoice.
/// </summary>
public sealed partial class VisitAgreementViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly int _siteId;

    public VisitAgreementViewModel(DialogManager dialog, int siteId, string siteName, DateTime day)
    {
        (_dialog, _siteId, SiteName, _day) = (dialog, siteId, siteName, day.Date);
        Read();
    }

    public string SiteName { get; }
    public string Lead => $"{SiteName}. Mark work that the client did not agree to pay for yet. A mark never blocks work.";
    public ObservableCollection<VisitWorkItem> Items { get; } = [];
    public bool CanMark => ClientAccess.CanEdit(GlobalConfig.currentUser);

    [ObservableProperty] private DateTime? _day;
    [ObservableProperty] private string _agreementText = string.Empty;
    [ObservableProperty] private string _reason = string.Empty;
    [ObservableProperty] private string? _validationMessage;

    partial void OnDayChanged(DateTime? value) => Read();

    private void Read()
    {
        Items.Clear();
        if (Day is not { } day) return;
        ValidationMessage = Attempt(() =>
        {
            var agreement = AgreementCoverage.ActiveFor(ServiceAgreements.ForSite(_siteId), day);
            AgreementText = agreement is null ? "No agreement of this site is active on this day." : $"{agreement.Title} ({agreement.ClientName}), until {MoneyText.Day(agreement.End)}";
            var marks = OutsideWork.OfVisit(_siteId, day);
            Items.Add(new VisitWorkItem(null, "The whole visit", "Travel and every test of this day", marks.FirstOrDefault(m => m.SessionId is null), false));
            foreach (var test in AgreementCoverage.OfVisit(_siteId, day))
                Items.Add(new VisitWorkItem(test.SessionId, test.UnitLabel, test.Outside ?? (test.Line is { } line ? $"Included: {line.Description}, {line.FrequencyText}" : "No agreement"),
                    marks.FirstOrDefault(m => m.SessionId == test.SessionId), test.Outside is not null));
        }, "Could not read the agreement.");
    }

    /// <summary>Marks the visit or the test, with the typed reason, or with what Olympus found when nothing is typed.</summary>
    [RelayCommand]
    private void Mark(VisitWorkItem? item)
    {
        if (item is null || Day is not { } day) return;
        var why = Reason.NullIfBlank() ?? (item.IsOutside ? item.Detail : null);
        ValidationMessage = why is null ? "Type the reason first."
            : Attempt(() =>
            {
                if (item.SessionId is { } session) OutsideWork.MarkTest(session, why);
                else OutsideWork.MarkVisit(_siteId, day, why);
            }, "Could not save the mark.");
        if (ValidationMessage is not null) return;
        Reason = string.Empty;
        Read();
    }

    [RelayCommand]
    private void Unmark(VisitWorkItem? item)
    {
        if (item is null || Day is not { } day) return;
        ValidationMessage = Attempt(() =>
        {
            if (item.SessionId is { } session) OutsideWork.ClearTest(session);
            else OutsideWork.ClearVisit(_siteId, day);
        }, "Could not take the mark off.");
        if (ValidationMessage is null) Read();
    }

    [RelayCommand]
    private void Close() => _dialog.Close(this, new CloseDialogOptions { Success = true });

    public static void Open(DialogManager dialog, int siteId, string siteName, DateTime day, Action? closed = null)
    {
        UnitTabDialogs.Ensure<VisitAgreementView, VisitAgreementViewModel>(dialog);
        dialog.CreateDialog(new VisitAgreementViewModel(dialog, siteId, siteName, day)).Dismissible().WithSuccessCallback(_ => closed?.Invoke()).Show();
    }
}
