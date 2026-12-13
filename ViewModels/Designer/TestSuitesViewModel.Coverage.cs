namespace Olympus_2.ViewModels;

// SUI.04 and SUI.19: the Coverage tab (accreditation coverage matrix and starter packs).
public partial class TestSuitesViewModel
{
    /// <summary>The index of the Coverage tab among the page tabs (Suites, Releases, Test Library, Coverage).</summary>
    public const int CoverageTab = 3;

    private CoverageViewModel? _coverage;

    /// <summary>The Coverage tab's content, made the first time it is asked for.</summary>
    public CoverageViewModel Coverage => _coverage ??= new CoverageViewModel(() => Draft) { LibraryChanged = Library.Refresh };

    /// <summary>Opening the Coverage tab reads the suites again, so the matrix shows the drafts as they are now.</summary>
    partial void OnPageTabChanged(int value)
    {
        if (value != CoverageTab) return;
        Draft?.Flush();
        _ = Coverage.Refresh();
    }
}
