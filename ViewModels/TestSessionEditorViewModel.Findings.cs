using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Faults;

namespace Olympus_2.ViewModels;

/// <summary>The testing dialog's Insert Standard Finding pickers: one on each failed test's card and one by the session notes.</summary>
public partial class TestSessionEditorViewModel
{
    private IReadOnlyList<StandardFinding>? _standardFindings;
    private StandardFindingPickerViewModel? _sessionFindingPicker;

    /// <summary>The practice's active standard findings, read once per dialog when a picker first opens.</summary>
    internal IReadOnlyList<StandardFinding> StandardFindingEntries => _standardFindings ??= StandardFindings.List();

    /// <summary>The session notes' picker: hidden in a read-only session.</summary>
    public bool ShowSessionFindingPicker => !IsReadOnly;

    /// <summary>The session notes' picker; the entries that match any failed test come first. Picking one appends it to the session notes.</summary>
    public StandardFindingPickerViewModel SessionFindingPicker => _sessionFindingPicker ??= new StandardFindingPickerViewModel(
        () => StandardFindingEntries, Unit.Modality,
        e => Tests.Any(t => t.IsFail && StandardFindings.MatchesTest(e, t.Definition.Id, t.Name)),
        e => SessionNotes = StandardFindings.Append(SessionNotes, e), "Failed test");

    private FaultFinderViewModel? _faultFinder;

    /// <summary>The Find Fault dropdown beside the session notes (B4.09): ranks the likely faults from this session's results on a click.</summary>
    public FaultFinderViewModel FaultFinder => _faultFinder ??= new FaultFinderViewModel(
        () => Tests.Select(t => t.ToResult()).ToList(), Unit.Modality,
        text => SessionNotes = string.IsNullOrWhiteSpace(SessionNotes) ? text : SessionNotes.TrimEnd() + "\n" + text,
        AddFaultToTestNotes);

    /// <summary>Appends the fault-finder's text to the notes of the failed tests that led to it, and opens their notes.</summary>
    private void AddFaultToTestNotes(IReadOnlyList<string> testIds, string text)
    {
        foreach (var entry in Tests.Where(t => t.IsFail && testIds.Contains(t.Definition.Id, StringComparer.OrdinalIgnoreCase)))
        {
            entry.Notes = string.IsNullOrWhiteSpace(entry.Notes) ? text : entry.Notes.TrimEnd() + "\n" + text;
            entry.NotesOpen = true;
        }
    }
}

public partial class TestEntryViewModel
{
    private StandardFindingPickerViewModel? _findingPicker;

    /// <summary>The card's Insert Standard Finding button: on a failed test of an editable session only.</summary>
    public bool ShowFindingPicker => IsFail && !IsReadOnly;

    /// <summary>The card's picker: entries that name this test first, then the others for the unit's modality.</summary>
    public StandardFindingPickerViewModel FindingPicker => _findingPicker ??= new StandardFindingPickerViewModel(
        () => _owner.StandardFindingEntries, _owner.Unit.Modality,
        e => StandardFindings.MatchesTest(e, Definition.Id, Name), InsertFinding);

    /// <summary>Appends the entry's finding and recommendation to this test's notes and shows the notes box.</summary>
    public void InsertFinding(StandardFinding entry)
    {
        Notes = StandardFindings.Append(Notes, entry);
        NotesOpen = true;
    }
}
