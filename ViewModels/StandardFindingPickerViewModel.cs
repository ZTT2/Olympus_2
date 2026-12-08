using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Testing;

namespace Olympus_2.ViewModels;

/// <summary>One row of the Insert Standard Finding picker: the entry, whether it matches (listed first) and the badge then shown.</summary>
public sealed record StandardFindingRow(StandardFinding Entry, bool IsMatch, string MatchLabel)
{
    public string Title => Entry.Title;

    /// <summary>The text the entry inserts, as the row's second line and tooltip.</summary>
    public string Preview => StandardFindings.TextOf(Entry);
}

/// <summary>
/// The Insert Standard Finding picker (glossary: standard finding) of a failed test's card and of the session notes: the practice's
/// active standard findings for the unit's modality, those that match first, filtered by the typed text; picking one hands it to
/// <c>insert</c>, which appends its text to the notes. The entries are read when the picker opens (<see cref="Refresh"/>), not before.
/// No reference to its owner (D52): values and delegates through the constructor.
/// </summary>
public sealed partial class StandardFindingPickerViewModel : ObservableObject
{
    private readonly Func<IReadOnlyList<StandardFinding>> _entries;
    private readonly string? _modality;
    private readonly Func<StandardFinding, bool> _matches;
    private readonly Action<StandardFinding> _insert;
    private readonly string _matchLabel;
    private List<(StandardFinding Entry, bool Matches)> _all = [];

    public StandardFindingPickerViewModel(Func<IReadOnlyList<StandardFinding>> entries, string? modality,
        Func<StandardFinding, bool> matches, Action<StandardFinding> insert, string matchLabel = "This test")
    {
        _entries = entries;
        _modality = modality;
        _matches = matches;
        _insert = insert;
        _matchLabel = matchLabel;
    }

    public BulkObservableCollection<StandardFindingRow> Rows { get; } = new();

    [ObservableProperty] private string? _filter;

    partial void OnFilterChanged(string? value) => Apply();

    /// <summary>No standard finding at all for this modality.</summary>
    public bool HasNone => _all.Count == 0;

    /// <summary>There are entries, but the filter hides every one.</summary>
    public bool NoMatches => _all.Count > 0 && Rows.Count == 0;

    /// <summary>Raised after an entry was inserted, so the view closes the picker.</summary>
    public event EventHandler? Inserted;

    /// <summary>Reads the entries again and orders them (matching ones first); called when the picker opens.</summary>
    public void Refresh()
    {
        _all = StandardFindings.Ordered(_entries(), _modality, _matches);
        Apply();
    }

    private void Apply()
    {
        var text = Filter?.Trim();
        Rows.ReplaceAll(_all
            .Where(x => string.IsNullOrEmpty(text) || x.Entry.Title.ContainsText(text) || x.Entry.Finding.ContainsText(text)
                        || x.Entry.Recommendation.ContainsText(text))
            .Select(x => new StandardFindingRow(x.Entry, x.Matches, _matchLabel)));
        OnPropertyChanged(nameof(HasNone));
        OnPropertyChanged(nameof(NoMatches));
    }

    [RelayCommand]
    private void Insert(StandardFindingRow? row)
    {
        if (row is null) return;
        _insert(row.Entry);
        Filter = null;
        Inserted?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void ClearFilter() => Filter = null;
}
