using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Olympus_2.Controls;

/// <summary>
/// <c>controls:KeyCapture.IsEnabled="True"</c> on a text box (SET.14, Settings › Keyboard shortcuts): a key pressed with Ctrl or
/// Alt, or a function key, is written into the box as key text ("Ctrl+Shift+K") instead of reaching the box or the shell. Tab and
/// plain typing still work as usual. The handler is on the box itself, so nothing outlives it.
/// </summary>
public static class KeyCapture
{
    public static readonly AttachedProperty<bool> IsEnabledProperty =
        AvaloniaProperty.RegisterAttached<TextBox, bool>("IsEnabled", typeof(KeyCapture));

    static KeyCapture() => IsEnabledProperty.Changed.AddClassHandler<TextBox>((box, e) =>
    {
        box.RemoveHandler(InputElement.KeyDownEvent, OnKeyDown);
        if (e.NewValue is true) box.AddHandler(InputElement.KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
    });

    public static bool GetIsEnabled(TextBox box) => box.GetValue(IsEnabledProperty);
    public static void SetIsEnabled(TextBox box, bool value) => box.SetValue(IsEnabledProperty, value);

    private static void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (sender is not TextBox box || Text(e.Key, e.KeyModifiers) is not { } text) return;
        box.Text = text;
        box.CaretIndex = text.Length;
        e.Handled = true;
    }

    /// <summary>The key text for a press, or null for a press the box keeps (plain typing, Tab, a modifier alone).</summary>
    internal static string? Text(Key key, KeyModifiers modifiers)
    {
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin
            or Key.Tab)
            return null;
        var isFunctionKey = key is >= Key.F1 and <= Key.F24;
        if (!isFunctionKey && (modifiers & (KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Meta)) == 0) return null;
        return ViewModels.ShortcutBindings.Text(new KeyGesture(key, modifiers));
    }
}
