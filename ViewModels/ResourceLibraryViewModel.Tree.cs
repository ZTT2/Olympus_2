using System;
using System.Collections.Generic;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Olympus_2.ViewModels;

/// <summary>A category's heading inside an open resource tab of the Library's tree ("REFERENCE MODELS", "DOCUMENTS").</summary>
public sealed record LibraryGroupHeading(string Label);

/// <summary>
/// The Library's tree as one flat list (RES-05, P3): the resource tabs, and under an open one its category headings, manufacturer
/// and product line nodes and entries, in the order they show. One virtualised list draws it, so only the rows in view are
/// built even with every manufacturer open. Rebuilt whenever a tab opens or closes or its rows change.
/// </summary>
public sealed partial class ResourceLibraryViewModel
{
    /// <summary>The rows of the tree in order: <see cref="LibraryCategory"/>, <see cref="LibraryGroupHeading"/>,
    /// <see cref="LibraryBranch"/> and <see cref="LibraryLeaf"/>.</summary>
    [ObservableProperty] private IReadOnlyList<object> _treeRows = Array.Empty<object>();

    private void WatchTree()
    {
        foreach (var category in Categories) category.PropertyChanged += OnCategoryChanged;
        RebuildTreeRows();
    }

    private void OnCategoryChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(LibraryCategory.Groups) or nameof(LibraryCategory.IsExpanded)) RebuildTreeRows();
    }

    private void RebuildTreeRows()
    {
        var rows = new List<object>();
        foreach (var category in Categories)
        {
            rows.Add(category);
            if (!category.IsExpanded) continue;
            foreach (var group in category.Groups)
            {
                rows.Add(new LibraryGroupHeading(group.Label));
                rows.AddRange(group.Rows);
            }
        }
        TreeRows = rows;
    }
}
