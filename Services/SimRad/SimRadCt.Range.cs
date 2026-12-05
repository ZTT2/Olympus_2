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
    /// The one series a scanner-console scan makes (D261): the planned range on the whole-body phantom, phantom z <paramref name="zMinMm"/> to
    /// <paramref name="zMaxMm"/>, with the head technique for a head study, else the body technique in the order's contrast phase.
    /// </summary>
    public static SimRadPersonSeries RangeSeries(SimImagingRequest order, double zMinMm, double zMaxMm)
    {
        ArgumentNullException.ThrowIfNull(order);
        double lo = Math.Min(zMinMm, zMaxMm), hi = Math.Max(zMinMm, zMaxMm);
        return order.Region is SimImagingRegion.Head
            ? HeadSeries(order.Study.Name, "1-Series", lo, hi)
            : new SimRadPersonSeries(order.Study.Name, "1-Series", lo, hi, false, PhaseFor(order), PersonBodyFovMm, PersonBodyAnchorWaterMm);
    }

    /// <summary>
    /// Scans the range planned on the scanner console's topogram (D261): the whole-body phantom's slab over it, painted and phased as a Sim Med
    /// order's would be, one thin acquisition and every <see cref="CtOutputs"/> series made from it, written under the job's folder. Null when
    /// the phantom or its labels are not here yet.
    /// </summary>
    public async Task<SimImagingResult?> MakeRangeAsync(SimRadJob job, double zMinMm, double zMaxMm, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(job);
        if (_person() is not { } person || _personLabels() is not { } labels) return null;
        SimRadPersonSeries plan = RangeSeries(job.Request, zMinMm, zMaxMm);
        string studyKey = "scanner-ct-" + Path.GetFileName(job.OutputFolder);
        OperatorSet operators = ComputeResolver.Resolve(_compute());
        SimRadCtSeries s = await Task.Run(() => MakePersonSeries(job, person, labels, plan), cancellationToken).ConfigureAwait(false);
        await RunDerivedSeriesAsync(job, s, plan.ZMinMm, plan.ZMaxMm, 0, CtOutputs.Count, operators, studyKey, cancellationToken).ConfigureAwait(false);
        return new SimImagingResult(job.OutputFolder, PersonFindings(job.Request, person, labels));
    }
}
