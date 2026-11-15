using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Raster;

namespace Olympus.Simulation.Tests;

/// <summary>Step 5.6 gate of "one noise-free sinogram per z-invariant module": rows that share a cross-section are bit-identical to casting each row.</summary>
public class ZInvariantRowsTests
{
    /// <summary>The reference job's 32 slices: 5 mm apart from −17.5 to 137.5 mm (four 40 mm rotations).</summary>
    private static readonly double[] ReferenceJobSlices = Enumerable.Range(0, 32).Select(i => -17.5 + 5.0 * i).ToArray();

    [Fact]
    public void Acr_rows_that_share_a_cross_section_project_bit_identically()
    {
        PhantomDefinition acr = BuiltInDefinitions.Phantoms.Get("acr-ct-464@1");
        double[] rows = [.. ReferenceJobSlices, 0.0, 80.0, 120.0];
        int[] rep = ZInvariantRows.Representatives(acr, PhantomPlacement.Default, rows);
        FanBeamGeometry u = FanBeamGeometry.FromUnit(CtTestHelpers.Unit);
        var g = new FanBeamGeometry(u.SourceToIsocentreMm, u.SourceToDetectorMm, u.Channels, u.ChannelPitchRad, u.QuarterDetectorOffset, 24, u.FocalSpotFwhmMm);
        var projector = new AnalyticProjector(CompiledPhantom.Compile(acr, PhantomPlacement.Default), PhantomMaterialLibrary.BuiltIn, g,
            ProjectorSpectrum.Monoenergetic(60.0, g.Channels), new ProjectorOptions { DetectorSubRays = 2, FocalSpotSubRays = 2 });
        Sinogram all = projector.Project(rows, TestContext.Current.CancellationToken);
        int length = g.ViewsPerRotation * g.Channels;
        for (int row = 0; row < rows.Length; row++)
        {
            if (rep[row] == row) continue;
            Assert.True(all.Values.AsSpan((int)all.Index(row, 0, 0), length).SequenceEqual(all.Values.AsSpan((int)all.Index(rep[row], 0, 0), length)),
                $"row z = {rows[row]} differs from its representative z = {rows[rep[row]]}");
        }
        // modules 2, 3 and 4 are z-invariant at the reference job's slices: one cross-section each; module 1 differs only where the
        // ramps' wires are; the BB plane (z = 0, 120) and the bead plane (z = 80) are cast on their own
        int distinct = rep.Take(ReferenceJobSlices.Length).Distinct().Count();
        Assert.InRange(distinct, 4, 10);
        foreach (double z in new[] { 0.0, 80.0, 120.0 }) Assert.Equal(Array.IndexOf(rows, z), rep[Array.IndexOf(rows, z)]);
        TestContext.Current.SendDiagnosticMessage($"reference job: {distinct} distinct cross-sections of {ReferenceJobSlices.Length} slices");
    }

    [Fact]
    public void A_row_on_a_prism_face_or_through_a_sphere_is_cast_on_its_own()
    {
        PhantomDefinition acr = BuiltInDefinitions.Phantoms.Get("acr-ct-464@1");
        double[] rows = [20.0, 20.0, 40.0, 40.0]; // 20 mm is the module 1/2 face; 40 mm is mid module 2 (z-invariant)
        int[] rep = ZInvariantRows.Representatives(acr, PhantomPlacement.Default, rows);
        Assert.Equal([0, 1, 2, 2], rep);
    }
}
