using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Olympus_2.Models.Imaging;

namespace Olympus_2.Services.Imaging;

/// <summary>
/// A phantom analysis kept with a saved series (glossary: Phantom analysis): the analyzer, ROI sizes and pinned stations it used, every
/// measured value by test, the values the user confirmed by eye, when it ran, the raw readings a test's input pages take
/// (<see cref="Olympus.PhantomQa.PhantomReadings"/>) and the protocol family it was judged as (a <c>ProtocolFamily</c> name); the
/// last two are null in a file written before 2.52. <c>Extras</c> holds text an analysis keeps for the next one of the same detector (the
/// bad-pixel map: pixel coordinates only), null when there is none; the numbers typed for an analysis are kept in <c>Confirmed</c> under
/// <see cref="PhantomAnalysisRunner.ParameterPrefix"/>.
/// </summary>
public sealed record StoredPhantomAnalysis(string AnalyzerId, string RoiPresetId, Dictionary<string, int> Pins, Dictionary<string, double> Measured,
    Dictionary<string, double> Confirmed, DateTime AnalysedUtc, Dictionary<string, double>? Readings = null, string? Family = null,
    Dictionary<string, string>? Extras = null);

/// <summary>
/// Keeps a saved series' phantom analysis as <see cref="FileName"/> in the series' folder (so it travels with the series in asset
/// backups and is deleted with it). Unsaved series keep their analysis in memory only.
/// </summary>
public static class PhantomAnalysisStore
{
    public const string FileName = "phantom-analysis.json";

    /// <summary>Shown when a series' stored folder is not its own folder under Assets/Images, so its analysis is not kept.</summary>
    public const string NotASeriesFolderMessage =
        "The analysis was not kept with this series: its stored folder is not the series' own folder in the Olympus data folder. The results shown here are not saved.";

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    /// <summary>
    /// The stored analysis of <paramref name="series"/>, or null (none, unreadable: logged, or the stored folder is not the
    /// series' own folder, <see cref="ImageSeriesManager.SeriesFolder"/>).
    /// </summary>
    public static StoredPhantomAnalysis? Load(ImageSeries series) =>
        ImageSeriesManager.SeriesFolder(series) is { } folder ? Load(Path.Combine(folder, FileName)) : null;

    public static StoredPhantomAnalysis? Load(string path)
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<StoredPhantomAnalysis>(File.ReadAllText(path), Json) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            LogService.Warn("Could not read a stored phantom analysis: " + path, e);
            return null;
        }
    }

    /// <summary>True when <paramref name="series"/>' stored folder is its own folder, so <see cref="Save(ImageSeries, StoredPhantomAnalysis)"/> may write there.</summary>
    public static bool CanKeepWith(ImageSeries series) => ImageSeriesManager.SeriesFolder(series) is not null;

    /// <summary>
    /// Writes <paramref name="analysis"/> beside <paramref name="series"/>' images; false when it could not be written (logged).
    /// Refused (false, nothing written, warning logged) when the stored folder is not the series' own folder: stored paths are
    /// untrusted (a restored database, sync), and <see cref="ImageSeriesManager.FullFolder"/> of a hostile folder is anywhere.
    /// </summary>
    public static bool Save(ImageSeries series, StoredPhantomAnalysis analysis)
    {
        if (ImageSeriesManager.SeriesFolder(series) is { } folder) return Save(Path.Combine(folder, FileName), analysis);
        LogService.Warn($"Did not keep the phantom analysis of image series {series.Id}: its stored folder '{series.Folder}' is not a series folder under Assets/Images");
        return false;
    }

    public static bool Save(string path, StoredPhantomAnalysis analysis)
    {
        try
        {
            if (Path.GetDirectoryName(path) is not { } folder || !Directory.Exists(folder)) return false;
            // written beside it, then moved over it: a crash never leaves half a file
            string temp = path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(analysis, Json));
            File.Move(temp, path, overwrite: true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            LogService.Warn("Could not keep the phantom analysis with the series: " + path, e);
            return false;
        }
    }
}
