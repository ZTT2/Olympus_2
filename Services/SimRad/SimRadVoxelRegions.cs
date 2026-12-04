using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Olympus.Simulation.Phantoms.Voxel;
using Olympus_2.Models.SimMed;

namespace Olympus_2.Services.SimRad;

/// <summary>
/// The stretch of a labelled voxel body (phantom z, mm, towards the head) each Sim Med study region covers (D231): the same landmarks and
/// margins as <see cref="SimRadRegions"/> on the mesh, found in the body's organ labels, so one long phantom gives every CT study its own
/// range. Head = C1 to the vertex; head and neck (CTA) = below the aortic arch to the vertex; chest = lung apices to bases; abdomen and
/// pelvis = liver dome to below the ischia; pelvis = the hip bones; whole body = below the ischia to the vertex; each landmark with
/// <see cref="SimRadRegions.MarginMm"/>, clipped to the body.
/// </summary>
public static class SimRadVoxelRegions
{
    /// <summary>
    /// How far below the top of the "aorta" label the arch ends, mm: the label is the whole aorta, the arch about 25-30 mm high in adults
    /// (Redheuil 2011), so a CTA starts this far below its top, plus the margin.
    /// </summary>
    public const double AorticArchHeightMm = 30.0;

    private static readonly ConditionalWeakTable<BodyLabels, Dictionary<int, (int Min, int Max)>> Extents = new();

    /// <summary>The z-range of <paramref name="region"/> in <paramref name="body"/> by its <paramref name="labels"/>, clipped to the body.</summary>
    public static (double ZMinMm, double ZMaxMm) ZRange(CtVoxelVolume body, BodyLabels labels, SimImagingRegion region)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(labels);
        double top = body.Bounds.Max.Z, bottom = body.Bounds.Min.Z, m = SimRadRegions.MarginMm;
        (double lo, double hi) = region switch
        {
            SimImagingRegion.Head => (Span(body, labels, "vertebrae_C1").Min, top),
            SimImagingRegion.HeadAndNeck => (Span(body, labels, "aorta").Max - AorticArchHeightMm - m, top),
            SimImagingRegion.Chest => Widen(Span(body, labels, "lung_")),
            SimImagingRegion.AbdomenAndPelvis => (Span(body, labels, "hip_").Min - m, Span(body, labels, "liver").Max + m),
            SimImagingRegion.Pelvis => Widen(Span(body, labels, "hip_")),
            SimImagingRegion.WholeBody => (Span(body, labels, "hip_").Min - m, top),
            _ => throw new ArgumentOutOfRangeException(nameof(region), region, "No such region."),
        };
        return (Math.Max(lo, bottom), Math.Min(hi, top));
    }

    /// <summary>True when <paramref name="labels"/> hold every landmark <see cref="ZRange"/> needs.</summary>
    public static bool HasLandmarks(BodyLabels labels)
    {
        ArgumentNullException.ThrowIfNull(labels);
        Dictionary<int, (int Min, int Max)> extents = Extents.GetValue(labels, ClassExtents);
        return new[] { "vertebrae_C1", "vertebrae_C7", "aorta", "lung_", "hip_", "liver" }.All(n => Ids(labels, n).Any(extents.ContainsKey));
    }

    /// <summary>
    /// The z-span (mm, the outer faces of its label voxels) of the classes named <paramref name="name"/>, or starting with it when it ends
    /// in '_' ("lung_" = every lobe, "hip_" = both hip bones).
    /// </summary>
    public static (double Min, double Max) Span(CtVoxelVolume body, BodyLabels labels, string name) =>
        TrySpan(body, labels, name) ?? throw new InvalidOperationException($"The body's labels lack the landmark '{name}' Sim Rad needs.");

    /// <summary><see cref="Span"/>, or null when no voxel has the class.</summary>
    public static (double Min, double Max)? TrySpan(CtVoxelVolume body, BodyLabels labels, string name)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(labels);
        Dictionary<int, (int Min, int Max)> extents = Extents.GetValue(labels, ClassExtents);
        var slices = Ids(labels, name).Where(extents.ContainsKey).Select(id => extents[id]).ToList();
        if (slices.Count == 0) return null;
        // label slice c is centred on body slice c·labels.DzMm/body.DzMm, i.e. z = origin + c·labels.DzMm
        double z0 = body.OriginMm.Z;
        return (z0 + slices.Min(s => s.Min) * labels.DzMm - labels.DzMm / 2, z0 + slices.Max(s => s.Max) * labels.DzMm + labels.DzMm / 2);
    }

    private static IReadOnlyList<int> Ids(BodyLabels labels, string name)
    {
        if (name.EndsWith('_')) return labels.IdsStartingWith(name);
        int id = labels.IdOf(name);
        return id >= 0 ? [id] : [];
    }

    /// <summary>Every class's lowest and highest label slice.</summary>
    private static Dictionary<int, (int Min, int Max)> ClassExtents(BodyLabels labels)
    {
        var min = new int[256];
        var max = new int[256];
        Array.Fill(min, int.MaxValue);
        Array.Fill(max, -1);
        long plane = (long)labels.Nx * labels.Ny;
        for (int c = 0; c < labels.Nz; c++)
            for (long o = c * plane, end = o + plane; o < end; o++)
            {
                byte id = labels.Ids[o];
                if (id == 0) continue;
                if (c < min[id]) min[id] = c;
                if (c > max[id]) max[id] = c;
            }
        var result = new Dictionary<int, (int Min, int Max)>();
        for (int id = 1; id < 256; id++) if (max[id] >= 0) result[id] = (min[id], max[id]);
        return result;
    }

    private static (double Min, double Max) Widen((double Min, double Max) z) => (z.Min - SimRadRegions.MarginMm, z.Max + SimRadRegions.MarginMm);

    /// <summary>
    /// The body slices to project for a scan from <paramref name="zMinMm"/> to <paramref name="zMaxMm"/> with <paramref name="marginMm"/>
    /// of body beyond each end (scatter from outside the scanned slab, the slice profile's tails), clipped to the body, starting on a slice
    /// that is also a label slice (body slice k0 sits on label slice k0·body.DzMm/labels.DzMm exactly), so
    /// <see cref="CtVoxelVolume.Slab"/> and <see cref="BodyLabels.Slab"/> stay aligned: the first body slice, its count, the first label slice.
    /// </summary>
    public static (int K0, int Count, int C0) SlabFor(CtVoxelVolume body, BodyLabels labels, double zMinMm, double zMaxMm, double marginMm)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(labels);
        int want = Math.Clamp((int)Math.Floor((zMinMm - marginMm - body.OriginMm.Z) / body.DzMm), 0, body.Nz - 1);
        int k0 = want;
        while (k0 > 0 && !OnLabelSlice(k0, body, labels)) k0--;
        int k1 = Math.Clamp((int)Math.Ceiling((zMaxMm + marginMm - body.OriginMm.Z) / body.DzMm), k0, body.Nz - 1);
        return (k0, k1 - k0 + 1, (int)Math.Round(k0 * body.DzMm / labels.DzMm));
    }

    private static bool OnLabelSlice(int k, CtVoxelVolume body, BodyLabels labels)
    {
        double c = k * body.DzMm / labels.DzMm;
        return Math.Abs(c - Math.Round(c)) < 1e-6;
    }
}
