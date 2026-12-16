using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

// The site visit plan's Travel section (glossary: visit travel): odometer readings, miles driven, travel time and a note for the
// visit (the site and the plan's day), saved with Save Travel.
public partial class SiteVisitViewModel
{
    [ObservableProperty] private string? _startOdometer;
    [ObservableProperty] private string? _endOdometer;
    [ObservableProperty] private string? _milesDriven;
    [ObservableProperty] private string? _travelTime;
    [ObservableProperty] private string? _travelNotes;

    /// <summary>"Saved by A. Physicist" under the section once the visit has travel recorded; empty before.</summary>
    [ObservableProperty] private string _travelSavedText = string.Empty;

    /// <summary>The miles last filled in from the odometer readings: while Miles driven still shows them, new readings replace them.</summary>
    private string? _milesFromOdometer;

    partial void OnStartOdometerChanged(string? value) => FillMilesFromOdometer();
    partial void OnEndOdometerChanged(string? value) => FillMilesFromOdometer();

    /// <summary>With both odometer readings, Miles driven becomes their difference unless the physicist typed miles of their own.</summary>
    private void FillMilesFromOdometer()
    {
        if (!VisitTravel.TryParseNumber(StartOdometer, out var start) || !VisitTravel.TryParseNumber(EndOdometer, out var end)) return;
        if (start is not { } s || end is not { } e || e < s) return;
        if (!string.IsNullOrWhiteSpace(MilesDriven) && MilesDriven != _milesFromOdometer) return;
        _milesFromOdometer = VisitTravel.NumberText(e - s);
        MilesDriven = _milesFromOdometer;
    }

    /// <summary>Reads the visit's travel into the boxes (inside the constructor; a failed read leaves them empty with a message).</summary>
    private void LoadTravel()
    {
        VisitTravelEntry? entry = null;
        if (Attempt(() => entry = VisitTravel.ForVisit(Site.SiteID ?? 0, Day), "Could not read the visit's travel.") is { } failure)
        {
            Message = failure;
            return;
        }

        ShowTravel(entry);
    }

    private void ShowTravel(VisitTravelEntry? entry)
    {
        StartOdometer = VisitTravel.NumberText(entry?.StartOdometer);
        EndOdometer = VisitTravel.NumberText(entry?.EndOdometer);
        MilesDriven = VisitTravel.NumberText(entry?.Miles);
        _milesFromOdometer = null;
        TravelTime = VisitTravel.DurationBoxText(entry?.TravelMinutes);
        TravelNotes = entry?.Notes;
        TravelSavedText = entry is null ? string.Empty
            : string.IsNullOrWhiteSpace(entry.RecordedBy) ? "Travel saved" : $"Travel saved by {entry.RecordedBy}";
    }

    /// <summary>The typed travel as numbers, or the sentence that says which box can't be read.</summary>
    internal (VisitTravelInput? Input, string? Problem) ReadTravel()
    {
        if (!VisitTravel.TryParseNumber(StartOdometer, out var start)) return (null, "Enter the start odometer reading as a number.");
        if (!VisitTravel.TryParseNumber(EndOdometer, out var end)) return (null, "Enter the end odometer reading as a number.");
        if (!VisitTravel.TryParseNumber(MilesDriven, out var miles)) return (null, "Enter the miles driven as a number.");
        if (!VisitTravel.TryParseDuration(TravelTime, out var minutes)) return (null, "Enter the travel time as minutes (90) or hours and minutes (1:30).");
        var input = new VisitTravelInput(start, end, miles, minutes, TravelNotes);
        return VisitTravel.Problem(input) is { } problem ? (null, problem) : (input, null);
    }

    /// <summary>Visit Expenses… (Q47) of this visit.</summary>
    [RelayCommand]
    private void ShowExpenses() => Money.VisitExpensesViewModel.Open(InnerDialog, Site.SiteID ?? 0, Site.Name ?? "Site", Day);

    /// <summary>Agreement… (Q30): what the agreement includes, and the marks for work outside it.</summary>
    [RelayCommand]
    private void ShowAgreement() => Money.VisitAgreementViewModel.Open(InnerDialog, Site.SiteID ?? 0, Site.Name ?? "Site", Day);

    /// <summary>Save Travel: stores the visit's travel (all boxes empty: removes it).</summary>
    [RelayCommand]
    private void SaveTravel()
    {
        if (!CanEdit) return;
        var (input, problem) = ReadTravel();
        if (input is null)
        {
            Message = problem;
            return;
        }

        VisitTravelEntry? saved = null;
        if (Attempt(() => saved = VisitTravel.Save(Site.SiteID ?? 0, Day, input), "Could not save the travel.") is { } failure)
        {
            Message = failure;
            return;
        }

        ShowTravel(saved);
        Message = saved is null ? "Travel cleared." : "Travel saved.";
    }
}
