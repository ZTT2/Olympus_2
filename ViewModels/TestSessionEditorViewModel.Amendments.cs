using CommunityToolkit.Mvvm.Input;

namespace Olympus_2.ViewModels;

// Compare with Signed Version in the header of an amended signed test (glossary: amendment diff), over the testing dialog.
public partial class TestSessionEditorViewModel
{
    /// <summary>The stored test is signed and was amended at least once: its versions can be compared.</summary>
    public bool CanCompareVersions => !IsReadOnly && !IsTrial && _existing is { IsSigned: true, Version: > 1, Id: not null };

    /// <summary>Opens Compare Versions over the testing dialog: the signed version against the stored one.</summary>
    [RelayCommand]
    private void CompareVersions()
    {
        if (!CanCompareVersions || _existing is not { } session) return;
        AmendmentDiffViewModel.Show(InnerDialog, session);
    }
}
