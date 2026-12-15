using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.Input;

namespace Olympus_2.ViewModels;

// Undo and Redo in the testing dialog (item 28): Ctrl+Z, Ctrl+Y and Ctrl+Shift+Z, and the Undo and Redo buttons. The steps are
// kept by TestEditHistory; this part only says which values are tracked.
public partial class TestSessionEditorViewModel
{
    /// <summary>What was entered, step by step, for Undo and Redo.</summary>
    internal TestEditHistory History { get; } = new();

    /// <summary>Each input page's content as last seen, so a change of the page becomes one step (before → after).</summary>
    private readonly Dictionary<InputPageViewModel, Dictionary<string, string?>> _pageContent = new();

    /// <summary>Starts tracking once the dialog's values are loaded: what it opened with is not a step.</summary>
    private void InitEditHistory()
    {
        InitUncertainty();
        if (IsReadOnly) return;
        History.Track(this, nameof(SessionNotes), nameof(Physicist), nameof(TestDateText), nameof(TestType), nameof(AmendmentReason));
        TestEditHistory.ForEach(Tests, entry =>
        {
            History.Track(entry, nameof(TestEntryViewModel.Notes), nameof(TestEntryViewModel.NotPerformed));
            TestEditHistory.ForEach(entry.Inputs, input =>
            {
                History.Track(input, nameof(TestInputViewModel.Target));
                TestEditHistory.ForEach(input.Readings, reading => History.Track(reading, nameof(ReadingViewModel.Value)));
            });
        });
        TestEditHistory.ForEach(InputPages, TrackPage);
        History.Changed += () =>
        {
            UndoCommand.NotifyCanExecuteChanged();
            RedoCommand.NotifyCanExecuteChanged();
        };
    }

    private void TrackPage(InputPageViewModel page)
    {
        _pageContent[page] = page.ToKeys();
        page.SessionUndo = () => Undo();   // Ctrl+Z in a page cell takes back the session's last step, as anywhere in the dialog
        page.Changed += () =>
        {
            var before = _pageContent[page];
            var after = page.ToKeys();
            _pageContent[page] = after;
            if (History.IsApplying || SameContent(before, after)) return;
            History.Record(page, ChangeName(before, after), before, after, value =>
            {
                var keys = (Dictionary<string, string?>)value!;
                page.SetContent(keys);
                _pageContent[page] = page.ToKeys();
            });
        };
    }

    /// <summary>
    /// The step's name: the one cell typed in, so typing in that cell merges into one step; a change to more than one cell (a paste,
    /// a cleared row) or a cell emptied gets a name of its own and is always its own step.
    /// </summary>
    private static string ChangeName(Dictionary<string, string?> before, Dictionary<string, string?> after)
    {
        var changed = before.Keys.Union(after.Keys)
            .Where(k => before.GetValueOrDefault(k) != after.GetValueOrDefault(k)).Take(2).ToList();
        // A cell emptied (Clear Row, Delete) is its own step too, so it is not merged into the typing before it.
        return changed.Count == 1 && !string.IsNullOrEmpty(after.GetValueOrDefault(changed[0]))
            ? "cell:" + changed[0] : "change:" + Guid.NewGuid().ToString("N");
    }

    private static bool SameContent(Dictionary<string, string?> a, Dictionary<string, string?> b)
    {
        if (a.Count != b.Count) return false;
        foreach (var (key, value) in a)
            if (!b.TryGetValue(key, out var other) || other != value) return false;
        return true;
    }

    private bool CanUndo() => CanEdit && History.CanUndo;
    private bool CanRedo() => CanEdit && History.CanRedo;

    /// <summary>Undo (Ctrl+Z): takes back the last change to what was entered.</summary>
    [RelayCommand(CanExecute = nameof(CanUndo))]
    private void Undo()
    {
        if (CanEdit) History.Undo();
    }

    /// <summary>Redo (Ctrl+Y, Ctrl+Shift+Z): does the last undone change again.</summary>
    [RelayCommand(CanExecute = nameof(CanRedo))]
    private void Redo()
    {
        if (CanEdit) History.Redo();
    }
}
