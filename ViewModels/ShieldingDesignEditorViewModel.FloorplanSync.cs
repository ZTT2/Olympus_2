using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

public partial class ShieldingDesignEditorViewModel
{
    // ------------------------------------------------------ floorplan sync

    private void OnFloorplanChanged()
    {
        if (_suppressSync) return;
        _suppressSync = true;
        try
        {
            if (!IsReadOnly) Floorplan.SyncLinkedSources();
            if (IsNmMethod && !IsReadOnly) FillDefaultNuclides();
            OnPropertyChanged(nameof(SelectedSourceBodyTransmissionHint));
            OnPropertyChanged(nameof(SelectedSourceActivityMciDisplay));
            RebuildZoneChoices();
            SyncBarriersFromFloorplan();
            OnPropertyChanged(nameof(SelectedWallDistanceDisplay));
            OnPropertyChanged(nameof(SelectedWallLengthDisplay));
            OnPropertyChanged(nameof(SelectedWallAreaDisplay));
            OnPropertyChanged(nameof(SelectedZoneGoalDisplay));
            OnPropertyChanged(nameof(SelectedSourceWorkloadDisplay));
            OnPropertyChanged(nameof(HasFloorplanContent));
            RebuildWallSourceChoices();
            OnPropertyChanged(nameof(ShowWallSourceChoices));
            OnPropertyChanged(nameof(SelectedWallSourcesDisplay));
            OnPropertyChanged(nameof(HasSeveralSources));
            OnPropertyChanged(nameof(DeleteItemText));
            NotifyResultCard();
            NotifyLinkState();
        }
        finally
        {
            _suppressSync = false;
        }
    }

    /// <summary>
    /// Creates/updates one barrier row per wall and removes rows whose wall was deleted.
    /// Distance, adjacent area, T and P are calculated from the drawing; rows entered by hand
    /// (no WallId) are left untouched. The source's workload feeds the workload fields.
    /// </summary>
    private void SyncBarriersFromFloorplan()
    {
        foreach (var wall in Floorplan.Walls)
        {
            var row = Barriers.FirstOrDefault(r => r.WallId == wall.Id);
            if (row is null)
            {
                row = new BarrierRowViewModel { WallId = wall.Id, DesignGoalText = Format(0.02) };
                Barriers.Add(row);
            }

            row.Name = string.IsNullOrWhiteSpace(wall.Name) ? "Barrier" : wall.Name;
            row.BarrierType = wall.BarrierType;
            row.Material = wall.Material;
            row.Thickness = wall.Thickness;
            // The numbers are shown rounded; the row keeps the drawing's own (SyncNumber, A17-07).
            row.SyncNumber(nameof(BarrierRowViewModel.UseFactorText), wall.BarrierType == "Primary" ? wall.UseFactor : null);
            row.Preshielding = string.IsNullOrWhiteSpace(wall.Preshielding) ? ShieldingConstantsService.PreshieldNone : wall.Preshielding;
            row.SyncNumber(nameof(BarrierRowViewModel.PreshieldingCustomText), wall.PreshieldingCustom > 0 ? wall.PreshieldingCustom : null);
            row.SecondaryKerma = NcrpTable47.Normalize(wall.SecondaryKerma);
            row.Notes = wall.Notes;
            row.SyncNumber(nameof(BarrierRowViewModel.DistanceText), Floorplan.DistanceFor(wall));

            var zone = Floorplan.AdjacentZoneFor(wall);
            if (zone is not null)
            {
                row.AdjacentArea = zone.Name;
                row.SyncNumber(nameof(BarrierRowViewModel.OccupancyText), zone.Occupancy);
                row.SyncNumber(nameof(BarrierRowViewModel.DesignGoalText), zone.DesignGoal);
            }
            else
            {
                row.AdjacentArea = null;
            }
        }

        var wallIds = Floorplan.Walls.Select(w => w.Id).ToHashSet();
        foreach (var orphan in Barriers.Where(r => r.WallId is not null && !wallIds.Contains(r.WallId)).ToList())
            Barriers.Remove(orphan);

        // One source: its workload is the design's (as before the source list). Several: each keeps its own.
        if (Floorplan.Sources.Count == 1 && Floorplan.Sources[0] is { } src)
        {
            if (src.PatientsPerWeek > 0)
                Numbers.Sync(nameof(PatientsPerWeekText), src.PatientsPerWeek, Format(src.PatientsPerWeek), PatientsPerWeekText, t => PatientsPerWeekText = t);
            if (src.WorkloadPerPatient > 0)
                Numbers.Sync(nameof(WorkloadPerPatientText), src.WorkloadPerPatient, Format(src.WorkloadPerPatient), WorkloadPerPatientText, t => WorkloadPerPatientText = t);
        }

        UpdateRowLocks();
        Recalculate();
    }

    private void RebuildZoneChoices()
    {
        var wanted = new[] { new ZoneChoice(null, "Auto-detect (area beyond the barrier)") }
            .Concat(Floorplan.Zones.Select(z => new ZoneChoice(z.Id, string.IsNullOrWhiteSpace(z.Name) ? "Area" : z.Name!)))
            .ToList();
        if (wanted.SequenceEqual(ZoneChoices)) return;

        ZoneChoices.ReplaceAll(wanted);
        OnPropertyChanged(nameof(SelectedWallZoneChoice));
    }

    private void UpdateRowLocks()
    {
        foreach (var row in Barriers)
        {
            row.IsReadOnly = IsReadOnly || row.IsLinked;
            row.IsSpecReadOnly = IsReadOnly;
        }
    }

    /// <summary>Updates the image shown in the Floorplan section of the Design tab.</summary>
    private void RefreshPreview()
    {
        try
        {
            if (!Floorplan.IsEmpty)
                FloorplanPreview = FloorplanRenderer.RenderToBitmap(Floorplan, UnderlayImage);
            else
                FloorplanPreview = UnderlayImage ?? _storedImage;
        }
        catch (Exception e)
        {
            LogService.Error("Could not render floorplan", e);
            FloorplanPreview = UnderlayImage ?? _storedImage;
        }
    }

    /// <summary>A floorplan file a save wrote: where, and what an existing file there held before (null = it did not exist).</summary>
    private sealed record WrittenFile(string Path, byte[]? Before);

    /// <summary>
    /// Writes the underlay and the floorplan image to Assets/Shielding and records their paths and the floorplan JSON on
    /// <paramref name="target"/> (the copy being saved), noting each file in <paramref name="written"/>. Null when it worked,
    /// otherwise the message to show: a failed underlay save keeps the old path and leaves the "underlay changed"
    /// flag set, so the next save tries again. The caller undoes the files with <see cref="UndoFloorplanFiles"/> if the save fails later.
    /// </summary>
    private string? SaveFloorplanFiles(ShieldingDesign target, List<WrittenFile> written)
    {
        if (_underlayChanged)
        {
            var failure = Attempt(() => Floorplan.UnderlayPath = UnderlayImage is null
                ? null
                : WritePng(UnderlayImage, ReuseName(Floorplan.UnderlayPath, "underlay"), written),
                "Could not save the floorplan underlay image.");
            if (failure is not null) return failure;
            _underlayChanged = false;
        }

        RefreshPreview();
        if (FloorplanPreview is null) target.FloorplanImagePath = null;
        else
        {
            var failure = Attempt(() => target.FloorplanImagePath = WritePng(FloorplanPreview,
                ReuseName(target.FloorplanImagePath, "floorplan"), written),
                "Could not save the floorplan image.");
            if (failure is not null) return failure;
        }

        target.FloorplanData = Floorplan.IsEmpty && Floorplan.UnderlayPath is null ? null : Floorplan.ToJson();
        return null;
    }

    /// <summary>Saves a PNG into Assets/Shielding, first keeping what a file of that name holds, so a failed save can put it back.</summary>
    private static string WritePng(Bitmap bitmap, string name, List<WrittenFile> written)
    {
        var fullPath = Path.Combine(GlobalConfig.assetPath_Shielding, GlobalConfig.SafeFileName(name) + ".png");
        var before = File.Exists(fullPath) ? File.ReadAllBytes(fullPath) : null;
        var stored = ImageService.SavePng(bitmap, GlobalConfig.assetPath_Shielding, name);
        written.Add(new WrittenFile(fullPath, before));
        return stored;
    }

    /// <summary>Puts a file's old bytes back (tests replace it to make the restore fail).</summary>
    internal static Action<string, byte[]> RestoreFile = RestoreFileBytes;

    /// <summary>Written next to the file under a temporary name and moved over it, like <see cref="ImageService.SavePng"/>, so a failed restore leaves the file as it is.</summary>
    private static void RestoreFileBytes(string path, byte[] bytes)
    {
        var temp = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllBytes(temp, bytes);
            File.Move(temp, path, overwrite: true);
        }
        catch (IOException)
        {
            DeleteQuietly(temp);
            throw;
        }
        catch (UnauthorizedAccessException)
        {
            DeleteQuietly(temp);
            throw;
        }
    }

    private static void DeleteQuietly(string path)
    {
        try { File.Delete(path); }
        catch (IOException e) { LogService.Warn($"Could not delete '{path}'", e); }
        catch (UnauthorizedAccessException e) { LogService.Warn($"Could not delete '{path}'", e); }
    }

    /// <summary>The note added to the message of a failed save when its floorplan files could not all be put back.</summary>
    private const string NotRestoredMessage = "The floorplan files could not be put back.";

    /// <summary>
    /// A save failed after it wrote floorplan files: deletes the files it created, puts back the bytes of the ones it overwrote
    /// (files that existed before are never deleted), and gives the drawing its underlay path and "changed" flag back.
    /// The message to show: <paramref name="failure"/>, with a note when a file could not be put back.
    /// </summary>
    private string UndoFloorplanFiles(List<WrittenFile> written, string? underlayPath, bool underlayChanged, string failure)
    {
        var allBack = true;
        foreach (var file in written)
        {
            try
            {
                if (file.Before is null) File.Delete(file.Path);
                else RestoreFile(file.Path, file.Before);
            }
            catch (IOException e) { allBack = false; LogService.Warn($"Could not undo '{file.Path}'", e); }
            catch (UnauthorizedAccessException e) { allBack = false; LogService.Warn($"Could not undo '{file.Path}'", e); }
        }

        if (!string.Equals(Floorplan.UnderlayPath, underlayPath, StringComparison.Ordinal)) Floorplan.UnderlayPath = underlayPath;
        _underlayChanged = underlayChanged;
        return allBack ? failure : $"{failure} {NotRestoredMessage}";
    }

    /// <summary>Keeps an existing file name so re-saving overwrites it instead of piling up copies.</summary>
    private static string ReuseName(string? storedPath, string prefix)
    {
        var existing = string.IsNullOrWhiteSpace(storedPath)
            ? null
            : Path.GetFileNameWithoutExtension(storedPath.Replace('\\', '/').Split('/').Last());
        return string.IsNullOrWhiteSpace(existing) ? $"{prefix}_{Guid.NewGuid():N}" : existing;
    }
}
