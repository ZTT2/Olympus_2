using System.Collections.Generic;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Help;
using ShadUI;

namespace Olympus_2.ViewModels;

// Help from the shell: F1 opens the user guide of the page (or of the open testing dialog), Ctrl+/ the keyboard shortcuts.
public partial class HomeViewModel
{
    private UserGuideViewModel? _guide;
    private KeyboardShortcutsViewModel? _shortcuts;
    private ReportProblemViewModel? _problem;

    /// <summary>The last report dialog, for tests.</summary>
    internal ReportProblemViewModel? OpenProblemReport => _problem;

    /// <summary>Takes the picture of the window for a problem report (set by the main window); null without one.</summary>
    internal System.Func<byte[]?> TakeWindowPicture { get; set; } = () => null;

    /// <summary>The account menu's Report a Problem (Q23). The picture is taken before the dialog covers the page; it goes nowhere unless the person ticks it.</summary>
    [RelayCommand]
    internal async System.Threading.Tasks.Task ReportProblem()
    {
        if (_problem is { IsClosed: false } || Data.GlobalConfig.currentUser is not { } user) return;
        _problem = new ReportProblemViewModel(Dialog, user, CurrentPageName ?? Data.ApplicationPageNames.Home, TakeWindowPicture());
        var problem = _problem;
        Dialog.CreateDialog(problem).WithCancelCallback(problem.Dismissed).Show();
        await problem.LoadAsync();
    }

    /// <summary>Closes every dialog of the shell without an answer: nothing that one account wrote or opened stays for the next one.</summary>
    private void CloseDialogs()
    {
        if (_dialog is null) return;
        _isClosingDialogs = true;
        try
        {
            _shellDialogDone?.TrySetResult(false);   // a DICOM import that waits for its dialog ends
            _problem?.Dismissed();
            _guide?.Dismissed();
            _shortcuts?.Dismissed();
            _openDocument?.Dispose();
            _openDocument = null;
            _dialog.Dispose();                       // closes all, keeps the registrations
        }
        finally
        {
            _isClosingDialogs = false;
        }
    }

    /// <summary>The account menu's User Guide: the guide of the page on screen.</summary>
    [RelayCommand]
    private void OpenUserGuide() => ShowUserGuide(null);

    /// <summary>The account menu's Keyboard Shortcuts.</summary>
    [RelayCommand]
    private void OpenKeyboardShortcuts() => ShowKeyboardShortcuts();

    /// <summary>
    /// F1: opens the user guide over the current page: the section of the innermost of <paramref name="dialogs"/> (view model type
    /// names, innermost first) that has one, else the page's guide (<see cref="UserGuide.For"/>). Nothing while a guide is open.
    /// </summary>
    internal UserGuideViewModel? ShowUserGuide(IEnumerable<string>? dialogs)
    {
        if (_guide is { IsClosed: false }) return null;
        _guide = new UserGuideViewModel(Dialog, UserGuide.For(CurrentPageName, dialogs));
        var guide = _guide;
        Dialog.CreateDialog(guide).Dismissible().WithCancelCallback(guide.Dismissed).Show();
        return guide;
    }

    /// <summary>Ctrl+/: the keyboard shortcuts list. Nothing while it is open.</summary>
    internal KeyboardShortcutsViewModel? ShowKeyboardShortcuts()
    {
        if (_shortcuts is { IsClosed: false }) return null;
        _shortcuts = new KeyboardShortcutsViewModel(Dialog);
        var shortcuts = _shortcuts;
        Dialog.CreateDialog(shortcuts).Dismissible().WithCancelCallback(shortcuts.Dismissed).Show();
        return shortcuts;
    }
}
