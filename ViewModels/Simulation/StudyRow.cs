using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Models.Simulation;

namespace Olympus_2.ViewModels.Simulation;

/// <summary>
/// A row of the Studies list and the study browser (glossary: Worklist row): the study, its reconstructions, the folder of
/// its default reconstruction (null until it has one on this computer) and its thumbnail once drawn.
/// </summary>
public sealed partial class StudyRow : ObservableObject, IDisposable
{
    /// <param name="rawDataOnComputer">The study's raw data file is in this computer's simulation cache (read with the list).</param>
    public StudyRow(SimulatedStudy study, IReadOnlyList<SimulationReconstruction>? reconstructions = null, string? reconstructionFolder = null,
        bool rawDataOnComputer = true)
    {
        ArgumentNullException.ThrowIfNull(study);
        Study = study;
        RawDataOnComputer = rawDataOnComputer;
        Reconstructions = reconstructions ?? [];
        ReconstructionFolder = reconstructionFolder;
        Detail = StudyStates.DetailOf(study);
        Chip = StudyStates.ChipFor(study.State);
        Created = StudyStates.CreatedText(study);
    }

    /// <summary>A row without its reconstructions (the study browser, tests).</summary>
    public static StudyRow From(SimulatedStudy study) => new(study);

    public SimulatedStudy Study { get; }

    public int Id => Study.Id;

    public string Uid => Study.Uid;

    public string Name => Study.Name;

    /// <summary>"phantom · simulated unit".</summary>
    public string Detail { get; }

    public StudyStateChip Chip { get; }

    /// <summary>A study of an Acquire a Series sweep (SRD-09): "Series · 80 kV" on its row; null otherwise.</summary>
    public string? SeriesLabel => Study.GroupKind == StudyGroupKind.Sweep && !string.IsNullOrWhiteSpace(Study.GroupRole) ? "Series · " + Study.GroupRole : null;

    public bool IsInSeries => SeriesLabel is not null;

    public string Created { get; }

    public IReadOnlyList<SimulationReconstruction> Reconstructions { get; }

    /// <summary>The raw data file is in this computer's simulation cache.</summary>
    public bool RawDataOnComputer { get; }

    /// <summary>
    /// A Complete study whose raw data is not in this computer's cache (glossary: Raw data not on this computer): its
    /// reconstructions open, a new reconstruction needs Acquire Again. Shown as a chip beside the state.
    /// </summary>
    public bool RawDataNotOnThisComputer => Study.State == SimulatedStudyState.Complete && !RawDataOnComputer;

    /// <summary>Delete Raw Data… applies: a Complete study with its raw data on this computer.</summary>
    public bool CanDeleteRawData => Study.State == SimulatedStudyState.Complete && RawDataOnComputer;

    /// <summary>The default reconstruction's DICOM folder when it is on this computer (the thumbnail and the live pane read it).</summary>
    public string? ReconstructionFolder { get; }

    /// <summary>The thumbnail's accessible name: what the picture is of.</summary>
    public string ThumbnailName => HasThumbnail ? $"Middle slice of {Name}" : $"{Name}: no image yet";

    /// <summary>The middle slice of the default reconstruction (40 px in the row), or null (the row shows the flask icon).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasThumbnail), nameof(ThumbnailName), nameof(ShowsPlaceholderIcon))]
    private Bitmap? _thumbnail;

    public bool HasThumbnail => Thumbnail is not null;

    /// <summary>The thumbnail is being drawn (SRD-04): the row shows a skeleton tile in its place.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsPlaceholderIcon))]
    private bool _isThumbnailPending;

    /// <summary>No picture and none on its way: the flask icon.</summary>
    public bool ShowsPlaceholderIcon => !HasThumbnail && !IsThumbnailPending;

    /// <summary>Text the Studies filter matches: the name, phantom, simulated unit and state.</summary>
    public bool Matches(string filter) =>
        Name.Contains(filter, StringComparison.CurrentCultureIgnoreCase)
        || Detail.Contains(filter, StringComparison.CurrentCultureIgnoreCase)
        || Chip.Label.Contains(filter, StringComparison.CurrentCultureIgnoreCase);

    /// <summary>The preview pane's key facts (plan §3.3): quality, seed, duration, raw data size, reconstructions, made by.</summary>
    public IReadOnlyList<StudyFact> Facts =>
    [
        new("Quality", Study.Quality.ToString()),
        new("Seed", Study.Seed.ToString(CultureInfo.CurrentCulture)),
        new("Duration", Study.DurationSeconds is { } s ? SimulationSizes.Duration(s) : "Not acquired yet"),
        new("Raw data", RawDataNotOnThisComputer ? RawDataNotOnThisComputerText
            : Study.RawBytes > 0 ? SimulationSizes.Size(Study.RawBytes) : "None"),
        new("Reconstructions", Reconstructions.Count.ToString(CultureInfo.CurrentCulture)),
        new("Created by", string.IsNullOrWhiteSpace(Study.CreatedBy) ? "Unknown" : Study.CreatedBy),
        new("Created", Created),
    ];

    /// <summary>The reconstructions' names, the default one marked.</summary>
    public IReadOnlyList<string> ReconstructionNames =>
        Reconstructions.Select(r => r.IsDefault ? $"{r.Name} (default)" : r.Name).ToList();

    public bool HasReconstructions => Reconstructions.Count > 0;

    /// <summary>The chip's and the fact's words (glossary: Raw data not on this computer).</summary>
    public const string RawDataNotOnThisComputerText = "Raw data not on this computer";

    /// <summary>
    /// The preview pane's subtitle: the recipe parts the study's name does not already say (a new study is named after its phantom and
    /// simulated unit, so this is usually the technique and quality; checkpoint B 12).
    /// </summary>
    public string SubtitleText => string.Join(" · ", StudyStates.RecipeOf(Study).Select(p => p.Text)
        .Where(text => !Name.Contains(text, System.StringComparison.OrdinalIgnoreCase)));

    /// <summary>Lets the thumbnail's bitmap go (the list was replaced or the page left).</summary>
    public void Dispose()
    {
        var bitmap = Thumbnail;
        Thumbnail = null;
        bitmap?.Dispose();
    }
}

/// <summary>A label and value of the Studies preview pane's key facts.</summary>
public sealed record StudyFact(string Label, string Value);

/// <summary>Sizes and measured durations as the Simulation page shows them: GB (binary) with one decimal from 1 GB, otherwise MB.</summary>
public static class SimulationSizes
{
    private const double BytesPerMiB = 1024.0 * 1024;
    private const double BytesPerGiB = BytesPerMiB * 1024;

    /// <summary>A measured duration: "12 s" or "1 min 5 s", rounded to whole seconds first so the seconds never read 60 (A24-17). Estimates say "about 3 min" instead (<c>SimulationEstimates.DurationText</c>).</summary>
    public static string Duration(double seconds)
    {
        var total = (long)Math.Round(seconds, MidpointRounding.AwayFromZero);
        return total < 60
            ? string.Create(CultureInfo.CurrentCulture, $"{total} s")
            : string.Create(CultureInfo.CurrentCulture, $"{total / 60} min {total % 60} s");
    }

    public static string Size(long bytes) =>
        bytes >= BytesPerGiB
            ? (bytes / BytesPerGiB).ToString("0.0", CultureInfo.CurrentCulture) + " GB"
            : (bytes / BytesPerMiB).ToString(bytes < BytesPerMiB / 10 && bytes > 0 ? "0.00" : "0.0", CultureInfo.CurrentCulture) + " MB";
}
