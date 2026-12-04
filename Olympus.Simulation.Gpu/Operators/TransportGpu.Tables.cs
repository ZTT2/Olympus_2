using Olympus.Simulation.Geometry;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Radiography;
using Olympus.Simulation.Physics.Transport;
using Olympus.Simulation.Rng;

namespace Olympus.Simulation.Gpu.Operators;

public sealed partial class TransportGpu
{
    /// <summary>Words of the shader's Params struct.</summary>
    private const int ParamWords = 40;

    /// <summary>The shader's voxel word of a vacuum voxel (VACUUM), and the flag of a mixed voxel's composition index (MIXED).</summary>
    private const uint VacuumVoxel = 0xFFFFFFFFu, MixedVoxel = 0x80000000u;

    // indices of the per-submit Params words (the struct's order in transport.wgsl)
    private const int ParamJobStart = 23, ParamJobCount = 24, ParamGroupJobs = 35;

    /// <summary>Floats per material table (transport.wgsl's T_SMAX + 1, rounded up to 4): 5 energy-grid tables, 3 x-grid tables and S_max.</summary>
    private const int MaterialStride = 25512;

    /// <summary>
    /// Floats ahead of each view's bins (transport.wgsl's VIEW_HEADER): source, three axes, aperture, area, fixed-point scale, then a
    /// focused grid's panel axis U and normal N (zero without one), one spare.
    /// </summary>
    private const int ViewHeader = 24;

    /// <summary>The shader's acceptance modes (Params.gridOn): none, the CT arc grid's geometric limit, a radiograph's tabulated focused grid (D181).</summary>
    private const uint GridNone = 0, GridArc = 1, GridFocused = 2;

    /// <summary>Floats per bin: centre (grid-local, mm), face normal at the centre, then the grid acceptance's: the in-plane focal direction (x, y) of an arc grid, or a focused grid's offset ÷ focus and a spare.</summary>
    private const int FloatsPerBin = 8;

    /// <summary>
    /// The shader's inputs for one scatter run: the u32 buffer (voxel compositions, the composition table, empty blocks, spectrum ranges),
    /// the f32 buffer (densities, block majorant densities, the response on the energy grid, the spectrum, each view's source and bins,
    /// the material tables), the Params words (per-submit words left 0) and each view's fixed-point scale (units per tally unit).
    /// Positions are grid-local (mm from the minimum corner); every value is worked out in double and rounded once.
    /// </summary>
    private static (uint[] U, float[] F, uint[] Params, double[] Scale) Tables(TransportGrid grid, IReadOnlyList<MonteCarloScatter> views, ulong seed,
        AntiScatterGrid? acceptanceGrid, FocusedGridAcceptance? focusedGrid = null, GridWords? gridWords = null)
    {
        MonteCarloScatter first = views[0];
        int bins = first.Detector.BinCount, m = grid.Materials.Count;
        ScatterSpectrum spectrum = first.Source.Spectrum;
        if (views.Any(v => !ReferenceEquals(v.Source.Spectrum, spectrum) || v.Detector.BinCount != bins || v.Options != first.Options))
            throw new InvalidOperationException("The GPU transport needs one spectrum, one bin count and one set of transport options for every view.");
        uint gridMode = first.Acceptance is null ? GridNone : focusedGrid is not null ? GridFocused : acceptanceGrid is not null ? GridArc : GridNone;
        if (gridMode == GridArc && views.Any(v => v.Detector is not ArcScatterDetector))
            throw new InvalidOperationException("The grid acceptance on the GPU needs arc detectors.");
        if (gridMode == GridFocused && (views.Count != 1 || focusedGrid!.OffsetsMm.Count != bins))
            throw new InvalidOperationException("A focused grid on the GPU needs one view whose bins it describes.");

        GridWords words = gridWords ?? GridWords.Of(grid);
        var u = new List<uint>(words.U.Length + 2 * spectrum.Bins);
        u.AddRange(words.U);
        (int oCount, int oMat, int oEmpty) = (words.OCount, words.OMat, words.OEmpty);
        int oSpec = u.Count;

        var f = new List<float>(words.F.Length + TransportMaterial.EnergyCount + views.Count * (ViewHeader + FloatsPerBin * bins) + m * MaterialStride);
        f.AddRange(words.F);
        (int oVoxDen, int oDen, int oBlk) = (0, words.ODen, words.OBlk);
        int oResp = f.Count;
        for (int i = 0; i < TransportMaterial.EnergyCount; i++) f.Add((float)first.Response(i * TransportMaterial.EnergyStepKeV));
        int oFlu = f.Count;
        for (int sb = 0; sb < spectrum.Bins; sb++) f.Add((float)spectrum.Fluence(sb));
        for (int sb = 0; sb < spectrum.Bins; sb++)
        {
            ReadOnlySpan<double> energies = spectrum.Energies(sb), cdf = spectrum.Cdf(sb);
            u.Add((uint)f.Count);
            u.Add((uint)energies.Length);
            foreach (double e in energies) f.Add((float)e);
            foreach (double c in cdf) f.Add((float)c);
        }

        Vec3 origin = grid.MinCornerMm;
        int oViews = f.Count, viewStride = ViewHeader + FloatsPerBin * bins;
        var scale = new double[views.Count];
        for (int index = 0; index < views.Count; index++)
        {
            MonteCarloScatter mc = views[index];
            ScatterSource s = mc.Source;
            double brightest = mc.BlankSignal().Max();
            scale[index] = (float)(brightest > 0 ? UnitsPerBlank / brightest : 1.0); // the f32 the shader multiplies by
            AddVec(f, s.PositionMm - origin);
            AddVec(f, s.Axis);
            AddVec(f, s.Axis1);
            AddVec(f, s.Axis2);
            f.Add((float)s.ApertureDistanceMm);
            f.Add((float)s.HalfWidth1Mm);
            f.Add((float)s.HalfWidth2Mm);
            f.Add((float)s.ApertureAreaMm2);
            f.Add((float)scale[index]);
            if (gridMode == GridFocused)
            {
                AddVec(f, focusedGrid!.U);
                AddVec(f, focusedGrid.Normal);
            }
            else f.AddRange([0f, 0f, 0f, 0f, 0f, 0f]);
            f.Add(0f);
            (double[] nx, double[] ny) = gridMode switch
            {
                GridArc => GridAcceptance.FocalDirections((ArcScatterDetector)mc.Detector),
                GridFocused => (focusedGrid!.OffsetsMm.Select(x => x / focusedGrid.FocusMm).ToArray(), new double[bins]),
                _ => (new double[bins], new double[bins]),
            };
            for (int b = 0; b < bins; b++)
            {
                Vec3 centre = mc.Detector.Centre(b);
                AddVec(f, centre - origin);
                AddVec(f, mc.Detector.FaceNormal(centre));
                f.Add((float)nx[b]);
                f.Add((float)ny[b]);
            }
        }

        int oTables = f.Count;
        foreach (TransportMaterial material in grid.Materials)
        {
            var t = material.Tables;
            int start = f.Count;
            foreach (double[] table in new[] { t.Total, t.Coherent, t.Incoherent, t.CoherentNorm, t.IncoherentNorm, t.F2, t.S, t.F2Cumulative })
                foreach (double v in table) f.Add((float)v);
            f.Add((float)t.SMax);
            while (f.Count - start < MaterialStride) f.Add(0f);
        }

        // a focused grid's transmission table over tan Δ (FocusedGridAcceptance.Table), read by the shader's grid_table
        int oAcc = f.Count;
        if (gridMode == GridFocused) foreach (double v in focusedGrid!.Table) f.Add((float)v);

        MonteCarloScatterOptions o = first.Options;
        (uint k0, uint k1) = Philox4x32.Key(seed, o.RandomDomain);
        uint[] p =
        [
            (uint)grid.Nx, (uint)grid.Ny, (uint)grid.Nz, (uint)m,
            (uint)grid.BlocksX, (uint)grid.BlocksY, (uint)grid.BlocksZ, (uint)bins,
            (uint)oCount, (uint)oMat, (uint)oEmpty, (uint)oSpec,
            (uint)oDen, (uint)oBlk, (uint)oResp, (uint)oFlu,
            (uint)oViews, (uint)viewStride, (uint)oTables, MaterialStride,
            (uint)spectrum.Bins, (uint)Math.Max(0, o.ForcedDetectionBins), (uint)o.HistoriesPerBatch, 0,
            0, k0, k1, gridMode,
            Bits(grid.VoxelMm), Bits(o.CutoffKeV), Bits(o.RouletteWeightFraction), Bits(o.RouletteSurvival),
            Bits(acceptanceGrid?.InterspaceWidthMm ?? 0), Bits(acceptanceGrid?.HeightMm ?? 0), Bits(acceptanceGrid?.PeriodMm ?? 1), 0,
            (uint)oVoxDen, (uint)oAcc, gridMode == GridFocused ? (uint)focusedGrid!.Table.Count : 0, Bits(focusedGrid?.MaxTan ?? 0),
        ];
        if (p.Length != ParamWords) throw new InvalidOperationException("The transport parameters do not match the shader's Params.");
        return (u.ToArray(), f.ToArray(), p, scale);
    }

    /// <summary>
    /// The grid's own words, which do not depend on where it sits or on the views: the u32 part (voxel words, composition counts and
    /// materials, empty blocks; offsets <see cref="OCount"/>, <see cref="OMat"/>, <see cref="OEmpty"/>) and the f32 part (one-material
    /// voxels' densities, composition densities at <see cref="ODen"/>, block majorants at <see cref="OBlk"/>). A grid moved along z
    /// (<see cref="TransportGrid.ShiftedZ"/>: one per rotation of a voxel phantom, D218) shares them, so they are built once
    /// (<see cref="For"/>; ~0.3 s for the voxel body's 8 M voxels) and only each run's views are added.
    /// </summary>
    internal sealed class GridWords
    {
        private GridWords(object identity, IReadOnlyList<TransportMaterial> materials, uint[] u, float[] f, int oCount, int oMat, int oEmpty, int oDen, int oBlk)
        {
            Identity = identity;
            Materials = materials;
            U = u;
            F = f;
            (OCount, OMat, OEmpty, ODen, OBlk) = (oCount, oMat, oEmpty, oDen, oBlk);
        }

        public object Identity { get; }
        public IReadOnlyList<TransportMaterial> Materials { get; }
        public uint[] U { get; }
        public float[] F { get; }
        public int OCount { get; }
        public int OMat { get; }
        public int OEmpty { get; }
        public int ODen { get; }
        public int OBlk { get; }

        /// <summary>The words of <paramref name="grid"/>: <paramref name="last"/> when it was built for the same voxels and materials, else new ones.</summary>
        public static GridWords For(TransportGrid grid, GridWords? last) =>
            last is not null && ReferenceEquals(last.Identity, grid.VoxelsIdentity) && ReferenceEquals(last.Materials, grid.Materials) ? last : Of(grid);

        /// <summary>Builds the words of <paramref name="grid"/>.</summary>
        public static GridWords Of(TransportGrid grid)
        {
            // voxel words (transport.wgsl): vacuum, a mixed voxel's composition, or a one-material voxel's material (its density goes to F)
            ReadOnlySpan<int> compositions = grid.CompositionIndices, counts = grid.CompositionCounts, slotMaterials = grid.CompositionMaterials;
            ReadOnlySpan<double> slotDensities = grid.CompositionDensities, blockMax = grid.BlockMaxDensities;
            ReadOnlySpan<bool> empty = grid.BlocksEmpty;
            int oCount = compositions.Length, oMat = oCount + counts.Length, oEmpty = oMat + slotMaterials.Length;
            var u = new uint[oEmpty + empty.Length];
            int oDen = compositions.Length, oBlk = oDen + slotDensities.Length;
            var f = new float[oBlk + blockMax.Length];
            for (int v = 0; v < compositions.Length; v++)
            {
                int c = compositions[v];
                if (c < 0) u[v] = VacuumVoxel;
                else if (counts[c] == 1)
                {
                    u[v] = (uint)slotMaterials[c * TransportGrid.SlotsPerVoxel];
                    f[v] = (float)slotDensities[c * TransportGrid.SlotsPerVoxel];
                }
                else u[v] = MixedVoxel | (uint)c;
            }
            for (int i = 0; i < counts.Length; i++) u[oCount + i] = (uint)counts[i];
            for (int i = 0; i < slotMaterials.Length; i++) u[oMat + i] = (uint)slotMaterials[i];
            for (int i = 0; i < empty.Length; i++) u[oEmpty + i] = empty[i] ? 1u : 0u;
            for (int i = 0; i < slotDensities.Length; i++) f[oDen + i] = (float)slotDensities[i];
            for (int i = 0; i < blockMax.Length; i++) f[oBlk + i] = (float)blockMax[i];
            return new GridWords(grid.VoxelsIdentity, grid.Materials, u, f, oCount, oMat, oEmpty, oDen, oBlk);
        }
    }

    private static void AddVec(List<float> f, Vec3 v)
    {
        f.Add((float)v.X);
        f.Add((float)v.Y);
        f.Add((float)v.Z);
    }

    private static uint Bits(double v) => BitConverter.SingleToUInt32Bits((float)v);
}
