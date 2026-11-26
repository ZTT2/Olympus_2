using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>The previous test of the testing dialog: what it is compared with, and Copy previous readings.</summary>
public partial class TestSessionEditorViewModel
{
    /// <summary>The unit's newest other Complete test session on or before this one's day: the Previous values come from it.</summary>
    private readonly TestSession? _previous;

    /// <summary>Where Copy previous readings takes each test's readings from (null when viewing only).</summary>
    private readonly LatestResults? _latest;

    private static TestSession? LoadPrevious(Units unit, TestSession? existing, ResolvedSuite? suite, out LatestResults? latest)
    {
        latest = null;
        if (unit.id is not { } unitId) return null;
        var day = existing?.TestDate ?? DateTime.Today;
        try
        {
            // Only tests before this one (by date, then id): never one saved after it on the same day, such as its own retest.
            latest = LatestResults.For(unitId, suite, existing?.Id, day);
            return TestManager.GetPreviousCompleted(unitId, existing?.Id, day);
        }
        catch (Exception e)
        {
            LogService.Warn("Could not read the previous test.", e);
            latest = null;
            return null;
        }
    }

    public bool HasPrevious => _previous is not null;
    public string PreviousText => _previous is { } p ? $"Previous test: {p.TestType}, {p.TestDateDisplay}" : string.Empty;

    /// <summary>Copying is offered while nothing is locked; readings already typed are never overwritten.</summary>
    public bool CanFillFromPrevious => CanEdit && !IsSigned && HasPrevious;

    /// <summary>
    /// Copies into every empty field the readings of the last full test and the retests after it (each test from its newest
    /// stored result, <see cref="LatestResults"/>; input pages as Start from last copies them), and ticks the instruments still
    /// in calibration of every test a copied value came from. Each copied value is still checked against the limits, and
    /// changed fields are easy to spot because the Previous value is shown beside each test.
    /// </summary>
    [RelayCommand]
    private void FillFromPrevious()
    {
        if (!CanFillFromPrevious || _latest is not { } latest) return;
        var filled = 0;
        var sources = new List<TestSession>();
        foreach (var entry in Tests)
        {
            // The earlier result is found under the test's id or one of its previous ids; readings copy by index.
            Func<TestResult, bool>? sameKind = entry.SuiteTest is null ? null : r => TestMethods.Is(r.Method, TestMethods.Checklist) == entry.IsChecklist;
            if (latest.Find(entry.Definition.Id, sameKind) is not { } found) continue;
            var count = entry.FillFrom(found.Result);
            filled += count;
            if (count > 0) sources.Add(found.Session);
        }

        var pageCopy = FillPreviousPages(latest);
        filled += pageCopy.Count;
        sources.AddRange(pageCopy.Sources);
        sources = sources.Distinct().OrderBy(s => s.TestDate).ThenBy(s => s.Id).ToList();

        var used = sources.SelectMany(s => s.Instruments).Select(i => i.InstrumentId).ToHashSet();
        foreach (var instrument in Instruments.Where(i => !i.IsSelected && !i.IsExpired && used.Contains(i.InstrumentId)))
            instrument.IsSelected = true;

        InfoMessage = filled == 0
            ? "Every field already has a value: nothing was copied."
            : $"Copied {filled} reading{(filled == 1 ? "" : "s")} from the {DateList(sources)} test{(sources.Count == 1 ? "" : "s")}. Check each one before completing.";
        if (pageCopy.Notice.Length > 0) InfoMessage += "\n" + pageCopy.Notice;
    }

    /// <summary>"2025-03-12", "2025-03-12 and 2025-04-02", "2025-01-10, 2025-03-12 and 2025-04-02".</summary>
    private static string DateList(IReadOnlyList<TestSession> sessions)
    {
        var dates = sessions.Select(s => s.TestDateDisplay).Distinct().ToList();
        return dates.Count <= 1 ? string.Join("", dates) : string.Join(", ", dates.Take(dates.Count - 1)) + " and " + dates[^1];
    }
}
