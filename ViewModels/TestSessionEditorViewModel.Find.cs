using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Olympus_2.ViewModels;

/// <summary>One hit of Find a reading (Q6): the input, and where it lives as "Section › Field".</summary>
public sealed record ReadingFindResult(TestInputViewModel Input, string Path)
{
    public override string ToString() => Path;
}

/// <summary>Find a reading in the testing dialog (Q6, Ctrl+F): type part of a test or field name, Enter jumps to the reading.</summary>
public partial class TestSessionEditorViewModel
{
    /// <summary>Most results listed under the find box; the count still says how many matched.</summary>
    public const int MaxFindRows = 8;

    /// <summary>True while the find box is open.</summary>
    [ObservableProperty] private bool _isFindOpen;

    /// <summary>What is typed in the find box: words, each of which must appear in the section, test or field name.</summary>
    [ObservableProperty] private string _findText = "";

    /// <summary>The result Enter jumps to (Up and Down move it).</summary>
    [ObservableProperty] private ReadingFindResult? _selectedFindResult;

    private IReadOnlyList<ReadingFindResult> _allFindResults = Array.Empty<ReadingFindResult>();

    /// <summary>The first <see cref="MaxFindRows"/> results.</summary>
    public ObservableCollection<ReadingFindResult> FindResults { get; } = new();

    /// <summary>"3 matches", "No match", or empty while nothing is typed.</summary>
    public string FindCountText => string.IsNullOrWhiteSpace(FindText)
        ? ""
        : _allFindResults.Count == 0 ? "No match" : _allFindResults.Count == 1 ? "1 match" : $"{_allFindResults.Count} matches";

    /// <summary>Raised when the find box opens, so the view puts the cursor in it.</summary>
    public event Action? FindFocusRequested;

    partial void OnFindTextChanged(string value)
    {
        _allFindResults = Find(Tests, value);
        FindResults.Clear();
        foreach (var result in _allFindResults.Take(MaxFindRows)) FindResults.Add(result);
        SelectedFindResult = FindResults.FirstOrDefault();
        OnPropertyChanged(nameof(FindCountText));
    }

    /// <summary>
    /// The inputs whose "section test field" text holds every word of <paramref name="text"/> (case does not matter), in test order.
    /// Tests marked Not performed are listed too: a physicist may look for one to un-mark it. Empty text finds nothing.
    /// </summary>
    internal static IReadOnlyList<ReadingFindResult> Find(IEnumerable<TestEntryViewModel> tests, string? text)
    {
        var words = (text ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (words.Length == 0) return Array.Empty<ReadingFindResult>();
        var results = new List<ReadingFindResult>();
        foreach (var test in tests)
        {
            var section = test.Definition.Section ?? "";
            var path = $"{(section.Length == 0 ? "Tests" : section)} › {test.Name}";
            foreach (var input in test.Inputs)
            {
                var label = test.Inputs.Count > 1 ? input.Label : "";
                var shown = label.Length > 0 ? $"{path} › {label}" : path;
                var haystack = $"{section} {test.Name} {input.Label} {input.Unit}";
                if (words.All(w => haystack.Contains(w, StringComparison.OrdinalIgnoreCase)))
                    results.Add(new ReadingFindResult(input, shown));
            }
        }

        return results;
    }

    /// <summary>Opens the find box (Ctrl+F) and puts the cursor in it.</summary>
    [RelayCommand]
    private void OpenFind()
    {
        IsFindOpen = true;
        FindFocusRequested?.Invoke();
    }

    /// <summary>Closes the find box and clears it.</summary>
    [RelayCommand]
    private void CloseFind()
    {
        IsFindOpen = false;
        FindText = "";
    }

    /// <summary>Jumps to a result: its section, and the cursor in its first reading.</summary>
    [RelayCommand]
    private void JumpToFound(ReadingFindResult? result)
    {
        result ??= SelectedFindResult;
        if (result is null) return;
        FocusReading(result.Input.Readings[0]);
        // The find box stays open (with its text), so Enter again goes on; Esc closes it.
    }

    /// <summary>Moves the selected result down (1) or up (-1), round the list's ends.</summary>
    internal void MoveFindSelection(int step)
    {
        if (FindResults.Count == 0) return;
        var index = SelectedFindResult is null ? -1 : FindResults.IndexOf(SelectedFindResult);
        SelectedFindResult = FindResults[(index + step + FindResults.Count) % FindResults.Count];
    }
}
