using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>One section of the test designer's outline: its title and the suite tests of it that match the filter.</summary>
public sealed class OutlineSectionViewModel : ObservableObject
{
    /// <summary>Creates the section row for <paramref name="name"/> holding <paramref name="tests"/>.</summary>
    public OutlineSectionViewModel(string name, IEnumerable<SuiteTest> tests, bool isExpanded = true, Action<string, bool>? expandedChanged = null)
    {
        Name = name;
        Tests = new ObservableCollection<SuiteTest>(tests);
        _isExpanded = isExpanded;
        _expandedChanged = expandedChanged;
    }

    private readonly Action<string, bool>? _expandedChanged;
    private bool _isExpanded;
    private bool _isRenaming;
    private string _editName = string.Empty;

    /// <summary>The section title (the Group name on screen); "General" when a suite test has no section.</summary>
    public string Name { get; }

    /// <summary>The number of suite tests of this group shown (those matching the outline filter).</summary>
    public int TestCount => Tests.Count;

    /// <summary>True while the group's tests are listed; view state only, kept by the outline across rebuilds and never saved.</summary>
    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (!SetProperty(ref _isExpanded, value)) return;
            _expandedChanged?.Invoke(Name, value);
        }
    }

    /// <summary>True while the group name is being edited.</summary>
    public bool IsRenaming
    {
        get => _isRenaming;
        set => SetProperty(ref _isRenaming, value);
    }

    /// <summary>The text of the name box while <see cref="IsRenaming"/>.</summary>
    public string EditName
    {
        get => _editName;
        set => SetProperty(ref _editName, value);
    }

    /// <summary>The suite tests of this section that match the outline filter, in suite order.</summary>
    public ObservableCollection<SuiteTest> Tests { get; }
}

/// <summary>One row of the Find Tests table: a suite test with its group, kind and the number of problems it has.</summary>
public sealed class FindTestRow
{
    /// <summary>Creates the row for <paramref name="test"/> with <paramref name="problemCount"/> problems.</summary>
    public FindTestRow(SuiteTest test, string group, int problemCount)
    {
        Test = test;
        Group = group;
        ProblemCount = problemCount;
    }

    /// <summary>The suite test the row stands for.</summary>
    public SuiteTest Test { get; }

    /// <summary>The test name.</summary>
    public string Name => Test.Name;

    /// <summary>The test id.</summary>
    public string Id => Test.Id;

    /// <summary>The name of the group the test is in.</summary>
    public string Group { get; }

    /// <summary>The test kind as a word for the screen ("Numeric", "Checklist", "Informational").</summary>
    public string KindText => OutlineViewModel.KindWord(Test.Kind);

    /// <summary>The number of problems (errors, warnings and notes) that concern this test.</summary>
    public int ProblemCount { get; }

    /// <summary>True when at least one problem concerns this test.</summary>
    public bool HasProblems => ProblemCount > 0;

    /// <summary>True when no problem concerns this test.</summary>
    public bool HasNoProblems => ProblemCount == 0;
}

/// <summary>
/// The outline pane of the test designer: the suite tests of a suite definition grouped by section, with a filter box and
/// the structure edits (add, duplicate, remove, move within or across sections). Every structure edit changes the suite
/// definition in place and then calls the <c>changed</c> action given to the constructor, so the owner can mark the draft as
/// edited. The view calls <see cref="MoveTest"/> for drag and drop and <see cref="MoveSelected"/> for Alt+Up and Alt+Down.
/// </summary>
public sealed partial class OutlineViewModel : ObservableObject
{
    private const string DefaultSection = "General";

    private SuiteDefinition _definition;
    private readonly Action _changed;
    private string _shownKey = string.Empty;

    /// <summary>Creates the outline over <paramref name="definition"/>; <paramref name="changed"/> runs after every structure edit.</summary>
    public OutlineViewModel(SuiteDefinition definition, Action changed)
    {
        _definition = definition;
        _changed = changed;
        AddTestCommand = new RelayCommand(() => AddTest());
        ToggleGroupCommand = new RelayCommand<OutlineSectionViewModel>(g => { if (g != null) ToggleGroup(g); });
        BeginRenameCommand = new RelayCommand<OutlineSectionViewModel>(g => { if (g != null) BeginRename(g); });
        CommitRenameCommand = new RelayCommand<OutlineSectionViewModel>(g => { if (g != null) CommitRename(g); });
        CancelRenameCommand = new RelayCommand<OutlineSectionViewModel>(g => { if (g != null) CancelRename(g); });
        AddGroupCommand = new RelayCommand(() => AddGroup());
        RenameSelectedGroupCommand = new RelayCommand(() => RenameSelectedGroup(), HasSelection);
        Rebuild();
    }

    // Group name -> expanded. View state only: survives Rebuild and Reload, is not saved and is not in the definition.
    private readonly Dictionary<string, bool> _expandedByName = new();

    /// <summary>Expands or collapses a group (the argument is an <see cref="OutlineSectionViewModel"/>).</summary>
    public IRelayCommand<OutlineSectionViewModel> ToggleGroupCommand { get; }

    /// <summary>Starts renaming a group (the argument is an <see cref="OutlineSectionViewModel"/>).</summary>
    public IRelayCommand<OutlineSectionViewModel> BeginRenameCommand { get; }

    /// <summary>Applies the group's <see cref="OutlineSectionViewModel.EditName"/> as its new name.</summary>
    public IRelayCommand<OutlineSectionViewModel> CommitRenameCommand { get; }

    /// <summary>Leaves renaming without changing the name.</summary>
    public IRelayCommand<OutlineSectionViewModel> CancelRenameCommand { get; }

    /// <summary>Adds a new test in a new group ("New group n"); an empty group cannot be stored in a suite definition.</summary>
    public IRelayCommand AddGroupCommand { get; }

    /// <summary>Starts renaming the group of the selected test (the ribbon's Rename Group); disabled while no test is selected.</summary>
    public IRelayCommand RenameSelectedGroupCommand { get; }

    /// <summary>The reason the last rename was refused; empty when none. Cleared by the next rename attempt or edit.</summary>
    [ObservableProperty] private string _renameMessage = string.Empty;

    private bool FilterActive => !string.IsNullOrWhiteSpace(Filter);

    /// <summary>Whether the group <paramref name="name"/> lists its tests; an active filter expands every group shown.</summary>
    private bool IsGroupExpanded(string name) => FilterActive || !_expandedByName.TryGetValue(name, out var open) || open;

    private void OnGroupExpandedChanged(string name, bool expanded) => _expandedByName[name] = expanded;

    /// <summary>The suite tests that are listed now, in order: those of expanded groups only (the keyboard walk and selection neighbours use it).</summary>
    public IReadOnlyList<SuiteTest> VisibleTests => Sections.Where(s => s.IsExpanded).SelectMany(s => s.Tests).ToList();

    /// <summary>Flips <paramref name="group"/> between expanded and collapsed.</summary>
    public void ToggleGroup(OutlineSectionViewModel group) => group.IsExpanded = !group.IsExpanded;

    private OutlineSectionViewModel? GroupOfSelected() =>
        SelectedTest is { } t ? Sections.FirstOrDefault(s => s.Tests.Contains(t)) : null;

    /// <summary>Left key: collapses the group of the selected test. Returns false when nothing is selected or it is already collapsed.</summary>
    public bool CollapseSelectedGroup()
    {
        if (GroupOfSelected() is not { IsExpanded: true } g) return false;
        g.IsExpanded = false;
        return true;
    }

    /// <summary>Right key: expands the group of the selected test. Returns false when nothing is selected or it is already expanded.</summary>
    public bool ExpandSelectedGroup()
    {
        if (GroupOfSelected() is not { IsExpanded: false } g) return false;
        g.IsExpanded = true;
        return true;
    }

    /// <summary>Enter or F2 on a group: starts renaming the group of the selected test. Returns false when nothing is selected.</summary>
    public bool RenameSelectedGroup()
    {
        if (GroupOfSelected() is not { } g) return false;
        BeginRename(g);
        return true;
    }

    /// <summary>Starts renaming <paramref name="group"/> (any other rename in progress is cancelled); the edit box starts with the current name.</summary>
    public void BeginRename(OutlineSectionViewModel group)
    {
        foreach (var s in Sections) s.IsRenaming = false;
        RenameMessage = string.Empty;
        group.EditName = group.Name;
        group.IsRenaming = true;
    }

    /// <summary>Leaves renaming without a change.</summary>
    public void CancelRename(OutlineSectionViewModel group)
    {
        group.IsRenaming = false;
        RenameMessage = string.Empty;
    }

    /// <summary>
    /// Renames the group: sets the section of every suite test of it (also those the filter hides) and calls <c>changed</c> once.
    /// An empty name or a name another group already has is refused with <see cref="RenameMessage"/> and the box stays open
    /// (no merge). The same name just ends renaming. Returns true when the name changed.
    /// </summary>
    public bool CommitRename(OutlineSectionViewModel group)
    {
        var newName = (group.EditName ?? string.Empty).Trim();
        if (newName.Length == 0)
        {
            RenameMessage = "A group needs a name.";
            return false;
        }
        if (newName == group.Name)
        {
            CancelRename(group);
            return false;
        }
        if (Groups().Any(g => g.Name == newName))
        {
            RenameMessage = "A group named \"" + newName + "\" already exists.";
            return false;
        }

        var old = group.Name;
        foreach (var t in _definition.Tests.Where(t => NormalizeSection(t.Section) == old))
            t.Section = newName;
        if (_expandedByName.Remove(old, out var open)) _expandedByName[newName] = open;
        RenameMessage = string.Empty;
        Rebuild();
        _changed();
        return true;
    }

    /// <summary>Adds a new test in a new group named "New group n" (first free n) and selects it. Returns the test.</summary>
    public SuiteTest? AddGroup()
    {
        var names = Groups().Select(g => g.Name).ToHashSet();
        var n = 1;
        while (names.Contains("New group " + n)) n++;
        return AddTest("New group " + n);
    }

    /// <summary>The sections in order of first appearance, holding only the suite tests that match <see cref="Filter"/>; a section with no match is left out.</summary>
    public BulkObservableCollection<OutlineSectionViewModel> Sections { get; } = new();

    /// <summary>The suite test selected in the outline; null when none.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DuplicateCommand))]
    [NotifyCanExecuteChangedFor(nameof(RemoveCommand))]
    [NotifyCanExecuteChangedFor(nameof(RenameSelectedGroupCommand))]
    private SuiteTest? _selectedTest;

    /// <summary>Case-insensitive text the test name or id must contain; empty shows every suite test. Changing it rebuilds <see cref="Sections"/>.</summary>
    [ObservableProperty] private string _filter = string.Empty;

    /// <summary>Adds a new numeric suite test at the end of the selected test's section and selects it.</summary>
    public IRelayCommand AddTestCommand { get; }

    partial void OnFilterChanged(string value) => Rebuild();

    /// <summary>Case-insensitive text the test name, id or group must contain on the Find Tests table; empty lists every suite test. Independent of <see cref="Filter"/>.</summary>
    [ObservableProperty] private string _findFilter = string.Empty;

    partial void OnFindFilterChanged(string value) => RebuildFindRows();

    /// <summary>The flat table of the Find Tests tab: every suite test in suite order whose name, id or group matches <see cref="FindFilter"/>.</summary>
    public BulkObservableCollection<FindTestRow> FindRows { get; } = new();

    /// <summary>The number of suite tests in the whole suite (the filter does not change it).</summary>
    public int TestCount => _definition.Tests.Count;

    /// <summary>True when the suite has no tests at all.</summary>
    public bool HasNoTests => TestCount == 0;

    /// <summary>The number of groups in the whole suite (the filter does not change it).</summary>
    public int GroupCount => Groups().Count;

    /// <summary>"N tests · N groups" for the header of the outline section.</summary>
    public string CountText => TestCount.Plural("test") + " · " + GroupCount.Plural("group")
        + (SuiteMinutes.Estimate(_definition) is { HasEstimate: true } estimate ? " · " + estimate.Text : string.Empty);   // SUI.16

    /// <summary>The number of tests <see cref="FindRows"/> lists, as "N of N tests".</summary>
    public string FindCountText => FindRows.Count + " of " + TestCount.Plural("test");

    /// <summary>True when <see cref="FindRows"/> is empty.</summary>
    public bool HasNoFindRows => FindRows.Count == 0;

    private Dictionary<string, int> _problemCounts = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Sets the problems shown in the Find Tests table's Problems column: the count per test id (problems without a test id are not counted).</summary>
    public void SetProblems(IEnumerable<SuiteProblem> problems)
    {
        _problemCounts = problems.Where(p => p.TestId != null)
            .GroupBy(p => p.TestId!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);
        RebuildFindRows();
    }

    /// <summary>The screen word for a test kind: the kind with a capital first letter ("numeric" gives "Numeric").</summary>
    public static string KindWord(string? kind) =>
        string.IsNullOrWhiteSpace(kind) ? string.Empty : char.ToUpperInvariant(kind[0]) + kind[1..];

    private void RebuildFindRows()
    {
        var text = (FindFilter ?? string.Empty).Trim();
        var rows = new List<FindTestRow>();
        foreach (var group in Groups())
        {
            foreach (var t in group.Tests)
            {
                if (text.Length > 0
                    && !t.Name.Contains(text, StringComparison.OrdinalIgnoreCase)
                    && !t.Id.Contains(text, StringComparison.OrdinalIgnoreCase)
                    && !group.Name.Contains(text, StringComparison.OrdinalIgnoreCase)) continue;
                rows.Add(new FindTestRow(t, group.Name, _problemCounts.TryGetValue(t.Id, out var n) ? n : 0));
            }
        }
        FindRows.ReplaceAll(rows);
        OnPropertyChanged(nameof(TestCount));
        OnPropertyChanged(nameof(GroupCount));
        OnPropertyChanged(nameof(HasNoTests));
        OnPropertyChanged(nameof(CountText));
        OnPropertyChanged(nameof(FindCountText));
        OnPropertyChanged(nameof(HasNoFindRows));
    }

    /// <summary>The sample result of each suite test by id (the chips of the rows); null before the first pass.</summary>
    public IReadOnlyDictionary<string, SampleResult>? Samples { get; private set; }

    private static bool SameSamples(IReadOnlyDictionary<string, SampleResult>? a, IReadOnlyDictionary<string, SampleResult>? b)
    {
        if (a is null || b is null) return a is null && b is null;
        if (a.Count != b.Count) return false;
        foreach (var (id, result) in a)
            if (!b.TryGetValue(id, out var other) || other != result) return false;
        return true;
    }

    /// <summary>The sample result of a suite test, or null when there is none.</summary>
    public SampleResult? SampleOf(string? testId) => testId != null && Samples != null && Samples.TryGetValue(testId, out var r) ? r : null;

    /// <summary>Sets the sample results and tells the view, which redraws the rows' chips (the sections are not rebuilt).</summary>
    public void SetSamples(IReadOnlyDictionary<string, SampleResult>? samples)
    {
        if (SameSamples(Samples, samples)) return;   // nothing changed: the rows (and the scroll, a rename box, a drag) stay as they are
        Samples = samples;
        OnPropertyChanged(nameof(Samples));
    }

    private IReadOnlyDictionary<string, string>? _origins;

    /// <summary>
    /// The origin (a <see cref="ResolvedOrigin"/> value) of a suite test shown in an override layer's scope, so the outline can
    /// tint its row; "base" when no origins were set or the id is not listed.
    /// </summary>
    public string OriginOf(string? testId) =>
        testId != null && _origins != null && _origins.TryGetValue(testId, out var origin) ? origin : ResolvedOrigin.Base;

    /// <summary>
    /// Sets the origin of each suite test by id (from a resolved suite) and redraws the rows tinted by it; null clears the tint
    /// so every row is base again.
    /// </summary>
    public void SetOrigins(IReadOnlyDictionary<string, string>? origins)
    {
        _origins = origins == null ? null : new Dictionary<string, string>(origins, StringComparer.OrdinalIgnoreCase);
        Rebuild();
    }

    /// <summary>
    /// Swaps in a new suite definition (after Undo or Redo) and rebuilds <see cref="Sections"/>; the selection is kept by
    /// test id when that test still exists, otherwise cleared.
    /// </summary>
    public void Reload(SuiteDefinition definition)
    {
        var selectedId = SelectedTest?.Id;
        _definition = definition;
        SelectedTest = selectedId == null ? null : definition.Find(selectedId);
        Rebuild();
    }

    /// <summary>
    /// Rebuilds <see cref="Sections"/> from the current definition and filter (after an outside edit such as a rename), with one
    /// collection change so the pane redraws once. The selection is kept.
    /// </summary>
    public void Rebuild()
    {
        var sections = BuildSections();
        _shownKey = KeyOf(sections);
        Sections.ReplaceAll(sections);
        RebuildFindRows();
    }

    /// <summary>
    /// Rebuilds <see cref="Sections"/> only when what the outline shows (a test's section, id or name, or which tests match the
    /// filter) differs from the last build; the test editor calls it after every edit so titles and section grouping follow a
    /// rename without redrawing the list for an edit that does not change it. Returns true when it rebuilt.
    /// </summary>
    public bool RebuildIfChanged()
    {
        if (KeyOf(BuildSections()) == _shownKey) return false;
        Rebuild();
        return true;
    }

    private List<OutlineSectionViewModel> BuildSections()
    {
        var sections = new List<OutlineSectionViewModel>();
        foreach (var group in Groups())
        {
            var shown = group.Tests.Where(Matches).ToList();
            if (shown.Count > 0) sections.Add(new OutlineSectionViewModel(group.Name, shown, IsGroupExpanded(group.Name), OnGroupExpandedChanged));
        }
        return sections;
    }

    /// <summary>A text that differs whenever a row of the outline would read differently: section, id and name of every shown test.</summary>
    private static string KeyOf(IEnumerable<OutlineSectionViewModel> sections) =>
        string.Join("\n", sections.Select(s => s.Name + "\t" + string.Join("\t", s.Tests.Select(t => t.Id + "\u001f" + t.Name))));

    /// <summary>
    /// Moves the suite test <paramref name="id"/> into <paramref name="section"/> at <paramref name="index"/>, counted among the
    /// tests of that section after the moved test has left it (clamped to the section's size). A section name nobody uses yet
    /// becomes a new last section. The suite tests are rewritten section by section in order of first appearance. Returns false
    /// when the id is unknown or nothing would change; otherwise calls <c>changed</c> once.
    /// </summary>
    public bool MoveTest(string id, string section, int index)
    {
        var test = _definition.Find(id);
        if (test == null) return false;
        var target = NormalizeSection(section);

        var groups = Groups();
        var source = groups.First(g => g.Tests.Contains(test));
        source.Tests.Remove(test);
        var destination = groups.FirstOrDefault(g => g.Name == target);
        if (destination == null)
        {
            destination = new Group(target);
            groups.Add(destination);
        }
        destination.Tests.Insert(Math.Clamp(index, 0, destination.Tests.Count), test);
        groups.RemoveAll(g => g.Tests.Count == 0);

        var flat = groups.SelectMany(g => g.Tests).ToList();
        if (test.Section == target && flat.SequenceEqual(_definition.Tests)) return false;

        test.Section = target;
        _definition.Tests.Clear();
        _definition.Tests.AddRange(flat);
        Rebuild();
        _changed();
        return true;
    }

    /// <summary>
    /// Moves the whole group <paramref name="name"/> with its suite tests to position <paramref name="index"/> among the groups,
    /// counted after the moved group has left (clamped). The order of the tests inside every group is kept. Returns false when the
    /// name is unknown or nothing would change; otherwise calls <c>changed</c> once.
    /// </summary>
    public bool MoveGroup(string name, int index)
    {
        var groups = Groups();
        var group = groups.FirstOrDefault(g => g.Name == name);
        if (group == null) return false;
        groups.Remove(group);
        groups.Insert(Math.Clamp(index, 0, groups.Count), group);

        var flat = groups.SelectMany(g => g.Tests).ToList();
        if (flat.SequenceEqual(_definition.Tests)) return false;

        _definition.Tests.Clear();
        _definition.Tests.AddRange(flat);
        Rebuild();
        _changed();
        return true;
    }

    /// <summary>
    /// Adds a new numeric suite test at the end of <paramref name="section"/> (default: the selected test's section, else
    /// "General") with the next free id ("test" + n) and name ("New test n"), and selects it. A filter that would hide the new
    /// test is cleared.
    /// </summary>
    public SuiteTest? AddTest(string? section = null)
    {
        var target = NormalizeSection(section ?? SelectedTest?.Section);
        var test = SuiteIds.NewNumberedTest(id => _definition.Find(id) != null, target);

        var last = _definition.Tests.FindLastIndex(t => NormalizeSection(t.Section) == target);
        _definition.Tests.Insert(last < 0 ? _definition.Tests.Count : last + 1, test);

        if (!Matches(test)) Filter = string.Empty;
        else Rebuild();
        SelectedTest = test;
        _changed();
        return test;
    }

    /// <summary>
    /// Inserts an independent copy of the selected suite test right after it and selects the copy. The copy gets a free id
    /// (<see cref="SuiteIds.FreeTestId(string?, SuiteDefinition)"/>: the id with 2, 3, ... appended), the name plus " (copy)" and no previous ids. Returns null when nothing is selected.
    /// </summary>
    public SuiteTest? DuplicateSelected()
    {
        if (SelectedTest is not { } original) return null;
        var owned = PageGuard.OwnedBy(_definition, original.Id).ToList();
        var shared = PageGuard.SharedPages(_definition);
        var copied = TestPageCopier.Copy(original, owned, _definition, shared);
        var copy = copied.Test;
        copy.Id = SuiteIds.FreeTestId(original.Id, _definition);
        copy.Name = original.Name + " (copy)";
        copy.PreviousIds = null;
        foreach (var page in copied.Pages) page.Test = copy.Id;

        var at = _definition.Tests.IndexOf(original);
        _definition.Tests.Insert(at < 0 ? _definition.Tests.Count : at + 1, copy);
        _definition.Pages.AddRange(copied.Pages);

        if (!Matches(copy)) Filter = string.Empty;
        else Rebuild();
        SelectedTest = copy;
        _changed();
        return copy;
    }

    /// <summary>
    /// Removes the selected suite test and selects its neighbour (the next one shown, else the previous one, else none).
    /// This is the structure edit only; asking about stored results is up to the owner. Returns false when nothing is selected.
    /// </summary>
    public bool RemoveSelected()
    {
        if (SelectedTest is not { } test) return false;
        var visible = VisibleTests.ToList();
        var order = visible.Contains(test) ? visible : _definition.Tests;
        var pos = order.IndexOf(test);
        var neighbour = pos < 0 ? null : pos + 1 < order.Count ? order[pos + 1] : pos > 0 ? order[pos - 1] : null;

        if (!_definition.Tests.Remove(test)) return false;
        foreach (var page in PageGuard.OwnedBy(_definition, test.Id)) _definition.Pages.Remove(page);
        Rebuild();
        SelectedTest = neighbour;
        _changed();
        return true;
    }

    /// <summary>
    /// Moves the selected suite test one place up (<paramref name="delta"/> below zero) or down within its section. At the top of
    /// a section it goes to the end of the previous section, at the bottom to the start of the next one. Returns false at the very
    /// top or bottom of the suite, or when nothing is selected.
    /// </summary>
    public bool MoveSelected(int delta)
    {
        if (SelectedTest is not { } test || delta == 0) return false;
        var groups = Groups();
        var gi = groups.FindIndex(g => g.Tests.Contains(test));
        if (gi < 0) return false;
        var pi = groups[gi].Tests.IndexOf(test);

        // Collapsed groups are stepped over: the test crosses them into the next expanded group.
        if (delta < 0)
        {
            if (pi > 0) return MoveTest(test.Id, groups[gi].Name, pi - 1);
            var prev = groups.FindLastIndex(gi - 1 < 0 ? 0 : gi - 1, g => IsGroupExpanded(g.Name));
            return gi > 0 && prev >= 0 && prev < gi && MoveTest(test.Id, groups[prev].Name, groups[prev].Tests.Count);
        }
        if (pi < groups[gi].Tests.Count - 1) return MoveTest(test.Id, groups[gi].Name, pi + 1);
        var next = groups.FindIndex(gi + 1 > groups.Count ? groups.Count : gi + 1, g => IsGroupExpanded(g.Name));
        return next > gi && MoveTest(test.Id, groups[next].Name, 0);
    }

    private bool HasSelection() => SelectedTest != null;

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void Duplicate() => DuplicateSelected();

    /// <summary>
    /// Raised by the Remove button instead of removing, so the owner can ask about stored results first; it then calls
    /// <see cref="RemoveSelected"/> itself. Without a subscriber the Remove button removes straight away.
    /// </summary>
    public event EventHandler? RemoveRequested;

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void Remove()
    {
        if (RemoveRequested is { } requested) requested(this, EventArgs.Empty);
        else RemoveSelected();
    }

    private sealed class Group
    {
        public Group(string name) => Name = name;
        public string Name { get; }
        public List<SuiteTest> Tests { get; } = new();
    }

    private static string NormalizeSection(string? section) =>
        string.IsNullOrWhiteSpace(section) ? DefaultSection : section;

    /// <summary>The suite tests of the current definition grouped by section, sections in order of first appearance.</summary>
    private List<Group> Groups()
    {
        var groups = new List<Group>();
        foreach (var t in _definition.Tests)
        {
            var name = NormalizeSection(t.Section);
            var group = groups.FirstOrDefault(g => g.Name == name);
            if (group == null) groups.Add(group = new Group(name));
            group.Tests.Add(t);
        }
        return groups;
    }

    private bool Matches(SuiteTest test)
    {
        var text = (Filter ?? string.Empty).Trim();
        if (text.Length == 0) return true;
        return test.Name.Contains(text, StringComparison.OrdinalIgnoreCase)
            || test.Id.Contains(text, StringComparison.OrdinalIgnoreCase);
    }
}
