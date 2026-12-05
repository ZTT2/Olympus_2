using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Olympus.Simulation.Phantoms.Anatomy;
using Olympus_2.Models.SimMed;
using Olympus_2.Services.Simulation;

namespace Olympus_2.Services.SimRad;

/// <summary>
/// Sim Rad's side of the Sim Med imaging contract (D155, D162): picks the modality for the ordered study, gives it a new folder and
/// the anatomy, and runs it off the simulation thread. Refuses a newer contract and a modality it has no engine for (the order then
/// ends at "no images yet"), stops a modality at Sim Med's wait for that modality, and logs a failure instead of throwing.
/// </summary>
public sealed class SimRadImaging : ISimImagingProvider
{
    /// <summary>The folder under the simulation cache (never backed up) that holds Sim Med's images.</summary>
    public const string FolderName = "SimMedImages";

    private readonly string _outputRoot;
    private readonly Dictionary<string, ISimRadModality> _modalities;
    private readonly Func<AnatomicalPhantom> _anatomy;

    /// <summary>A provider writing under <paramref name="outputRoot"/> with <paramref name="modalities"/> (one per modality code).</summary>
    public SimRadImaging(string outputRoot, IEnumerable<ISimRadModality> modalities, Func<AnatomicalPhantom>? anatomy = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(outputRoot);
        ArgumentNullException.ThrowIfNull(modalities);
        _outputRoot = Path.GetFullPath(outputRoot);
        _modalities = modalities.ToDictionary(m => m.Modality, StringComparer.OrdinalIgnoreCase);
        _anatomy = anatomy ?? (() => AnatomicalPhantom.AdultMale);
    }

    /// <summary>The app's provider: the simulation cache of the current data folder, every modality Sim Rad has so far.</summary>
    public static SimRadImaging ForApp() =>
        new(Path.Combine(SimulationStore.Default.CacheRoot, FolderName), [new SimRadCt(), new SimRadDx(), new SimRadMr()]);

    /// <summary>The modality codes this provider can image.</summary>
    public IReadOnlyCollection<string> Modalities => _modalities.Keys;

    public async Task<SimImagingResult?> MakeImagesAsync(SimImagingRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Version > SimImagingContract.Version) return null;
        if (!_modalities.TryGetValue(request.Study.Modality, out ISimRadModality? modality)) return null;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(SimImagingContract.TimeoutFor(request.Study.Modality));
        string folder = Path.Combine(_outputRoot, FolderFor(request, DateTime.UtcNow));
        try
        {
            var result = await Task.Run(() => modality.MakeAsync(new SimRadJob(request, _anatomy(), folder), timeout.Token), timeout.Token)
                .ConfigureAwait(false);
            if (result is not null && Directory.Exists(result.SeriesReference)) WriteTruth(request, result);
            return result;
        }
        catch (Exception e) when (e is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            LogService.Warn($"Sim Rad could not make the images of Sim Med order {request.OrderId} ({request.Study.Key})", e);
            return null;
        }
    }

    /// <summary>Writes the study's truth file (D252) beside its series; a failure is logged and the images are still handed back.</summary>
    private static void WriteTruth(SimImagingRequest request, SimImagingResult result)
    {
        try
        {
            SimRadTruth.Write(request, result, DateTime.UtcNow);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or System.Text.Json.JsonException)
        {
            LogService.Warn($"Sim Rad could not write the truth file of Sim Med order {request.OrderId}", e);
        }
    }

    /// <summary>A new folder name for the order: time, order number, study key and a random part (never reused).</summary>
    public static string FolderFor(SimImagingRequest request, DateTime utc)
    {
        ArgumentNullException.ThrowIfNull(request);
        string key = new(request.Study.Key.Select(c => char.IsLetterOrDigit(c) || c == '-' ? c : '_').ToArray());
        string stamp = utc.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        string id = request.OrderId.ToString(CultureInfo.InvariantCulture);
        return $"{stamp}-order{id}-{key}-{Guid.NewGuid().ToString("N")[..8]}";
    }
}
