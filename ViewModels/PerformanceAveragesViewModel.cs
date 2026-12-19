using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using LiveChartsCore;
using LiveChartsCore.SkiaSharpView;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>A headline number at the top of a summary.</summary>
public sealed record StatTile(string Label, string Value, string Caption);

/// <summary>
/// The Performance Averages tab of a reference model: read-only, tabulated from the completed tests of
/// every unit of the same make and model at every site (<see cref="PerformanceAverages"/>).
/// </summary>
public sealed partial class PerformanceAveragesViewModel : ViewModelBase
{
    private const string What = "the averages";
    private readonly string _modality;
    private readonly string? _make;
    private readonly string? _model;
    private readonly int? _referenceModelId;

    private PerformanceAveragesViewModel(string modality, string? make, string? model, int? referenceModelId)
    {
        _modality = modality;
        _make = make;
        _model = model;
        _referenceModelId = referenceModelId;
        _ = new WeakThemeSubscription<PerformanceAveragesViewModel>(this, vm => vm.RedrawChartsForTheme());
    }

    /// <summary>Tabulates a reference model (make and model are needed to find matching units).</summary>
    public static PerformanceAveragesViewModel For(string modality, string? make, string? model, int? referenceModelId = null)
    {
        var vm = new PerformanceAveragesViewModel(modality, make, model, referenceModelId);
        vm.Load();
        return vm;
    }

    private void Load()
    {
        if (_referenceModelId is null && (string.IsNullOrWhiteSpace(_make) || string.IsNullOrWhiteSpace(_model)))
        {
            Loading.Forget(What);
            Show(null, "Enter the make and model to see the averages for matching units.");
            return;
        }

        _ = Loading.Run(What, () =>
        {
            var idsOf = PublishedIdsOf(m => string.Equals(ModalityGroup.ForModality(m)?.Name, _modality, StringComparison.OrdinalIgnoreCase));
            return (Summary: PerformanceAverages.Tabulate(_modality, _referenceModelId, _make, _model, idsOf), Consistency: ReadConsistency(idsOf));
        }, r =>
        {
            Apply(r.Summary);
            ApplyConsistency(r.Consistency);
        });

        // A tab opened inside a dialog has no banner: say why it is empty there too (a retry replaces this).
        if (Loading.Error is { } error && Summary is null && EmptyMessage.Length == 0) Show(null, error);
    }

    /// <summary>
    /// The history-join function for the modalities that <paramref name="includeModality"/> accepts: a test's id plus its previous
    /// ids, from every published or retired suite version of those modalities and every override layer of each, because the units
    /// joined here can be on any release and any layer. Newest versions first, so the current id leads the set.
    /// Null when there is no such version or the suites cannot be read (then ids are used as they are).
    /// One read of the suite versions, not one per row.
    /// </summary>
    internal static Func<string, IReadOnlyList<string>>? PublishedIdsOf(Func<string, bool> includeModality)
    {
        try
        {
            var resolved = new List<ResolvedSuite>();
            foreach (var suite in SuiteManager.GetSuites().Where(s => includeModality(s.Modality)))
                foreach (var version in SuiteManager.GetVersions(suite.Id).Where(v => v.State != SuiteStates.Draft).OrderByDescending(v => v.VersionNumber))
                {
                    var definition = version.ParseDefinition();
                    resolved.Add(SuiteResolver.Resolve(definition, null, null));
                    foreach (var layer in definition.Overrides) resolved.Add(SuiteResolver.Resolve(definition, layer.Make, layer.Model));
                }

            if (resolved.Count == 0) return null;
            // A suite that does not know the id returns just the id, so the sets that join something come first and the current id stays first.
            return id => resolved.Select(s => s.IdsOf(id)).OrderByDescending(set => set.Count > 1).SelectMany(set => set)
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }
        catch (System.Text.Json.JsonException e)
        {
            LogService.Warn("Could not read the suites for the history joins.", e);
            return null;
        }
        catch (Microsoft.Data.Sqlite.SqliteException e)
        {
            // Suites not set up yet (or unreadable): the averages still work, just without joining renamed tests.
            LogService.Warn("Could not read the suites for the history joins.", e);
            return null;
        }
    }

    private void Apply(PerformanceSummary summary)
    {
        if (summary.UnitCount == 0)
            Show(null, "No units of this make and model are in the Equipment Manager yet. Averages appear once units are added and tested.");
        else if (!summary.HasMetrics)
            Show(null, $"{summary.UnitCount.Plural("unit")} of this make and model, but no completed tests yet. " +
                "Averages appear once tests are completed on the units' Test Results tab.");
        else
            Show(summary, null);
    }

    private void Show(PerformanceSummary? summary, string? emptyMessage)
    {
        Summary = summary;
        EmptyMessage = emptyMessage ?? string.Empty;
        Tiles = Array.Empty<StatTile>();
        Metrics = Array.Empty<TestAverage>();
        TrendSeries = Array.Empty<ISeries>();
        TrendXAxes = Array.Empty<Axis>();
        TrendYAxes = Array.Empty<Axis>();
        TrendKey = Array.Empty<ChartKey>();
        PassRateSeries = Array.Empty<ISeries>();
        PassRateXAxes = Array.Empty<Axis>();
        PassRateYAxes = Array.Empty<Axis>();
        if (summary is not null)
        {
            var c = CultureInfo.CurrentCulture;
            Tiles = new[]
            {
                new StatTile("Units", summary.UnitCount.ToString(c),
                    $"At {summary.SiteCount.Plural("site")}"),
                new StatTile("Units tested", summary.UnitsWithResults.ToString(c), "With completed tests"),
                new StatTile("Test sessions", summary.SessionCount.ToString(c), "Completed, all years"),
                new StatTile("Results within limits",
                    summary.OverallPassRate is { } p ? (p * 100).ToString("0", c) + " %" : "—", "All tests")
            };
            Metrics = summary.Metrics;
            BuildTrendChart(summary);
            BuildPassRateChart(summary);
        }

        var lore = summary?.Lore ?? Array.Empty<LoreLine>();
        LoreLines = lore.Select(l => l.Text).ToList();
        LoreReworded = false;
        OnPropertyChanged(string.Empty);   // everything below was replaced
        if (LoreLines.Count > 0) _ = RewordLoreAsync(lore, LoreLines);
    }

    /// <summary>Model lore (B4.18): lines from the practice's own findings, counted by rules; with a Claude key set they are reworded (numbers kept).</summary>
    public IReadOnlyList<string> LoreLines { get; private set; } = Array.Empty<string>();
    public bool HasLore => LoreLines.Count > 0;
    public bool LoreReworded { get; private set; }

    private async System.Threading.Tasks.Task RewordLoreAsync(IReadOnlyList<LoreLine> lore, IReadOnlyList<string> lines)
    {
        var (words, reworded) = await Services.Assistant.ModelLoreReader.RewordAsync(lore);
        if (!reworded) return;
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (!ReferenceEquals(lines, LoreLines)) return;
            LoreLines = words;
            LoreReworded = true;
            OnPropertyChanged(nameof(LoreLines));
            OnPropertyChanged(nameof(LoreReworded));
        });
    }

    /// <summary>
    /// Rebuilds the two charts and the trend key from the loaded summary: their colours are read from the theme when a chart is
    /// built, so a theme change would otherwise leave the old colours until the page is opened again.
    /// </summary>
    public void RedrawChartsForTheme()
    {
        if (Summary is not { } summary) return;
        BuildTrendChart(summary);
        BuildPassRateChart(summary);
        OnPropertyChanged(string.Empty);
    }

    public PerformanceSummary? Summary { get; private set; }
    public bool HasSummary => Summary is not null;
    public bool IsEmpty => Summary is null;
    public string EmptyMessage { get; private set; } = string.Empty;

    public string Title => Summary is null ? string.Empty : $"{Summary.Make} {Summary.Model}".Trim();

    public string SourceText => Summary is not { } s
        ? string.Empty
        : $"Averaged from the completed tests of {s.UnitsWithResults} of the {s.UnitCount.Plural("unit")} " +
          $"of this make and model in Olympus, across {s.SiteCount.Plural("site")}. Updated automatically.";

    public IReadOnlyList<StatTile> Tiles { get; private set; } = Array.Empty<StatTile>();
    public IReadOnlyList<TestAverage> Metrics { get; private set; } = Array.Empty<TestAverage>();

    /// <summary>The average results table as a list for Copy and Print (QOL Q3, Q54).</summary>
    public Olympus_2.Models.Lists.IListSnapshotSource AverageList => _averageList ??= new TestAverageList("Average results by test", () => Metrics);

    private TestAverageList? _averageList;

    // ------------------------------------------------------------------ charts

    public string TrendTitle => Summary?.Headline is { } h ? $"{h.DisplayName}: average by year" : string.Empty;
    public ISeries[] TrendSeries { get; private set; } = Array.Empty<ISeries>();
    public Axis[] TrendXAxes { get; private set; } = Array.Empty<Axis>();
    public Axis[] TrendYAxes { get; private set; } = Array.Empty<Axis>();
    public IReadOnlyList<ChartKey> TrendKey { get; private set; } = Array.Empty<ChartKey>();

    public string PassRateTitle => "Results within limits, by test";
    public ISeries[] PassRateSeries { get; private set; } = Array.Empty<ISeries>();
    public Axis[] PassRateXAxes { get; private set; } = Array.Empty<Axis>();
    public Axis[] PassRateYAxes { get; private set; } = Array.Empty<Axis>();

    private void BuildTrendChart(PerformanceSummary summary)
    {
        if (summary.Headline is not { } metric || summary.HeadlineTrend.Count == 0) return;
        var trend = summary.HeadlineTrend;
        var series = new List<ISeries>
        {
            ChartStyle.Line("Average of all units", trend.Select(t => (double?)Math.Round(t.Mean, metric.Decimals + 1)))
        };
        var key = new List<ChartKey> { new("Average of all units", ChartStyle.Primary) };
        ChartStyle.AddLimits(series, key, metric.LimitMin, metric.LimitMax, trend.Count);

        TrendSeries = series.ToArray();
        TrendKey = key;
        TrendXAxes = new[] { ChartStyle.Axis(trend.Select(t => t.Year.ToString(CultureInfo.InvariantCulture)).ToArray()) };
        TrendYAxes = new[] { ChartStyle.Axis() };
    }

    private void BuildPassRateChart(PerformanceSummary summary)
    {
        // Horizontal bars so the test names read in full; listed top to bottom in table order.
        var tests = summary.Metrics.Where(m => m.PassRate is not null).Reverse().ToList();
        if (tests.Count == 0) return;
        PassRateSeries = new ISeries[]
        {
            ChartStyle.Rows("Within limits", tests.Select(m => (double?)Math.Round(m.PassRate!.Value * 100, 1)))
        };
        PassRateYAxes = new[] { ChartStyle.Axis(tests.Select(m => ShortName(m.TestName)).ToArray()) };
        var x = ChartStyle.Axis(labeler: v => v.ToString("0", CultureInfo.CurrentCulture) + " %");
        x.MinLimit = 0;
        x.MaxLimit = 100;
        PassRateXAxes = new[] { x };
    }

    /// <summary>Axis label for a test: its name without the bracketed unit, shortened if very long.</summary>
    internal static string ShortName(string name) => ChartStyle.ShortName(name);

}
