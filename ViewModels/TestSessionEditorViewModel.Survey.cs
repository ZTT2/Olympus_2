using System;
using System.Collections.Generic;
using Olympus_2.Models.Testing;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// The testing dialog shown inside the survey (<see cref="SiteSurveyViewModel"/>) instead of as a dialog of its own: Save Draft and
/// Complete hand the saved test session to the survey (which opens the draft again or moves to the next unit), Close and Esc leave
/// the survey, and moving to another unit saves what was entered (<see cref="LeaveForSurvey"/>). Outside the survey nothing changes.
/// </summary>
public partial class TestSessionEditorViewModel
{
    /// <summary>The survey's "a test session was saved" (Save Draft, Complete); null outside the survey.</summary>
    private Action<TestSessionEditorViewModel>? _surveySaved;

    /// <summary>The survey's Close (the testing dialog's Close and Esc, and a close without saving); null outside the survey.</summary>
    private Action? _surveyLeave;

    /// <summary>True when this testing dialog is shown inside the survey: Complete reads "Complete &amp; Next".</summary>
    public bool InSurvey => _surveySaved is not null;

    /// <summary>Shows this testing dialog inside the survey, which takes its saves and its Close.</summary>
    internal void ShowInSurvey(Action<TestSessionEditorViewModel> saved, Action leave)
    {
        _surveySaved = saved;
        _surveyLeave = leave;
        OnPropertyChanged(nameof(InSurvey));
        OnPropertyChanged(nameof(IsEmbedded));
        OnPropertyChanged(nameof(CompleteText));
        OnPropertyChanged(nameof(ShowExportPdf));
        LeaveFocusModeForSurvey();
    }

    /// <summary>The page's "the testing screen closed" (saved or not) when a page shows it in place (the Site Workspace, SWS-03); null otherwise.</summary>
    private Action<bool>? _pageClosed;

    /// <summary>Shown inside a page or the survey instead of as a dialog: the card fills the space it is given.</summary>
    public bool IsEmbedded => InSurvey || _pageClosed is not null;

    /// <summary>
    /// Shows this testing dialog inside a page's own area (the Site Workspace's record area, SWS-03) instead of as a dialog:
    /// Save Draft, Complete and Close call <paramref name="closed"/> (true after a save) instead of closing a dialog.
    /// </summary>
    public void ShowInPage(Action<bool> closed)
    {
        _pageClosed = closed;
        OnPropertyChanged(nameof(IsEmbedded));
        OnPropertyChanged(nameof(CanUseFocusMode));   // the page moves the screen onto the shell's Focus mode layer while it is on
    }

    /// <summary>Export PDF: never in a trial run; not in the survey either, whose finish step makes the visit report (and whose footer is narrower).</summary>
    public bool ShowExportPdf => ShowSessionActions && !InSurvey;

    /// <summary>The dialog closes after a save (<paramref name="saved"/>) or without one: the page's dialog, or the survey's.</summary>
    private void CloseDialog(bool saved)
    {
        if (_surveySaved is { } survey)
        {
            if (saved) survey(this);
            else _surveyLeave?.Invoke();
            return;
        }

        if (_pageClosed is { } page)
        {
            page(saved);
            return;
        }

        if (saved) _dialog.Close(this, new CloseDialogOptions { Success = true });
        else _dialog.Close(this);
    }

    /// <summary>Closes the dialog for the one raised by <see cref="Replaced"/>; in the survey that one takes this one's place.</summary>
    private void CloseForReplacement()
    {
        if (!IsEmbedded) _dialog.Close(this);
    }

    /// <summary>
    /// Moving to another unit of the survey: what was entered is saved (as a draft, or as it was for a completed test) and the
    /// dialog closes without asking. False, with <see cref="ValidationMessage"/> where there is one, when it can't be saved: the
    /// dialog stays open.
    /// </summary>
    internal bool LeaveForSurvey()
    {
        if (IsClosed) return true;
        if (HasUnsavedChanges)
        {
            if (!Persist(KeepsComplete ? TestSession.Complete : TestSession.Draft)) return false;
        }
        else ClearRecovery();   // left on purpose: nothing to recover

        FinishClosing();
        return true;
    }

    /// <summary>
    /// The test equipment of the survey's previous unit, ticked on a new test: each instrument that is in this test's list and
    /// calibrated on the test date (<see cref="SessionEquipmentViewModel.SelectUsed"/>). Counts as the test's starting point, not as
    /// a change to save.
    /// </summary>
    internal void CarryInstruments(IReadOnlySet<int> instrumentIds)
    {
        if (!IsNew || IsReadOnly || instrumentIds.Count == 0) return;
        SessionEquipment.SelectUsed(instrumentIds);
        _savedState = CurrentState();
        _autosavedState = _savedState;
    }
}
