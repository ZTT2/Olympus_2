using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Testing;

namespace Olympus_2.ViewModels;

/// <summary>
/// The section tabs of the Tests tab: one tab per section of the test protocol or suite (after the Data Entry tab, see
/// TestSessionEditorViewModel.Tabs.cs), so the physicist works on one section at a time, plus the "Go to test" drop-down of the
/// tests in that section. A suite with one section and no input pages shows no tab strip and lists every test, as before.
/// </summary>
public partial class TestSessionEditorViewModel
{
    /// <summary>The groups in suite order; empty until the first summary update.</summary>
    public BulkObservableCollection<TestGroupViewModel> TestGroups { get; } = new();

    /// <summary>True when the suite has more than one section: the tab strip then shows the section tabs.</summary>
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
        RefreshGroupSelection();
        JumpTarget = null;
    }

    /// <summary>A section tab was clicked: shows its tests (in the Tabs layout this leaves the Data Entry tab).</summary>
    internal void SelectGroup(TestGroupViewModel group)
    {
        SelectedGroup = group;
        IsDataEntrySelected = false;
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
        TestGroups.ReplaceAll(Tests.GroupBy(t => t.Definition.Section ?? string.Empty)
            .Select(section => new TestGroupViewModel(this, string.IsNullOrWhiteSpace(section.Key) ? "Tests" : section.Key, section.ToList())).ToList());
        OnPropertyChanged(nameof(HasGroupTabs));
        OnPropertyChanged(nameof(ShowTabStrip));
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
    /// on the first group and does not jump to another group for the cursor; on the Data Entry tab no card is shown, so none.
    /// </summary>
    public ReadingViewModel? FirstEmptyShownReading() => !ShowSectionPane ? null :
        VisibleTests.Where(t => t.Status != TestStatus.NotPerformed).SelectMany(t => t.Inputs).Where(i => i.NeedsReading)
            .Select(i => i.FirstEmptyReading()).FirstOrDefault(r => r is not null);

    /// <summary>The group a test card belongs to.</summary>
    internal TestGroupViewModel? GroupOf(TestEntryViewModel entry) => TestGroups.FirstOrDefault(g => g.Tests.Contains(entry));

    /// <summary>Shows the section tab of a test (when it is not the one shown); true when the tab changed.</summary>
    internal bool SelectGroupOf(TestEntryViewModel entry)
    {
        var changed = !ShowSectionPane;
        IsDataEntrySelected = false;
        if (!HasGroupTabs || GroupOf(entry) is not { } group || ReferenceEquals(group, SelectedGroup)) return changed;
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

    /// <summary>"3 / 8": tests with a result (or Not performed) out of the group's tests that apply to the unit; "N/A" when none does (Q11).</summary>
    public string ProgressText
    {
        get
        {
            var applying = Tests.Where(t => !t.IsFeatureMissing).ToList();
            return applying.Count == 0 && Tests.Count > 0 ? "N/A"
                : string.Create(CultureInfo.CurrentCulture, $"{applying.Count(t => t.Status != TestStatus.Incomplete)} / {applying.Count}");
        }
    }

    public bool HasFail => Tests.Any(t => t.Status == TestStatus.Fail);
    public bool IsDone => Tests.All(t => t.Status != TestStatus.Incomplete);

    [RelayCommand]
    private void Select() => _owner.SelectGroup(this);

    internal void Refresh()
    {
        OnPropertyChanged(nameof(ProgressText));
        OnPropertyChanged(nameof(HasFail));
        OnPropertyChanged(nameof(IsDone));
    }
}
