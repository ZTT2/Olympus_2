using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;
using TestResult = Olympus_2.Models.Testing.TestResult;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The Performance tab's Results over time chart: the Control limits toggle, the range picker and the Trending chip.</summary>
public class ControlLimitsChartTests
{
    private static readonly DateTime Today = new(2026, 12, 8);

    private static void Save(Units unit, DateTime date, double value)
    {
        TestManager.SaveSession(new TestSession
        {
            UnitId = unit.id!.Value, UnitType = Modalities.XRayRoom, ProtocolName = "Test", ProtocolVersion = 1, TestDate = date,
            TestType = "Annual survey", Physicist = "Tester", Status = TestSession.Complete,
            Results =
            {
                new TestResult
                {
                    TestId = "kvp", TestName = "kV accuracy", Section = "General", Method = "formula", ResultValue = value,
                    ResultUnit = "%", Decimals = 2, Status = TestStatus.Pass, LimitMin = 0, LimitMax = 100
                }
            }
        });
    }

    private static UnitTestingViewModel OpenPerformance(Sites site, Units unit)
    {
        var testing = new UnitTestingViewModel(new DialogManager(), readOnly: false, (_, _, _) => { }) { Today = () => Today };
        testing.Load(unit, site);
        testing.ActiveTab = UnitTestingViewModel.PerformanceTab;
        return testing;
    }

    private static IReadOnlyList<string> Keys(UnitTestingViewModel testing) => testing.HistoryKey.Select(k => k.Name).ToList();

    [AvaloniaFact]
    public void Fewer_than_five_results_say_so_and_draw_no_control_lines()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        for (var i = 0; i < 4; i++) Save(unit, Today.AddYears(-i), 10 + i);
        var testing = OpenPerformance(site, unit);
        var plain = testing.HistorySeries.Length;

        testing.ShowControlLimits = true;

        Assert.Equal(ControlLimits.NeedMoreText, testing.ControlLimitsNote);
        Assert.True(testing.HasControlLimitsNote);
        Assert.Equal(plain, testing.HistorySeries.Length);
        Assert.DoesNotContain("± 2 SD", Keys(testing));
    }

    [AvaloniaFact]
    public void The_toggle_draws_the_mean_and_the_SD_lines_and_marks_results_beyond_them_in_the_theme_colours()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var values = new[] { 9.0, 11, 9, 11, 9, 11, 9, 11, 9, 11, 9, 11, 9, 11, 9, 11, 9, 11, 9, 11, 15 };
        for (var i = 0; i < values.Length; i++) Save(unit, Today.AddMonths(-3 * (values.Length - 1 - i)), values[i]);
        var testing = OpenPerformance(site, unit);
        Assert.Empty(testing.ControlLimitsNote);
        Assert.DoesNotContain("Mean", Keys(testing));

        testing.ShowControlLimits = true;

        Assert.Empty(testing.ControlLimitsNote);
        Assert.Contains("Mean", Keys(testing));
        Assert.Contains(testing.HistoryKey, k => k.Name == "± 2 SD" && k.Color == ChartStyle.Warning);
        Assert.Contains(testing.HistoryKey, k => k.Name == "± 3 SD" && k.Color == ChartStyle.Error);
        // 15 against a mean near 10.2 and an SD near 1.5 is beyond 3 SD; nothing is between 2 and 3 SD.
        Assert.Contains("Beyond 3 SD", Keys(testing));
        Assert.DoesNotContain("Beyond 2 SD", Keys(testing));
        var markers = testing.HistorySeries.Single(s => s.Name == "Beyond 3 SD");
        Assert.Equal(new double?[] { 15 }, ((IEnumerable<double?>)markers.Values!).Where(v => v is not null));

        testing.ShowControlLimits = false;
        Assert.DoesNotContain("Mean", Keys(testing));
    }

    [AvaloniaFact]
    public void The_range_picker_shows_the_last_2_or_5_years_or_all()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        for (var year = 0; year < 8; year++) Save(unit, Today.AddYears(-year).AddDays(-1), 10 + year % 2);
        var testing = OpenPerformance(site, unit);
        int Points() => ((IEnumerable<double?>)testing.HistorySeries[0].Values!).Count();

        Assert.Equal("All", testing.SelectedHistoryRange!.Label);
        Assert.Equal(8, Points());
        testing.SelectedHistoryRange = testing.HistoryRanges.Single(r => r.Range == HistoryRange.TwoYears);
        Assert.Equal(2, Points());
        testing.SelectedHistoryRange = testing.HistoryRanges.Single(r => r.Range == HistoryRange.FiveYears);
        Assert.Equal(5, Points());
    }

    [AvaloniaFact]
    public void A_test_whose_last_three_results_run_away_from_the_mean_gets_the_Trending_chip()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var values = new[] { 9.0, 11, 9, 11, 9, 11, 9, 11, 13, 13.5, 14 };
        for (var i = 0; i < values.Length; i++) Save(unit, Today.AddMonths(-6 * (values.Length - 1 - i)), values[i]);
        var testing = OpenPerformance(site, unit);

        var test = Assert.Single(testing.PerformanceTests);
        Assert.True(test.IsTrending);

        var panel = new UnitPerformancePanel { DataContext = testing };
        var window = TestWindows.Show(panel, 1200, 900);
        var chips = panel.GetVisualDescendants().OfType<Border>()
            .Where(b => b.Classes.Contains("StatusBadge") && b.Classes.Contains("Warning") && b.IsEffectivelyVisible).ToList();
        window.Close();

        var chip = Assert.Single(chips);
        Assert.Contains(chip.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Trending");
    }
}
