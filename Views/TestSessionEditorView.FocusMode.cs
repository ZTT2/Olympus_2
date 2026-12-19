using System.Linq;
using Avalonia;
using Avalonia.Input;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

// Focus mode (glossary): the window full screen and the card without its margin, so the dialog has the whole screen.
public partial class TestSessionEditorView
{
    private readonly FocusModeWindow _focus = new();

    /// <summary>The window side of focus mode (tests read it).</summary>
    internal FocusModeWindow FocusWindow => _focus;

    /// <summary>
    /// Focus mode on (and the dialog on screen in a window, not in the survey): the window goes full screen and the card fills it
    /// with no margin. Off: the window goes back to its state before, and the card gets its margin back. The card is fitted again
    /// when the margin changes (and the window's new size fits it again too).
    /// </summary>
    private void ApplyFocusMode()
    {
        // In a page (the Site Workspace) only the copy on the shell's Focus mode layer takes the window; the page's own copy is
        // detached meanwhile, so the window state is entered and kept once.
        var on = _viewModel is { IsFocusMode: true, InSurvey: false } vm && _window is not null && (!vm.IsEmbedded || OnFocusLayer());
        if (on) _focus.Enter(_window);
        else _focus.Exit();
        double? margin = on ? 0 : null;
        if (_fill.Margin == margin) return;
        _fill.Margin = margin;
        _fill.Refit();
    }

    /// <summary>
    /// F11 switches focus mode; Esc leaves it (before it would close the dialog). Esc is left to an open drop-down and to a dialog
    /// opened inside this one.
    /// </summary>
    private void OnFocusModeKeyDown(object? sender, KeyEventArgs e)
    {
        if (_viewModel is not { } vm) return;
        var tabIdx = KeyMap.TabIndex(e.Key, e.KeyModifiers);
        if (tabIdx is >= 0 and < 5)
        {
            vm.SelectedTabIndex = tabIdx;
            e.Handled = true;
            return;
        }
        if (e.KeyModifiers != KeyModifiers.None) return;
        if (e.Key == Key.F11)
        {
            if (!vm.CanUseFocusMode && !vm.IsFocusMode) return;
            vm.ToggleFocusModeCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && vm.IsFocusMode && !DialogKeys.HasOpenDropDown(this) && !InInnerDialog(e.Source))
        {
            vm.IsFocusMode = false;
            e.Handled = true;
        }
    }

    /// <summary>True when this view is on the shell's Focus mode layer (HomeView's AppFocusLayer).</summary>
    private bool OnFocusLayer() => this.GetVisualAncestors().OfType<Avalonia.Controls.Control>().Any(c => c.Name == "AppFocusLayer");

    /// <summary>True when the key comes from a dialog shown inside this one (its own dialog host).</summary>
    private bool InInnerDialog(object? source) =>
        source is Visual visual && visual.GetSelfAndVisualAncestors().TakeWhile(v => !ReferenceEquals(v, this)).Any(v => v is ShadUI.DialogHost);
}
