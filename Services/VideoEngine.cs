using System;
using System.IO;
using System.Runtime.InteropServices;
using LibVLCSharp.Shared;

namespace Olympus_2.Services;

/// <summary>
/// The one LibVLC instance that plays videos inside Olympus (the CBT video player, D286). It starts on first use and stays for the
/// session. Windows and macOS builds ship VLC's native files under <c>libvlc/&lt;runtime&gt;</c>; Linux uses the system's libvlc.
/// When it cannot start (no native files, an unsupported computer), <see cref="TryGet"/> returns null once and for all, and the
/// caller opens the video in the computer's own player instead.
/// </summary>
public static class VideoEngine
{
    private static readonly object Gate = new();
    private static LibVLC? _libVlc;
    private static bool _tried;

    /// <summary>False turns the engine off (tests, which have no video output); the player then falls back.</summary>
    public static bool Enabled { get; set; } = true;

    /// <summary>The engine, or null when it is off or could not start (logged once).</summary>
    public static LibVLC? TryGet()
    {
        if (!Enabled) return null;
        lock (Gate)
        {
            if (_tried) return _libVlc;
            _tried = true;
            try
            {
                if (NativeFolder() is { } folder) Core.Initialize(folder);
                else Core.Initialize();
                // No window title over the picture, no screensaver block, no extra windows: Olympus draws the frames itself.
                _libVlc = new LibVLC("--no-video-title-show", "--no-snapshot-preview", "--quiet");
                LogService.Info($"Video engine started (LibVLC {_libVlc.Version}).");
            }
            catch (Exception e) when (e is VLCException or DllNotFoundException or BadImageFormatException or EntryPointNotFoundException
                                          or InvalidOperationException or TypeInitializationException)
            {
                LogService.Warn("The video engine could not start; videos open in the computer's own player.", e);
                _libVlc = null;
            }
            return _libVlc;
        }
    }

    /// <summary>The folder of the shipped native files for this computer, or null to let LibVLC look in its usual places.</summary>
    private static string? NativeFolder()
    {
        var arch = RuntimeInformation.ProcessArchitecture switch
        {
            Architecture.Arm64 => "arm64",
            Architecture.X86 => "x86",
            _ => "x64"
        };
        string? folder = null;
        if (OperatingSystem.IsWindows()) folder = Path.Combine(AppContext.BaseDirectory, "libvlc", $"win-{arch}");
        else if (OperatingSystem.IsMacOS()) folder = Path.Combine(AppContext.BaseDirectory, "libvlc", $"osx-{arch}", "lib");
        return folder is not null && Directory.Exists(folder) ? folder : null;
    }
}
