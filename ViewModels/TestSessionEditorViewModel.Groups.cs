using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Testing;

namespace Olympus_2.ViewModels;

/// <summary>
/// The group tabs of the Tests tab: one tab per group (the section of the test protocol or suite), so the physicist works
/// on one group at a time, plus the "Go to test" drop-down of the tests in that group. A suite with one group shows no
/// group tabs and lists every test, as before.
/// </summary>
public partial class TestSessionEditorViewModel
{
    /// <summary>The groups in suite order; empty until the first summary update.</summary>
    public ObservableCollection<TestGroupViewModel> TestGroups { get; } = new();

    /// <summary>True when the suite has more than one group: the Tests tab then shows the group tabs.</summary>
    public bool HasGroupTabs => TestGroups.Count > 1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(VisibleTests), nameof(GroupJumpPlaceholder))]
    private TestGroupViewModel? _selectedGroup;

    /// <summary>The test cards shown on the Tests tab: the selected group's tests, or every test without group tabs.</summary>
    public IReadOnlyList<TestEntryViewModel> VisibleTests => HasGroupTabs && SelectedGroup is { } group ? group.Tests : Tests;

    /// <summary>The "Go to test" drop-down's choice; picking a test scrolls to its card, then the drop-down clears.</summary>
    [ObservableProperty] private TestEntryViewModel? _jumpTarget;

    public string GroupJumpPlaceholder => $"Go to a test in {SelectedGroup?.Name ?? "this list"}…";

    partial void OnSelectedGroupChanged(TestGroupViewModel? value)
    {
        foreach (var group in TestGroups) group.IsSelected = ReferenceEquals(group, value);
        JumpTarget = null;
    }

    partial void OnJumpTargetChanged(TestEntryViewModel? value)
    {
        if (value is null) return;
        ShowTest(value.Index);
        JumpTarget = null;
    }

    /// <summary>Makes the groups from the tests' sections (in the order the sections first appear) and selects the first.</summary>
    private void BuildGroups()
    {
        TestGroups.Clear();
        foreach (var section in Tests.GroupBy(t => t.Definition.Section ?? string.Empty))
            TestGroups.Add(new TestGroupViewModel(this, string.IsNullOrWhiteSpace(section.Key) ? "Tests" : section.Key, section.ToList()));
        OnPropertyChanged(nameof(HasGroupTabs));
        SelectedGroup = TestGroups.FirstOrDefault();
        OnPropertyChanged(nameof(VisibleTests));
    }

    /// <summary>Called from <see cref="UpdateSummary"/>: builds the groups once, then refreshes each group's progress.</summary>
    private void RefreshGroups()
    {
        if (TestGroups.Count == 0 && Tests.Count > 0) BuildGroups();
        foreach (var group in TestGroups) group.Refresh();
    }

    /// <summary>
    /// Where the cursor starts when the dialog opens: the first reading still to enter among the cards shown. The dialog opens
    /// on the first group and does not jump to another group for the cursor.
    /// </summary>
    public ReadingViewModel? FirstEmptyShownReading() =>
        VisibleTests.Where(t => t.Status != TestStatus.NotPerformed).SelectMany(t => t.Inputs).Where(i => i.NeedsReading)
            .Select(i => i.FirstEmptyReading()).FirstOrDefault(r => r is not null);

    /// <summary>The group a test card belongs to.</summary>
    internal TestGroupViewModel? GroupOf(TestEntryViewModel entry) => TestGroups.FirstOrDefault(g => g.Tests.Contains(entry));

    /// <summary>Shows the group of a test (when it is not the selected one); true when the group changed.</summary>
    internal bool SelectGroupOf(TestEntryViewModel entry)
    {
        if (!HasGroupTabs || GroupOf(entry) is not { } group || ReferenceEquals(group, SelectedGroup)) return false;
        SelectedGroup = group;
        return true;
    }
}

public partial class TestEntryViewModel
{
    /// <summary>The group heading above the first card of a group; the group tabs name the group instead.</summary>
    public bool ShowSectionHeader => IsFirstInSection && !_owner.HasGroupTabs;

    /// <summary>True once the physicist asked for the notes box (Add Note); a test with notes always shows it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowNotes), nameof(ShowAddNote))]
    private bool _notesOpen;

    public bool ShowNotes => NotesOpen || !string.IsNullOrWhiteSpace(Notes);
    public bool ShowAddNote => !ShowNotes && !IsReadOnly;

    [RelayCommand]
    private void AddNote() => NotesOpen = true;
}

/// <summary>One group tab of the testing dialog: its name, its tests and how far they are.</summary>
public sealed partial class TestGroupViewModel : ObservableObject
{
    private readonly TestSessionEditorViewModel _owner;

    public TestGroupViewModel(TestSessionEditorViewModel owner, string name, IReadOnlyList<TestEntryViewModel> tests)
    {
        _owner = owner;
        Name = name;
        Tests = tests;
    }

    public string Name { get; }
    public IReadOnlyList<TestEntryViewModel> Tests { get; }

    [ObservableProperty] private bool _isSelected;

    /// <summary>"3 / 8": tests with a result (or Not performed) out of the group's tests.</summary>
    public string ProgressText =>
        string.Create(CultureInfo.CurrentCulture, $"{Tests.Count(t => t.Status != TestStatus.Incomplete)} / {Tests.Count}");

    public bool HasFail => Tests.Any(t => t.Status == TestStatus.Fail);
    public bool IsDone => Tests.All(t => t.Status != TestStatus.Incomplete);

    [RelayCommand]
    private void Select() => _owner.SelectedGroup = this;

    internal void Refresh()
    {
        OnPropertyChanged(nameof(ProgressText));
        OnPropertyChanged(nameof(HasFail));
        OnPropertyChanged(nameof(IsDone));
    }
}
