using Olympus.Simulation.Geometry;

namespace Olympus.Simulation.Phantoms.Voxel;

/// <summary>The body region whose size a patient's weight and height set (<see cref="VoxelBodySize"/>).</summary>
public enum BodySizeRegion
{
    /// <summary>The slices that hold lung (any <c>lung_*</c> label).</summary>
    Chest,

    /// <summary>From under the lowest lung slice down to the lowest hip-bone slice (<c>hip_*</c>).</summary>
    AbdomenPelvis,
}

/// <summary>
/// A voxel body sized to a patient (<see cref="VoxelBodySize.Fit"/>): the body and its labels, the region's mean water-equivalent
/// diameter before and after against the target, and how it got there.
/// </summary>
/// <param name="Body">The sized body.</param>
/// <param name="Labels">Its labels: the same object when the grid did not change, else on the padded or scaled grid.</param>
/// <param name="TargetWedMm">The patient's water-equivalent diameter for the region (<see cref="VoxelBodySize.TargetWedMm"/>), mm.</param>
/// <param name="SourceWedMm">The body's mean water-equivalent diameter over the region before, mm.</param>
/// <param name="ResultWedMm">The same after, mm.</param>
/// <param name="ShellMm">Fat added round the torso, mm (0 when the body was scaled down or kept).</param>
/// <param name="Scale">The factor the body was scaled by across (x and y; 1 when it was kept or grew).</param>
/// <param name="Capped">True when the layer could not reach the target (it stops at <see cref="VoxelBodySize.MaxGrowMm"/>) or the scale stopped at <see cref="VoxelBodySize.MinScale"/>, so
/// <paramref name="ResultWedMm"/> misses it.</param>
public sealed record BodySizeResult(CtVoxelVolume Body, BodyLabels Labels, double TargetWedMm, double SourceWedMm, double ResultWedMm,
    double ShellMm, double Scale, bool Capped);

/// <summary>
/// Patient size on a voxel body (D226): the mean water-equivalent diameter (AAPM Report 220) of a region is made what the patient's
/// weight and height give (Hoerner, Grizzard &amp; Moroz 2022). A heavier patient than the source gets an even layer of subcutaneous fat
/// round the torso, under a new skin, with organs, bone and muscle as the source has them. A lighter one is the source scaled down across
/// (x and y, organs too): trimming fat to size was tried and left the breasts and the flanks in shapes no patient has.
/// </summary>
public static class VoxelBodySize
{
    /// <summary>
    /// WED = C·√(W/H) (W kg, H mm, WED mm) for the chest: 1140 mm^1.5 kg^-0.5, the fitted slope over 241 chest CTs (Hoerner, Grizzard &amp;
    /// Moroz, J Appl Clin Med Phys 2022;23(7):e13582, Fig. 3A, Pearson r 0.925; a water cylinder gives 1130, their Eq. 3).
    /// </summary>
    public const double ChestWedCoefficient = 1140;

    /// <summary>The same for the abdomen and pelvis: 1154, over 245 abdomen/pelvis CTs (Hoerner et al. 2022, Fig. 3B, r 0.964).</summary>
    public const double AbdomenWedCoefficient = 1154;

    /// <summary>
    /// Adipose tissue on CT, HU: −190 to −30, the window Kvist et al. set for segmenting adipose tissue (Am J Clin Nutr 1988;48:1351-1361)
    /// and still the most used one.
    /// </summary>
    public const short FatLowHu = -190, FatHighHu = -30;

    /// <summary>
    /// The air/body boundary of a slice, HU: half way from air (−1000) to fat (about −100), so a voxel half filled with body counts as
    /// body. A choice, not a measurement; the water-equivalent area counts every voxel's own CT number either way.
    /// </summary>
    public const short BodyThresholdHu = -500;

    /// <summary>
    /// Dermis of the trunk, mm: 2.10 (men) and 1.99 (women) on the abdomen by ultrasound, adults 20-85 y (Derraik et al., PLoS ONE
    /// 2014;9:e86637; adults with diabetes). With one voxel of partial volume it is the skin layer a grown body gets on top of the new
    /// fat (the old one goes under it as fat).
    /// </summary>
    public const double DermisMm = 2.1;

    /// <summary>The most fat <see cref="Fit"/> adds round the torso, mm (a WED of about 550 mm on an average-sized source).</summary>
    public const double MaxGrowMm = 150;

    /// <summary>The least <see cref="Fit"/> scales a body down to (0.6: a 300 mm WED source to 180 mm, below a 40 kg adult's).</summary>
    public const double MinScale = 0.6;

    /// <summary>
    /// Above the lung apices the fat layer fades out over this length, mm, so the neck is not stepped and the head keeps its own size
    /// (a choice: subcutaneous fat of the neck is not part of the WED fits, and scalp fat hardly follows body weight).
    /// </summary>
    public const double NeckFadeMm = 50;

    /// <summary>Every <see cref="SolveSliceStep"/>-th slice of the region is used to find the layer (the mean over all changes by well under 1 mm).</summary>
    public const int SolveSliceStep = 4;

    /// <summary>The patient's water-equivalent diameter for <paramref name="region"/>, mm: C·√(W/H) (Hoerner et al. 2022, Eq. 3, Fig. 3).</summary>
    public static double TargetWedMm(BodySizeRegion region, double weightKg, double heightCm)
    {
        if (!(weightKg > 0)) throw new ArgumentOutOfRangeException(nameof(weightKg), "The weight must be positive.");
        if (!(heightCm > 0)) throw new ArgumentOutOfRangeException(nameof(heightCm), "The height must be positive.");
        double c = region == BodySizeRegion.Chest ? ChestWedCoefficient : AbdomenWedCoefficient;
        return c * Math.Sqrt(weightKg / (heightCm * 10));
    }

    /// <summary>
    /// The water-equivalent diameter of slice <paramref name="k"/>, mm (AAPM Report 220, Eq. 2-3): A_w = Σ (HU/1000 + 1)·pixel area over
    /// the body (inside the outline at <see cref="BodyThresholdHu"/>, lungs included), WED = 2√(A_w/π).
    /// </summary>
    public static double SliceWedMm(CtVoxelVolume body, int k)
    {
        ArgumentNullException.ThrowIfNull(body);
        var slice = new short[body.Nx * body.Ny];
        Array.Copy(body.Hu, (long)k * slice.Length, slice, 0, slice.Length);
        bool[] outside = Outside(slice, body.Nx, body.Ny);
        double sum = 0;
        for (int p = 0; p < slice.Length; p++)
            if (!outside[p]) sum += Math.Max(0, slice[p] / 1000.0 + 1);
        return Wed(sum * body.DxMm * body.DyMm);
    }

    /// <summary>The slices (inclusive, body grid) of <paramref name="region"/>, from the labels; null when the labels lack its classes.</summary>
    public static (int First, int Last)? RegionSlices(CtVoxelVolume body, BodyLabels labels, BodySizeRegion region)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(labels);
        var (lungLo, lungHi) = LabelSlices(body, labels, labels.IdsStartingWith("lung_"));
        if (region == BodySizeRegion.Chest) return lungLo < 0 ? null : (lungLo, lungHi);
        var (hipLo, _) = LabelSlices(body, labels, labels.IdsStartingWith("hip_"));
        if (hipLo < 0) return null;
        int top = lungLo < 0 ? body.Nz - 1 : lungLo - 1;
        return top < hipLo ? null : (hipLo, top);
    }

    /// <summary>The mean water-equivalent diameter over <paramref name="region"/>, mm.</summary>
    public static double MeanWedMm(CtVoxelVolume body, BodyLabels labels, BodySizeRegion region)
    {
        var range = RegionSlices(body, labels, region) ?? throw new ArgumentException($"The labels hold no {region}.", nameof(labels));
        var w = new double[range.Last - range.First + 1];
        Parallel.For(0, w.Length, s => w[s] = SliceWedMm(body, range.First + s));
        return w.Average();
    }

    /// <summary>
    /// <paramref name="body"/> sized to a patient of <paramref name="weightKg"/> and <paramref name="heightCm"/>, so that the mean WED over
    /// every <see cref="SolveSliceStep"/>-th slice of <paramref name="region"/> is <see cref="TargetWedMm"/>.
    /// Heavier than the source: one fat layer thickness for every slice below the lung apices (torso, pelvis, legs and the arms with them), fading over
    /// <see cref="NeckFadeMm"/> above them); the layer takes the body's own subcutaneous fat CT numbers (its texture too) under a skin of
    /// <see cref="DermisMm"/> plus a voxel (the body's own skin CT numbers), and the old skin goes under it as fat. The grid grows
    /// (whole voxels of air on each side) when the layer needs room; the labels are moved onto it.
    /// Lighter: the voxel spacing across is scaled (the WED scales with it exactly) about the grid's middle, labels with it; the whole body scales, head and arms too.
    /// </summary>
    public static BodySizeResult Fit(CtVoxelVolume body, BodyLabels labels, BodySizeRegion region, double weightKg, double heightCm)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(labels);
        double target = TargetWedMm(region, weightKg, heightCm);
        var range = RegionSlices(body, labels, region) ?? throw new ArgumentException($"The labels hold no {region}.", nameof(labels));
        int[] solveSlices = Enumerable.Range(0, (range.Last - range.First) / SolveSliceStep + 1).Select(s => range.First + s * SolveSliceStep).ToArray();
        var sourceWeds = new double[solveSlices.Length];
        Parallel.For(0, solveSlices.Length, s => sourceWeds[s] = SliceWedMm(body, solveSlices[s]));
        double source = sourceWeds.Average();

        if (Math.Abs(target - source) < 0.05) return new BodySizeResult(body, labels, target, source, source, 0, 1, false);
        if (target < source) return ScaleDown(body, labels, target, source);

        // Growing: the solve slices with room round them ((target − source)/1.5 + 10 mm is enough: a layer t thick adds at least
        // ~2t·0.9 to the WED of a round body, fat being ~0.9 water, and more to a flat one).
        double hi = Math.Min(MaxGrowMm, (target - source) / 1.5 + 10);
        int pad = (int)Math.Ceiling(hi / Math.Min(body.DxMm, body.DyMm)) + 2;
        var solve = new SliceGeometry[solveSlices.Length];
        Parallel.For(0, solve.Length, s => solve[s] = SliceGeometry.Of(body, solveSlices[s], pad));
        var fat = new List<short>();
        var skin = new List<short>();
        foreach (var g in solve) g.Sample(fat, skin);
        // The new fat and skin draw their CT numbers from the body's own (so they carry its noise and texture), by voxel position.
        short[] fatHu = fat.Count > 0 ? [.. fat] : [-100], skinHu = skin.Count > 0 ? [.. skin] : [(short)0];

        double MeanWed(double t)
        {
            var w = new double[solve.Length];
            Parallel.For(0, solve.Length, s => w[s] = Wed(solve[s].Grow(t, fatHu, skinHu, solveSlices[s]).WaterAreaMm2));
            return w.Average();
        }

        double lo = 0, t, atHi = MeanWed(hi);
        bool capped = false;
        if (atHi <= target) { t = hi; capped = atHi < target - 0.5; }
        else
        {
            for (int it = 0; it < 30 && hi - lo > 0.05; it++)
            {
                double mid = (lo + hi) / 2;
                if (MeanWed(mid) < target) lo = mid; else hi = mid;
            }
            t = (lo + hi) / 2;
        }

        // Room for the layer: whole voxels of air on each side where the grown torso would reach the grid's edge.
        int padX = 0, padY = 0;
        {
            var (mx, my) = BodyMargins(body);
            padX = Math.Max(0, (int)Math.Ceiling(t / body.DxMm) + 2 - mx);
            padY = Math.Max(0, (int)Math.Ceiling(t / body.DyMm) + 2 - my);
        }
        int nx = body.Nx + 2 * padX, ny = body.Ny + 2 * padY, nz = body.Nz;
        var hu = new short[(long)nx * ny * nz];
        var (_, apex) = LabelSlices(body, labels, labels.IdsStartingWith("lung_"));
        double zApex = apex < 0 ? double.PositiveInfinity : apex * body.DzMm;
        Parallel.For(0, nz, k =>
        {
            double above = k * body.DzMm - zApex, layer = above <= 0 ? t : t * Math.Max(0, 1 - above / NeckFadeMm);
            long at = (long)k * nx * ny;
            if (layer < 1e-6)
            {
                for (int j = 0; j < ny; j++)
                {
                    int sj = j - padY;
                    Span<short> row = hu.AsSpan().Slice((int)(at + (long)j * nx), nx);
                    if (sj < 0 || sj >= body.Ny) { row.Fill(CtVoxelVolume.AirHu); continue; }
                    row[..padX].Fill(CtVoxelVolume.AirHu);
                    row[(padX + body.Nx)..].Fill(CtVoxelVolume.AirHu);
                    body.Hu.AsSpan().Slice((int)(((long)k * body.Ny + sj) * body.Nx), body.Nx).CopyTo(row[padX..]);
                }
                return;
            }
            var g = SliceGeometry.Of(body, k, padX, padY);
            g.Grow(layer, fatHu, skinHu, k).Hu.CopyTo(hu.AsSpan().Slice((int)at, nx * ny));
        });
        var origin = new Vec3(body.OriginMm.X - padX * body.DxMm, body.OriginMm.Y - padY * body.DyMm, body.OriginMm.Z);
        var sized = new CtVoxelVolume(body.Key, body.Version, nx, ny, nz, body.DxMm, body.DyMm, body.DzMm, origin, body.SourceKv, hu);
        BodyLabels sizedLabels = padX == 0 && padY == 0 ? labels : Pad(labels, body, padX, padY, nx, ny);
        var after = new double[solveSlices.Length];
        Parallel.For(0, solveSlices.Length, s => after[s] = SliceWedMm(sized, solveSlices[s]));
        return new BodySizeResult(sized, sizedLabels, target, source, after.Average(), t, 1, capped);
    }

    // Lighter than the source: the spacing across scaled by target/source (A_w scales with its square, so the WED with it), about the
    // middle of the grid; the labels' spacing with it, so they stay on their voxels.
    private static BodySizeResult ScaleDown(CtVoxelVolume body, BodyLabels labels, double target, double source)
    {
        double s = Math.Max(MinScale, target / source);
        double cx = body.OriginMm.X + (body.Nx - 1) * body.DxMm / 2, cy = body.OriginMm.Y + (body.Ny - 1) * body.DyMm / 2;
        var origin = new Vec3(cx - (body.Nx - 1) * body.DxMm * s / 2, cy - (body.Ny - 1) * body.DyMm * s / 2, body.OriginMm.Z);
        var scaled = new CtVoxelVolume(body.Key, body.Version, body.Nx, body.Ny, body.Nz, body.DxMm * s, body.DyMm * s, body.DzMm, origin,
            body.SourceKv, body.Hu);
        var scaledLabels = new BodyLabels(labels.Nx, labels.Ny, labels.Nz, labels.DxMm * s, labels.DyMm * s, labels.DzMm, labels.Ids, labels.Classes);
        return new BodySizeResult(scaled, scaledLabels, target, source, source * s, 0, s, s > target / source + 1e-9);
    }


    private static double Wed(double waterAreaMm2) => 2 * Math.Sqrt(Math.Max(0, waterAreaMm2) / Math.PI);

    // The air round the body: voxels below the threshold reached from the slice's edge (lungs and bowel gas stay inside).
    internal static bool[] Outside(short[] hu, int nx, int ny)
    {
        var outside = new bool[nx * ny];
        var stack = new Stack<int>();
        void Seed(int p) { if (!outside[p] && hu[p] < BodyThresholdHu) { outside[p] = true; stack.Push(p); } }
        for (int i = 0; i < nx; i++) { Seed(i); Seed((ny - 1) * nx + i); }
        for (int j = 0; j < ny; j++) { Seed(j * nx); Seed(j * nx + nx - 1); }
        while (stack.Count > 0)
        {
            int p = stack.Pop(), i = p % nx, j = p / nx;
            if (i > 0) Seed(p - 1);
            if (i < nx - 1) Seed(p + 1);
            if (j > 0) Seed(p - nx);
            if (j < ny - 1) Seed(p + nx);
        }
        return outside;
    }

    // The first and last body slice holding any of the classes, or (−1, −1); a body slice's labels are those BodyLabels.AtBodyVoxel picks.
    private static (int Lo, int Hi) LabelSlices(CtVoxelVolume body, BodyLabels labels, IReadOnlyList<int> ids)
    {
        if (ids.Count == 0) return (-1, -1);
        var want = new bool[256];
        foreach (int id in ids) want[id] = true;
        int plane = labels.Nx * labels.Ny;
        var has = new bool[labels.Nz];
        Parallel.For(0, labels.Nz, c =>
        {
            for (int p = 0; p < plane; p++)
                if (want[labels.Ids[(long)c * plane + p]]) { has[c] = true; break; }
        });
        int lo = -1, hi = -1;
        for (int k = 0; k < body.Nz; k++)
        {
            int c = (int)Math.Round(k * body.DzMm / labels.DzMm);
            if ((uint)c >= (uint)labels.Nz || !has[c]) continue;
            if (lo < 0) lo = k;
            hi = k;
        }
        return (lo, hi);
    }

    // The fewest air voxels between the body (any slice) and the grid's sides, in x and in y.
    private static (int X, int Y) BodyMargins(CtVoxelVolume body)
    {
        int mx = int.MaxValue, my = int.MaxValue;
        object gate = new();
        Parallel.For(0, body.Nz, k =>
        {
            int lx = int.MaxValue, ly = int.MaxValue;
            long b = (long)k * body.Nx * body.Ny;
            for (int j = 0; j < body.Ny; j++)
                for (int i = 0; i < body.Nx; i++)
                    if (body.Hu[b + j * body.Nx + i] >= BodyThresholdHu)
                    {
                        lx = Math.Min(lx, Math.Min(i, body.Nx - 1 - i));
                        ly = Math.Min(ly, Math.Min(j, body.Ny - 1 - j));
                    }
            lock (gate) { mx = Math.Min(mx, lx); my = Math.Min(my, ly); }
        });
        return (mx == int.MaxValue ? body.Nx : mx, my == int.MaxValue ? body.Ny : my);
    }

    // The labels on the padded grid: each label voxel takes the old label nearest its centre. With AtBodyVoxel's own rounding a body voxel can land one label voxel (1.5 mm) off where it was.
    private static BodyLabels Pad(BodyLabels labels, CtVoxelVolume body, int padX, int padY, int nx, int ny)
    {
        int lx = (int)Math.Ceiling(nx * body.DxMm / labels.DxMm), ly = (int)Math.Ceiling(ny * body.DyMm / labels.DyMm), lz = labels.Nz;
        var ids = new byte[(long)lx * ly * lz];
        double sx = padX * body.DxMm / labels.DxMm, sy = padY * body.DyMm / labels.DyMm;
        Parallel.For(0, lz, c =>
        {
            for (int b = 0; b < ly; b++)
            {
                int ob = (int)Math.Round(b - sy);
                for (int a = 0; a < lx; a++)
                    ids[((long)c * ly + b) * lx + a] = labels.At((int)Math.Round(a - sx), ob, c);
            }
        });
        return new BodyLabels(lx, ly, lz, labels.DxMm, labels.DyMm, labels.DzMm, ids, labels.Classes);
    }

    /// <summary>One slice with its outline and each voxel's distance to it: outside voxels how far from the body, body voxels how deep.</summary>
    private sealed class SliceGeometry
    {
        private SliceGeometry(short[] hu, int nx, int ny, double dx, double dy)
        {
            Hu = hu; Nx = nx; Ny = ny; Dx = dx; Dy = dy;
            Ring = Math.Max(dx, dy) * 1.01;
            Skin = DermisMm + Ring;
            Outside = VoxelBodySize.Outside(hu, nx, ny);
            var inBody = new bool[hu.Length];
            for (int p = 0; p < hu.Length; p++) inBody[p] = !Outside[p];
            Distance = DistanceTo(inBody, nx, ny, dx, dy); // outside voxels: to the nearest body voxel
            Depth = DistanceTo(Outside, nx, ny, dx, dy);   // body voxels: to the nearest outside voxel
        }

        /// <summary>Slice <paramref name="k"/> of <paramref name="body"/> with <paramref name="pad"/> voxels of air added on every side.</summary>
        public static SliceGeometry Of(CtVoxelVolume body, int k, int pad) => Of(body, k, pad, pad);

        /// <summary>Slice <paramref name="k"/> with <paramref name="padX"/> and <paramref name="padY"/> voxels of air added each side.</summary>
        public static SliceGeometry Of(CtVoxelVolume body, int k, int padX, int padY)
        {
            int nx = body.Nx + 2 * padX, ny = body.Ny + 2 * padY;
            var hu = new short[nx * ny];
            if (padX > 0 || padY > 0) Array.Fill(hu, CtVoxelVolume.AirHu);
            for (int j = 0; j < body.Ny; j++)
                Array.Copy(body.Hu, ((long)k * body.Ny + j) * body.Nx, hu, (j + padY) * nx + padX, body.Nx);
            return new SliceGeometry(hu, nx, ny, body.DxMm, body.DyMm);
        }

        public short[] Hu { get; }
        public int Nx { get; }
        public int Ny { get; }
        public double Dx { get; }
        public double Dy { get; }
        public double Ring { get; }

        /// <summary>The skin layer's depth on this grid: <see cref="DermisMm"/> plus one voxel of partial volume, mm.</summary>
        public double Skin { get; }

        public bool[] Outside { get; }
        public float[] Distance { get; }
        public float[] Depth { get; }

        private bool IsFat(int p) => Hu[p] >= FatLowHu && Hu[p] <= FatHighHu;

        /// <summary>
        /// Adds this slice's skin CT numbers (non-fat voxels within the skin's depth, its partial-volume edge included) and
        /// subcutaneous fat CT numbers (fat-window voxels from under the skin to 20 mm deeper) to the lists.
        /// </summary>
        public void Sample(List<short> fat, List<short> skin)
        {
            for (int p = 0; p < Hu.Length; p++)
            {
                if (Outside[p]) continue;
                if (Depth[p] <= Skin && !IsFat(p)) skin.Add(Hu[p]);
                else if (Depth[p] > Skin + Ring && Depth[p] <= Skin + 20 && IsFat(p)) fat.Add(Hu[p]);
            }
        }

        /// <summary>
        /// The slice with a fat layer <paramref name="t"/> mm thick round it under a new skin (the old skin, non-fat voxels within the
        /// skin's depth, or the outer t of it when t is thinner, turned to fat), and its water-equivalent area (AAPM Report 220), mm². New fat and skin voxels take CT numbers
        /// from <paramref name="fat"/> and <paramref name="skin"/>, picked by a hash of the voxel's position (slice <paramref name="k"/>).
        /// </summary>
        public (short[] Hu, double WaterAreaMm2) Grow(double t, short[] fat, short[] skin, int k)
        {
            short Pick(short[] from, int p)
            {
                ulong h = (ulong)(uint)p * 0x9E3779B97F4A7C15UL ^ (ulong)(uint)k * 0xC2B2AE3D27D4EB4FUL;
                h ^= h >> 29; h *= 0xBF58476D1CE4E5B9UL; h ^= h >> 32;
                return from[(int)(h % (ulong)from.Length)];
            }
            var hu = (short[])Hu.Clone();
            double sum = 0;
            for (int p = 0; p < hu.Length; p++)
            {
                if (Outside[p])
                {
                    if (Distance[p] > t) continue;
                    hu[p] = Distance[p] > t - Skin ? Pick(skin, p) : Pick(fat, p);
                }
                else if (Depth[p] <= Math.Min(t, Skin) && !IsFat(p)) hu[p] = Pick(fat, p); // the skin moves out by t (continuous in t)
                sum += Math.Max(0, hu[p] / 1000.0 + 1);
            }
            return (hu, sum * Dx * Dy);
        }

        // Exact Euclidean distance (mm) from each voxel to the nearest voxel where target is true (0 there; +∞ when there is none):
        // Felzenszwalb & Huttenlocher's separable transform (Theory of Computing 2012;8:415-428), rows then columns, with the spacing.
        private static float[] DistanceTo(bool[] target, int nx, int ny, double dx, double dy)
        {
            const double inf = 1e20;
            int m = Math.Max(nx, ny);
            var g = new double[nx * ny];
            var f = new double[m];
            var d = new double[m];
            var v = new int[m];
            var z = new double[m + 1];
            for (int j = 0; j < ny; j++)
            {
                for (int i = 0; i < nx; i++) f[i] = target[j * nx + i] ? 0 : inf;
                Transform1D(f, nx, dx, d, v, z);
                for (int i = 0; i < nx; i++) g[j * nx + i] = d[i];
            }
            var distance = new float[nx * ny];
            for (int i = 0; i < nx; i++)
            {
                for (int j = 0; j < ny; j++) f[j] = g[j * nx + i];
                Transform1D(f, ny, dy, d, v, z);
                for (int j = 0; j < ny; j++) distance[j * nx + i] = d[j] >= inf ? float.PositiveInfinity : (float)Math.Sqrt(d[j]);
            }
            return distance;
        }

        // 1-D squared distance transform of f (squared mm) along a line of n samples spaced s mm: d[q] = min_p f[p] + ((q − p)·s)².
        private static void Transform1D(double[] f, int n, double s, double[] d, int[] v, double[] z)
        {
            double s2 = s * s;
            int k = -1;
            for (int q = 0; q < n; q++)
            {
                if (f[q] >= 1e20) continue;
                if (k < 0) { k = 0; v[0] = q; z[0] = double.NegativeInfinity; z[1] = double.PositiveInfinity; continue; }
                double x = Intersect(f, s2, v[k], q);
                while (k > 0 && x <= z[k])
                {
                    k--;
                    x = Intersect(f, s2, v[k], q);
                }
                if (x <= z[k]) { v[0] = q; z[0] = double.NegativeInfinity; z[1] = double.PositiveInfinity; continue; }
                k++;
                v[k] = q;
                z[k] = x;
                z[k + 1] = double.PositiveInfinity;
            }
            if (k < 0)
            {
                Array.Fill(d, 1e20, 0, n);
                return;
            }
            int m = 0;
            for (int q = 0; q < n; q++)
            {
                while (z[m + 1] < q) m++;
                double r = (q - v[m]) * s;
                d[q] = r * r + f[v[m]];
            }
        }

        // Where the parabolas from samples p and q (p < q) cross, in sample units.
        private static double Intersect(double[] f, double s2, int p, int q) =>
            ((f[q] + s2 * q * q) - (f[p] + s2 * p * p)) / (2 * s2 * (q - p));
    }
}
