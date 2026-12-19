using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform;
using Olympus_2.Models.Testing;

namespace Olympus_2.Views;

/// <summary>The pattern window (B3.04): full screen on the chosen screen; Esc, Enter, Space or a click closes it.</summary>
public partial class DisplayPatternWindow : Window
{
    public DisplayPatternWindow()
    {
        InitializeComponent();
    }

    public DisplayPatternWindow(DisplayPattern pattern, Screen? screen) : this()
    {
        Canvas.Pattern = pattern;
        if (screen is not null)
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Position = screen.Bounds.Position;
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key is Key.Escape or Key.Enter or Key.Space) Close();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Close();
    }

    /// <summary>The screens of this computer, primary first, for the picker (empty when the platform gives none).</summary>
    public static System.Collections.Generic.IReadOnlyList<Screen> ScreensOf(TopLevel? top) =>
        top?.Screens?.All.OrderByDescending(s => s.IsPrimary).ToList() ?? [];
}
