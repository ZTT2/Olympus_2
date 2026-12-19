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

    [AvaloniaFact]
    public void Three_way_switch_toggles_my_day_overview_and_insights_and_cta_follows_today_visit()
    {
        using var db = TestDatabase.Create();
        var vm = new DashboardViewModel();

        vm.ShowMyDaySectionCommand.Execute(null);
        Assert.True(vm.IsMyDay);
        Assert.False(vm.IsOverviewSection);
        Assert.False(vm.IsInsightsSection);

        vm.ShowTodaySectionCommand.Execute(null);
        Assert.False(vm.IsMyDay);
        Assert.True(vm.IsOverviewSection);
        Assert.False(vm.IsInsightsSection);

        vm.ShowInsightsSectionCommand.Execute(null);
        Assert.False(vm.IsMyDay);
        Assert.False(vm.IsOverviewSection);
        Assert.True(vm.IsInsightsSection);

        Assert.False(vm.HasVisitToday);
        Assert.Equal("Open Site Workspace", vm.PrimaryActionText);
    }
}
