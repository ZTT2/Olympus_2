using Olympus.Simulation.Compute;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Pipeline;

namespace Olympus.Simulation.Truth;

/// <summary>One ROI of the Ground truth tab: the expected (true) value, the measured reading and their difference (HU).</summary>
/// <param name="Roi">The ROI.</param>
/// <param name="ExpectedHu">The true value: the noise-free reference reconstruction's ROI mean, or the spectrum estimate when there is none.</param>
/// <param name="Measured">The reading on the reconstruction; null when no reconstructed slice holds the ROI.</param>
/// <param name="ExpectedFromReference">True when <paramref name="ExpectedHu"/> is the reference reconstruction's (else the spectrum estimate).</param>
public sealed record TruthRow(TruthRoi Roi, double? ExpectedHu, RoiReading? Measured, bool ExpectedFromReference)
{
    /// <summary>Measured mean minus the expected value, HU.</summary>
    public double? DifferenceHu => Measured is { Pixels: > 0 } m && ExpectedHu is { } e ? m.MeanHu - e : null;
}

/// <summary>
/// The ground truth of a simulated CT study (glossary: Ground truth). The expected value of a region is the Phase 5 reference
/// definition: the same acquisition and reconstruction run noise-free and scatter-free (<see cref="ReferenceRecipe"/>), which at each kV
/// is what "expected from the spectrum" means once the reconstruction's own corrections are included. Until that reference exists, the
/// Phase 3 spectrum estimate (<see cref="SpectrumEstimateHu"/>: the region's material under the reference spectrum at the study's kV,
/// <see cref="CtNumberReference"/>) stands in and is labelled as such.
/// </summary>
public static class GroundTruth
{
    /// <summary>
    /// How far (mm) a reconstructed slice may lie from an ROI's z and still measure it: the 40 mm ACR modules less a 5 mm margin at each
    /// end (inserts, rods, uniformity and bars fill their module along z).
    /// </summary>
    public const double ModuleSliceToleranceMm = 15.0;

    /// <summary>The reference recipe: <paramref name="recipe"/> with scatter off and noise off (Phase 5's reference; everything else, corrections included, as run).</summary>
    public static SimulationRecipe ReferenceRecipe(SimulationRecipe recipe)
    {
        ArgumentNullException.ThrowIfNull(recipe);
        return recipe with { Scatter = ScatterModel.Off, QuantumNoise = false };
    }

    /// <summary>The reference request of <paramref name="request"/>: the same acquisition and reconstruction with <see cref="ReferenceRecipe"/>.</summary>
    public static CtAcquisitionRequest ReferenceRequest(CtAcquisitionRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return request with { Recipe = ReferenceRecipe(request.Recipe) };
    }

    /// <summary>
    /// The Phase 3 spectrum estimate of a region's CT number (HU): its material (density scale applied) under the reference spectrum at
    /// <paramref name="kv"/>. No scatter, beam hardening or reconstruction: an estimate, not the reference.
    /// </summary>
    public static double SpectrumEstimateHu(PhantomDefinition phantom, PhantomMaterialLibrary materials, string regionId, double kv)
    {
        ArgumentNullException.ThrowIfNull(phantom);
        ArgumentNullException.ThrowIfNull(materials);
        PhantomRegion region = phantom.AllRegions.FirstOrDefault(r => r.Id == regionId)
                               ?? throw new ArgumentException($"The phantom has no region '{regionId}'.", nameof(regionId));
        PhantomMaterial material = materials.Resolve(region.MaterialKey);
        var spectrum = CtNumberReference.Spectrum(kv);
        double water = CtNumberReference.EffectiveMuPerCm(BuiltInMaterials.Water, spectrum);
        double mu = CtNumberReference.EffectiveMuPerCm(material.MassFractions, material.DensityGPerCm3.Value * region.EffectiveDensityScale, spectrum);
        return CtNumberReference.HuScale * (mu - water) / water;
    }

    /// <summary>
    /// Measures every ROI on <paramref name="measured"/> and its expected value on <paramref name="reference"/> (the slice nearest the
    /// ROI's z within <see cref="ModuleSliceToleranceMm"/>); without a reference, <paramref name="estimate"/> gives the expected value of
    /// an ROI that names a region (null for none).
    /// </summary>
    public static IReadOnlyList<TruthRow> Measure(IReadOnlyList<TruthRoi> rois, CtImageVolume measured, CtImageVolume? reference,
        Func<TruthRoi, double?>? estimate = null)
    {
        ArgumentNullException.ThrowIfNull(rois);
        ArgumentNullException.ThrowIfNull(measured);
        var rows = new List<TruthRow>();
        foreach (TruthRoi roi in rois)
        {
            RoiReading? reading = CtImageMeasure.NearestSlice(measured, roi.ZMm, ModuleSliceToleranceMm) is { } s
                ? CtImageMeasure.Roi(measured, s, roi.XMm, roi.YMm, roi.RadiusMm) : null;
            double? expected = null;
            bool fromReference = false;
            if (reference is not null && CtImageMeasure.NearestSlice(reference, roi.ZMm, ModuleSliceToleranceMm) is { } r
                && CtImageMeasure.Roi(reference, r, roi.XMm, roi.YMm, roi.RadiusMm) is { Pixels: > 0 } truth)
            {
                expected = truth.MeanHu;
                fromReference = true;
            }
            else if (estimate is not null) expected = estimate(roi);
            rows.Add(new TruthRow(roi, expected, reading, fromReference));
        }
        return rows;
    }
}
