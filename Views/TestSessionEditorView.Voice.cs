using System;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

// Voice entry: the box that last had focus is the one filled; the microphone button (not focusable, so the box keeps
// focus) and Ctrl+Space are held while talking.
public partial class TestSessionEditorView : Controls.IKeepsCtrlSpace
{
    /// <summary>While voice entry works, Ctrl+Space is its key, so the command bar leaves it to the testing dialog.</summary>
    bool Controls.IKeepsCtrlSpace.KeepsCtrlSpace(object? source) => _viewModel is { CanUseVoice: true };

    private void AttachVoice()
    {
        AddHandler(GotFocusEvent, OnFocusForVoice, RoutingStrategies.Bubble, handledEventsToo: true);
        AddHandler(KeyDownEvent, OnVoiceKeyDown, RoutingStrategies.Tunnel);
        AddHandler(KeyUpEvent, OnVoiceKeyUp, RoutingStrategies.Tunnel, handledEventsToo: true);
        // Hold to talk, or click to start and click again to stop (item 24: a quick click used to stop at once, so nothing
        // seemed to happen).
        VoiceButton.AddHandler(PointerPressedEvent, (_, e) =>
        {
            if (_viewModel is not { } vm) return;
            if (vm.IsListening)
            {
                _voiceToggled = false;
                StopVoice();
                return;
            }
            e.Pointer.Capture(VoiceButton);
            _voicePressedAt = Environment.TickCount64;
            vm.StartVoiceCommand.Execute(null);
        }, RoutingStrategies.Tunnel, handledEventsToo: true);
        VoiceButton.AddHandler(PointerReleasedEvent, (_, _) => ReleaseVoice(), RoutingStrategies.Tunnel, handledEventsToo: true);
        VoiceButton.AddHandler(PointerCaptureLostEvent, (_, _) => { if (!_voiceToggled) StopVoice(); }, RoutingStrategies.Direct, handledEventsToo: true);
    }

    /// <summary>A press shorter than this is a click: listening goes on until the next click.</summary>
    internal const int VoiceClickMilliseconds = 400;

    private long _voicePressedAt;
    private bool _voiceToggled;

    /// <summary>The microphone let go: a hold stops listening; a click keeps listening until the microphone is clicked again.</summary>
    private void ReleaseVoice()
    {
        if (_viewModel is not { IsListening: true } vm) return;
        if (Environment.TickCount64 - _voicePressedAt < VoiceClickMilliseconds)
        {
            _voiceToggled = true;
            vm.VoiceStatus += " Click the microphone again to stop.";
            return;
        }
        StopVoice();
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
        if (box.DataContext is PageCellViewModel cell) return VoiceField.ForPageCell(cell);   // a Data Entry cell (item 24)
        if (box.DataContext is FocusField focus) return TestSessionEditorViewModel.VoiceFieldOf(focus);   // a Focus mode step's box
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
