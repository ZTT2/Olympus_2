using CommunityToolkit.Mvvm.Input;

namespace Olympus_2.ViewModels;

// Compare with signed version (glossary: amendment diff) on the Test Results tab's "..." menu and right-click menu.
public partial class UnitTestingViewModel
{
    /// <summary>The selected test is signed and was amended at least once (version 2 or later).</summary>
    public bool CanCompareVersions => CanEdit && SelectedSession is { IsSigned: true, Version: > 1, Id: not null };

    /// <summary>Opens Compare Versions on the selected amended test: the signed version against the current one.</summary>
    [RelayCommand]
    private void CompareVersions()
    {
        if (!CanCompareVersions || SelectedSession is not { } session) return;
        AmendmentDiffViewModel.Show(_dialog, session);
    }
}
