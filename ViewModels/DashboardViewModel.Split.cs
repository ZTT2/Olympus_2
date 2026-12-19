using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Olympus_2.ViewModels;

/// <summary>Splits the Dashboard body into Today (action queue, calendar, reviews) and Insights (charts, forecasts, workload).</summary>
public partial class DashboardViewModel
{
    /// <summary>True when the Dashboard body shows Insights analytics instead of the Today triage queue.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTodaySection))]
    private bool _isInsightsSection;

    /// <summary>True when the Dashboard body shows the Today action queue, calendar and reviews.</summary>
    public bool IsTodaySection => !IsInsightsSection;

    [RelayCommand]
    private void ShowTodaySection() => IsInsightsSection = false;

    [RelayCommand]
    private void ShowInsightsSection() => IsInsightsSection = true;
}
