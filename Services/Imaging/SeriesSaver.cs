using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using FellowOakDicom;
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
    string? AmendmentReason);

/// <summary>A saved series: its id, file count, bytes written and the fields the leftover check removed.</summary>
public sealed record SaveSeriesResult(int SeriesId, int Files, long Bytes, IReadOnlyList<string> LeftoverHits);

/// <summary>
/// Saves an imported series to a unit (glossary: image series). Every file is blacked out (when planned) and
/// anonymised into a staging folder off the UI thread, hashed, registered through <see cref="ImageSeriesManager"/>
/// and only then moved into <c>Assets/Images/&lt;unit&gt;/&lt;uid&gt;</c>. A cancel or any failure deletes the staging
/// folder and leaves no rows, so a half-saved series never exists. Original files are never copied.
/// </summary>
public static class SeriesSaver
{
    public const string BlackoutMissing = "Black out burned-in text before saving.";

    private sealed record WrittenFile(int Index, string Name, string Sha256, long Size, int FrameCount);

    private sealed record Staged(List<WrittenFile> Files, string? SeriesDescription, IReadOnlyList<string> LeftoverHits);

    public static async Task<SaveSeriesResult> SaveAsync(SaveSeriesRequest r, IProgress<int>? filesDone, CancellationToken ct, DateTime? now = null)
    {
        ClientAccess.EnsureCanEdit();
        // The backstop: whatever page asked, a simulated series never becomes a real record of a unit.
        if (r.Series.IsSimulated) throw new InvalidOperationException(ImportedSeries.SimulatedSaveRefusal);
        if (!SeriesKinds.IsKnown(r.Kind)) throw new ArgumentException($"Unknown series kind: {r.Kind}", nameof(r));
        if (string.IsNullOrWhiteSpace(r.ScanSetting)) throw new ArgumentException("Enter a scan setting.", nameof(r));
        if (r.Series.Slices.Count == 0) throw new ArgumentException("The series has no images.", nameof(r));
        if (r.Blackout is null && r.Series.Slices.Any(DicomBlackout.RequiresBlackout)) throw new InvalidOperationException(BlackoutMissing);
        var hash = DicomAnonymiser.SourceUidHash(r.Series.SeriesUid);
        if (ImageSeriesManager.FindBySourceHash(r.UnitId, hash) is { } existing)
            throw new InvalidOperationException($"Already saved to {UnitText(r.UnitId)} on {existing.CreatedAt.ToLocalTime().ToString("d MMM yyyy", CultureInfo.CurrentCulture)}.");

        var uid = Guid.NewGuid().ToString("N");
        var staging = Path.Combine(GlobalConfig.assetPath_Images, ".staging", uid);
        var unitFolder = Path.Combine(GlobalConfig.assetPath_Images, r.UnitId.ToString(CultureInfo.InvariantCulture));
        var final = Path.Combine(unitFolder, uid);
        var folder = $"Images/{r.UnitId.ToString(CultureInfo.InvariantCulture)}/{uid}";
        var moved = false;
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
            };
            var files = staged.Files
                .Select(f => new ImageSeriesFile(0, Guid.NewGuid().ToString("N"), 0, f.Index, $"{folder}/{f.Name}", f.Sha256, f.Size, f.FrameCount))
                .ToList();
            var id = ImageSeriesManager.Register(series, files, r.TestSessionId is null ? Array.Empty<string>() : r.TestIds, r.AmendmentReason);
            try
            {
                Directory.CreateDirectory(unitFolder);
                await MoveFolderAsync(staging, final);
                moved = true;
            }
            catch
            {
                // The rows exist but the files couldn't be put in place: take the rows back out.
                ImageSeriesManager.DeleteForSeries(id);
                throw;
            }
            // Only test series are baselines (D29); an artifact record ticked by mistake is saved without it.
            if (r.MarkBaseline && r.Kind == SeriesKinds.Test) ImageSeriesManager.SetBaseline(id, now ?? DateTime.UtcNow);
            LogService.Info($"Saved image series {uid} to unit {r.UnitId}: {files.Count} files, {series.SizeBytes} bytes.");
            return new SaveSeriesResult(id, files.Count, series.SizeBytes, staged.LeftoverHits);
        }
        finally
        {
            if (!moved) DeleteFolder(staging);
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
        var frame = 0;
        for (var i = 0; i < r.Series.Slices.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var header = r.Series.Slices[i];
            var source = DicomFile.Open(header.FilePath, FileReadOption.ReadAll).Dataset;
            var ds = r.Blackout is { } plan ? DicomBlackout.Apply(source, frame, plan) : source;
            var anonymised = anonymiser.Anonymise(ds);
            if (i == 0) description = anonymised.TryGetString(DicomTag.SeriesDescription, out var d) ? d : null;
            var name = (i + 1).ToString("0000", CultureInfo.InvariantCulture) + ".dcm";
            var path = Path.Combine(staging, name);
            new DicomFile(anonymised).Save(path);
            using (var stream = File.OpenRead(path))
                written.Add(new WrittenFile(i + 1, name, Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant(), stream.Length,
                    Math.Max(1, header.FrameCount)));
            frame += Math.Max(1, header.FrameCount);
            filesDone?.Report(i + 1);
        }
        return new Staged(written, description, anonymiser.LeftoverHits.ToList());
    }

    private static void DeleteFolder(string folder)
    {
        try { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            LogService.Warn("Could not delete the staging folder " + folder, e);
        }
    }
}
