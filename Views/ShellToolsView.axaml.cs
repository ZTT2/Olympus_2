using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>The header tools of the shell ideas (quick capture, undo history, header timer); see the markup.</summary>
public partial class ShellToolsView : UserControl
{
    public ShellToolsView()
    {
        InitializeComponent();
        // Quick capture opens with the caret in its box; Enter saves (the dialog key, KeyMap Dialogs), Esc closes the popup.
        QuickCapturePopup.Opened += (_, _) => Dispatcher.UIThread.Post(() => QuickCaptureText.Focus(), DispatcherPriority.Input);
        QuickCaptureText.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter || e.KeyModifiers != KeyModifiers.None || DataContext is not HomeViewModel home) return;
            home.QuickCapture.SaveCommand.Execute(null);
            e.Handled = true;
        };
    }
}
