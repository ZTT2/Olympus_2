using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Reporting;

namespace Olympus_2.ViewModels;

// SUI.15: Compare Releases — two releases side by side per modality (suite version, report template, make templates) with the
// test-level changes of each modality whose suite version differs.
public sealed partial class ReleasesViewModel
{
    /// <summary>True while the Compare Releases panel shows.</summary>
    [ObservableProperty] private bool _isComparing;

    /// <summary>The first (older) release.</summary>
    [ObservableProperty] private Release? _compareFirst;

    /// <summary>The second (newer) release.</summary>
    [ObservableProperty] private Release? _compareSecond;

    /// <summary>The comparison table, or null until two releases are picked.</summary>
    [ObservableProperty] private CompareTableViewModel? _compareTable;

    /// <summary>The test-level changes per modality.</summary>
    [ObservableProperty] private IReadOnlyList<ReleaseModalityChanges> _compareChanges = Array.Empty<ReleaseModalityChanges>();

    /// <summary>The releases the pickers offer, newest first.</summary>
    public IReadOnlyList<Release> CompareOptions => Releases.Select(r => r.Release).ToList();

    /// <summary>"No differences" or empty.</summary>
    public string CompareSummary => CompareTable is null ? "Pick two releases." : CompareChanges.Count == 0 && CompareTable.Rows.All(r => !r.IsDifferent)
        ? "The two releases are the same." : string.Empty;

    /// <summary>Compare…: opens the panel with the selected release and the one before it.</summary>
    [RelayCommand]
    private void ToggleCompare()
    {
        IsComparing = !IsComparing;
        if (!IsComparing) return;
        OnPropertyChanged(nameof(CompareOptions));
        var options = CompareOptions;
        var second = SelectedRelease?.Release ?? options.FirstOrDefault();
        var at = second is null ? -1 : options.ToList().FindIndex(r => r.Id == second.Id);
        SetPair(at >= 0 && at + 1 < options.Count ? options[at + 1] : options.FirstOrDefault(r => r.Id != second?.Id), second);
    }

    private bool _settingPair;

    private void SetPair(Release? first, Release? second)
    {
        _settingPair = true;
        try
        {
            CompareFirst = first;
            CompareSecond = second;
        }
        finally
        {
            _settingPair = false;
        }
        BuildComparison();
    }

    partial void OnCompareFirstChanged(Release? value)
    {
        if (!_settingPair) BuildComparison();
    }

    partial void OnCompareSecondChanged(Release? value)
    {
        if (!_settingPair) BuildComparison();
    }

    /// <summary>Swaps the two releases.</summary>
    [RelayCommand]
    private void SwapCompare() => SetPair(CompareSecond, CompareFirst);

    private void BuildComparison()
    {
        if (CompareFirst is not { } a || CompareSecond is not { } b)
        {
            CompareTable = null;
            CompareChanges = Array.Empty<ReleaseModalityChanges>();
            OnPropertyChanged(nameof(CompareSummary));
            return;
        }
        Run(() =>
        {
            var versions = new Dictionary<int, SuiteVersion?>();
            SuiteVersion? Version(int id) => versions.TryGetValue(id, out var v) ? v : versions[id] = SuiteManager.GetVersion(id);
            var result = ReleaseComparison.Build(a.Name, ReleaseManager.GetItems(a.Id), b.Name, ReleaseManager.GetItems(b.Id),
                id => Version(id) is { VersionNumber: { } n } ? $"v{n}" : $"version {id}",
                TemplateLabel,
                id => Version(id)?.ParseDefinition());
            CompareTable = new CompareTableViewModel(result.Items, result.Fields) { OnlyDifferences = true };
            CompareChanges = result.Changes;
        }, "The releases could not be compared.");
        OnPropertyChanged(nameof(CompareSummary));
    }

    /// <summary>"Standard", or "Name v2" of a report template version.</summary>
    private static string TemplateLabel(int? versionId)
    {
        if (versionId is not { } id) return "Standard";
        var version = ReportTemplateManager.GetVersion(id);
        var template = version is null ? null : ReportTemplateManager.GetTemplate(version.TemplateId);
        return version is null || template is null ? $"Template version {id}" : $"{template.Name} v{version.VersionNumber}";
    }
}
