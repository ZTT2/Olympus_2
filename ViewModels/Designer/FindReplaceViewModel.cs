using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Testing.Suites;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>One draft Find And Replace searches: the suite's name, the draft's suite version and its definition (the open one in memory).</summary>
/// <param name="SuiteName">The suite's name.</param>
/// <param name="VersionId">The draft's suite version id.</param>
/// <param name="Definition">The definition to search and change.</param>
/// <param name="IsOpen">True for the draft open in the editor: it is changed in memory and saved by its own autosave.</param>
public sealed record FindReplaceDraft(string SuiteName, int VersionId, SuiteDefinition Definition, bool IsOpen);

/// <summary>One match row: where the text is, the field's text, and whether Replace Selected changes it.</summary>
public sealed partial class FindReplaceRow : ObservableObject
{
    internal FindReplaceRow(FindReplaceDraft draft, SuiteFindHit hit)
    {
        Draft = draft;
        Hit = hit;
    }

    internal FindReplaceDraft Draft { get; }
    internal SuiteFindHit Hit { get; }

    /// <summary>The suite's name.</summary>
    public string SuiteName => Draft.SuiteName;

    /// <summary>Where in the suite.</summary>
    public string Where => Hit.Where;

    /// <summary>The field's text now (one line).</summary>
    public string Text => Hit.Text.ReplaceLineEndings(" ");

    /// <summary>True when Replace Selected changes this field.</summary>
    [ObservableProperty] private bool _isChecked = true;
}

/// <summary>
/// The Find And Replace dialog of the Test Suites page (SUI.08): finds a text in every suite draft (formulas, limits, labels, units,
/// criteria, walkthrough text) and replaces it in the matches the administrator keeps ticked. The open draft is changed in memory as one
/// Undo step; the other drafts are saved at once. Published and retired versions never change.
/// </summary>
public sealed partial class FindReplaceViewModel : ViewModelBase
{
    private readonly DialogManager? _dialog;
    private readonly IReadOnlyList<FindReplaceDraft> _drafts;
    private readonly Action<FindReplaceDraft> _openChanged;
    private readonly Func<FindReplaceDraft, string?> _saveDraft;

    /// <summary>Creates the dialog.</summary>
    /// <param name="dialog">The page's dialog manager (null in a test).</param>
    /// <param name="drafts">The drafts to search.</param>
    /// <param name="openChanged">Called after the open draft's definition was changed, so its editor marks it edited and rebuilds.</param>
    /// <param name="saveDraft">Saves another draft; returns an error message or null.</param>
    public FindReplaceViewModel(DialogManager? dialog, IReadOnlyList<FindReplaceDraft> drafts, Action<FindReplaceDraft> openChanged,
        Func<FindReplaceDraft, string?> saveDraft)
    {
        _dialog = dialog;
        _drafts = drafts;
        _openChanged = openChanged;
        _saveDraft = saveDraft;
    }

    /// <summary>The window title.</summary>
    public string Title => "Find And Replace In Drafts";

    /// <summary>The text to find.</summary>
    [ObservableProperty] private string _findText = string.Empty;

    /// <summary>The text to put in its place.</summary>
    [ObservableProperty] private string _replaceText = string.Empty;

    /// <summary>Match case.</summary>
    [ObservableProperty] private bool _matchCase;

    /// <summary>Whole words only.</summary>
    [ObservableProperty] private bool _wholeWord;

    /// <summary>The result line ("12 matches in 3 drafts", "Replaced 4 in 2 drafts").</summary>
    [ObservableProperty] private string _message = string.Empty;

    /// <summary>The matches.</summary>
    public ObservableCollection<FindReplaceRow> Rows { get; } = new();

    /// <summary>"3 drafts searched" for the hint under the boxes.</summary>
    public string ScopeText => _drafts.Count == 0 ? "There are no drafts to search. Make a draft of a suite first." : $"Searches the {_drafts.Count.Plural("draft")}; published versions never change.";

    private SuiteFindQuery Query => new(FindText, MatchCase, WholeWord);

    partial void OnFindTextChanged(string value) => Search();
    partial void OnMatchCaseChanged(bool value) => Search();
    partial void OnWholeWordChanged(bool value) => Search();

    /// <summary>Finds the text again in every draft.</summary>
    [RelayCommand]
    public void Search()
    {
        Rows.Clear();
        if (string.IsNullOrEmpty(FindText))
        {
            Message = string.Empty;
            ReplaceSelectedCommand.NotifyCanExecuteChanged();
            return;
        }
        foreach (var draft in _drafts)
        foreach (var hit in SuiteFindReplace.Find(draft.Definition, Query))
            Rows.Add(new FindReplaceRow(draft, hit));
        var drafts = Rows.Select(r => r.Draft.VersionId).Distinct().Count();
        var matches = Rows.Sum(r => r.Hit.Count);
        Message = matches == 0 ? "No matches." : $"{matches.Plural("match", "matches")} in {Rows.Count.Plural("field")} of {drafts.Plural("draft")}.";
        ReplaceSelectedCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Ticks every match.</summary>
    [RelayCommand]
    private void TickAll()
    {
        foreach (var row in Rows) row.IsChecked = true;
    }

    /// <summary>Clears every tick.</summary>
    [RelayCommand]
    private void ClearTicks()
    {
        foreach (var row in Rows) row.IsChecked = false;
    }

    private bool CanReplaceSelected() => Rows.Count > 0;

    /// <summary>Replace Selected: the ticked fields, per draft; the open draft as one Undo step, the others saved at once.</summary>
    [RelayCommand(CanExecute = nameof(CanReplaceSelected))]
    public void ReplaceSelected()
    {
        var replaced = 0;
        var changedDrafts = 0;
        var errors = new List<string>();
        foreach (var group in Rows.Where(r => r.IsChecked).GroupBy(r => r.Draft))
        {
            var count = SuiteFindReplace.Replace(group.Select(r => r.Hit), Query, ReplaceText);
            if (count == 0) continue;
            if (group.Key.IsOpen) _openChanged(group.Key);
            else if (_saveDraft(group.Key) is { } error)
            {
                errors.Add($"{group.Key.SuiteName}: {error}");
                continue;
            }
            replaced += count;
            changedDrafts++;
        }
        Search();
        Message = (replaced == 0 ? "Nothing was replaced." : $"Replaced {replaced.Plural("match", "matches")} in {changedDrafts.Plural("draft")}.")
                  + (errors.Count > 0 ? " " + string.Join(" ", errors) : string.Empty);
    }

    /// <summary>Closes the dialog.</summary>
    [RelayCommand]
    private void Close() => _dialog?.Close(this, new CloseDialogOptions { Success = true });
}
