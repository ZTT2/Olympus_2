using System;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Olympus.Simulation.Phantoms.Anatomy;
using Olympus_2.Models.SimMed;
using Olympus_2.Services.Simulation;

namespace Olympus_2.Services.SimRad;

/// <summary>
/// What the scanner console asks Sim Rad to scan (D262): the patient, the study and the planned range in phantom z, mm; and the contrast
/// phase the injector timing gives (D265; null: the study's own).
/// </summary>
public sealed record SimRadScannerScanRequest(string PatientName, int AgeYears, bool Female, double WeightKg, double HeightCm, string StudyKey,
    double ZMinMm, double ZMaxMm, Olympus.Simulation.Phantoms.Voxel.ContrastPhase? Phase = null)
{
    /// <summary>The technique set on the console (D277; null: Sim Rad's validated one).</summary>
    public SimRadScanTechnique? Technique { get; init; }
}

/// <summary>
/// Runs a scanner-console scan (D262): a Sim Med-shaped order for the study (so the technique, phase and findings are the same as an order's),
/// the planned range on the whole-body phantom through <see cref="SimRadCt.MakeRangeAsync"/>, written under the simulation cache's
/// <see cref="FolderName"/> folder with its truth file (D252).
/// </summary>
public static class SimRadScannerScan
{
    /// <summary>The folder under the simulation cache that holds console scans.</summary>
    public const string FolderName = "ScannerScans";

    /// <summary>The Sim Med study a practice exam's region scans as: head without contrast, chest as a CT pulmonary angiogram, else abdomen.</summary>
    public static string StudyKeyFor(string region) => region switch
    {
        "Head" or "Neck" => "ct-head",
        "Chest" => "ctpa",
        _ => "ct-abdomen-nc",
    };

    /// <summary>The order the scan stands for (contract version current, order id 1; the sex picks the whole-body phantom, D261).</summary>
    public static SimImagingRequest OrderFor(SimRadScannerScanRequest r)
    {
        ArgumentNullException.ThrowIfNull(r);
        var study = ImagingStudies.Find(r.StudyKey) ?? throw new ArgumentException($"No study {r.StudyKey}.", nameof(r));
        var patient = SimPatient.Default with
        {
            Name = r.PatientName, AgeYears = r.AgeYears, Sex = r.Female ? PatientSex.Female : PatientSex.Male, WeightKg = r.WeightKg, HeightCm = r.HeightCm,
        };
        return new SimImagingRequest(SimImagingContract.Version, 1, study, patient, 0, 0, [], [], false, false);
    }

    /// <summary>A new folder for one scan: time, study and a random part.</summary>
    public static string FolderFor(string root, string studyKey, DateTime utc) =>
        Path.Combine(root, $"{utc.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}-{studyKey}-{Guid.NewGuid().ToString("N")[..8]}");

    /// <summary>
    /// Scans a Sim Med order at the console (D269): the patient as Sim Med sent them, over the range and in the phase the console planned;
    /// the images go back to Sim Med through <paramref name="door"/>, with <paramref name="note"/> (the scan score, D270) for the run log. Returns the series folder, or null when the phantom is not here (the
    /// order then stays on the worklist, so the scan can be run again).
    /// </summary>
    public static async Task<string?> RunOrderAsync(SimRadScannerOrder order, SimRadScannerDoor door, SimRadScannerScanRequest r,
        CancellationToken cancellationToken, SimRadCt? ct = null, string? root = null, string? note = null)
    {
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(door);
        var (folder, findings) = await ScanAsync(order.Request, r, cancellationToken, ct, root).ConfigureAwait(false);
        if (folder is not null) door.Finish(order, new SimImagingResult(folder, findings), note);
        return folder;
    }

    /// <summary>Scans <paramref name="r"/> with <paramref name="ct"/> (the app's engine by default); returns the series folder, or null when the phantom is not here.</summary>
    public static async Task<string?> RunAsync(SimRadScannerScanRequest r, CancellationToken cancellationToken, SimRadCt? ct = null, string? root = null) =>
        (await ScanAsync(OrderFor(r), r, cancellationToken, ct, root).ConfigureAwait(false)).Folder;

    private static async Task<(string? Folder, string? Findings)> ScanAsync(SimImagingRequest order, SimRadScannerScanRequest r,
        CancellationToken cancellationToken, SimRadCt? ct, string? root)
    {
        var folder = FolderFor(root ?? Path.Combine(SimulationStore.Default.CacheRoot, FolderName), r.StudyKey, DateTime.UtcNow);
        Directory.CreateDirectory(folder);
        var result = await (ct ?? new SimRadCt()).MakeRangeAsync(new SimRadJob(order, AnatomicalPhantom.AdultMale, folder), r.ZMinMm, r.ZMaxMm,
            cancellationToken, r.Phase, r.Technique).ConfigureAwait(false);
        if (result is null) return (null, null);
        try
        {
            SimRadTruth.Write(order, result, DateTime.UtcNow);
        }
        catch (IOException e)
        {
            LogService.Warn("The scanner scan's truth file could not be written", e);
        }
        return (result.SeriesReference, result.Findings);
    }
}
