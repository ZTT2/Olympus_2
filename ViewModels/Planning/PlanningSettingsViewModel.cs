using System;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Planning;
using Olympus_2.Services.Planning;

namespace Olympus_2.ViewModels.Planning;

/// <summary>
/// Administration › Practice › Public Holidays and Visit Forecast (Q14, Q67): whether the holidays load from the internet and for which
/// region, the year's list that an administrator corrects by hand, and the switch of the visit forecast. Both switches start off.
/// </summary>
public sealed partial class PlanningSettingsViewModel : ViewModelBase
{
    private readonly Action<string, string, bool> _notify;
    private bool _loading;

    public PlanningSettingsViewModel(Action<string, string, bool> notify) => _notify = notify;

    protected override void NotifyUser(string title, string message, bool success = true) => _notify(title, message, success);

    private const string Holidays = "Public holidays";

    [ObservableProperty] private bool _loadsHolidays;
    [ObservableProperty] private string _region = string.Empty;
    [ObservableProperty] private string? _holidayError;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(YearText))] private int _year = DateTime.Today.Year;
    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(LoadNowCommand))] private bool _isLoadingHolidays;

    public string YearText => Year.ToString(System.Globalization.CultureInfo.CurrentCulture);
    public BulkObservableCollection<PublicHoliday> List { get; } = new();
    public bool HasNoHolidays => List.Count == 0;

    // the add or change form
    [ObservableProperty] private DateTime? _day;
    [ObservableProperty] private string? _name;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsEditing), nameof(SaveText))] private PublicHoliday? _editing;
    public bool IsEditing => Editing is not null;
    public string SaveText => IsEditing ? "Save Changes" : "Add Holiday";

    [ObservableProperty] private bool _showsForecast;

    public void Load()
    {
        _loading = true;
        LoadsHolidays = PublicHolidays.LoadsFromInternet;
        Region = PublicHolidays.Region;
        ShowsForecast = VisitForecastSetting.IsOn;
        _loading = false;
        ReadList();
    }

    private void ReadList()
    {
        HolidayError = Attempt(() => List.ReplaceAll(PublicHolidays.All(new DateTime(Year, 1, 1), new DateTime(Year, 12, 31))), "Could not read the public holidays.");
        OnPropertyChanged(nameof(HasNoHolidays));
    }

    partial void OnYearChanged(int value) => ReadList();

    [RelayCommand]
    private void PreviousYear() => Year--;

    [RelayCommand]
    private void NextYear() => Year++;

    /// <summary>The switch saves with the region in the box; without a region it goes back off and says why.</summary>
    partial void OnLoadsHolidaysChanged(bool value)
    {
        if (_loading) return;
        if (SaveSettings()) return;
        _loading = true;
        LoadsHolidays = PublicHolidays.LoadsFromInternet;
        _loading = false;
    }

    partial void OnRegionChanged(string value)
    {
        if (!_loading && (value ?? string.Empty).Trim() != PublicHolidays.Region) SaveSettings();
    }

    private bool SaveSettings()
    {
        HolidayError = Attempt(() => PublicHolidays.SaveSettings(LoadsHolidays, Region ?? string.Empty), "Could not save the public holidays setting.");
        if (HolidayError is not null) return false;
        _loading = true;
        Region = PublicHolidays.Region;
        _loading = false;
        ReadList();
        return true;
    }

    private bool CanLoadNow() => !IsLoadingHolidays;

    /// <summary>Load Now: this year and next year from Nager.Date. What is in the list already stays as it is.</summary>
    [RelayCommand(CanExecute = nameof(CanLoadNow))]
    private async Task LoadNow()
    {
        if (!LoadsHolidays)
        {
            HolidayError = "Turn on Load public holidays first.";
            return;
        }

        IsLoadingHolidays = true;
        var added = 0;
        var problem = await AttemptAsync(async () => added = await Task.Run(() => HolidayService.ForApp.LoadAsync(DateTime.Today, onlyMissing: false)),
            "The holidays could not be loaded. Check the internet connection. The list stays as it is.");
        IsLoadingHolidays = false;
        ReadList();
        if (problem is not null) HolidayError = problem;
        else NotifyUser(Holidays, added == 0 ? "The list was up to date." : $"Added {added.Plural("public holiday")}.");
    }

    [RelayCommand]
    private void SaveHoliday()
    {
        if (PublicHolidays.Problem(Day, Name) is { } problem)
        {
            HolidayError = problem;
            return;
        }

        var (id, day, name) = (Editing?.Id ?? 0, Day!.Value, Name!);
        HolidayError = Attempt(() => PublicHolidays.Save(id, day, name), "Could not save the holiday.");
        if (HolidayError is not null) return;
        CancelEdit();
        if (day.Year != Year) Year = day.Year;
        else ReadList();
    }

    [RelayCommand]
    private void Edit(PublicHoliday? holiday)
    {
        if (holiday is null) return;
        Editing = holiday;
        Day = holiday.Day;
        Name = holiday.Name;
    }

    [RelayCommand]
    private void CancelEdit()
    {
        Editing = null;
        Day = null;
        Name = null;
    }

    [RelayCommand]
    private void Remove(PublicHoliday? holiday) => Change(holiday, PublicHolidays.Remove, "Could not remove the holiday.");

    [RelayCommand]
    private void Restore(PublicHoliday? holiday) => Change(holiday, PublicHolidays.Restore, "Could not put the holiday back.");

    private void Change(PublicHoliday? holiday, Action<int> change, string failure)
    {
        if (holiday is null) return;
        var error = Attempt(() => change(holiday.Id), failure);
        ReadList();
        if (error is not null) HolidayError = error;
        if (Editing?.Id == holiday.Id) CancelEdit();
    }

    partial void OnShowsForecastChanged(bool value)
    {
        if (_loading) return;
        _ = Try("Visit forecast", () => VisitForecastSetting.Save(value),
            value ? "The Dashboard now shows the weather for visits in the next three days." : "The visit forecast is off.", "Could not save the visit forecast setting.");
    }
}
