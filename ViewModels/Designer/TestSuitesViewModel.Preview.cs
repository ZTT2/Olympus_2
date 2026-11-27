using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>One line of the suite preview's outline: a group with its test count ("Image quality (4)") or a test name.</summary>
/// <param name="Text">The line's text.</param>
/// <param name="IsGroup">True for a group line, false for a test.</param>
public sealed record SuitePreviewOutlineRow(string Text, bool IsGroup)
{
    /// <summary>True for a test line.</summary>
    public bool IsTest => !IsGroup;
}

/// <summary>
/// The Test Suites page: the preview beside the suite list (the selected suite's tests, input pages, scope, releases, problems and
/// outline). It reads what selecting a suite already loads: the open draft when the suite has one (the same numbers the suite home
/// shows), else the suite version's definition.
/// </summary>
public partial class TestSuitesViewModel
{
    /// <summary>True while the suite list with its preview is shown (Suites tab, suite list screen).</summary>
    public bool ShowsPreview => IsSuitesTab && IsSuiteListScreen;

    /// <summary>The columns the page tabs span: 1 beside the preview, else 2 (the whole width).</summary>
    public int TabsColumnSpan => ShowsPreview ? 1 : 2;

    /// <summary>True when the breadcrumb bar shows: on the suite screens past the list and on the Edit Test screen (the list itself has none).</summary>
    public bool ShowsBreadcrumbBar => (IsSuitesTab && !IsSuiteListScreen) || IsEditTestScreen;

    /// <summary>True when a suite is selected, so the preview has something to show (else it shows its empty state).</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasNoPreview))] private bool _hasPreview;

    /// <summary>True when no suite is selected.</summary>
    public bool HasNoPreview => !HasPreview;

    /// <summary>The selected suite's name (the preview's title).</summary>
    [ObservableProperty] private string _previewTitle = string.Empty;

    /// <summary>"CT · Draft of version 1", "CT · Version 2" or "CT · No version yet".</summary>
    [ObservableProperty] private string _previewSubtitle = string.Empty;

    /// <summary>True when the selected suite has a draft: the preview's Primary is Edit Draft, else Open Suite.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(PreviewIsNotDraft))] private bool _previewIsDraft;

    /// <summary>True when the selected suite has no draft.</summary>
    public bool PreviewIsNotDraft => !PreviewIsDraft;

    /// <summary>Suite tests in the previewed definition (the suite home's Tests and Outline count for a draft).</summary>
    [ObservableProperty] private int _previewTestCount;

    /// <summary>Groups in the previewed definition.</summary>
    [ObservableProperty] private int _previewGroupCount;

    /// <summary>"8 in 3 groups".</summary>
    [ObservableProperty] private string _previewTestsText = string.Empty;

    /// <summary>Input pages in the previewed definition.</summary>
    [ObservableProperty] private int _previewPageCount;

    /// <summary>True when input pages are shown (as on the suite home's Input Pages card).</summary>
    [ObservableProperty] private bool _previewShowsPages = true;

    /// <summary>"All CT units" or "All CT units · 2 override layers".</summary>
    [ObservableProperty] private string _previewScopeText = string.Empty;

    /// <summary>"3 releases": the releases (not retired) that hold a version of the suite; empty when they could not be read.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(PreviewHasUsedBy))] private string _previewUsedByText = string.Empty;

    /// <summary>True when the release count could be read.</summary>
    public bool PreviewHasUsedBy => PreviewUsedByText.Length > 0;

    /// <summary>True when the open draft of the selected suite has errors or warnings (the warning callout shows).</summary>
    [ObservableProperty] private bool _previewHasProblems;

    /// <summary>"2 problems before publishing".</summary>
    [ObservableProperty] private string _previewProblemsTitle = string.Empty;

    /// <summary>"1 error, 1 warning" (the suite home's Problems card summary).</summary>
    [ObservableProperty] private string _previewProblemsSummary = string.Empty;

    /// <summary>The first problem's message (errors first), one line.</summary>
    [ObservableProperty] private string _previewFirstProblem = string.Empty;

    /// <summary>The outline: each group with its count, then its tests, groups in order of first appearance.</summary>
    public ObservableCollection<SuitePreviewOutlineRow> PreviewOutline { get; } = new();

    /// <summary>The tests by group, groups in order of first appearance (a blank group is "General"); the suite home and the preview count the same way.</summary>
    internal static List<(string Name, List<SuiteTest> Tests)> OutlineGroups(IEnumerable<SuiteTest> tests)
    {
        var groups = new List<(string Name, List<SuiteTest> Tests)>();
        foreach (var t in tests)
        {
            var name = string.IsNullOrWhiteSpace(t.Section) ? "General" : t.Section;
            var at = groups.FindIndex(g => string.Equals(g.Name, name, StringComparison.Ordinal));
            if (at < 0) { groups.Add((name, new List<SuiteTest>())); at = groups.Count - 1; }
            groups[at].Tests.Add(t);
        }
        return groups;
    }

    private static string Plural(int n, string one, string many) => $"{n} {(n == 1 ? one : many)}";

    /// <summary>
    /// Refills the preview from the selected suite. The definition is the open draft's when it is this suite's draft (live numbers and
    /// problems), else the suite's draft or latest published version as stored. <paramref name="usedBy"/> re-reads the release count.
    /// </summary>
    private void RefreshPreview(bool usedBy = false)
    {
        if (List is null) return;
        PreviewOutline.Clear();
        if (List.SelectedSuite is not { } suite)
        {
            HasPreview = false;
            PreviewHasProblems = false;
            PreviewUsedByText = string.Empty;
            return;
        }
        var draftRow = List.Versions.FirstOrDefault(v => v.State == SuiteStates.Draft);
        var publishedRow = List.Versions.FirstOrDefault(v => v.State == SuiteStates.Published);
        var live = draftRow is not null && Draft is { } open && open.VersionId == draftRow.Version.Id ? open : null;
        live?.EnsureValidated();
        SuiteDefinition? definition = live?.Definition;
        if (definition is null && (draftRow ?? publishedRow) is { } stored)
        {
            try
            {
                definition = SuiteDefinition.FromJson(stored.Version.Definition);
            }
            catch (System.Text.Json.JsonException e) { PreviewUnreadable(e); }
            catch (InvalidOperationException e) { PreviewUnreadable(e); }
            catch (ArgumentException e) { PreviewUnreadable(e); }
        }

        PreviewTitle = suite.Name;
        PreviewIsDraft = draftRow is not null;
        string version;
        if (draftRow is not null)
        {
            var basedOn = List.Versions.FirstOrDefault(v => v.Version.Id == draftRow.Version.BasedOnVersionId)?.Version.VersionNumber;
            version = basedOn is { } n ? $"Draft of version {n}" : "Draft";
        }
        else version = publishedRow?.Version.VersionNumber is { } p ? $"Version {p}" : "No version yet";
        PreviewSubtitle = $"{suite.Modality} · {version}";

        var tests = definition?.Tests ?? new List<SuiteTest>();
        var groups = OutlineGroups(tests);
        PreviewTestCount = tests.Count;
        PreviewGroupCount = groups.Count;
        PreviewTestsText = $"{tests.Count} in {Plural(groups.Count, "group", "groups")}";
        PreviewPageCount = definition?.Pages.Count ?? 0;
        PreviewShowsPages = Home?.InputPagesAvailable ?? true;
        var layers = definition?.Overrides.Count ?? 0;
        PreviewScopeText = layers == 0 ? $"All {suite.Modality} units" : $"All {suite.Modality} units · {Plural(layers, "override layer", "override layers")}";
        foreach (var (name, groupTests) in groups)
        {
            PreviewOutline.Add(new SuitePreviewOutlineRow($"{name} ({groupTests.Count})", true));
            foreach (var t in groupTests) PreviewOutline.Add(new SuitePreviewOutlineRow(string.IsNullOrWhiteSpace(t.Name) ? t.Id : t.Name, false));
        }

        var errors = live?.ErrorCount ?? 0;
        var warnings = live?.Problems.Count(p => p.Severity == ProblemSeverity.Warning) ?? 0;
        PreviewHasProblems = errors + warnings > 0;
        PreviewProblemsTitle = $"{Plural(errors + warnings, "problem", "problems")} before publishing";
        PreviewProblemsSummary = $"{Plural(errors, "error", "errors")}, {Plural(warnings, "warning", "warnings")}";
        PreviewFirstProblem = live?.Problems.FirstOrDefault(p => p.IsError || p.Severity == ProblemSeverity.Warning)?.Message ?? string.Empty;

        if (usedBy) PreviewUsedByText = ReadUsedBy();
        HasPreview = true;
    }

    /// <summary>"3 releases": the releases that are not retired and hold a version of the selected suite; empty when the database cannot be read.</summary>
    private string ReadUsedBy()
    {
        var ids = List.Versions.Select(v => v.Version.Id).ToHashSet();
        try
        {
            var count = ReleaseManager.GetReleases().Count(r => r.State != SuiteStates.Retired && ReleaseManager.GetItems(r.Id).Any(i => ids.Contains(i.SuiteVersionId)));
            return Plural(count, "release", "releases");
        }
        catch (Microsoft.Data.Sqlite.SqliteException e)
        {
            LogService.Warn("Could not read the releases of the suite shown in the suite preview.", e);
            return string.Empty;
        }
    }

    /// <summary>
    /// Edit Draft on the suite preview: opens the selected suite's draft straight on the Tests and Outline screen (what the suite home's
    /// Edit Tests card opens), through the leave check.
    /// </summary>
    [RelayCommand]
    private async Task EditDraftAsync()
    {
        var draftRow = List.Versions.FirstOrDefault(v => v.State == SuiteStates.Draft);
        if (draftRow is null) return;
        await RequestScreenAsync(SuiteScreen.Outline, () =>
        {
            if (!ReferenceEquals(List.SelectedVersion, draftRow)) List.SelectedVersion = draftRow;
            return Draft?.VersionId == draftRow.Version.Id;
        });
    }

    private static void PreviewUnreadable(Exception e) =>
        LogService.Warn("Could not read the suite version shown in the suite preview.", e);
}
