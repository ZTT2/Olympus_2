using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

// The input page panel and the Applies when formula of the test editor (E§4.2, E§4.3).
public sealed partial class TestEditorViewModel
{
    private PageEditorViewModel? _ownedPageEditor;
    private string? _ownedPageEditorId;

    /// <summary>The Applies when formula (<c>applies</c>): a yes or no formula over choice cells, unit attributes and suite constants; empty means always applies.</summary>
    public string AppliesWhen { get => Test.Applies ?? string.Empty; set => Set(AppliesWhen, value, v => Test.Applies = Blank(v)); }

    /// <summary>The first problem of <see cref="AppliesWhen"/> ("F225 …" for a reading, calculated or text cell), or empty.</summary>
    public string AppliesProblem => FirstProblem(Test.Applies, AppliesContext, ref _appliesProblem);

    /// <summary>The input page this test owns (its <c>test</c> is this test's id), or null. The editor is created once per page.</summary>
    public PageEditorViewModel? OwnedPage
    {
        get
        {
            var page = _context?.Definition is { } d ? PageGuard.OwnedBy(d, Test.Id).FirstOrDefault() : null;
            if (page is null) { _ownedPageEditor = null; _ownedPageEditorId = null; return null; }
            if (_ownedPageEditor is null || !string.Equals(_ownedPageEditorId, page.Id, StringComparison.Ordinal))
            {
                _ownedPageEditor = CreatePageEditor(page);
                _ownedPageEditorId = page.Id;
            }
            return _ownedPageEditor;
        }
    }

    /// <summary>True when the test owns an input page or reads a shared one (the panel shows its empty state otherwise).</summary>
    public bool HasAnyPages => OwnedPage is not null || SharedPagesRead.Count > 0;

    // The one place that builds the page editor view model of the owned page.
    private PageEditorViewModel CreatePageEditor(SuitePage page) =>
        new(page, Edited, new PageEditorContext
        {
            Definition = _context?.Definition, Modality = _context?.Modality, DraftProblems = _context?.DraftProblems, Published = _context?.Published,
            // The owned page's Problems strip waits for the validation pause too (D129); the form disposes the editor.
            ProblemsTimer = SuiteDraftViewModel.ValidationTimerFactory?.Invoke()
        });

    /// <summary>The shared pages (no owner) this test reads in a formula, limit, condition or Applies when, in definition order.</summary>
    public IReadOnlyList<SuitePage> SharedPagesRead
    {
        get
        {
            var texts = new[] { Test.Formula, Test.When, Test.Applies, Test.Limits?.Min, Test.Limits?.Max, Test.Limits?.Pass };
            return (_context?.Definition?.Pages ?? new List<SuitePage>())
                .Where(p => string.IsNullOrEmpty(p.Test) && texts.Any(t => t.ContainsText("{data." + p.Id + ".")))
                .ToList();
        }
    }

    /// <summary>Raised by Edit In Input Pages with the id of the shared page; the page that hosts the form opens the Input Pages screen on it.</summary>
    public event Action<string>? EditSharedPageRequested;

    /// <summary>Adds an input page owned by this test (its <c>test</c> is this test's id); one owned page per test.</summary>
    [RelayCommand(CanExecute = nameof(CanAddInputPage))]
    private void AddInputPage()
    {
        if (_context?.Definition is not { } d || OwnedPage is not null) return;
        var taken = d.Pages.Select(p => p.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var n = 1;
        while (taken.Contains($"page{n}")) n++;
        d.Pages.Add(new SuitePage { Id = $"page{n}", Name = $"{(string.IsNullOrWhiteSpace(Test.Name) ? Test.Id : Test.Name)} page", Test = Test.Id });
        _idOwnedPages = null;   // the id box takes the owned pages again on its next change
        LastEditedField = nameof(OwnedPage);
        Edited();
    }

    private bool CanAddInputPage() => _context?.Definition is not null && OwnedPage is null;

    /// <summary>Removes the owned input page from the draft.</summary>
    [RelayCommand(CanExecute = nameof(CanRemoveOwnedPage))]
    private void RemoveOwnedPage()
    {
        if (_context?.Definition is not { } d) return;
        d.Pages.RemoveAll(p => string.Equals(p.Test, Test.Id, StringComparison.OrdinalIgnoreCase));
        _idOwnedPages = null;
        LastEditedField = nameof(OwnedPage);
        Edited();
    }

    private bool CanRemoveOwnedPage() => OwnedPage is not null;

    /// <summary>The "Edit in Input Pages" link of a shared page: raises <see cref="EditSharedPageRequested"/>.</summary>
    [RelayCommand]
    private void EditSharedPage(string? pageId)
    {
        if (!string.IsNullOrEmpty(pageId)) EditSharedPageRequested?.Invoke(pageId);
    }
}
