using System;

namespace Olympus_2.Services;

/// <summary>
/// The wall display's tie to the idle lock (Q84). Opening it locks the main window at once: the wall display window is exempt
/// from the idle lock (it shows no patient data and must stay up with nobody at the keyboard), and that exemption must not leave
/// the main window usable behind it. Leaving the wall display goes to the lock screen: the main window stays locked until its
/// password is typed. If the lock is lifted or the account signs out while the wall display is open, it closes. The idle lock
/// itself never closes the wall display.
/// </summary>
public sealed class WallDisplayController
{
    private readonly IdleLock _lock;
    private readonly Action _showWindow;
    private readonly Action _closeWindow;

    public WallDisplayController(IdleLock idleLock, Action showWindow, Action closeWindow)
    {
        _lock = idleLock;
        _showWindow = showWindow;
        _closeWindow = closeWindow;
        _lock.LockChanged += OnLockChanged;
    }

    public bool IsOpen { get; private set; }

    /// <summary>Locks the main window, then shows the wall display. False when nobody is signed in or it is open already.</summary>
    public bool Open()
    {
        if (IsOpen || !_lock.LockNow()) return false;
        IsOpen = true;
        _showWindow();
        return true;
    }

    /// <summary>Leaves the wall display; the main window stays locked.</summary>
    public void Leave()
    {
        if (!IsOpen) return;
        IsOpen = false;
        _closeWindow();
    }

    private void OnLockChanged(object? sender, EventArgs e)
    {
        if (!_lock.IsLocked) Leave();
    }
}
