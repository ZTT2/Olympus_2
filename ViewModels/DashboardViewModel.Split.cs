using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Olympus_2.ViewModels;

/// <summary>Splits the Dashboard into My Day, Overview (triage queue, calendar, reviews) and Insights (charts, forecasts, workload).</summary>
public partial class DashboardViewModel
{
    /// <summary>True when the Dashboard body shows Insights analytics instead of the Today triage queue.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTodaySection), nameof(IsOverviewSection))]
    private bool _isInsightsSection;

    /// <summary>True when the Dashboard body shows the Today action queue, calendar and reviews.</summary>
    public bool IsTodaySection => !IsInsightsSection;

    /// <summary>True when the Overview segment is selected (neither My Day nor Insights).</summary>
    public bool IsOverviewSection => !IsMyDay && !IsInsightsSection;

    [RelayCommand]
    private void ShowMyDaySection()
    {
        IsInsightsSection = false;
        IsMyDay = true;
    }

    [RelayCommand]
    private void ShowTodaySection()
    {
        IsInsightsSection = false;
        IsMyDay = false;
    }

    [RelayCommand]
    private void ShowInsightsSection()
    {
        IsMyDay = false;
        IsInsightsSection = true;
    }
}
