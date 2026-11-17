using Olympus.Simulation.Compute;
using Olympus.Simulation.Geometry;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Physics.Ct;

namespace Olympus.Simulation.Gpu.Operators;

/// <summary>The buffers of one projection, laid out as Shaders/raycast.wgsl reads them (worked out in double, then rounded to f32).</summary>
public sealed partial class AnalyticProjectorGpu
{
    /// <summary>Most materials a ray can carry on the GPU (the shader's per-ray array; plan §2.4: ≤ 16 active materials).</summary>
    public const int MaxMaterials = 16;

    private const int FloatsPerSubRay = 8;
    private const int FloatsPerView = 4;
    private const int WordsPerPrimitive = 16;
    private const int WordsPerRegion = 16;
    private const int ParamWords = 16;
    private const float EmptyKind = 3f;
    private const double MmPerCm = 10.0;

    /// <summary>Region xy bounds are widened by this much (mm) so f32 rounding can never cull a ray that grazes a region.</summary>
    private const double BoundsMarginMm = 1e-3;

    private sealed class Tables
    {
        public required float[] Rays { get; init; }
        public required uint[] Primitives { get; init; }
        public required uint[] Regions { get; init; }
        public required uint[] Ints { get; init; }
        public required float[] Physics { get; init; }
        public required uint[] Params { get; init; }
        public required int SubRays { get; init; }
    }

    /// <summary>The tables of <paramref name="request"/> over <paramref name="scene"/>, or null when the GPU can't take it (too many materials, too deep a CSG).</summary>
    private static Tables? BuildTables(RayCastScene scene, ForwardProjectionRequest request)
    {
        FanBeamGeometry g = request.Geometry;
        ProjectorSpectrum spectrum = request.Spectrum;
        var keys = new List<string>();
        var prims = new List<uint>();
        var regions = new List<uint>();
        var programs = new List<uint>();
        foreach (RayCastRegion r in scene.Regions)
        {
            if (Flatten(r.Solid) is not { } flat) return null;
            int material = keys.IndexOf(r.MaterialKey);
            if (material < 0)
            {
                keys.Add(r.MaterialKey);
                material = keys.Count - 1;
            }
            int firstPrim = prims.Count / WordsPerPrimitive;
            foreach (RayCastPrimitive p in flat.Primitives) prims.AddRange(Encode(p));
            Box3 b = r.Bounds;
            regions.AddRange([F(b.Min.X - BoundsMarginMm), F(b.Min.Y - BoundsMarginMm), F(r.DensityScale), 0,
                F(b.Max.X + BoundsMarginMm), F(b.Max.Y + BoundsMarginMm), 0, 0,
                (uint)material, (uint)programs.Count, (uint)flat.Program.Count, (uint)firstPrim,
                (uint)flat.Primitives.Count, 0, 0, 0]);
            programs.AddRange(flat.Program);
        }
        if (keys.Count > MaxMaterials) return null;
        if (prims.Count == 0) prims.AddRange(new uint[WordsPerPrimitive]); // a binding needs one element
        if (regions.Count == 0) regions.AddRange(new uint[WordsPerRegion]);

        // integers: programs, then each row's active regions (bounds contain the row's z: as the CPU's RegionsAtZ), heads, channel groups
        var ints = new List<uint>(programs);
        var heads = new List<uint>();
        foreach (double z in request.RowZMm)
        {
            heads.Add((uint)ints.Count);
            int count = 0;
            for (int i = 0; i < scene.Regions.Count; i++)
            {
                Box3 b = scene.Regions[i].Bounds;
                if (b.IsEmpty || b.Min.Z > z || z > b.Max.Z) continue;
                ints.Add((uint)i);
                count++;
            }
            heads.Add((uint)count);
        }
        uint rowHeadOffset = (uint)ints.Count;
        ints.AddRange(heads);
        uint groupOffset = (uint)ints.Count;
        int groups = spectrum.HasSharedEnergies ? 1 : spectrum.Channels;
        for (int c = 0; c < g.Channels; c++) ints.Add(spectrum.HasSharedEnergies ? 0u : (uint)c);

        // physics: weights per channel, mu per group, material and energy, mu of the world, row z
        int nE = spectrum.MaxEnergiesPerChannel, nMat = Math.Max(1, keys.Count);
        PhantomMaterial[] materials = keys.Select(request.Materials.Resolve).ToArray();
        PhantomMaterial world = request.Materials.Resolve(scene.WorldMaterialKey);
        var physics = new float[g.Channels * nE + groups * nMat * nE + groups * nE + request.RowZMm.Count];
        for (int c = 0; c < g.Channels; c++)
        {
            ReadOnlySpan<double> w = spectrum.Weights(c);
            for (int e = 0; e < w.Length; e++) physics[c * nE + e] = (float)w[e];
        }
        int muOffset = g.Channels * nE, worldOffset = muOffset + groups * nMat * nE, zOffset = worldOffset + groups * nE;
        for (int grp = 0; grp < groups; grp++)
        {
            ReadOnlySpan<double> energies = spectrum.ChannelEnergiesKeV(grp);
            for (int e = 0; e < energies.Length; e++)
            {
                for (int m = 0; m < materials.Length; m++)
                    physics[muOffset + (grp * nMat + m) * nE + e] = (float)(MaterialMixing.LinearAttenuationPerCm(materials[m], energies[e]) / MmPerCm);
                physics[worldOffset + grp * nE + e] = (float)(MaterialMixing.LinearAttenuationPerCm(world, energies[e]) / MmPerCm);
            }
        }
        for (int r = 0; r < request.RowZMm.Count; r++) physics[zOffset + r] = (float)request.RowZMm[r];

        (float[] rays, int subRays) = RayTable(g, request.Options);
        var param = new uint[ParamWords];
        param[0] = (uint)g.Channels; param[1] = (uint)g.ViewsPerRotation;
        param[5] = (uint)request.Options.FocalSpotSubRays; param[6] = (uint)request.Options.DetectorSubRays;
        param[7] = (uint)nE; param[8] = (uint)keys.Count; param[9] = (uint)(g.Channels * subRays * FloatsPerSubRay / FloatsPerView);
        param[10] = rowHeadOffset; param[11] = groupOffset; param[12] = (uint)muOffset; param[13] = (uint)worldOffset; param[14] = (uint)zOffset;
        return new Tables
        {
            Rays = rays, Primitives = prims.ToArray(), Regions = regions.ToArray(), Ints = ints.ToArray(), Physics = physics, Params = param,
            SubRays = subRays,
        };
    }

    /// <summary>
    /// Per channel and sub-ray (focal point f, aperture point d; k = f·D + d): the foot point (closest to the isocentre) and the unit
    /// direction in the source frame (u toward the source, v tangential), the segment's s range and the weight w_f / D — the rays of
    /// <see cref="FanBeamGeometry.SourcePosition"/> and <see cref="FanBeamGeometry.DetectorPoint"/>; then (cos β, sin β) per view.
    /// </summary>
    private static (float[] Table, int SubRays) RayTable(FanBeamGeometry g, ProjectorOptions o)
    {
        var pattern = new SubRayPattern(o.DetectorSubRays, o.FocalSpotSubRays, g.DetectorApertureRad, g.FocalSpotFwhmMm);
        int subRays = pattern.FocalCount * pattern.DetectorCount;
        var t = new float[g.Channels * subRays * FloatsPerSubRay + g.ViewsPerRotation * FloatsPerView];
        double sid = g.SourceToIsocentreMm, sdd = g.SourceToDetectorMm;
        for (int c = 0; c < g.Channels; c++)
        {
            double gamma = g.ChannelAngleRad(c);
            for (int f = 0; f < pattern.FocalCount; f++)
            {
                double fo = pattern.FocalOffsetsMm[f];
                for (int d = 0; d < pattern.DetectorCount; d++)
                {
                    double gd = gamma + pattern.DetectorOffsetsRad[d], cg = Math.Cos(gd), sg = Math.Sin(gd);
                    double ex = -sdd * cg, ey = sdd * sg - fo, len = Math.Sqrt(ex * ex + ey * ey), du = ex / len, dv = ey / len;
                    double tf = -(sid * du + fo * dv), fu = sid + tf * du, fv = fo + tf * dv;
                    int i = ((c * pattern.FocalCount + f) * pattern.DetectorCount + d) * FloatsPerSubRay;
                    t[i] = (float)fu; t[i + 1] = (float)fv; t[i + 2] = (float)du; t[i + 3] = (float)dv;
                    t[i + 4] = (float)-tf; t[i + 5] = (float)(len - tf); t[i + 6] = (float)(pattern.FocalWeights[f] / pattern.DetectorCount);
                }
            }
        }
        int v0 = g.Channels * subRays * FloatsPerSubRay;
        for (int v = 0; v < g.ViewsPerRotation; v++)
        {
            double b = g.ViewAngleRad(v);
            t[v0 + v * FloatsPerView] = (float)Math.Cos(b);
            t[v0 + v * FloatsPerView + 1] = (float)Math.Sin(b);
        }
        return (t, subRays);
    }

    /// <summary>Program codes: the operation in the top 4 bits, a primitive's index within its region below (postfix order).</summary>
    private const int OpShift = 28;
    private const uint PushPrimitive = 0, OpUnion = 1, OpIntersection = 2, OpDifference = 3;

    /// <summary>The deepest CSG evaluation the shader's 32-bit stack holds.</summary>
    private const int MaxStackDepth = 32;

    /// <summary>
    /// Flattens one region's solid to its primitives (in order) and a postfix program over them; null when the CSG is deeper than
    /// <see cref="MaxStackDepth"/> (the CPU projects such a phantom).
    /// </summary>
    private static (List<RayCastPrimitive> Primitives, List<uint> Program)? Flatten(RayCastSolid solid)
    {
        var primitives = new List<RayCastPrimitive>();
        var program = new List<uint>();
        int depth = 0, maxDepth = 0;
        void Walk(RayCastSolid s)
        {
            switch (s)
            {
                case RayCastPrimitive p:
                    program.Add(PushPrimitive << OpShift | (uint)primitives.Count);
                    primitives.Add(p);
                    maxDepth = Math.Max(maxDepth, ++depth);
                    break;
                case RayCastNode n:
                    Walk(n.Left);
                    Walk(n.Right);
                    program.Add(n.Operation switch
                    {
                        RayCastOperation.Union => OpUnion,
                        RayCastOperation.Intersection => OpIntersection,
                        _ => OpDifference,
                    } << OpShift);
                    depth--;
                    break;
                default:
                    throw new ArgumentException($"Unknown ray-cast solid {s.GetType().Name}.", nameof(solid));
            }
        }
        Walk(solid);
        return maxDepth > MaxStackDepth ? null : (primitives, program);
    }

    /// <summary>A primitive as four vec4: the world-to-local rotation's rows with the sizes in w, then the centre with the kind in w.</summary>
    private static uint[] Encode(RayCastPrimitive p)
    {
        Transform3 t = p.LocalToWorld;
        Vec3 c0 = t.TransformVector(new Vec3(1, 0, 0)), c1 = t.TransformVector(new Vec3(0, 1, 0)), c2 = t.TransformVector(new Vec3(0, 0, 1));
        Vec3 s = p.SizeMm, centre = t.Translation;
        bool valid = Positive(s.X) && Positive(s.Y) && Positive(s.Z);
        float kind = valid ? (float)p.Kind : EmptyKind;
        // R maps local to world; its transpose (rows = R's columns) maps world to local.
        return [F(c0.X), F(c0.Y), F(c0.Z), F(s.X), F(c1.X), F(c1.Y), F(c1.Z), F(s.Y), F(c2.X), F(c2.Y), F(c2.Z), F(s.Z),
            F(centre.X), F(centre.Y), F(centre.Z), BitConverter.SingleToUInt32Bits(kind)];
    }

    private static bool Positive(double v) => v > 0.0 && double.IsFinite(v);

    private static uint F(double v) => BitConverter.SingleToUInt32Bits((float)v);
}
