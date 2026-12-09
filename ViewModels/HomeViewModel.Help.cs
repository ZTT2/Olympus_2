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
