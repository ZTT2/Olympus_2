using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>
/// Whether a heading of the Library overview (a group such as Reference models, or a manufacturer's section) shows its entries. Its
/// state is kept by the Library per tab and heading, so a rebuild (a save, a filter) keeps what the user opened.
/// </summary>
public sealed partial class LibraryFold : ObservableObject
{
    private readonly Action<bool> _changed;

    public LibraryFold(bool isExpanded, Action<bool> changed)
    {
        _isExpanded = isExpanded;
        _changed = changed;
    }

    [ObservableProperty] private bool _isExpanded;

    partial void OnIsExpandedChanged(bool value) => _changed(value);

    [RelayCommand]
    private void Toggle() => IsExpanded = !IsExpanded;
}

/// <summary>
/// The overview's folding and its filter box: every group and manufacturer section starts folded; Expand All and Collapse All open
/// and close them all; text in the filter box keeps the entries whose name or line under it holds the text, with their headings open.
/// </summary>
public sealed partial class ResourceLibraryViewModel
{
    // The open headings, as "tab|group" and "tab|group|section".
    private readonly HashSet<string> _openFolds = new(StringComparer.CurrentCultureIgnoreCase);

    /// <summary>The overview's own filter box (not the page's search): narrows the entries of the tab shown.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasOverviewFilter))]
    private string _overviewFilter = string.Empty;

    public bool HasOverviewFilter => OverviewFilter.Trim().Length > 0;

    /// <summary>The filter box hides every entry of the tab.</summary>
    public bool OverviewNoMatch => HasOverviewFilter && Overview.Count == 0;

    /// <summary>The overview has headings to fold (Expand All and Collapse All show).</summary>
    public bool CanFoldOverview => Overview.Count > 0;

    partial void OnOverviewFilterChanged(string value) => RebuildOverview();

    [RelayCommand]
    private void ClearOverviewFilter() => OverviewFilter = string.Empty;

    /// <summary>Opens every heading of the overview.</summary>
    [RelayCommand]
    private void ExpandAllOverview() => SetAllFolds(true);

    /// <summary>Closes every heading of the overview.</summary>
    [RelayCommand]
    private void CollapseAllOverview() => SetAllFolds(false);

    private void SetAllFolds(bool open)
    {
        foreach (var group in Overview)
        {
            group.Fold.IsExpanded = open;
            foreach (var section in group.Sections.Where(s => s.HasHeading)) section.Fold.IsExpanded = open;
        }
    }

    /// <summary>A heading's fold: open when the user opened it, or while the filter box has text (the matches show).</summary>
    private LibraryFold FoldFor(params string[] parts)
    {
        var key = string.Join("|", parts);
        return new LibraryFold(HasOverviewFilter || _openFolds.Contains(key), open =>
        {
            if (open) _openFolds.Add(key);
            else _openFolds.Remove(key);
        });
    }

    /// <summary>The text passes the overview's filter box (empty passes everything).</summary>
    private bool PassesOverviewFilter(params string?[] texts)
    {
        var filter = OverviewFilter.Trim();
        return filter.Length == 0 || texts.Any(t => t?.Contains(filter, StringComparison.CurrentCultureIgnoreCase) == true);
    }

    private bool PassesOverviewFilter(ReferenceModel m) =>
        PassesOverviewFilter(m.DisplayName, m.Make, m.Model, m.UnitType, ProductLines.Manufacturer(m.Make));

    private bool PassesOverviewFilter(ReferenceComponent c) => PassesOverviewFilter(c.DisplayName, c.KindLabel);

    private bool PassesOverviewFilter(ResourceItem r) => PassesOverviewFilter(r.Title, r.FileName, r.SubType, r.Year, r.Description);
}
