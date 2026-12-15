using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace Olympus_2.Services;

/// <summary>Settings › Exports (Q17), kept for this computer in <c>display-settings.json</c>. Off until a base folder is set.</summary>
public sealed class ExportOptions
{
    /// <summary>The folder exports are filed under; blank means off (every export asks where to save, as before).</summary>
    public string? BaseFolder { get; set; }

    public string FolderPattern { get; set; } = ExportNaming.DefaultFolderPattern;
    public string FilePattern { get; set; } = ExportNaming.DefaultFilePattern;

    public bool IsOn => !string.IsNullOrWhiteSpace(BaseFolder);

    public ExportOptions Copy() => (ExportOptions)MemberwiseClone();

    public bool SameAs(ExportOptions o) => BaseFolder == o.BaseFolder && FolderPattern == o.FolderPattern && FilePattern == o.FilePattern;
}

/// <summary>
/// Q17: the one place that decides whether a PDF, CSV or ZIP export is filed by the Settings › Exports pattern or asks where to save
/// (<see cref="ExportService.SaveAsync"/> and the page save helper both ask here). Holding Shift while choosing an export (Windows)
/// still opens the Save As dialog.
/// </summary>
public static class ExportFiling
{
    private static readonly HashSet<string> Filed = new(StringComparer.OrdinalIgnoreCase) { ".pdf", ".csv", ".zip" };

    /// <summary>The options in force; tests replace them.</summary>
    internal static Func<ExportOptions> Current { get; set; } = () => UiScaleService.Settings.Exports;

    /// <summary>True while the user holds Shift (a Save As dialog is wanted); tests replace it.</summary>
    internal static Func<bool> ShiftHeld { get; set; } = DefaultShiftHeld;

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);

    private static bool DefaultShiftHeld() => OperatingSystem.IsWindows() && (GetAsyncKeyState(0x10) & 0x8000) != 0;

    /// <summary>The path the export would be filed at, or null when filing is off, the type is not PDF, CSV or ZIP, or Shift is held.</summary>
    public static string? Plan(string suggestedName, ExportContext? context, DateTime? today = null, Func<string, bool>? exists = null)
    {
        var options = Current();
        var extension = Path.GetExtension(suggestedName);
        if (!options.IsOn || !Filed.Contains(extension) || ShiftHeld()) return null;
        try
        {
            return ExportNaming.Build(options.BaseFolder, options.FolderPattern, options.FilePattern, context ?? new ExportContext(),
                today ?? DateTime.Now, extension, Path.GetFileNameWithoutExtension(suggestedName), exists ?? File.Exists);
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    /// <summary>Files <paramref name="bytes"/> at the planned path, or returns null when no path is planned (the caller shows Save As). Never overwrites.</summary>
    public static async Task<string?> TryFileAsync(string suggestedName, ExportContext? context, byte[] bytes)
    {
        if (Plan(suggestedName, context) is not { } path) return null;
        var folder = Path.GetDirectoryName(path)!;
        try
        {
            Directory.CreateDirectory(folder);
            // CreateNew: a file that appeared since the plan makes this fail instead of overwriting it.
            for (var attempt = 0; ; attempt++)
            {
                try
                {
                    await using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
                    await stream.WriteAsync(bytes);
                    break;
                }
                catch (IOException) when (File.Exists(path) && attempt < 5)
                {
                    path = Plan(suggestedName, context) ?? throw new IOException("No free file name.");
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Unreachable();
            return null;                                    // the caller shows Save As
        }
        UserNotices.FileSaved(path);
        return path;
    }

    /// <summary>Says once why the Save As dialog opens instead of filing (the base folder can't be reached); tests replace it.</summary>
    internal static Action<string> UnreachableNotice { get; set; } =
        message => UserNotices.Info("Saving", message);

    private static void Unreachable() =>
        UnreachableNotice($"Olympus could not reach {Current().BaseFolder}, so choose a place.");

    /// <summary>The path to write for a caller that writes the file itself (the page save helper), announced once written by <see cref="Announce"/>.</summary>
    public static string? PlanFor(string suggestedName, ExportContext? context)
    {
        if (Plan(suggestedName, context) is not { } path) return null;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            return path;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Unreachable();
            return null;
        }
    }

    public static void Announce(string path) => UserNotices.FileSaved(path);
}
