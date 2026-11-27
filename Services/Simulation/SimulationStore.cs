using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Olympus_2.Data;

namespace Olympus_2.Services.Simulation;

/// <summary>A simulation file operation that can't go ahead, with a sentence for the user (shown by <c>UserMessages</c>).</summary>
public sealed class SimulationStorageException(string message) : InvalidOperationException(message);

/// <summary>
/// Where simulation files live (glossary: Simulation cache).
/// <list type="bullet">
/// <item>Raw data and stage results: <c>&lt;appFolder&gt;/SimulationCache/&lt;study Uid&gt;/</c>, beside <c>Assets</c>, so it
/// follows <c>OLYMPUS_DATA_DIR</c> and is never backed up (the asset backup copies only <c>Assets</c>).</item>
/// <item>Reconstructions (immutable DICOM): <c>Assets/Simulation/Studies/&lt;reconstruction Uid&gt;/</c>, stored as the portable
/// path <see cref="StoredReconstructionPath"/> (the folder rule of <c>SimulationReconstructions.Path</c>).</item>
/// <item>Work in progress: <c>SimulationCache/.staging/&lt;study Uid&gt;/</c> (<c>raw/</c> and <c>reconstructions/&lt;Uid&gt;/</c>),
/// moved into place by <see cref="PublishStaged"/> after the rows commit, and swept at start-up (<see cref="SweepStaging"/>).</item>
/// </list>
/// File clean-up after a database change is logged, never thrown (architecture §5.5).
/// </summary>
public sealed class SimulationStore
{
    public const string CacheFolderName = "SimulationCache";
    public const string StagingFolderName = ".staging";
    public const string RawFolderName = "raw";
    public const string ReconstructionsFolderName = "reconstructions";

    /// <summary>Thumbnails of the Simulation page's lists (study and phantom), under the cache root.</summary>
    public const string ThumbnailsFolderName = "thumbnails";

    /// <summary>Stage previews, one folder per study, under the cache root (kept apart from the raw data, which a publish replaces).</summary>
    public const string PreviewsFolderName = "previews";

    /// <summary>The reconstruction folders under Assets (portable, '/'-separated).</summary>
    public const string StudiesFolder = "Simulation/Studies";

    /// <summary>
    /// Free space a simulation must leave on the disk, so the database, logs and backups can still be written: 2 GB (binary).
    /// A margin of our choosing (plan step 4.3 asks for one without a figure).
    /// </summary>
    public const long FreeSpaceMarginBytes = 2L * BytesPerGiB;

    private const long BytesPerGiB = 1024L * 1024 * 1024;

    private readonly string _assetsRoot;
    private readonly Func<string, long?> _freeBytes;

    /// <summary>A store rooted at <paramref name="appFolder"/> and <paramref name="assetsRoot"/>; <paramref name="freeBytes"/> reports a folder's free disk space (tests pass their own).</summary>
    public SimulationStore(string appFolder, string assetsRoot, Func<string, long?>? freeBytes = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(appFolder);
        ArgumentException.ThrowIfNullOrWhiteSpace(assetsRoot);
        CacheRoot = Path.Combine(Path.GetFullPath(appFolder), CacheFolderName);
        _assetsRoot = Path.GetFullPath(assetsRoot);
        _freeBytes = freeBytes ?? DriveFreeBytes;
    }

    /// <summary>The store of the current data folder (read each time, so a changed data folder is followed).</summary>
    public static SimulationStore Default => new(CacheParentOverride ?? GlobalConfig.appFolder, GlobalConfig.assetsRoot);

    /// <summary>
    /// The folder <see cref="Default"/> keeps its cache in instead of the data folder; null in the app. Each test gets its own (T1), so
    /// a CTDI table, stage result or preview another test made never shows in it; a job keeps the store it started with.
    /// </summary>
    internal static string? CacheParentOverride { get; set; }

    public string CacheRoot { get; }

    public string StagingRoot => Path.Combine(CacheRoot, StagingFolderName);

    public string StudiesRoot => Path.Combine(_assetsRoot, "Simulation", "Studies");

    /// <summary>The value stored in <c>SimulationReconstructions.Path</c>: <c>Simulation/Studies/&lt;Uid&gt;</c>.</summary>
    public static string StoredReconstructionPath(string reconstructionUid) => $"{StudiesFolder}/{CheckUid(reconstructionUid)}";

    /// <summary>The full folder of a reconstruction's DICOM files.</summary>
    public string ReconstructionFolder(string reconstructionUid) => Path.Combine(StudiesRoot, CheckUid(reconstructionUid));

    /// <summary>The full folder of a study's raw data in the simulation cache.</summary>
    public string RawDataFolder(string studyUid) => Path.Combine(CacheRoot, CheckUid(studyUid));

    /// <summary>
    /// True when the study's raw data is not on this computer (its cache folder holds no <see cref="SimulationJobs.RawDataFileName"/>):
    /// it was made elsewhere, the cache was cleared, or it never finished. Reconstructions still open; a new reconstruction
    /// needs the raw data.
    /// </summary>
    public bool RawDataNotOnThisComputer(string studyUid) => !File.Exists(Path.Combine(RawDataFolder(studyUid), SimulationJobs.RawDataFileName));

    /// <summary>The study's staging folder (created).</summary>
    public string StagingFolder(string studyUid) => Directory.CreateDirectory(Path.Combine(StagingRoot, CheckUid(studyUid))).FullName;

    /// <summary>Where an acquisition writes the study's raw data before it is published (created).</summary>
    public string StagingRawFolder(string studyUid) => Directory.CreateDirectory(Path.Combine(StagingFolder(studyUid), RawFolderName)).FullName;

    /// <summary>Where a reconstruction's files are written before they are published (created).</summary>
    public string StagingReconstructionFolder(string studyUid, string reconstructionUid) =>
        Directory.CreateDirectory(Path.Combine(StagingFolder(studyUid), ReconstructionsFolderName, CheckUid(reconstructionUid))).FullName;

    /// <summary>
    /// Moves a study's staged files into place, after the rows that name them have committed: the raw data replaces the
    /// study's cache folder, and each staged reconstruction becomes its folder under Assets (never over an existing one,
    /// because a reconstruction never changes). The staging folder is then deleted. Returns the reconstruction Uids moved.
    /// </summary>
    /// <exception cref="SimulationStorageException">
    /// A reconstruction folder already exists, or the new raw data could not be moved in and the earlier raw data could not be put back
    /// (the message names the folder that keeps it).
    /// </exception>
    public IReadOnlyList<string> PublishStaged(string studyUid)
    {
        var staging = Path.Combine(StagingRoot, CheckUid(studyUid));
        if (!Directory.Exists(staging)) return Array.Empty<string>();
        var moved = new List<string>();
        var stagedRecons = Path.Combine(staging, ReconstructionsFolderName);
        if (Directory.Exists(stagedRecons))
        {
            foreach (var source in Directory.GetDirectories(stagedRecons).Order(StringComparer.Ordinal))
            {
                var uid = Path.GetFileName(source);
                var target = ReconstructionFolder(uid);
                if (Directory.Exists(target))
                    throw new SimulationStorageException($"The reconstruction folder {StoredReconstructionPath(uid)} already exists, so it was not replaced.");
                Directory.CreateDirectory(StudiesRoot);
                MoveDirectory(source, target);
                moved.Add(uid);
            }
        }

        var stagedRaw = Path.Combine(staging, RawFolderName);
        if (Directory.Exists(stagedRaw))
        {
            Directory.CreateDirectory(CacheRoot);
            ReplaceFolder(stagedRaw, RawDataFolder(studyUid), "raw data");
        }

        TryDelete(staging, "staging folder");
        return moved;
    }

    /// <summary>Deletes a study's staged files (the acquisition or reconstruction failed or was cancelled).</summary>
    public void DiscardStaged(string studyUid) => TryDelete(Path.Combine(StagingRoot, CheckUid(studyUid)), "staging folder");

    /// <summary>The stage cache's folder (<see cref="DiskStageCache"/>).</summary>
    public string StagesRoot => Path.Combine(CacheRoot, DiskStageCache.FolderName);

    /// <summary>The thumbnails' folder (<see cref="SimulationThumbnails"/>).</summary>
    public string ThumbnailsRoot => Path.Combine(CacheRoot, ThumbnailsFolderName);

    /// <summary>The folder of a study's stage previews (<see cref="SimulationThumbnails"/>).</summary>
    public string PreviewsFolder(string studyUid) => Path.Combine(CacheRoot, PreviewsFolderName, CheckUid(studyUid));

    /// <summary>The folder of the scatter kernel tables (glossary: Scatter kernel table; one <c>.osk</c> file per unit, beam, field and object length).</summary>
    public const string ScatterKernelsFolderName = ".scatter-kernels";

    /// <summary>The folder of the normalised CTDI tables (one <c>.ctdi.json</c> file per unit, kV, bowtie and CTDI phantom).</summary>
    public const string CtdiFolderName = ".ctdi";

    /// <summary>The scatter kernel tables' folder (a <see cref="Olympus.Simulation.Physics.Ct.DirectoryScatterKernelCache"/>).</summary>
    public string ScatterKernelsRoot => Path.Combine(CacheRoot, ScatterKernelsFolderName);

    /// <summary>The CTDI tables' folder (a <see cref="Olympus.Simulation.Physics.Ct.DirectoryNormalisedCtdiCache"/>).</summary>
    public string CtdiRoot => Path.Combine(CacheRoot, CtdiFolderName);

    /// <summary>The size of the scatter kernel tables, bytes.</summary>
    public long ScatterKernelsSizeBytes() => FolderBytes(ScatterKernelsRoot);

    /// <summary>
    /// Start-up, before any job exists: deletes everything left in the staging folder by a run that did not finish, and the
    /// stage cache's, kernel tables' and CTDI tables' half-written <c>*.tmp</c> files. Returns how many entries went.
    /// </summary>
    public int SweepStaging()
    {
        var removed = 0;
        if (Directory.Exists(StagingRoot))
        {
            foreach (var entry in Directory.EnumerateFileSystemEntries(StagingRoot).ToList())
            {
                if (Directory.Exists(entry) ? TryDelete(entry, "staging folder") : TryDeleteFile(entry)) removed++;
            }
        }

        foreach (var folder in new[] { StagesRoot, ScatterKernelsRoot, CtdiRoot })
        {
            if (!Directory.Exists(folder)) continue;
            foreach (var temp in Directory.EnumerateFiles(folder, "*" + DiskStageCache.TempExtension).ToList())
            {
                if (TryDeleteFile(temp)) removed++;
            }
        }

        if (removed > 0) LogService.Info($"Simulation cache: removed {removed.ToString(CultureInfo.InvariantCulture)} unfinished staging entries.");
        return removed;
    }

    /// <summary>
    /// Refuses to start work that needs <paramref name="neededBytes"/> when it would leave less than
    /// <see cref="FreeSpaceMarginBytes"/> free on the simulation cache's disk. An unknown free space lets the work go ahead.
    /// </summary>
    /// <exception cref="SimulationStorageException">Not enough free space, with the figures in the message.</exception>
    public void EnsureFreeSpace(long neededBytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(neededBytes);
        Directory.CreateDirectory(CacheRoot);
        if (_freeBytes(CacheRoot) is not { } free) return;
        if (free - neededBytes >= FreeSpaceMarginBytes) return;
        throw new SimulationStorageException(
            $"There isn't enough free disk space for this simulation. It needs about {Gb(neededBytes)} and {Gb(free)} is free; " +
            $"Olympus keeps {Gb(FreeSpaceMarginBytes)} free for the database and backups. Free up space on the disk, or clear the " +
            "simulation cache in Settings › Simulation, and try again.");
    }

    /// <summary>The size of everything in the simulation cache, staging and stage results included, bytes.</summary>
    public long CacheSizeBytes() => FolderBytes(CacheRoot);

    /// <summary>The size of the stage results (<see cref="StagesRoot"/>), bytes.</summary>
    public long StagesSizeBytes() => FolderBytes(StagesRoot);

    /// <summary>
    /// A warning for the user when the simulation cache, stage results included, is larger than <paramref name="quotaBytes"/>;
    /// null when it is not.
    /// </summary>
    public string? QuotaWarning(long quotaBytes)
    {
        var size = CacheSizeBytes();
        return size <= quotaBytes
            ? null
            : $"The simulation cache holds {Gb(size)} ({Gb(StagesSizeBytes())} of it stage results, {Gb(ScatterKernelsSizeBytes())} scatter kernel tables), " +
              $"more than the {Gb(quotaBytes)} set in Settings › Simulation. Clear Cache frees the stage results and kernel tables; delete studies you no longer need, or clear the raw data of " +
              "finished studies (their reconstructions stay).";
    }

    private static long FolderBytes(string folder) =>
        Directory.Exists(folder) ? Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length) : 0;

    /// <summary>After a study's rows were deleted: its raw data, staging and reconstruction folders. Failures are logged.</summary>
    public void DeleteStudyFiles(string studyUid, IEnumerable<string> reconstructionUids)
    {
        if (!string.IsNullOrWhiteSpace(studyUid))
        {
            TryDelete(RawDataFolder(studyUid), "raw data folder");
            DiscardStaged(studyUid);
            TryDelete(PreviewsFolder(studyUid), "stage previews folder");
            var thumbnail = SimulationThumbnails.StudyThumbnailPath(this, studyUid);
            if (File.Exists(thumbnail)) TryDeleteFile(thumbnail);
        }

        foreach (var uid in reconstructionUids) DeleteReconstructionFolder(uid);
    }

    /// <summary>The size of the reconstructions under Assets (<see cref="StudiesRoot"/>, backed up with the assets), bytes.</summary>
    public long ReconstructionsSizeBytes() => FolderBytes(StudiesRoot);

    /// <summary>The sentence Clear Cache refuses with while a simulation job is queued or running (it holds stage results).</summary>
    public const string ClearCacheBusyMessage = "A simulation is running. Wait for it to finish, or cancel it, then clear the cache.";

    /// <summary>
    /// Clear Cache (Settings › Simulation): deletes the stage results, thumbnails, stage previews, scatter kernel tables and CTDI tables, all of which are made again
    /// when needed. Raw data (Delete Raw Data… per study) and the reconstructions under Assets are never touched. Refused while a
    /// simulation job exists. Returns the bytes freed; a file that can't be deleted is logged and left.
    /// </summary>
    /// <exception cref="SimulationStorageException">A simulation job is queued or running.</exception>
    public long ClearCache()
    {
        if (SimulationJobs.Jobs.Count > 0) throw new SimulationStorageException(ClearCacheBusyMessage);
        var before = CacheSizeBytes();
        TryDelete(StagesRoot, "stage cache");
        TryDelete(ThumbnailsRoot, "thumbnails folder");
        TryDelete(Path.Combine(CacheRoot, PreviewsFolderName), "stage previews folder");
        TryDelete(ScatterKernelsRoot, "scatter kernel tables");
        TryDelete(CtdiRoot, "CTDI tables");
        TryDelete(Path.Combine(CacheRoot, SimulationDoseTables.LegacyFolderName), "Phase 6A instant CTDI tables");
        var freed = before - CacheSizeBytes();
        LogService.Info($"Simulation cache cleared: {Gb(freed)} freed.");
        return freed;
    }

    /// <summary>After Delete Raw Data… committed: the study's raw data folder and stage previews. Failures are logged.</summary>
    public void DeleteRawData(string studyUid)
    {
        TryDelete(RawDataFolder(studyUid), "raw data folder");
        TryDelete(PreviewsFolder(studyUid), "stage previews folder");
    }

    /// <summary>After a reconstruction's row was deleted: its folder. A failure is logged.</summary>
    public void DeleteReconstructionFolder(string reconstructionUid) => TryDelete(ReconstructionFolder(reconstructionUid), "reconstruction folder");

    /// <summary>A Uid names a folder, so it must be one path segment (no separators, no dots).</summary>
    private static string CheckUid(string uid)
    {
        if (string.IsNullOrWhiteSpace(uid) || uid.Any(ch => !char.IsAsciiLetterOrDigit(ch) && ch != '-'))
            throw new ArgumentException($"'{uid}' is not a valid Uid for a simulation folder.", nameof(uid));
        return uid;
    }

    /// <summary>Moves a folder; across disks (a data folder on another drive) it copies and then deletes.</summary>
    /// <summary>
    /// Replaces <paramref name="target"/> with <paramref name="source"/> without ever losing the earlier folder: it is renamed aside
    /// ("&lt;name&gt;.previous-&lt;UTC time&gt;"), the new one is moved in, and the aside folder is deleted only then. When the move fails
    /// the earlier folder is moved back and the error is rethrown; when that fails too, both folders stay, it is logged, and a
    /// <see cref="SimulationStorageException"/> says where the earlier data is (it is never deleted).
    /// </summary>
    private static void ReplaceFolder(string source, string target, string what)
    {
        string? aside = null;
        if (Directory.Exists(target))
        {
            aside = target + ".previous-" + DateTime.UtcNow.ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture);
            MoveDirectory(target, aside);
        }

        try
        {
            MoveDirectory(source, target);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException && aside is not null)
        {
            try
            {
                // a partial copy (another drive) is the new data, still whole in the source
                if (Directory.Exists(target)) Directory.Delete(target, recursive: true);
                MoveDirectory(aside!, target);
            }
            catch (Exception back) when (back is IOException or UnauthorizedAccessException)
            {
                LogService.Error($"The earlier {what} could not be put back; it is kept in {aside}", back);
                throw new SimulationStorageException(
                    $"The new {what} could not be moved into place ({e.Message}), and the earlier {what} could not be put back. It is kept in {aside}.");
            }

            throw;
        }

        if (aside is not null) TryDelete(aside, "earlier " + what);
    }

    /// <summary>Tests: called before every folder move with the source and target; throwing stands for a move the disk refuses.</summary>
    internal static Action<string, string>? BeforeMoveForTests { get; set; }

    private static void MoveDirectory(string source, string target)
    {
        BeforeMoveForTests?.Invoke(source, target);
        try
        {
            Directory.Move(source, target);
        }
        catch (IOException) when (!string.Equals(Path.GetPathRoot(source), Path.GetPathRoot(target), StringComparison.OrdinalIgnoreCase))
        {
            CopyDirectory(source, target);
            Directory.Delete(source, recursive: true);
        }
    }

    private static void CopyDirectory(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (var file in Directory.GetFiles(source)) File.Copy(file, Path.Combine(target, Path.GetFileName(file)));
        foreach (var dir in Directory.GetDirectories(source)) CopyDirectory(dir, Path.Combine(target, Path.GetFileName(dir)));
    }

    private static bool TryDelete(string folder, string what)
    {
        try
        {
            if (!Directory.Exists(folder)) return false;
            Directory.Delete(folder, recursive: true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            LogService.Warn($"Could not delete the simulation {what} {folder}", e);
            return false;
        }
    }

    private static bool TryDeleteFile(string file)
    {
        try
        {
            File.Delete(file);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            LogService.Warn($"Could not delete the simulation staging file {file}", e);
            return false;
        }
    }

    private static long? DriveFreeBytes(string folder)
    {
        try
        {
            var root = Path.GetPathRoot(Path.GetFullPath(folder));
            return string.IsNullOrEmpty(root) ? null : new DriveInfo(root).AvailableFreeSpace;
        }
        catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException)
        {
            LogService.Warn($"Could not read the free disk space of {folder}", e);
            return null;
        }
    }

    /// <summary>Bytes as GB (binary) with one decimal, e.g. "3.5 GB".</summary>
    private static string Gb(long bytes) => (bytes / (double)BytesPerGiB).ToString("0.0", CultureInfo.InvariantCulture) + " GB";
}
