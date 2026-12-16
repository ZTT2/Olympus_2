using System;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Planning;
using Olympus_2.Views.Planning;
using ShadUI;

namespace Olympus_2.ViewModels.Planning;

/// <summary>
/// Visit Mileage (Q63): the miles and travel time of one visit day, from the wrap-up card. It writes the same visit travel as the
/// survey's Travel section, for a day that can be in the past; odometer readings saved there are kept.
/// </summary>
public sealed partial class VisitMileageViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly int _siteId;
    private readonly string _siteName;
    private readonly DateTime _day;
    private readonly VisitTravelEntry? _saved;

    public VisitMileageViewModel(DialogManager dialog, int siteId, string siteName, DateTime day)
    {
        (_dialog, _siteId, _siteName, _day) = (dialog, siteId, siteName, day.Date);
        Subtitle = $"{siteName} · {PlanningText.Day(day)}";
        VisitTravelEntry? saved = null;
        Message = Attempt(() => saved = VisitTravel.ForVisit(siteId, day), "Could not read the visit's travel.");
        _saved = saved;
        Miles = VisitTravel.NumberText(saved?.Miles);
        TravelTime = VisitTravel.DurationBoxText(saved?.TravelMinutes);
        Notes = saved?.Notes;
    }

    public string Subtitle { get; }

    [ObservableProperty] private string? _miles;
    [ObservableProperty] private string? _travelTime;
    [ObservableProperty] private string? _notes;
    [ObservableProperty] private string? _message;

    [RelayCommand]
    private void Save()
    {
        Message = null;
        if (!VisitTravel.TryParseNumber(Miles, out var miles)) Message = "Enter the miles driven as a number.";
        else if (!VisitTravel.TryParseDuration(TravelTime, out var minutes)) Message = "Enter the travel time as minutes (90) or hours and minutes (1:30).";
        else if (miles is null && minutes is null) Message = "Enter the miles or the travel time. Enter 0 when there was no travel.";
        else
        {
            var input = new VisitTravelInput(_saved?.StartOdometer, _saved?.EndOdometer, miles, minutes, Notes);
            Message = VisitTravel.Problem(input) ?? Attempt(() => VisitTravel.Save(_siteId, _day, input), "Could not save the travel.");
            if (Message is null) _dialog.Close(this, new CloseDialogOptions { Success = true });
        }
    }

    /// <summary>Visit Expenses… (Q47): over this dialog, for the same visit.</summary>
    [RelayCommand]
    private void ShowExpenses() => Money.VisitExpensesViewModel.Open(_dialog, _siteId, _siteName, _day);

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);

    public static void Show(DialogManager dialog, VisitMileageViewModel viewModel, Action saved)
    {
        UnitTabDialogs.Ensure<VisitMileageView, VisitMileageViewModel>(dialog);
        dialog.CreateDialog(viewModel).WithSuccessCallback(_ => saved()).Show();
    }
}
