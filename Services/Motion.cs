using System;
using System.Runtime.InteropServices;

namespace Olympus_2.Services;

/// <summary>
/// Whether moving parts drawn by the app's own controls (the Site Map's zoom) go to their end at once: Settings › Accessibility ›
/// Reduce motion, or Windows' own "Animation effects" setting. On macOS and Linux only the app's setting counts.
/// </summary>
public static class Motion
{
    private const uint GetClientAreaAnimation = 0x1042;

    /// <summary>For tests: the answer in place of the two settings.</summary>
    internal static bool? Override { get; set; }

    public static bool IsReduced => Override ?? (AccessibilityService.Current.ReduceMotion || SystemTurnsItOff());

    private static bool SystemTurnsItOff()
    {
        if (!OperatingSystem.IsWindows()) return false;
        var on = 1;
        return SystemParametersInfo(GetClientAreaAnimation, 0, ref on, 0) && on == 0;
    }

#pragma warning disable SYSLIB1054 // Plain DllImport, as TaskbarFlash's: one simple blittable call.
    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SystemParametersInfo(uint action, uint parameter, ref int value, uint update);
#pragma warning restore SYSLIB1054
}
