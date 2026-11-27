using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.ViewModels;

// The test id of the test form: the id box of a test that was never published, which carries the test's own input pages
// along on every keystroke (A23-03), and Rename… of a published test.
public sealed partial class TestEditorViewModel
{
    // The pages (base and override-layer AddPage pages) this test owned when its id box was first edited, held by reference so
    // a half-typed id that equals another test's id can never capture that test's pages. The form is rebuilt on selecting
    // another test, Undo, Redo, discard and reload; Add Input Page, Remove Input Page and Rename… clear it so it is taken again.
    private List<SuitePage>? _idOwnedPages;

    // What the id box shows while it holds a refused id (IdError says why); null when it shows Test.Id.
    private string? _refusedId;

    /// <summary>
    /// The test id (identity across suite versions). Locked once the test is in a published suite version: use Rename….
    /// Each change moves the test's own input pages to the new id; an id another test uses or used (a previous id) is refused:
    /// the box keeps the typed text, <see cref="IdError"/> says why, and the test and its pages keep the last accepted id.
    /// </summary>
    public string Id
    {
        get => _refusedId ?? Test.Id;
        set
        {
            if (IsIdLocked) return;
            var id = value ?? string.Empty;
            var problem = DuplicateIdProblem(id);
            _refusedId = problem.Length > 0 ? id : null;
            IdError = problem;
            if (problem.Length > 0 || string.Equals(Test.Id, id, StringComparison.Ordinal)) return;
            var old = Test.Id;
            _idOwnedPages ??= PagesOwnedBy(old);
            foreach (var page in _idOwnedPages)
                if (string.Equals(page.Test, old, StringComparison.OrdinalIgnoreCase)) page.Test = id;
            Test.Id = id;
            LastEditedField = nameof(Id);
            Edited();
        }
    }

    /// <summary>Why the text typed in the id box was refused (an id or previous id of another test); empty when the box shows the test's id.</summary>
    [ObservableProperty] private string _idError = string.Empty;

    /// <summary>True when the test exists in a published suite version, so its id changes only through <see cref="RenameCommand"/>.</summary>
    public bool IsIdLocked => _context?.IsPublished(Test) == true;

    /// <summary>True when the id box is editable (the test was never published).</summary>
    public bool IsIdEditable => !IsIdLocked;

    // The draft's pages (base pages and override-layer AddPage pages) whose test is id (case-insensitive).
    private List<SuitePage> PagesOwnedBy(string id) =>
        _context?.Definition is { } d
            ? d.Pages.Concat(d.Overrides.SelectMany(l => l.Ops).Where(o => o.Op == OverrideOp.AddPage && o.Page is not null).Select(o => o.Page!))
                .Where(p => string.Equals(p.Test, id, StringComparison.OrdinalIgnoreCase)).ToList()
            : new List<SuitePage>();

    // Refuses an id another test of the draft has, now or as a previous id (case-insensitive); empty when it is free.
    private string DuplicateIdProblem(string id)
    {
        if (id.Length == 0) return string.Empty;
        foreach (var other in _context?.Definition?.Tests ?? new List<SuiteTest>())
        {
            if (ReferenceEquals(other, Test)) continue;
            if (string.Equals(other.Id, id, StringComparison.OrdinalIgnoreCase)) return $"The id '{id}' is already used by another test.";
            if (other.PreviousIds?.Contains(id, StringComparer.OrdinalIgnoreCase) == true)
                return $"The id '{id}' is a previous id of '{other.Id}'.";
        }
        return string.Empty;
    }

    /// <summary>True while the rename panel is open.</summary>
    [ObservableProperty] private bool _isRenaming;

    /// <summary>The new id typed in the rename panel.</summary>
    [ObservableProperty] private string _newId = string.Empty;

    /// <summary>Why the rename is refused (the id rule or a duplicate); empty when there is no problem.</summary>
    [ObservableProperty] private string _renameError = string.Empty;

    /// <summary>The count text of the rename panel: "214 results across 31 units stay linked through the previous id".</summary>
    [ObservableProperty] private string _renameCountText = string.Empty;

    /// <summary>True when Rename… is offered: the test exists in a published suite version.</summary>
    public bool CanRename => IsIdLocked;

    /// <summary>Opens the rename panel for a published test, with the count of stored results that stay linked through the previous id.</summary>
    [RelayCommand]
    private void Rename()
    {
        if (!IsIdLocked) return;
        var ids = ResolvedSuite.IdSet(Test);
        var (results, units) = _context?.CountResults is { } count ? count(ids) : TestManager.CountStoredResults(ids, _context?.Modality);
        RenameCountText = $"{results} result{(results == 1 ? "" : "s")} across {units} unit{(units == 1 ? "" : "s")} {(results == 1 ? "stays" : "stay")} linked through the previous id";
        NewId = Test.Id;
        RenameError = string.Empty;
        IsRenaming = true;
    }

    /// <summary>
    /// Applies the rename: the id becomes <see cref="NewId"/> and the old id is appended to the previous ids. A new id that
    /// breaks the id rule or is already used (as an id or a previous id) is refused with <see cref="RenameError"/>.
    /// </summary>
    [RelayCommand]
    private void ApplyRename()
    {
        var id = (NewId ?? string.Empty).Trim();
        var problem = RenameProblem(id);
        if (problem.Length > 0)
        {
            RenameError = problem;
            return;
        }
        var old = Test.Id;
        var previous = Test.PreviousIds ??= new List<string>();
        if (!previous.Contains(old, StringComparer.OrdinalIgnoreCase)) previous.Add(old);
        foreach (var page in PagesOwnedBy(old)) page.Test = id;
        Test.Id = id;
        _idOwnedPages = null;
        RenameError = string.Empty;
        IsRenaming = false;
        LastEditedField = null;
        Edited();
    }

    /// <summary>Closes the rename panel without changing anything.</summary>
    [RelayCommand]
    private void CancelRename()
    {
        IsRenaming = false;
        RenameError = string.Empty;
    }

    private string RenameProblem(string id)
    {
        if (id.Length == 0) return "The new id is empty.";
        if (id.Length > 40 || !IdPattern.IsMatch(id))
            return $"The test id '{id}' must start with a lowercase letter, use only letters and digits, and be at most 40 characters.";
        if (string.Equals(id, Test.Id, StringComparison.OrdinalIgnoreCase)) return "The new id is the same as the current id.";
        if (DuplicateIdProblem(id) is { Length: > 0 } duplicate) return duplicate;
        if (Test.PreviousIds?.Contains(id, StringComparer.OrdinalIgnoreCase) == true) return $"The id '{id}' is one of this test's previous ids.";
        return string.Empty;
    }
}
