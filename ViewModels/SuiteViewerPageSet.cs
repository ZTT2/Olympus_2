using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;

namespace Olympus_2.ViewModels;

/// <summary>
/// The read-only demo pages of one suite, made once for the View Suite dialog: the pages are analysed, built with demo data,
/// evaluated and shown once, and each test is then given only its own pages. A shared page is one view model, shown under
/// every test that reads it.
/// </summary>
public sealed class SuiteViewerPageSet
{
    private readonly List<InputPageViewModel> _pages;
    private readonly PageReadAnalysis _readers;

    /// <summary>Builds, evaluates and shows every page of the suite.</summary>
    public SuiteViewerPageSet(ResolvedSuite suite)
    {
        _readers = PageReadAnalysis.Analyze(suite.Pages, suite.TestList);
        _pages = suite.Pages.Select(p => new InputPageViewModel(p, PageDemoData.Fill(p), true)).ToList();
        var slots = _pages.ToDictionary(p => p.Definition.Id, p => PageSlots.From(p.Definition, p.Entries()));
        PageEvaluator.Evaluate(slots, suite.TestList, suite.Constants, everyItem: true);
        foreach (var page in _pages) page.Show(slots[page.Definition.Id]);
    }

    /// <summary>The pages one test shows, in suite order: the pages it owns and the shared pages it reads.</summary>
    public IReadOnlyList<InputPageViewModel> PagesFor(string testId) =>
        _pages.Where(p => p.Definition.Test == testId || p.IsShared && _readers.Readers[p.Definition.Id].Contains(testId)).ToList();
}
