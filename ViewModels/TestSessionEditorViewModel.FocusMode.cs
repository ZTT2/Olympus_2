using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// Focus mode (glossary: Focus mode): the testing dialog takes the whole screen. The view makes the window full screen and drops
/// the dialog's margin while it is on, and puts the window back as it was when it goes off or the dialog closes. Switched with the
/// Focus mode chip or F11; Esc leaves it. Remembered per account, as the layout is. Not in the survey (which has its own
/// full-window layout) nor in the test designer's live preview. Shown in a page (the Site Workspace, SWS-03), the page moves the
/// screen onto the shell's <see cref="FocusLayer"/> while it is on, so the sidebar and the page around it are hidden too.
/// </summary>
public partial class TestSessionEditorViewModel
{
    /// <summary>Focus mode is on. Remembered per account.</summary>
    [ObservableProperty] private bool _isFocusMode;

    /// <summary>The Focus mode chip and F11 are offered: not in the survey nor the designer's live preview.</summary>
    public bool CanUseFocusMode => !InSurvey && !IsReadOnlyPreview;

    /// <summary>F11 and the chip: focus mode on or off.</summary>
    [RelayCommand]
    private void ToggleFocusMode()
    {
        if (CanUseFocusMode || IsFocusMode) IsFocusMode = !IsFocusMode;
    }

    partial void OnIsFocusModeChanged(bool value)
    {
        if (!_loadingLayout && !IsTrial && CanUseFocusMode) TestingLayoutStore.SaveFocusMode(value);
        SyncFocusSteps();
    }

    /// <summary>The end of both constructors: the account's stored focus mode.</summary>
    private void InitFocusMode()
    {
        if (IsTrial || !CanUseFocusMode || !TestingLayoutStore.LoadFocusMode()) return;
        _loadingLayout = true;
        IsFocusMode = true;
        _loadingLayout = false;
    }

    /// <summary>Shown in the survey: focus mode goes off for this dialog without changing the account's choice.</summary>
    private void LeaveFocusModeForSurvey()
    {
        _loadingLayout = true;
        IsFocusMode = false;
        _loadingLayout = false;
        OnPropertyChanged(nameof(CanUseFocusMode));
    }
}
