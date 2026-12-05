using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Olympus.Simulation.Phantoms.Voxel;
using Olympus_2.Models.SimMed;

namespace Olympus_2.Services.SimRad;

/// <summary>
/// The truth file of a simulated study (D252): what Sim Rad was asked to image and what it drew, written beside the series folder as
/// <c>&lt;folder&gt;.truth.json</c> so the DICOM Viewer's teaching tools can grade a trainee without calling Sim Rad. Outside the folder,
/// so an import of the folder never sees it.
/// </summary>
/// <param name="Version">The file's format version (<see cref="SimRadTruth.FormatVersion"/>).</param>
/// <param name="Modality">The study's DICOM modality code.</param>
/// <param name="StudyKey">The Sim Med study key (e.g. "ct-head").</param>
/// <param name="WrittenUtc">When the file was written.</param>
/// <param name="Findings">The findings text Sim Rad handed back.</param>
/// <param name="Request">Sim Med's whole imaging request (contract version inside), as sent; kept as JSON so the file reads back
/// whatever the contract's types become.</param>
/// <param name="HeadBleed">The brain bleed a CT head drew (type, side, greatest thickness), or null.</param>
public sealed record SimRadTruthFile(
    int Version,
    string Modality,
    string StudyKey,
    DateTime WrittenUtc,
    string? Findings,
    JsonElement Request,
    SimRadTruthBleed? HeadBleed);

/// <summary>A brain bleed as the truth file keeps it: its kind and side names and its greatest thickness, mm.</summary>
public sealed record SimRadTruthBleed(string Kind, string Side, double ThicknessMm)
{
    public static SimRadTruthBleed From(IntracranialBleed b) => new(b.Kind.ToString(), b.Side.ToString(), b.ThicknessMm);
}

/// <summary>Writes and finds <see cref="SimRadTruthFile"/>s (D252).</summary>
public static class SimRadTruth
{
    /// <summary>The truth file format version; raise it when a field changes meaning.</summary>
    public const int FormatVersion = 1;

    /// <summary>The truth file's name suffix after the series folder's name.</summary>
    public const string Suffix = ".truth.json";

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
    };

    /// <summary>The truth file's path for a series folder.</summary>
    public static string PathFor(string seriesFolder) =>
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(seriesFolder)) + Suffix;

    /// <summary>The truth of <paramref name="request"/>'s images in <paramref name="result"/> (pure; <see cref="Write"/> saves it).</summary>
    public static SimRadTruthFile Of(SimImagingRequest request, SimImagingResult result, DateTime utc) =>
        new(FormatVersion, request.Study.Modality, request.Study.Key, utc, result.Findings,
            JsonSerializer.SerializeToElement(request, Options),
            request.Study.Modality == "CT" && SimRadCt.HeadBleedFor(request) is { } bleed ? SimRadTruthBleed.From(bleed) : null);

    /// <summary>Writes the truth file beside <paramref name="result"/>'s series folder; returns its path.</summary>
    public static string Write(SimImagingRequest request, SimImagingResult result, DateTime utc)
    {
        var path = PathFor(result.SeriesReference);
        var json = JsonSerializer.Serialize(Of(request, result, utc), Options);
        var temp = path + ".tmp";
        File.WriteAllText(temp, json);
        File.Move(temp, path, overwrite: true);
        return path;
    }

    /// <summary>
    /// The truth for a simulated series: looks for <c>&lt;folder&gt;.truth.json</c> beside <paramref name="pathInSeries"/> (a series
    /// folder or a file in it) and each folder above it. Null when there is none or it can't be read.
    /// </summary>
    public static SimRadTruthFile? Find(string pathInSeries)
    {
        try
        {
            var dir = Directory.Exists(pathInSeries) ? pathInSeries : Path.GetDirectoryName(pathInSeries);
            while (!string.IsNullOrEmpty(dir))
            {
                var candidate = PathFor(dir);
                if (File.Exists(candidate))
                    return JsonSerializer.Deserialize<SimRadTruthFile>(File.ReadAllText(candidate), Options);
                dir = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(dir));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            LogService.Warn($"Could not read the Sim Rad truth for {pathInSeries}", e);
        }
        return null;
    }
}
