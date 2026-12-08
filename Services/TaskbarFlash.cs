using System;
using System.Runtime.InteropServices;
using Avalonia.Controls;

namespace Olympus_2.Services;

/// <summary>
/// Windows: flashes the window's taskbar button a few times, then leaves it highlighted until the window comes to the front
/// (the daily summary, when Olympus is in the background). Does nothing on other systems or when the window is in front.
/// </summary>
public static class TaskbarFlash
{
    private const uint FlashTray = 0x2;              // FLASHW_TRAY
    private const uint FlashUntilForeground = 0xC;  // FLASHW_TIMERNOFG

    public static void Flash(Window? window)
    {
        if (!OperatingSystem.IsWindows() || window is null || window.IsActive) return;
        if (window.TryGetPlatformHandle()?.Handle is not { } handle || handle == IntPtr.Zero) return;
        var info = new FlashInfo
        {
            Size = (uint)Marshal.SizeOf<FlashInfo>(), Window = handle, Flags = FlashTray | FlashUntilForeground, Count = 3, Timeout = 0
        };
        try
        {
            FlashWindowEx(ref info);
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            LogService.Warn("Could not flash the taskbar button", e);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FlashInfo
    {
        public uint Size;
        public IntPtr Window;
        public uint Flags;
        public uint Count;
        public uint Timeout;
    }

#pragma warning disable SYSLIB1054 // Plain DllImport, as UiStyleService's: one simple blittable call.
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool FlashWindowEx(ref FlashInfo info);
#pragma warning restore SYSLIB1054
}
