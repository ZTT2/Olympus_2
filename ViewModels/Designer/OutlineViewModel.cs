using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.ViewModels;

/// <summary>One section of the test designer's outline: its title and the suite tests of it that match the filter.</summary>
public sealed class OutlineSectionViewModel : ObservableObject
{
    /// <summary>Creates the section row for <paramref name="name"/> holding <paramref name="tests"/>.</summary>
    public OutlineSectionViewModel(string name, IEnumerable<SuiteTest> tests)
    {
        Name = name;
        Tests = new ObservableCollection<SuiteTest>(tests);
    }

    /// <summary>The section title; "General" when a suite test has no section.</summary>
    public string Name { get; }

    /// <summary>The suite tests of this section that match the outline filter, in suite order.</summary>
    public ObservableCollection<SuiteTest> Tests { get; }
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
    private const int MaxIdLength = 40;

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private SuiteDefinition _definition;
    private readonly Action _changed;
    private string _shownKey = string.Empty;

    /// <summary>Creates the outline over <paramref name="definition"/>; <paramref name="changed"/> runs after every structure edit.</summary>
    public OutlineViewModel(SuiteDefinition definition, Action changed)
    {
        _definition = definition;
        _changed = changed;
        AddTestCommand = new RelayCommand(() => AddTest());
        Rebuild();
    }

    /// <summary>The sections in order of first appearance, holding only the suite tests that match <see cref="Filter"/>; a section with no match is left out.</summary>
    public BulkObservableCollection<OutlineSectionViewModel> Sections { get; } = new();

    /// <summary>The suite test selected in the outline; null when none.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DuplicateCommand))]
    [NotifyCanExecuteChangedFor(nameof(RemoveCommand))]
    private SuiteTest? _selectedTest;

    /// <summary>Case-insensitive text the test name or id must contain; empty shows every suite test. Changing it rebuilds <see cref="Sections"/>.</summary>
    [ObservableProperty] private string _filter = string.Empty;

    /// <summary>Adds a new numeric suite test at the end of the selected test's section and selects it.</summary>
    public IRelayCommand AddTestCommand { get; }

    partial void OnFilterChanged(string value) => Rebuild();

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
            if (shown.Count > 0) sections.Add(new OutlineSectionViewModel(group.Name, shown));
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
    /// Adds a new numeric suite test at the end of <paramref name="section"/> (default: the selected test's section, else
    /// "General") with the next free id ("test" + n) and name ("New test n"), and selects it. A filter that would hide the new
    /// test is cleared.
    /// </summary>
    public SuiteTest? AddTest(string? section = null)
    {
        var n = 1;
        while (_definition.Find("test" + n) != null) n++;
        var target = NormalizeSection(section ?? SelectedTest?.Section);
        var test = new SuiteTest { Id = "test" + n, Name = "New test " + n, Section = target };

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
    /// ("&lt;id&gt;Copy", "&lt;id&gt;Copy2", ...), the name plus " (copy)" and no previous ids. Returns null when nothing is selected.
    /// </summary>
    public SuiteTest? DuplicateSelected()
    {
        if (SelectedTest is not { } original) return null;
        var copy = JsonSerializer.Deserialize<SuiteTest>(JsonSerializer.Serialize(original, Json), Json) ?? new SuiteTest();
        copy.Id = FreeCopyId(original.Id);
        copy.Name = original.Name + " (copy)";
        copy.PreviousIds = null;

        var at = _definition.Tests.IndexOf(original);
        _definition.Tests.Insert(at < 0 ? _definition.Tests.Count : at + 1, copy);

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
        var visible = Sections.SelectMany(s => s.Tests).ToList();
        var order = visible.Contains(test) ? visible : _definition.Tests;
        var pos = order.IndexOf(test);
        var neighbour = pos < 0 ? null : pos + 1 < order.Count ? order[pos + 1] : pos > 0 ? order[pos - 1] : null;

        if (!_definition.Tests.Remove(test)) return false;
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

        if (delta < 0)
        {
            if (pi > 0) return MoveTest(test.Id, groups[gi].Name, pi - 1);
            return gi > 0 && MoveTest(test.Id, groups[gi - 1].Name, groups[gi - 1].Tests.Count);
        }
        if (pi < groups[gi].Tests.Count - 1) return MoveTest(test.Id, groups[gi].Name, pi + 1);
        return gi < groups.Count - 1 && MoveTest(test.Id, groups[gi + 1].Name, 0);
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

    /// <summary>A free id for a copy of <paramref name="id"/>: letters and digits only, starting with a lower-case letter, at most 40 characters.</summary>
    private string FreeCopyId(string id)
    {
        var clean = new string((id ?? string.Empty).Where(c => c < 128 && char.IsLetterOrDigit(c)).ToArray());
        if (clean.Length == 0) clean = "test";
        else if (!char.IsAsciiLetterLower(clean[0]))
            clean = char.IsAsciiLetterUpper(clean[0]) ? char.ToLowerInvariant(clean[0]) + clean[1..] : "test" + clean;

        for (var n = 1; ; n++)
        {
            var suffix = n == 1 ? "Copy" : "Copy" + n;
            var stem = clean.Length + suffix.Length > MaxIdLength ? clean[..(MaxIdLength - suffix.Length)] : clean;
            var candidate = stem + suffix;
            if (_definition.Find(candidate) == null) return candidate;
        }
    }
}
