using Avalonia.Controls;

namespace Olympus_2.Views;

/// <summary>
/// The window side of the testing dialog's focus mode (glossary: Focus mode): <see cref="Enter"/> makes the window full screen and
/// keeps the state it had; <see cref="Exit"/> puts that state back (maximized, normal, or full screen when it already was). Entering
/// twice keeps the first state, and exiting when not entered changes nothing, so the window always goes back to how the user had it.
/// </summary>
internal sealed class FocusModeWindow
{
    private Window? _window;
    private WindowState _previous;

    /// <summary>True between <see cref="Enter"/> and <see cref="Exit"/>.</summary>
    public bool IsEntered => _window is not null;

    /// <summary>The window state <see cref="Exit"/> puts back.</summary>
    public WindowState Previous => _previous;

    /// <summary>Makes <paramref name="window"/> full screen, keeping its state for <see cref="Exit"/>.</summary>
    public void Enter(Window? window)
    {
        if (window is null || _window is not null) return;
        _window = window;
        _previous = window.WindowState;
        window.WindowState = WindowState.FullScreen;
    }

    /// <summary>Puts the window back in the state it had before <see cref="Enter"/>.</summary>
    public void Exit()
    {
        if (_window is not { } window) return;
        _window = null;
        if (window.WindowState != _previous) window.WindowState = _previous;
    }
}
