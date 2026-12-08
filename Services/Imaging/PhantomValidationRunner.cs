using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Olympus_2.Models;
using Olympus_2.Models.Imaging;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.Services.Imaging;

/// <summary>What the admin validation found: every compared reading, how many signed tests and series it read, and what it skipped.</summary>
public sealed record PhantomValidationReport(IReadOnlyList<PhantomCheck> Checks, int Tests, int Series, IReadOnlyList<string> Notes)
{
    public int Agree => Checks.Count(c => c.Agrees);
}

/// <summary>
/// Runs the phantom analyses over the series linked to every signed test and compares them with the readings typed there (ADD-015 Phase 5,
/// glossary: Phantom analysis validation). Read-only: no test is changed and no analysis is saved beside a series.
/// </summary>
public static class PhantomValidationRunner
{
    public static async Task<PhantomValidationReport> RunAsync(Func<ImageSeries, Task<StoredPhantomAnalysis?>>? analysisOf = null,
        IProgress<string>? progress = null, CancellationToken token = default)
    {
        analysisOf ??= s => PhantomAnalysisRunner.StoredOrRunAsync(s, keep: false, token: token);
        var checks = new List<PhantomCheck>();
        var notes = new List<string>();
        int tests = 0, seriesRead = 0;
        foreach (var unit in EquipmentManager.GetUnits().Where(u => u.id is not null))
            foreach (var summary in TestManager.GetSessions(unit.id!.Value).Where(s => s.IsSigned && s.Id is not null))
            {
                token.ThrowIfCancellationRequested();
                var series = ImageSeriesManager.ForSession(summary.Id!.Value)
                    .Where(s => s.Kind == SeriesKinds.Test && PhantomAnalysisRunner.AnalyzerFor(s.Modality) is not null).ToList();
                if (series.Count == 0) continue;
                string label = string.Create(CultureInfo.CurrentCulture, $"{unit.Make} {unit.Model} {unit.SerialNumber}, {summary.TestDate:yyyy-MM-dd}").Trim();
                if (TestManager.GetSession(summary.Id.Value) is not { } session || session.SuiteVersionId is null
                    || ReleaseManager.AssignmentFor(session) is not { Resolved: { } resolved })
                {
                    notes.Add($"{label}: not entered on a test suite, so it has no pages to compare.");
                    continue;
                }
                progress?.Report($"Analysing {label}…");
                var sources = new List<PhantomFillSource>();
                foreach (var s in series)
                {
                    string name = PhantomAnalysisRunner.SeriesName(s);
                    try
                    {
                        if (await analysisOf(s) is { } analysis) sources.Add(PhantomAnalysisRunner.FillSource(s, name, analysis));
                        else notes.Add($"{label}, {name}: the phantom was not found, or the images are not on this computer.");
                    }
                    catch (Exception e) when (e is not OperationCanceledException)
                    {
                        notes.Add($"{label}, {name}: the analysis did not finish ({e.Message}).");
                    }
                }
                if (sources.Count == 0) continue;
                tests++;
                seriesRead += sources.Count;
                var results = session.CountedResults.ToList();
                var pages = new Dictionary<string, IReadOnlyDictionary<string, string?>>(StringComparer.Ordinal);
                string? Typed(string page, string table, string column, int row)
                {
                    if (!pages.TryGetValue(page, out var keys)) pages[page] = keys = PageRevisions.Load(results, page).Keys;
                    return keys.GetValueOrDefault(PageKeys.TableCell(page, table, column, row));
                }
                checks.AddRange(PhantomValidation.Compare(label, sources, resolved.Pages, Typed, CultureInfo.CurrentCulture));
            }
        return new PhantomValidationReport(checks, tests, seriesRead, notes);
    }
}
