using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using FellowOakDicom;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Imaging;
using Olympus_2.Services.Dicom;

namespace Olympus_2.Services.Imaging;

/// <summary>What to save: an imported series, where it goes and what it is linked to.</summary>
public sealed record SaveSeriesRequest(
    ImportedSeries Series,
    int UnitId,
    string Kind,
    string ScanSetting,
    bool MarkBaseline,
    int? TestSessionId,
    IReadOnlyList<string> TestIds,
    int? TestIssueId,
    int? QcRecordId,
    string? Description,
    string? Notes,
    BlackoutPlan? Blackout,
    string? AmendmentReason)
{
    /// <summary>The physicist's note acknowledging the recycled image warning (B4.13); null when there was none.</summary>
    public string? RecycleNote { get; init; }

    /// <summary>
    /// Olympus made the image itself from a camera picture (a phone photo, <see cref="PhonePhoto"/>): it has no burned-in
    /// annotation from a modality, so the black-out check that DICOM secondary captures get does not apply.
    /// </summary>
    public bool MadeByOlympus { get; init; }
}

/// <summary>A saved series: its id, file count, bytes written and the fields the leftover check removed.</summary>
public sealed record SaveSeriesResult(int SeriesId, int Files, long Bytes, IReadOnlyList<string> LeftoverHits);

/// <summary>
/// Saves an imported series to a unit (glossary: image series). Every file is blacked out (when planned) and
/// anonymised into a staging folder off the UI thread, hashed, registered through <see cref="ImageSeriesManager"/>
/// and only then moved into <c>Assets/Images/&lt;unit&gt;/&lt;uid&gt;</c>. A cancel or any failure deletes the staging
/// folder and leaves no rows, so a half-saved series never exists; a save the app stopped between registering and moving
/// is finished at the next start (<see cref="RecoverInterruptedSaves"/>). Original files are never copied. Nothing stops a
/// second Olympus from starting on the same computer, so the recovery leaves a staging folder written in the last
/// <see cref="RecoveryQuietTime"/> alone, and a save whose folder was put in place by someone else's move still succeeds.
/// </summary>
public static class SeriesSaver
{
    public const string BlackoutMissing = "Black out burned-in text before saving.";

    /// <summary>The folder under <c>Assets/Images</c> a series is written into before it is moved into place.</summary>
    public const string StagingFolderName = ".staging";

    /// <summary>The staging folder of the series with this Uid.</summary>
    internal static string StagingFolder(string uid) => Path.Combine(GlobalConfig.assetPath_Images, StagingFolderName, uid);

    /// <summary>
    /// How long after its last write a staging folder is left alone at start-up: a save in another Olympus on this computer may
    /// still be between registering its rows and moving the folder.
    /// </summary>
    public static readonly TimeSpan RecoveryQuietTime = TimeSpan.FromMinutes(10);

    /// <summary>
    /// Start-up, before the sign-in window (A15-22): finishes each save that stopped after its rows were registered and before
    /// its folder left staging. Lists <c>Images/.staging</c> first (nothing to do, and no database read, when it is missing or
    /// empty) and looks up only the series those folders name. A staging folder whose series' own folder
    /// (<see cref="ImageSeriesManager.SeriesFolder"/>) is missing is moved into place, unless it was written in the last
    /// <see cref="RecoveryQuietTime"/> (a save that may still be running). Nothing is ever deleted: a staging folder that
    /// belongs to no series, or to one whose folder is in place, is kept and logged once per start. Returns how many series were moved.
    /// </summary>
    public static int RecoverInterruptedSaves(DateTime? utcNow = null)
    {
        var root = Path.Combine(GlobalConfig.assetPath_Images, StagingFolderName);
        if (!Directory.Exists(root)) return 0;
        var folders = Directory.GetDirectories(root);
        if (folders.Length == 0) return 0;

        var now = utcNow ?? DateTime.UtcNow;
        var series = ImageSeriesManager.WithUids(folders.Select(f => Path.GetFileName(f)).ToList()).ToDictionary(s => s.Uid, StringComparer.Ordinal);
        var leftOver = new List<string>();
        var recovered = 0;
        foreach (var staging in folders)
        {
            var uid = Path.GetFileName(staging);
            if (!series.TryGetValue(uid, out var s) || Directory.Exists(ImageSeriesManager.FullFolder(s)))
            {
                leftOver.Add(uid);
                continue;
            }
            if (ImageSeriesManager.SeriesFolder(s) is not { } final)
            {
                LogService.Warn($"Image series {s.Uid}: its stored folder '{s.Folder}' is not a series folder under Assets/Images, so it was not recovered.");
                continue;
            }
            if (now - LastWrite(staging) < RecoveryQuietTime)
            {
                LogService.Info($"Image series {s.Uid}: its staging folder was written in the last {RecoveryQuietTime.TotalMinutes:0} minutes (a save may still be running), so it is left for the next start.");
                continue;
            }
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(final)!);
                Directory.Move(staging, final);
                recovered++;
                LogService.Info($"Recovered image series {s.Uid} of unit {s.UnitId}: its save was interrupted, so its staging folder was moved into place.");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                LogService.Error($"Could not move the staging folder of image series {s.Uid} into place; it was left where it is", e);
            }
        }
        if (leftOver.Count > 0)
            LogService.Warn($"{leftOver.Count} folder(s) in Assets/Images/{StagingFolderName} belong to no series waiting for its files; they were kept: {string.Join(", ", leftOver)}");
        return recovered;
    }

    /// <summary>The newest write time of a folder and the files in it (UTC).</summary>
    private static DateTime LastWrite(string folder) =>
        Directory.EnumerateFiles(folder).Select(File.GetLastWriteTimeUtc).Append(Directory.GetLastWriteTimeUtc(folder)).Max();

    /// <summary>
    /// True when <paramref name="final"/> holds every file of the save with its size: another Olympus's start-up recovery
    /// moved the staging folder into place while this save was between registering and moving (no single-instance guard).
    /// </summary>
    private static bool AlreadyInPlace(string final, IEnumerable<WrittenFile> files) =>
        Directory.Exists(final) && files.All(f => new FileInfo(Path.Combine(final, f.Name)) is { Exists: true } info && info.Length == f.Size);

    private sealed record WrittenFile(int Index, string Name, string Sha256, long Size, int FrameCount, ImageFingerprint Print);

    private sealed record Staged(List<WrittenFile> Files, string? SeriesDescription, IReadOnlyList<string> LeftoverHits, DeviceParts? Parts);

    public static async Task<SaveSeriesResult> SaveAsync(SaveSeriesRequest r, IProgress<int>? filesDone, CancellationToken ct, DateTime? now = null)
    {
        ClientAccess.EnsureCanEdit();
        // The backstop: whatever page asked, a simulated series never becomes a real record of a unit.
        if (r.Series.IsSimulated) throw new InvalidOperationException(ImportedSeries.SimulatedSaveRefusal);
        if (!SeriesKinds.IsKnown(r.Kind)) throw new ArgumentException($"Unknown series kind: {r.Kind}", nameof(r));
        if (string.IsNullOrWhiteSpace(r.ScanSetting)) throw new ArgumentException("Enter a scan setting.", nameof(r));
        if (r.Series.Slices.Count == 0) throw new ArgumentException("The series has no images.", nameof(r));
        if (r.Blackout is null && !r.MadeByOlympus && r.Series.Slices.Any(DicomBlackout.RequiresBlackout)) throw new InvalidOperationException(BlackoutMissing);
        var hash = DicomAnonymiser.SourceUidHash(r.Series.SeriesUid);
        if (ImageSeriesManager.FindBySourceHash(r.UnitId, hash) is { } existing)
            throw new InvalidOperationException($"Already saved to {UnitText(r.UnitId)} on {existing.CreatedAt.ToLocalTime().ToString("d MMM yyyy", CultureInfo.CurrentCulture)}.");

        var uid = Guid.NewGuid().ToString("N");
        var staging = StagingFolder(uid);
        var unitFolder = Path.Combine(GlobalConfig.assetPath_Images, r.UnitId.ToString(CultureInfo.InvariantCulture));
        var final = Path.Combine(unitFolder, uid);
        var folder = $"Images/{r.UnitId.ToString(CultureInfo.InvariantCulture)}/{uid}";
        var moved = false;
        var registered = false;
        try
        {
            var staged = await Task.Run(() => Stage(r, staging, filesDone, ct), ct);
            ct.ThrowIfCancellationRequested();

            var first = r.Series.Slices[0];
            var series = new ImageSeries
            {
                Uid = uid, UnitId = r.UnitId, Kind = r.Kind, ScanSetting = r.ScanSetting.Trim(), Modality = r.Series.Modality,
                SeriesDescription = staged.SeriesDescription, AcquisitionDate = first.StudyDate,
                Technique = first.Image?.Technique ?? new Dictionary<string, string>(), Manufacturer = first.Manufacturer, Model = first.Model,
                DeviceSerial = first.DeviceSerial, StationName = first.StationName, ImageCount = r.Series.FrameCount,
                SizeBytes = staged.Files.Sum(f => f.Size), Folder = folder, Anonymised = true, BlackedOut = r.Blackout is not null,
                SourceUidHash = hash, TestSessionId = r.TestSessionId, TestIssueId = r.TestIssueId, QcRecordId = r.QcRecordId,
                Description = r.Description, Notes = r.Notes,
                SoftwareVersion = staged.Parts?.SoftwareVersion, DetectorSerial = staged.Parts?.DetectorSerial, TubeSerial = staged.Parts?.TubeSerial,
            };
            var files = staged.Files
                .Select(f => new ImageSeriesFile(0, Guid.NewGuid().ToString("N"), 0, f.Index, $"{folder}/{f.Name}", f.Sha256, f.Size, f.FrameCount, f.Print.PixelSha256, f.Print.SopUidHash))
                .ToList();
            var id = ImageSeriesManager.Register(series, files, r.TestSessionId is null ? Array.Empty<string>() : r.TestIds, r.AmendmentReason, r.RecycleNote);
            registered = true;
            try
            {
                Directory.CreateDirectory(unitFolder);
                await MoveFolderAsync(staging, final);
                moved = true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException && AlreadyInPlace(final, staged.Files))
            {
                moved = true;
                LogService.Info($"Image series {uid}: its staging folder had already been moved into place (another Olympus's start-up recovery); the save is kept.");
            }
            catch
            {
                // The rows exist but the files couldn't be put in place: take the rows back out. When even that fails, the
                // staging copy is kept, so the start-up recovery (RecoverInterruptedSaves) can still put it in place.
                try
                {
                    ImageSeriesManager.DeleteForSeries(id);
                    registered = false;
                }
                catch (Exception e) when (e is SqliteException or IOException or InvalidOperationException or UnauthorizedAccessException)
                {
                    LogService.Error($"Image series {uid}: its files could not be moved into place and its rows could not be removed; the staging copy is kept for start-up recovery", e);
                }
                throw;
            }
            // Only test series are baselines (D29); an artifact record ticked by mistake is saved without it.
            if (r.MarkBaseline && r.Kind == SeriesKinds.Test) ImageSeriesManager.SetBaseline(id, now ?? DateTime.UtcNow);
            LogService.Info($"Saved image series {uid} to unit {r.UnitId}: {files.Count} files, {series.SizeBytes} bytes.");
            return new SaveSeriesResult(id, files.Count, series.SizeBytes, staged.LeftoverHits);
        }
        finally
        {
            // Never the staging copy of a series whose rows are registered: it is the only copy of its files.
            if (!moved && !registered) Cleanup.TryDeleteFolder(staging, "the staging folder");
        }
    }

    /// <summary>
    /// Moves a folder of files that were only just written. Windows refuses to rename a folder while any program
    /// has one of its files open, and a virus scanner or the search indexer opens new files for a moment, so a
    /// refusal is tried again for about a second before it is reported.
    /// </summary>
    internal static async Task MoveFolderAsync(string from, string to, int attempts = 10, int firstDelayMs = 20)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                Directory.Move(from, to);
                return;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException && attempt < attempts && Directory.Exists(from))
            {
                await Task.Delay(Math.Min(firstDelayMs * attempt, 250)).ConfigureAwait(false);
            }
        }
    }

    private static string UnitText(int unitId) =>
        EquipmentManager.GetUnit(unitId) is { } unit ? $"{ExportService.UnitLabel(unit)} ({unit.SerialNumber})" : $"unit {unitId}";

    /// <summary>Black-out, anonymise and write every file of the series into <paramref name="staging"/> (thread pool).</summary>
    private static Staged Stage(SaveSeriesRequest r, string staging, IProgress<int>? filesDone, CancellationToken ct)
    {
        Directory.CreateDirectory(staging);
        var anonymiser = new DicomAnonymiser(r.Kind == SeriesKinds.Artifact ? DicomAnonymiser.ArtifactName : DicomAnonymiser.TestSeriesName);
        var written = new List<WrittenFile>();
        string? description = null;
        DeviceParts? parts = null;
        var frame = 0;
        for (var i = 0; i < r.Series.Slices.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var header = r.Series.Slices[i];
            var source = DicomFile.Open(header.FilePath, FileReadOption.ReadAll).Dataset;
            if (i == 0 && !r.MadeByOlympus && r.Kind != SeriesKinds.Artifact) parts = DevicePartTags.Read(source, DevicePartTags.For(header.Manufacturer, DevicePartTags.Load()));   // Q13: before the private fields go
            var print = ImageFingerprint.Of(source);   // B4.13: of the original, before any black-out
            var ds = r.Blackout is { } plan ? DicomBlackout.Apply(source, frame, plan) : source;
            var anonymised = anonymiser.Anonymise(ds);
            if (i == 0) description = anonymised.TryGetString(DicomTag.SeriesDescription, out var d) ? d : null;
            var name = (i + 1).ToString("0000", CultureInfo.InvariantCulture) + ".dcm";
            var path = Path.Combine(staging, name);
            new DicomFile(anonymised).Save(path);
            using (var stream = File.OpenRead(path))
                written.Add(new WrittenFile(i + 1, name, Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant(), stream.Length,
                    Math.Max(1, header.FrameCount), print));
            frame += Math.Max(1, header.FrameCount);
            filesDone?.Report(i + 1);
        }
        return new Staged(written, description, anonymiser.LeftoverHits.ToList(), parts);
    }

}
