using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Comparison;
using Olympus_2.Models.Testing;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Compare Visits (SWS.06): two visits of a site side by side in the shared compare table (block #5), a row per unit and test with
/// the result of each visit, then what changed on the site's units between the two visits (read from the audit trail through
/// <see cref="ChangeFeed"/>).
/// </summary>
public sealed class VisitCompareViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;

    public VisitCompareViewModel(DialogManager dialog, string siteName, IReadOnlyList<VisitCompareSide> visits,
        IReadOnlyList<ResultPoint> results, IReadOnlyList<ChangeFeedLine> changes)
    {
        _dialog = dialog;
        Lead = $"{siteName}: {string.Join(" and ", visits.Select(v => v.Day.ToIsoDay()))}. A shaded result differs from the first visit's.";
        var (items, fields) = Build(visits, results);
        Table = new CompareTableViewModel(items, fields);
        Changes = changes.Select(c => c.Text).ToList();
        CloseCommand = new RelayCommand(() => _dialog.Close(this));
    }

    public string DialogTitle => "Compare Visits";
    public string Lead { get; }
    public CompareTableViewModel Table { get; }

    /// <summary>What changed on the units between the visits, newest first.</summary>
    public IReadOnlyList<string> Changes { get; }

    public bool HasChanges => Changes.Count > 0;
    public bool HasNoChanges => Changes.Count == 0;
    public IRelayCommand CloseCommand { get; }

    /// <summary>
    /// A column per visit and a row per unit and test, grouped by unit: the value with its unit, or the status for a test without a
    /// number (pure).
    /// </summary>
    public static (IReadOnlyList<CompareItem> Items, IReadOnlyList<CompareField> Fields) Build(IReadOnlyList<VisitCompareSide> visits,
        IReadOnlyList<ResultPoint> results)
    {
        var fields = new List<CompareField>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var bySession = visits.SelectMany(v => v.Sessions).ToDictionary(s => s.SessionId, s => s.UnitLabel);
        foreach (var r in results.Where(r => bySession.ContainsKey(r.SessionId)))
        {
            var key = Key(r);
            if (seen.Add(key)) fields.Add(new CompareField(key, r.TestName, bySession[r.SessionId]));
        }

        var items = visits.Select(v =>
        {
            var ids = v.Sessions.Select(s => s.SessionId).ToHashSet();
            var values = new Dictionary<string, string?>(StringComparer.Ordinal);
            foreach (var r in results.Where(r => ids.Contains(r.SessionId))) values[Key(r)] = Text(r);
            return new CompareItem(v.Day.ToIsoDay(), values);
        }).ToList();
        return (items, fields.OrderBy(f => f.Group, StringComparer.CurrentCultureIgnoreCase).ToList());
    }

    private static string Key(ResultPoint r) => $"{r.UnitId}:{r.TestId}";

    private static string Text(ResultPoint r)
    {
        var status = r.Status == TestStatus.Fail ? " (fail)" : string.Empty;
        return r.Value is { } v
            ? $"{v.ToString("F" + Math.Clamp(r.Decimals, 0, 6), CultureInfo.CurrentCulture)}{(string.IsNullOrWhiteSpace(r.Unit) ? "" : " " + r.Unit)}{status}"
            : r.Status;
    }
}

/// <summary>One visit of the compare: its day and its tests (session and unit label).</summary>
public sealed record VisitCompareSide(DateTime Day, IReadOnlyList<(int SessionId, string UnitLabel)> Sessions);
