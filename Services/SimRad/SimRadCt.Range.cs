using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Olympus.Simulation.Compute;
using Olympus.Simulation.Phantoms.Voxel;
using Olympus_2.Models.SimMed;

namespace Olympus_2.Services.SimRad;

public sealed partial class SimRadCt
{
    /// <summary>
    /// The one series a scanner-console scan makes (D262): the planned range on the whole-body phantom, phantom z <paramref name="zMinMm"/> to
    /// <paramref name="zMaxMm"/>, with the head technique for a head study, else the body technique in the order's contrast phase, or in
    /// <paramref name="phase"/> when the console's injector timing gives one (D265).
    /// </summary>
    public static SimRadPersonSeries RangeSeries(SimImagingRequest order, double zMinMm, double zMaxMm, ContrastPhase? phase = null)
    {
        ArgumentNullException.ThrowIfNull(order);
        double lo = Math.Min(zMinMm, zMaxMm), hi = Math.Max(zMinMm, zMaxMm);
        return order.Region is SimImagingRegion.Head
            ? HeadSeries(order.Study.Name, "1-Series", lo, hi)
            : new SimRadPersonSeries(order.Study.Name, "1-Series", lo, hi, false, phase ?? PhaseFor(order), PersonFovMm(order), PersonAnchorWaterMm(order));
    }

    /// <summary>
    /// Scans the range planned on the scanner console's topogram (D262): the whole-body phantom's slab over it, painted and phased as a Sim Med
    /// order's would be, one thin acquisition and every <see cref="CtOutputs"/> series made from it, written under the job's folder. Null when
    /// the phantom or its labels are not here yet.
    /// </summary>
    public async Task<SimImagingResult?> MakeRangeAsync(SimRadJob job, double zMinMm, double zMaxMm, CancellationToken cancellationToken,
        ContrastPhase? phase = null, SimRadScanTechnique? technique = null)
    {
        ArgumentNullException.ThrowIfNull(job);
        // A man's scan on the male whole-body phantom, a woman's on the female one (D261).
        (Func<CtVoxelVolume?> load, Func<BodyLabels?> loadLabels) = IsMan(job.Request) ? (_man, _manLabels) : (_person, _personLabels);
        if (load() is not { } person || loadLabels() is not { } labels) return null;
        SimRadPersonSeries plan = RangeSeries(job.Request, zMinMm, zMaxMm, phase) with { Technique = technique };
        string studyKey = "scanner-ct-" + Path.GetFileName(job.OutputFolder);
        OperatorSet operators = ComputeResolver.Resolve(_compute());
        SimRadCtSeries s = await Task.Run(() => MakePersonSeries(job, person, labels, plan), cancellationToken).ConfigureAwait(false);
        await RunDerivedSeriesAsync(job, s, plan.ZMinMm, plan.ZMaxMm, 0, CtOutputs.Count, operators, studyKey, cancellationToken).ConfigureAwait(false);
        string findings = PersonFindings(job.Request, person, labels);
        if (plan.Phase is { } scanned && !plan.HeadTechnique && scanned != PhaseFor(job.Request))
            findings += " The injector timing at the console put this scan in the " + SimRadContrastPhases.Words(scanned) + ", not the study's "
                + SimRadContrastPhases.Words(PhaseFor(job.Request)) + "; the images show the " + SimRadContrastPhases.Words(scanned) + ".";
        return new SimImagingResult(job.OutputFolder, findings);
    }
}
