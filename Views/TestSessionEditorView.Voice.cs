using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

// Voice entry: the box that last had focus is the one filled; the microphone button (not focusable, so the box keeps
// focus) and Ctrl+Space are held while talking.
public partial class TestSessionEditorView
{
    private void AttachVoice()
    {
        AddHandler(GotFocusEvent, OnFocusForVoice, RoutingStrategies.Bubble, handledEventsToo: true);
        AddHandler(KeyDownEvent, OnVoiceKeyDown, RoutingStrategies.Tunnel);
        AddHandler(KeyUpEvent, OnVoiceKeyUp, RoutingStrategies.Tunnel, handledEventsToo: true);
        VoiceButton.AddHandler(PointerPressedEvent, (_, e) =>
        {
            e.Pointer.Capture(VoiceButton);
            _viewModel?.StartVoiceCommand.Execute(null);
        }, RoutingStrategies.Tunnel, handledEventsToo: true);
        VoiceButton.AddHandler(PointerReleasedEvent, (_, _) => StopVoice(), RoutingStrategies.Tunnel, handledEventsToo: true);
        VoiceButton.AddHandler(PointerCaptureLostEvent, (_, _) => StopVoice(), RoutingStrategies.Direct, handledEventsToo: true);
    }

    private void StopVoice()
    {
        if (_viewModel is { IsListening: true } vm) _ = vm.StopVoiceCommand.ExecuteAsync(null);
    }

    private void OnFocusForVoice(object? sender, FocusChangedEventArgs e)
    {
        if (_viewModel is null || e.Source is not Control source) return;
        var box = source as TextBox ?? source.FindAncestorOfType<TextBox>();
        if (box is null) return;
        _viewModel.SetVoiceField(FieldOf(box, _viewModel));
    }

    /// <summary>The reading or notes box a text box is, or null for any other box (voice entry then has nowhere to go).</summary>
    internal static VoiceField? FieldOf(TextBox box, TestSessionEditorViewModel session)
    {
        if (box.Classes.Contains("Reading"))
            return box.DataContext switch
            {
                ReadingViewModel r => VoiceField.ForReading(r),
                TestInputViewModel { IsSingleNumeric: true } i => VoiceField.ForReading(i.Readings[0]),
                _ => null,
            };
        if (box.Classes.Contains("VoiceNotes"))
            return box.DataContext switch
            {
                TestEntryViewModel t => VoiceField.ForNotes($"the notes of {t.Name}", () => t.Notes, v => t.Notes = v),
                TestSessionEditorViewModel s when s == session => VoiceField.ForNotes("Session notes", () => s.SessionNotes, v => s.SessionNotes = v),
                _ => null,
            };
        return null;
    }

    private void OnVoiceKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Space || e.KeyModifiers != KeyModifiers.Control || _viewModel is not { CanUseVoice: true } vm) return;
        e.Handled = true;
        if (!vm.IsListening) vm.StartVoiceCommand.Execute(null);
    }

    private void OnVoiceKeyUp(object? sender, KeyEventArgs e)
    {
        if (e.Key is Key.Space or Key.LeftCtrl or Key.RightCtrl) StopVoice();
    }
}
