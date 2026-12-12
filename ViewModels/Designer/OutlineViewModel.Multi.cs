using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.ViewModels;

/// <summary>
/// Several tests selected in the outline (SUI.09): Shift or Ctrl with a click selects more than one, and the selection bar moves them
/// to a group, duplicates or removes them, or copies them to the test library, each as one edit (one undo step).
/// </summary>
public sealed partial class OutlineViewModel
{
    private List<SuiteTest> _selectedTests = new();

    /// <summary>The selected tests in suite order: the multi-selection, else the one <see cref="SelectedTest"/>, else none.</summary>
    public IReadOnlyList<SuiteTest> SelectedTests =>
        _selectedTests.Count > 0 ? _selectedTests : SelectedTest is { } one ? new[] { one } : Array.Empty<SuiteTest>();

    /// <summary>True when more than one test is selected; the selection bar shows.</summary>
    public bool HasManySelected => _selectedTests.Count > 1;

    /// <summary>"3 tests selected".</summary>
    public string SelectionText => $"{_selectedTests.Count.Plural("test")} selected";

    /// <summary>The group names, for the selection bar's Move To Group box.</summary>
    public ObservableCollection<string> GroupNames { get; } = new();

    /// <summary>The group typed or picked in the selection bar; a new name makes a new group.</summary>
    [ObservableProperty] private string _bulkGroup = string.Empty;

    /// <summary>Sets the multi-selection (the outline view calls it when the list selection changes); tests not in the suite are dropped.</summary>
    public void SetSelectedTests(IEnumerable<SuiteTest> tests)
    {
        var set = new HashSet<SuiteTest>(tests);
        var ordered = _definition.Tests.Where(set.Contains).ToList();
        if (ordered.SequenceEqual(_selectedTests)) return;
        _selectedTests = ordered;
        if (HasManySelected)
        {
            GroupNames.Clear();
            foreach (var g in Groups()) GroupNames.Add(g.Name);
        }
        OnPropertyChanged(nameof(SelectedTests));
        OnPropertyChanged(nameof(HasManySelected));
        OnPropertyChanged(nameof(SelectionText));
    }

    private void ClearMulti()
    {
        _selectedTests = new List<SuiteTest>();
        OnPropertyChanged(nameof(SelectedTests));
        OnPropertyChanged(nameof(HasManySelected));
        OnPropertyChanged(nameof(SelectionText));
    }

    /// <summary>
    /// Moves <paramref name="tests"/> to the end of group <paramref name="group"/> (a new name makes a new last group), keeping their
    /// order. One edit; returns false when nothing would change.
    /// </summary>
    public bool MoveTestsToGroup(IReadOnlyCollection<SuiteTest> tests, string? group)
    {
        if (tests.Count == 0 || string.IsNullOrWhiteSpace(group)) return false;
        var target = NormalizeSection(group.Trim());
        var moving = _definition.Tests.Where(tests.Contains).ToList();
        if (moving.Count == 0) return false;
        var groups = Groups();
        foreach (var g in groups) g.Tests.RemoveAll(moving.Contains);
        var destination = groups.FirstOrDefault(g => g.Name == target);
        if (destination == null) groups.Add(destination = new Group(target));
        destination.Tests.AddRange(moving);
        groups.RemoveAll(g => g.Tests.Count == 0);
        var flat = groups.SelectMany(g => g.Tests).ToList();
        if (flat.SequenceEqual(_definition.Tests) && moving.All(t => t.Section == target)) return false;
        foreach (var t in moving) t.Section = target;
        _definition.Tests.Clear();
        _definition.Tests.AddRange(flat);
        ClearMulti();
        Rebuild();
        SelectedTest = moving[0];
        _changed();
        return true;
    }

    /// <summary>Copies each of <paramref name="tests"/> (with its owned pages) right after the last of them. One edit; returns the copies.</summary>
    public IReadOnlyList<SuiteTest> DuplicateTests(IReadOnlyCollection<SuiteTest> tests)
    {
        var originals = _definition.Tests.Where(tests.Contains).ToList();
        if (originals.Count == 0) return Array.Empty<SuiteTest>();
        var copies = new List<SuiteTest>();
        var at = _definition.Tests.IndexOf(originals[^1]) + 1;
        var shared = PageGuard.SharedPages(_definition);
        foreach (var original in originals)
        {
            var copied = TestPageCopier.Copy(original, PageGuard.OwnedBy(_definition, original.Id).ToList(), _definition, shared);
            var copy = copied.Test;
            copy.Id = SuiteIds.FreeTestId(original.Id, _definition);
            copy.Name = original.Name + " (copy)";
            copy.PreviousIds = null;
            foreach (var page in copied.Pages) page.Test = copy.Id;
            _definition.Tests.Insert(at++, copy);
            _definition.Pages.AddRange(copied.Pages);
            copies.Add(copy);
        }
        ClearMulti();
        if (copies.Any(c => !Matches(c))) Filter = string.Empty;
        else Rebuild();
        SelectedTest = copies[0];
        _changed();
        return copies;
    }

    /// <summary>Removes <paramref name="tests"/> and the pages they own; selects the test after the last one removed. One edit.</summary>
    public bool RemoveTests(IReadOnlyCollection<SuiteTest> tests)
    {
        var removing = _definition.Tests.Where(tests.Contains).ToList();
        if (removing.Count == 0) return false;
        var last = _definition.Tests.IndexOf(removing[^1]);
        var neighbour = _definition.Tests.Skip(last + 1).FirstOrDefault(t => !removing.Contains(t))
                        ?? _definition.Tests.Take(last).LastOrDefault(t => !removing.Contains(t));
        foreach (var test in removing)
        {
            _definition.Tests.Remove(test);
            foreach (var page in PageGuard.OwnedBy(_definition, test.Id)) _definition.Pages.Remove(page);
        }
        ClearMulti();
        Rebuild();
        SelectedTest = neighbour;
        _changed();
        return true;
    }

    /// <summary>The selection bar's Move: moves the selected tests to <see cref="BulkGroup"/>.</summary>
    [RelayCommand]
    private void MoveSelectionToGroup() => MoveTestsToGroup(SelectedTests.ToList(), BulkGroup);

    /// <summary>The selection bar's Duplicate.</summary>
    [RelayCommand]
    private void DuplicateSelection() => DuplicateTests(SelectedTests.ToList());

    /// <summary>The selection bar's Clear: back to one selected test.</summary>
    [RelayCommand]
    private void ClearSelection()
    {
        var keep = SelectedTest;
        ClearMulti();
        SelectedTest = null;
        SelectedTest = keep;
    }
}
