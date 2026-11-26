using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Olympus_2.Models.Imaging;

namespace Olympus_2.Services.Imaging;

/// <summary>
/// A phantom analysis kept with a saved series (glossary: Phantom analysis): the analyzer, ROI sizes and pinned stations it used, every
/// measured value by test, the values the user confirmed by eye, and when it ran.
/// </summary>
public sealed record StoredPhantomAnalysis(string AnalyzerId, string RoiPresetId, Dictionary<string, int> Pins, Dictionary<string, double> Measured,
    Dictionary<string, double> Confirmed, DateTime AnalysedUtc);

/// <summary>
/// Keeps a saved series' phantom analysis as <see cref="FileName"/> in the series' folder (so it travels with the series in asset
/// backups and is deleted with it). Unsaved series keep their analysis in memory only.
/// </summary>
public static class PhantomAnalysisStore
{
    public const string FileName = "phantom-analysis.json";

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    /// <summary>The stored analysis of <paramref name="series"/>, or null (none, or unreadable: logged).</summary>
    public static StoredPhantomAnalysis? Load(ImageSeries series) => Load(Path.Combine(ImageSeriesManager.FullFolder(series), FileName));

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

    /// <summary>Writes <paramref name="analysis"/> beside <paramref name="series"/>' images; false when it could not be written (logged).</summary>
    public static bool Save(ImageSeries series, StoredPhantomAnalysis analysis) =>
        Save(Path.Combine(ImageSeriesManager.FullFolder(series), FileName), analysis);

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
