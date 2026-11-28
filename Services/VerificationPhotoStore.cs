using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Shielding;

namespace Olympus_2.Services;

/// <summary>
/// The files behind shielding verification photos (architecture.md D27). Each verification's photos live in
/// <c>Assets/Shielding/Verifications/&lt;id&gt;/</c>; photos added before a verification's first save are staged in
/// <c>Verifications/_staging/&lt;editor session&gt;/</c> and moved in by <see cref="MoveIntoPlace"/> after it is
/// saved. Stored paths are portable (<see cref="GlobalConfig.ToStoredAssetPath"/>). File errors are logged, never thrown,
/// except when importing a photo the user chose.
/// </summary>
public static class VerificationPhotoStore
{
    public const string FolderName = "Verifications";
    public const string StagingFolderName = "_staging";

    /// <summary>Image types Olympus can show (decoded by Skia).</summary>
    public static readonly IReadOnlyList<string> Extensions = new[] { ".jpg", ".jpeg", ".png", ".bmp", ".gif", ".webp" };

    /// <summary>The asset subfolder (relative to Assets) that backups include.</summary>
    public static string AssetSubfolder => "Shielding/" + FolderName;

    public static string Root => Path.Combine(GlobalConfig.assetPath_Shielding, FolderName);

    public static string FolderFor(int verificationId) => Path.Combine(Root, verificationId.ToString(CultureInfo.InvariantCulture));

    public static string StagingFolder(string session) => Path.Combine(Root, StagingFolderName, GlobalConfig.SafeFileName(session, "session"));

    public static bool IsSupported(string path) => Extensions.Contains(Path.GetExtension(path).ToLowerInvariant());

    /// <summary>
    /// Copies a chosen image into the verification's folder (or the editor's staging folder when the verification
    /// isn't saved yet) under a new unique name; returns the portable path. Throws for an unsupported or missing file.
    /// </summary>
    public static string Import(string sourceFile, int? verificationId, string stagingSession)
    {
        if (!File.Exists(sourceFile)) throw new FileNotFoundException("The photo file no longer exists.", sourceFile);
        if (!IsSupported(sourceFile))
            throw new InvalidOperationException($"\"{Path.GetFileName(sourceFile)}\" isn't a supported image (use JPEG, PNG, BMP, GIF or WebP).");

        var folder = verificationId is { } id ? FolderFor(id) : StagingFolder(stagingSession);
        Directory.CreateDirectory(folder);
        var target = Path.Combine(folder, NewFileName(sourceFile));
        File.Copy(sourceFile, target, overwrite: false);
        return GlobalConfig.ToStoredAssetPath(target);
    }

    private static string NewFileName(string sourceFile) =>
        $"{DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}-{Guid.NewGuid().ToString("N")[..8]}{Path.GetExtension(sourceFile).ToLowerInvariant()}";

    /// <summary>The photo's file on this machine, or null when it is missing.</summary>
    public static string? Resolve(ShieldingVerificationPhoto photo) => GlobalConfig.ResolveAssetPath(photo.FilePath);

    /// <summary>
    /// Moves every photo of a saved verification that isn't yet in its folder (staged photos) into it and updates
    /// <see cref="ShieldingVerificationPhoto.FilePath"/>; returns the photos whose path changed. <paramref name="failed"/>
    /// counts the photos that could not be moved: they keep their path and file (staging clean-up keeps files a stored
    /// photo refers to), and the next save tries again.
    /// </summary>
    public static List<ShieldingVerificationPhoto> MoveIntoPlace(ShieldingVerification v, out int failed)
    {
        var moved = new List<ShieldingVerificationPhoto>();
        failed = 0;
        if (v.Id is not { } id) return moved;
        var folder = Path.GetFullPath(FolderFor(id));
        foreach (var photo in v.Photos)
        {
            var current = Resolve(photo);
            if (current is null || IsInside(current, folder)) continue;
            try
            {
                Directory.CreateDirectory(folder);
                var target = Path.Combine(folder, Path.GetFileName(current));
                if (File.Exists(target)) target = Path.Combine(folder, NewFileName(current));
                if (IsInside(current, Path.GetFullPath(Path.Combine(Root, StagingFolderName)))) File.Move(current, target);
                else File.Copy(current, target);
                photo.FilePath = GlobalConfig.ToStoredAssetPath(target);
                moved.Add(photo);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                LogService.Warn($"Could not move verification photo {current} into {folder}", e);
                failed++;
            }
        }

        return moved;
    }

    /// <summary>
    /// Reverses <see cref="MoveIntoPlace"/> for one photo whose new path could not be stored: the file goes back to
    /// <paramref name="originalFile"/> when it was moved (a copy leaves the original in place) and the photo
    /// takes <paramref name="originalStoredPath"/> again.
    /// </summary>
    public static void UndoMove(ShieldingVerificationPhoto photo, string originalStoredPath, string? originalFile)
    {
        var placed = Resolve(photo);
        var original = originalFile;
        photo.FilePath = originalStoredPath;
        if (placed is null || original is null) return;
        try
        {
            if (!File.Exists(original) && File.Exists(placed)) File.Move(placed, original);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            LogService.Warn($"Could not move verification photo {placed} back to {original}", e);
        }
    }

    /// <summary>Deletes files in the verification's folder that none of its photos refer to (after an unsigned save).</summary>
    public static int RemoveUnreferenced(ShieldingVerification v)
    {
        if (v.Id is not { } id) return 0;
        var folder = FolderFor(id);
        if (!Directory.Exists(folder)) return 0;
        var keep = v.Photos.Select(Resolve).OfType<string>().Select(Path.GetFullPath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var removed = 0;
        foreach (var file in Directory.GetFiles(folder))
        {
            if (keep.Contains(Path.GetFullPath(file))) continue;
            try
            {
                File.Delete(file);
                removed++;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                LogService.Warn($"Could not delete unused verification photo {file}", e);
            }
        }

        return removed;
    }

    /// <summary>Deletes a verification's photo folder (after the verification is deleted).</summary>
    public static void DeleteFolder(int verificationId) => DeleteDirectory(FolderFor(verificationId));

    public static void DeleteFolders(IEnumerable<int> verificationIds)
    {
        foreach (var id in verificationIds) DeleteFolder(id);
    }

    /// <summary>
    /// Deletes an editor's staging folder (the editor closed). Files in <paramref name="keepFiles"/> (full paths of
    /// staged files a stored photo still refers to, after a move failed) are kept, and so is the folder holding them.
    /// </summary>
    public static void DeleteStaging(string session, IReadOnlySet<string>? keepFiles = null) =>
        DeleteStagingFolder(StagingFolder(session), keepFiles);

    /// <summary>
    /// Deletes staging folders older than <paramref name="age"/> (left by a crash), except the files in
    /// <paramref name="keepFiles"/>; returns how many folders were cleaned.
    /// </summary>
    public static int CleanStaleStaging(TimeSpan age, IReadOnlySet<string>? keepFiles = null)
    {
        var staging = Path.Combine(Root, StagingFolderName);
        if (!Directory.Exists(staging)) return 0;
        var removed = 0;
        foreach (var dir in Directory.GetDirectories(staging))
        {
            if (DateTime.Now - Directory.GetLastWriteTime(dir) < age) continue;
            DeleteStagingFolder(dir, keepFiles);
            removed++;
        }

        return removed;
    }

    private static void DeleteStagingFolder(string folder, IReadOnlySet<string>? keepFiles)
    {
        if (keepFiles is null || keepFiles.Count == 0 || !Directory.Exists(folder))
        {
            DeleteDirectory(folder);
            return;
        }
        var kept = 0;
        foreach (var file in Directory.GetFiles(folder, "*", SearchOption.AllDirectories))
        {
            if (keepFiles.Contains(Path.GetFullPath(file)))
            {
                kept++;
                continue;
            }
            try { File.Delete(file); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                LogService.Warn($"Could not delete staged verification photo {file}", e);
            }
        }
        if (kept == 0) DeleteDirectory(folder);
    }

    private static void DeleteDirectory(string folder)
    {
        try
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            LogService.Warn($"Could not delete verification photo folder {folder}", e);
        }
    }

    private static bool IsInside(string path, string folder)
    {
        var full = Path.GetFullPath(path);
        var root = folder.EndsWith(Path.DirectorySeparatorChar) ? folder : folder + Path.DirectorySeparatorChar;
        return full.StartsWith(root, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    }
}
