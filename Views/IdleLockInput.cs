using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Olympus_2.Services;

namespace Olympus_2.Views;

/// <summary>
/// Feeds keyboard and pointer input from every Olympus window to the idle lock (D225), through class handlers on
/// <see cref="Window"/> that see handled events too, and picks the windows the lock hides. Never polls the operating
/// system's idle time (it differs on macOS and Linux).
/// </summary>
public static class IdleLockInput
{
    private static bool _installed;

    /// <summary>The lock that input goes to: the main window's.</summary>
    public static IdleLock? Target { get; set; }

    /// <summary>Registers the class handlers once for the app's lifetime.</summary>
    public static void Install()
    {
        if (_installed) return;
        _installed = true;
        const RoutingStrategies Routes = RoutingStrategies.Tunnel | RoutingStrategies.Bubble;
        InputElement.KeyDownEvent.AddClassHandler<Window>((_, _) => Note(), Routes, handledEventsToo: true);
        InputElement.PointerMovedEvent.AddClassHandler<Window>((_, _) => Note(), Routes, handledEventsToo: true);
        InputElement.PointerPressedEvent.AddClassHandler<Window>((_, _) => Note(), Routes, handledEventsToo: true);
        InputElement.PointerWheelChangedEvent.AddClassHandler<Window>((_, _) => Note(), Routes, handledEventsToo: true);
    }

    private static void Note() => Target?.NoteInput();

    /// <summary>
    /// The windows a lock hides: every visible window except the main window (which shows the lock screen) and the windows
    /// that show only simulated data (<see cref="IIdleLockExempt"/>: the patient monitor and the Sim Med panel windows).
    /// </summary>
    public static IReadOnlyList<Window> WindowsToCover(IEnumerable<Window> windows, Window main) =>
        windows.Where(w => !ReferenceEquals(w, main) && w is not IIdleLockExempt && w.IsVisible).ToList();
}
