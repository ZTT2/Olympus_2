using Avalonia.Headless.XUnit;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Xunit;

namespace Olympus_2.Tests.ViewModels;

/// <summary>Today / Insights segmented split on <see cref="DashboardViewModel"/>.</summary>
public class DashboardSplitTests
{
    [AvaloniaFact]
    public void Dashboard_starts_on_today_switches_to_insights_and_customise_opens_insights()
    {
        using var db = TestDatabase.Create();
        var vm = new DashboardViewModel();

        Assert.True(vm.IsTodaySection);
        Assert.False(vm.IsInsightsSection);

        vm.ShowInsightsSectionCommand.Execute(null);
        Assert.False(vm.IsTodaySection);
        Assert.True(vm.IsInsightsSection);

        vm.ShowTodaySectionCommand.Execute(null);
        Assert.True(vm.IsTodaySection);
        Assert.False(vm.IsInsightsSection);

        vm.CustomiseCommand.Execute(null);
        Assert.True(vm.IsCustomising);
        Assert.True(vm.IsInsightsSection);
    }
}
