using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Olympus_2.Data;

namespace Olympus_2.Services;

/// <summary>What <see cref="LauncherService.OpenFileAsync"/> did.</summary>
public enum OpenFileResult { Opened, NotAllowed, Failed }

/// <summary>
/// Opens files, folders and web links with the operating system's default application. A network or device path
/// (<see cref="GlobalConfig.IsNetworkOrDevicePath(string?)"/>) is checked on a pool thread: the check reaches the server and
/// can block for its timeout.
/// </summary>
public static class LauncherService
{
    /// <summary>
    /// Opens a file in its default application, but only a type in <see cref="AttachableFileTypes"/>: anything else is
    /// <see cref="OpenFileResult.NotAllowed"/> and nothing is launched. Shows no dialog; the caller tells the user and
    /// offers <see cref="ShowInFolderAsync"/>. <paramref name="launch"/> replaces the launch itself (tests).
    /// </summary>
    public static async Task<OpenFileResult> OpenFileAsync(Control? anchor, string path, Func<Control?, string, Task<bool>>? launch = null)
    {
        if (!AttachableFileTypes.IsAttachable(path)) return OpenFileResult.NotAllowed;
        if (!await CheckAsync(path, () => FileExists(path))) return OpenFileResult.Failed;
        return await (launch ?? Launch)(anchor, path) ? OpenFileResult.Opened : OpenFileResult.Failed;
    }

    /// <summary>
    /// Opens an email draft (<c>.eml</c>, <see cref="EmailDraftFile"/>) with the default mail app. Only a <c>.eml</c> file is
    /// opened (it is not an attachable type); false when it is something else, missing, or could not be opened.
    /// <paramref name="launch"/> replaces the launch itself (tests).
    /// </summary>
    public static async Task<bool> OpenEmailDraftAsync(Control? anchor, string path, Func<Control?, string, Task<bool>>? launch = null)
    {
        if (!string.Equals(Path.GetExtension(path), ".eml", StringComparison.OrdinalIgnoreCase)) return false;
        if (!await CheckAsync(path, () => FileExists(path))) return false;
        return await (launch ?? Launch)(anchor, path);
    }

    private static async Task<bool> Launch(Control? anchor, string path)
    {
        if (TopLevel.GetTopLevel(anchor)?.Launcher is { } launcher &&
            await launcher.LaunchFileInfoAsync(new FileInfo(path)))
            return true;
        return ShellOpen(path);
    }

    /// <summary>
    /// Shows a file in its folder: on Windows the folder opens with the file selected, elsewhere the folder opens.
    /// False when the folder could not be opened.
    /// </summary>
    public static async Task<bool> ShowInFolderAsync(Control? anchor, string path)
    {
        if (OperatingSystem.IsWindows() && await CheckAsync(path, () => FileExists(path)))
        {
            try
            {
                using var _ = Process.Start(new ProcessStartInfo("explorer.exe") { Arguments = $"/select,\"{Path.GetFullPath(path)}\"" });
                return true;
            }
            catch (Exception e)
            {
                LogService.Error($"Could not show '{path}' in its folder", e);
            }
        }
        return await OpenFolderAsync(anchor, path);
    }

    /// <summary>Opens the folder containing a file (or the folder itself).</summary>
    public static async Task<bool> OpenFolderAsync(Control? anchor, string path)
    {
        var folder = await CheckAsync(path, () =>
        {
            var f = DirectoryExists(path) ? path : Path.GetDirectoryName(path);
            return f is not null && DirectoryExists(f) ? f : null;
        });
        if (folder is null) return false;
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

    /// <summary>
    /// Opens a <c>mailto:</c> draft in the default mail app (the email bridge's fallback, MSG.20). Only a mailto link is opened;
    /// a failure is logged without the link, which holds addresses.
    /// </summary>
    public static async Task<bool> OpenMailtoAsync(Control? anchor, Uri mailto)
    {
        if (mailto.Scheme != Uri.UriSchemeMailto) return false;
        if (TopLevel.GetTopLevel(anchor)?.Launcher is { } launcher && await launcher.LaunchUriAsync(mailto))
            return true;
        try
        {
            using var _ = Process.Start(new ProcessStartInfo(mailto.AbsoluteUri) { UseShellExecute = true });
            return true;
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            LogService.Warn("Could not open an email draft in the mail app", e);
            return false;
        }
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

    /// <summary>Tests: stands in for the file and folder existence checks, for this async flow only.</summary>
    internal static readonly System.Threading.AsyncLocal<Func<string, bool>?> ExistsForTests = new();

    /// <summary>Runs <paramref name="check"/> on a pool thread for a network or device path, otherwise here.</summary>
    private static Task<T> CheckAsync<T>(string path, Func<T> check) =>
        GlobalConfig.IsNetworkOrDevicePath(path) ? Task.Run(check) : Task.FromResult(check());

    private static bool FileExists(string path) => ExistsForTests.Value is { } probe ? probe(path) : File.Exists(path);

    private static bool DirectoryExists(string path) => ExistsForTests.Value is { } probe ? probe(path) : Directory.Exists(path);

    private static bool ShellOpen(string target)
    {
        try
        {
            using var _ = Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
            return true;
        }
        catch (Exception e)
        {
            LogService.Error($"Could not open '{target}'", e);
            return false;
        }
    }
}
