using System;
using System.Linq;
using Olympus.Simulation.Phantoms.Anatomy;
using Olympus_2.Models.SimMed;

namespace Olympus_2.Services.SimRad;

/// <summary>
/// The stretch of the body (anatomy z, mm, towards the head) each Sim Med study region covers, from landmarks of the anatomy rather
/// than fixed numbers, so a different body (size, sex) gets its own ranges (D162). Clinical coverage: head = skull base (C1) to
/// vertex; head and neck = aortic arch to vertex (CTA); chest = lung apices to bases; abdomen and pelvis = liver dome to below the
/// ischia; pelvis = iliac crests to below the ischia; whole body (trauma) = below the ischia to vertex. Each with a margin.
/// </summary>
public static class SimRadRegions
{
    /// <summary>Added beyond each landmark, mm.</summary>
    public const double MarginMm = 10.0;

    /// <summary>The z-range of <paramref name="region"/> in <paramref name="anatomy"/>, clipped to the body.</summary>
    public static (double ZMinMm, double ZMaxMm) ZRange(AnatomicalPhantom anatomy, SimImagingRegion region)
    {
        ArgumentNullException.ThrowIfNull(anatomy);
        double top = anatomy.Structures.Max(s => s.Bounds.Max.Z);
        double bottom = anatomy.Structures.Min(s => s.Bounds.Min.Z);
        (double lo, double hi) = region switch
        {
            SimImagingRegion.Head => (Span(anatomy, IsNamed("Atlas")).Min, top),
            SimImagingRegion.HeadAndNeck => (Span(anatomy, IsNamed("Arch of aorta")).Min - MarginMm, top),
            SimImagingRegion.Chest => Widen(Span(anatomy, s => s.TissueKey == "lung")),
            SimImagingRegion.AbdomenAndPelvis => (Span(anatomy, IsHipBone).Min - MarginMm, Span(anatomy, s => s.TissueKey == "liver").Max + MarginMm),
            SimImagingRegion.Pelvis => Widen(Span(anatomy, IsHipBone)),
            SimImagingRegion.WholeBody => (Span(anatomy, IsHipBone).Min - MarginMm, top),
            _ => throw new ArgumentOutOfRangeException(nameof(region), region, "No such region."),
        };
        return (Math.Max(lo, bottom), Math.Min(hi, top));
    }

    private static (double Min, double Max) Widen((double Min, double Max) z) => (z.Min - MarginMm, z.Max + MarginMm);

    private static bool IsHipBone(AnatomyStructure s) => IsNamed("Right hip bone")(s) || IsNamed("Left hip bone")(s);

    /// <summary>The structure called <paramref name="name"/>, or a part of it the generator split off ("Atlas (cortical shell)").</summary>
    private static Func<AnatomyStructure, bool> IsNamed(string name) => s => s.Name == name || s.Name.StartsWith(name + " (", StringComparison.Ordinal);

    private static (double Min, double Max) Span(AnatomicalPhantom anatomy, Func<AnatomyStructure, bool> pick)
    {
        var picked = anatomy.Structures.Where(pick).ToList();
        if (picked.Count == 0) throw new InvalidOperationException("The anatomy lacks a landmark Sim Rad needs.");
        return (picked.Min(s => s.Bounds.Min.Z), picked.Max(s => s.Bounds.Max.Z));
    }
}
