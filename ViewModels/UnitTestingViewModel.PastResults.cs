using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.Input;
using LiveChartsCore;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.ViewModels.PastResults;

namespace Olympus_2.ViewModels;

/// <summary>Past results of the unit from before Olympus (Q37, Q38): their import, the list of imports, and their marks in the charts.</summary>
public partial class UnitTestingViewModel
{
    private PastResultFlow? _pastResults;

    /// <summary>Opens the dialogs of past results on this page's dialog manager.</summary>
    internal PastResultFlow PastResults => _pastResults ??= new PastResultFlow(_dialog, _notify, Refresh);

    /// <summary>Physicists and administrators, on a page that can be edited.</summary>
    public bool CanImportPastResults => CanManage && PastResultFlow.Allowed;

    [RelayCommand]
    private Task ImportPastResults(Control? anchor) => CanImportPastResults && _unit is { } unit ? PastResults.ImportSpreadsheet(anchor, unit) : Task.CompletedTask;

    [RelayCommand]
    private void ImportProviderReport()
    {
        if (CanImportPastResults && _unit is { } unit) PastResults.ImportReport(unit);
    }

    [RelayCommand]
    private void ShowPastResultImports()
    {
        if (CanImportPastResults && _unit is { } unit) PastResults.ShowImports(unit);
    }

    /// <summary>"All years", or "All years, and 3 imported" (tests from before Olympus count in the trends, not as completed tests).</summary>
    private static string ImportedCountText(IEnumerable<ResultPoint> results) =>
        results.Where(r => r.IsImported).Select(r => r.SessionId).Distinct().Count() is > 0 and var n ? $"All years, and {n} imported" : "All years";

    /// <summary>The marks of the imported points among <paramref name="points"/>, or null.</summary>
    private static string? ImportedTexts(IEnumerable<ResultPoint> points) =>
        string.Join("; ", points.Select(p => p.ImportedText).Where(t => t is not null).Distinct()).NullIfBlank();

    /// <summary><see cref="AddImportedMarks"/> for a line of yearly means: a year with an imported result is marked.</summary>
    private void AddImportedYearMarks(List<ISeries> series, List<ChartKey> key, string testId, IReadOnlyList<int> years, Func<int, double?> meanOf)
    {
        var points = HistoryOf(testId, UnitResults);
        AddImportedMarks(series, key, years.Select(y => (meanOf(y), ImportedTexts(points.Where(p => p.Date.Year == y)))).ToList());
    }

    /// <summary>Marks the imported points of a chart line: their own colour and key, and who imported them and when in the tooltip.</summary>
    private static void AddImportedMarks(List<ISeries> series, List<ChartKey> key, IReadOnlyList<(double? Value, string? Imported)> points)
    {
        if (points.All(p => p.Imported is null || p.Value is null)) return;
        var marks = ChartStyle.Markers(TestSession.Imported, points.Select(p => p.Imported is null ? null : p.Value), ChartStyle.Secondary);
        marks.YToolTipLabelFormatter = point => point.Index < points.Count && points[point.Index].Imported is { } text ? text : string.Empty;
        series.Add(marks);
        key.Add(new ChartKey("Imported, not done in Olympus", ChartStyle.Secondary));
    }
}
