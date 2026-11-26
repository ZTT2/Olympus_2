using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;

namespace Olympus_2.Services;

/// <summary>
/// The image files of a verification's floorplan snapshot (D125): the drawing, the imported drawing and inserted images
/// are copied into <c>Assets/Shielding/Verifications/&lt;id&gt;/floorplan-&lt;n&gt;/</c> (inside the verification's photo folder,
/// so backups carry them and deleting the verification removes them). The design editor rewrites a design's files in
/// place, so a snapshot that named the design's files would change with it. Photo clean-up looks only at the top of the
/// folder, so it never removes these.
/// </summary>
public static class VerificationFloorplanFiles
{
    /// <summary>Each snapshot's copies live in their own subfolder with this prefix.</summary>
    public const string FolderPrefix = "floorplan-";

    /// <summary>
    /// Copies the files <paramref name="source"/> names into a new snapshot folder of the verification and returns the
    /// snapshot naming the copies (a file that doesn't exist becomes null). Nothing is copied when it names no file.
    /// Throws <see cref="InvalidOperationException"/> (after removing what it copied) when a file can't be copied.
    /// </summary>
    public static VerificationFloorplanSnapshot Copy(int verificationId, VerificationFloorplanSnapshot source)
    {
        var plan = string.IsNullOrWhiteSpace(source.FloorplanData) ? null : FloorplanModel.FromJson(source.FloorplanData);
        var named = new[] { source.FloorplanImagePath, plan?.UnderlayPath }
            .Concat(plan?.Items.Select(i => i.ImagePath) ?? []).Any(p => !string.IsNullOrWhiteSpace(p));
        if (!named) return source;

        var folder = Path.Combine(VerificationPhotoStore.FolderFor(verificationId), FolderPrefix + Guid.NewGuid().ToString("N"));
        try
        {
            string? CopyFile(string? stored)
            {
                if (GlobalConfig.ResolveAssetPath(stored) is not { } file) return null;
                Directory.CreateDirectory(folder);
                var target = Path.Combine(folder, Path.GetFileName(file));
                if (File.Exists(target)) target = Path.Combine(folder, $"{Guid.NewGuid():N}{Path.GetExtension(file)}");
                File.Copy(file, target);
                return GlobalConfig.ToStoredAssetPath(target);
            }

            var image = CopyFile(source.FloorplanImagePath);
            var data = source.FloorplanData;
            if (plan is not null && (plan.UnderlayPath is not null || plan.Items.Any(i => i.ImagePath is not null)))
            {
                plan.UnderlayPath = CopyFile(plan.UnderlayPath);
                foreach (var item in plan.Items.Where(i => i.ImagePath is not null)) item.ImagePath = CopyFile(item.ImagePath);
                data = plan.ToJson();
            }

            return new VerificationFloorplanSnapshot(data, image);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            DeleteFolder(folder);
            LogService.Error($"Could not copy the floorplan files of verification {verificationId}", e);
            throw new InvalidOperationException("Could not copy the floor plan drawing into the verification's folder. Nothing was saved.", e);
        }
    }

    /// <summary>
    /// Deletes the verification's snapshot folders that <paramref name="keep"/> doesn't use (earlier snapshots of an unsigned
    /// verification, or copies of a save that failed). Callers never pass a signed verification's earlier state.
    /// </summary>
    public static void RemoveOthers(int verificationId, VerificationFloorplanSnapshot? keep)
    {
        var root = VerificationPhotoStore.FolderFor(verificationId);
        if (!Directory.Exists(root)) return;
        var used = keep is null ? new HashSet<string>() : FoldersOf(keep).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var folder in Directory.GetDirectories(root, FolderPrefix + "*"))
            if (!used.Contains(Path.GetFullPath(folder))) DeleteFolder(folder);
    }

    /// <summary>
    /// The snapshot folders made during one write: deleted when it is disposed unless <see cref="Keep"/> was called after
    /// the commit, so a create, save or sign that fails leaves no copies behind.
    /// </summary>
    public sealed class PendingCopies : IDisposable
    {
        private readonly List<string> _folders = new();
        private bool _kept;

        /// <summary>Remembers the folder holding the snapshot's copies; returns the snapshot.</summary>
        public VerificationFloorplanSnapshot Track(VerificationFloorplanSnapshot snapshot)
        {
            _folders.AddRange(FoldersOf(snapshot));
            return snapshot;
        }

        /// <summary>The write committed: the copies stay.</summary>
        public void Keep() => _kept = true;

        public void Dispose()
        {
            if (_kept) return;
            foreach (var folder in _folders) DeleteFolder(folder);
        }
    }

    /// <summary>The snapshot folders (<see cref="FolderPrefix"/>) holding the files the snapshot names.</summary>
    private static IEnumerable<string> FoldersOf(VerificationFloorplanSnapshot snapshot) =>
        Paths(snapshot).Select(GlobalConfig.ResolveAssetPath).OfType<string>()
            .Select(f => Path.GetDirectoryName(Path.GetFullPath(f))!)
            .Where(d => Path.GetFileName(d).StartsWith(FolderPrefix, StringComparison.Ordinal))
            .Distinct(StringComparer.OrdinalIgnoreCase);

    /// <summary>Every file path the snapshot names.</summary>
    public static IEnumerable<string?> Paths(VerificationFloorplanSnapshot snapshot)
    {
        var plan = FloorplanModel.FromJson(snapshot.FloorplanData);
        return new[] { snapshot.FloorplanImagePath, plan.UnderlayPath }.Concat(plan.Items.Select(i => i.ImagePath));
    }

    private static void DeleteFolder(string folder)
    {
        try
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            LogService.Warn($"Could not delete the floorplan snapshot folder {folder}", e);
        }
    }
}
