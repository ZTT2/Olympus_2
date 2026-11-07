using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;

namespace Olympus_2.Services;

/// <summary>Opens files, folders and web links with the operating system's default application.</summary>
public static class LauncherService
{
    /// <summary>Opens a file in its default application; returns false when it could not be opened.</summary>
    public static async Task<bool> OpenFileAsync(Control? anchor, string path)
    {
        if (!File.Exists(path)) return false;
        if (TopLevel.GetTopLevel(anchor)?.Launcher is { } launcher &&
            await launcher.LaunchFileInfoAsync(new FileInfo(path)))
            return true;
        return ShellOpen(path);
    }

    /// <summary>Opens the folder containing a file (or the folder itself).</summary>
    public static async Task<bool> OpenFolderAsync(Control? anchor, string path)
    {
        var folder = Directory.Exists(path) ? path : Path.GetDirectoryName(path);
        if (folder is null || !Directory.Exists(folder)) return false;
        if (TopLevel.GetTopLevel(anchor)?.Launcher is { } launcher &&
            await launcher.LaunchDirectoryInfoAsync(new DirectoryInfo(folder)))
            return true;
        return ShellOpen(folder);
    }

    /// <summary>Opens a web address (http/https only) in the default browser.</summary>
    public static async Task<bool> OpenUrlAsync(Control? anchor, string? url)
    {
        if (!TryMakeWebUri(url, out var uri)) return false;
        if (TopLevel.GetTopLevel(anchor)?.Launcher is { } launcher && await launcher.LaunchUriAsync(uri))
            return true;
        return ShellOpen(uri.AbsoluteUri);
    }

    /// <summary>Accepts "https://…", "http://…" or a bare "www.example.org/…" address.</summary>
    public static bool TryMakeWebUri(string? text, out Uri uri)
    {
        uri = null!;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var t = text.Trim();
        if (!t.Contains("://", StringComparison.Ordinal)) t = "https://" + t;
        if (!Uri.TryCreate(t, UriKind.Absolute, out var parsed)) return false;
        if (parsed.Scheme != Uri.UriSchemeHttp && parsed.Scheme != Uri.UriSchemeHttps) return false;
        if (string.IsNullOrWhiteSpace(parsed.Host) || !parsed.Host.Contains('.')) return false;
        uri = parsed;
        return true;
    }

    private static bool ShellOpen(string target)
    {
        try
        {
            using var _ = Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
            return true;
        }
        catch (Exception e)
        {
            Console.WriteLine($"[Olympus] Could not open '{target}': {e.Message}");
            return false;
        }
    }
}
