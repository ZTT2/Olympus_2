using Olympus.Simulation.Physics.Ct.ReconKernels;

namespace Olympus.Simulation.Physics.Ct;

/// <summary>
/// The ADMIRE-style engine's internal grid (plan step 5.9e2, addendum §2.5 "Field of view"): the raw-data loop compares the data with the
/// projection of the image, so the image must hold the whole object; a field smaller than the object (a 350 mm body in a 250 mm field)
/// would leave the outside's line integrals in every residual. The support grid has the field's pixels (same size, same lattice, same
/// centre) and enough of them to cover the object's support (every ray whose line integral exceeds
/// <see cref="SiemensStyleIr.ObjectLineIntegral"/>, plus <see cref="MarginMm"/>); the result is cropped back to the field. Distances in mm.
/// </summary>
public static class SupportGrid
{
    /// <summary>Margin added to the support radius (a few pixels of the coarsest grid, so the object's edge blur stays inside).</summary>
    public const double MarginMm = 4.0;

    /// <summary>The support's radius about the isocentre: the largest |s| of a ray of <paramref name="data"/> whose line integral exceeds the object threshold.</summary>
    public static double SupportRadiusMm(ParallelSinogram data)
    {
        ArgumentNullException.ThrowIfNull(data);
        double largest = 0.0;
        for (int row = 0; row < data.RowZMm.Count; row++)
            for (int v = 0; v < data.Views; v++)
                for (int b = 0; b < data.Bins; b++)
                    if (data[row, v, b] > SiemensStyleIr.ObjectLineIntegral) largest = Math.Max(largest, Math.Abs(data.FirstBinMm + b * data.BinSpacingMm));
        return largest;
    }

    /// <summary>
    /// The grid the engine reconstructs on for <paramref name="field"/>: the field itself when it covers the support disc (radius
    /// <see cref="SupportRadiusMm"/> + <see cref="MarginMm"/> about the isocentre), else the field's lattice grown symmetrically (the same
    /// matrix parity, so pixel centres coincide) until it does.
    /// </summary>
    public static ReconstructionGrid For(ParallelSinogram data, ReconstructionGrid field)
    {
        ArgumentNullException.ThrowIfNull(field);
        double reach = SupportRadiusMm(data) + MarginMm + Math.Max(Math.Abs(field.CentreXMm), Math.Abs(field.CentreYMm));
        int needed = (int)Math.Ceiling(2.0 * reach / field.PixelSpacingMm);
        if (needed <= field.Matrix) return field;
        if ((needed - field.Matrix) % 2 != 0) needed++;
        return field with { Matrix = needed };
    }

    /// <summary>The <paramref name="field"/> part of <paramref name="image"/> (<paramref name="slices"/> slices on <paramref name="support"/>, from <see cref="For"/>).</summary>
    public static float[] Crop(float[] image, ReconstructionGrid support, ReconstructionGrid field, int slices)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(support);
        ArgumentNullException.ThrowIfNull(field);
        int big = support.Matrix, m = field.Matrix, offset = (big - m) / 2;
        if (offset < 0 || (big - m) % 2 != 0 || support.PixelSpacingMm != field.PixelSpacingMm || support.CentreXMm != field.CentreXMm || support.CentreYMm != field.CentreYMm)
            throw new ArgumentException("The support grid must be the field's lattice grown symmetrically.", nameof(support));
        if (image.Length != (long)slices * big * big) throw new ArgumentException("The image must hold the support grid's slices.", nameof(image));
        var cropped = new float[(long)slices * m * m];
        for (int s = 0; s < slices; s++)
            for (int row = 0; row < m; row++)
                Array.Copy(image, ((long)s * big + row + offset) * big + offset, cropped, ((long)s * m + row) * m, m);
        return cropped;
    }

    /// <summary>
    /// The ADMIRE-style profile from fan data (plan steps 5.9e, 5.9e2): <paramref name="fanSubSlices"/> holds the sub-slices as rows (counts
    /// at the sub-slice thickness in <paramref name="fanVariance"/>, every processing step folded in). Output slice by output slice (5B
    /// review finding 1: no coupling between slices, and memory for one slice's stack at a time): rebins that slice's sub-slices, builds
    /// their count weights (their own median) and noise map on that slice's support grid of <paramref name="field"/>, reconstructs there and
    /// crops to the field (1/mm, one slice per <paramref name="subSlicesPerSlice"/> sub-slices).
    /// </summary>
    public static float[] ReconstructAdmireMu(Sinogram fanSubSlices, FanBeamGeometry geometry, Sinogram fanVariance, ReconstructionGrid field,
        KernelCalibration kernel, SiemensStyleIrSettings settings, int subSlicesPerSlice, IrStrengthTable? table = null, int maxThreads = 0,
        IProgress<double>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(fanSubSlices);
        ArgumentNullException.ThrowIfNull(fanVariance);
        ArgumentNullException.ThrowIfNull(field);
        ArgumentNullException.ThrowIfNull(kernel);
        int rows = fanSubSlices.RowZMm.Count;
        if (subSlicesPerSlice < 1 || rows % subSlicesPerSlice != 0)
            throw new ArgumentOutOfRangeException(nameof(subSlicesPerSlice), subSlicesPerSlice, $"The {rows} sub-slices must split into whole slices.");
        if (fanVariance.Values.Length != fanSubSlices.Values.Length) throw new ArgumentException("Data and variance must have the same layout.", nameof(fanVariance));
        IKernelWindow engineKernel = SiemensStyleIr.EngineKernel(kernel, field.PixelSpacingMm);
        return PerSlice(rows / subSlicesPerSlice, field, progress, (k, inner) =>
        {
            Sinogram fan = fanSubSlices.Rows(k * subSlicesPerSlice, subSlicesPerSlice), fanVar = fanVariance.Rows(k * subSlicesPerSlice, subSlicesPerSlice);
            ParallelSinogram data = FanToParallelRebinning.Rebin(fan, geometry, maxThreads, cancellationToken);
            ReconstructionGrid support = For(data, field);
            float[] variance = SliceNoiseVariance(fanVar, geometry, engineKernel, support, subSlicesPerSlice, maxThreads, cancellationToken);
            float[] weights = SiemensStyleIr.AdmireRayWeights(data, FanToParallelRebinning.Rebin(fanVar, geometry, maxThreads, cancellationToken));
            float[] image = SiemensStyleIr.ReconstructAdmireMu(data, variance, weights, support, kernel, settings, subSlicesPerSlice, table, maxThreads, inner, cancellationToken);
            return ReferenceEquals(support, field) ? image : Crop(image, support, field, 1);
        });
    }

    /// <summary>
    /// The SAFIRE-style profile from fan data on the support grid of <paramref name="field"/> (the raw-data loops project the image, so it
    /// must hold the whole object, as ADMIRE-style's; plan step 5.9b3), with the 4× coarser noise map (5.9i), cropped to the field (1/mm).
    /// Slice by slice, each with its own support grid (5B review finding 1: a slice does not depend on the others in the run).
    /// </summary>
    public static float[] ReconstructSafireMu(Sinogram fan, FanBeamGeometry geometry, Sinogram fanVariance, ReconstructionGrid field, KernelCalibration kernel,
        SiemensStyleIrSettings settings, int maxThreads = 0, IProgress<double>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(fan);
        ArgumentNullException.ThrowIfNull(fanVariance);
        ArgumentNullException.ThrowIfNull(field);
        ArgumentNullException.ThrowIfNull(kernel);
        if (fanVariance.Values.Length != fan.Values.Length) throw new ArgumentException("Data and variance must have the same layout.", nameof(fanVariance));
        IKernelWindow engineKernel = SiemensStyleIr.EngineKernel(kernel, field.PixelSpacingMm);
        return PerSlice(fan.RowZMm.Count, field, progress, (k, inner) =>
        {
            ParallelSinogram data = FanToParallelRebinning.Rebin(fan.Rows(k, 1), geometry, maxThreads, cancellationToken);
            ReconstructionGrid support = For(data, field);
            float[] variance = SiemensStyleIr.NoiseVarianceCoarse(fanVariance.Rows(k, 1), geometry, engineKernel, support, maxThreads, cancellationToken);
            float[] image = SiemensStyleIr.ReconstructMu(data, variance, support, kernel, settings, maxThreads, inner, cancellationToken);
            return ReferenceEquals(support, field) ? image : Crop(image, support, field, 1);
        });
    }

    /// <summary>
    /// Runs <paramref name="reconstructSlice"/> (output slice index, its share of <paramref name="progress"/>) → that slice on
    /// <paramref name="field"/> for each of <paramref name="slices"/> slices and stacks the results.
    /// </summary>
    private static float[] PerSlice(int slices, ReconstructionGrid field, IProgress<double>? progress, Func<int, IProgress<double>?, float[]> reconstructSlice)
    {
        int pixels = field.Matrix * field.Matrix;
        var image = new float[(long)slices * pixels];
        for (int k = 0; k < slices; k++)
        {
            IProgress<double>? inner = progress is null ? null : new ScaledProgress(progress, (double)k / slices, 1.0 / slices);
            Array.Copy(reconstructSlice(k, inner), 0, image, (long)k * pixels, pixels);
        }
        return image;
    }

    /// <summary>
    /// The sub-slices' noise map, once per output slice on the 4× coarser grid (addendum §2.6, gated in 5.9i: the S3 noise ratio moved by
    /// less than 0.0001 and the map took 3.8 s instead of 22.4 s for four sub-slices): each slice's sub-slice ray variances are averaged
    /// into one row, mapped (<see cref="SiemensStyleIr.NoiseVarianceCoarse"/>) and the map is used for every sub-slice of the slice.
    /// </summary>
    internal static float[] SliceNoiseVariance(Sinogram fanVariance, FanBeamGeometry geometry, IKernelWindow kernelA, ReconstructionGrid grid, int subSlicesPerSlice,
        int maxThreads, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(fanVariance);
        ArgumentNullException.ThrowIfNull(grid);
        if (subSlicesPerSlice < 1) throw new ArgumentOutOfRangeException(nameof(subSlicesPerSlice), subSlicesPerSlice, "The sub-slices must split into whole slices.");
        int rowLength = fanVariance.Views * fanVariance.Channels, rows = fanVariance.Values.Length / rowLength, slices = rows / subSlicesPerSlice, pixels = grid.Matrix * grid.Matrix;
        if (rows % subSlicesPerSlice != 0) throw new ArgumentOutOfRangeException(nameof(subSlicesPerSlice), subSlicesPerSlice, "The sub-slices must split into whole slices.");
        var perSlice = new Sinogram(Enumerable.Range(0, slices).Select(s => (double)s).ToArray(), fanVariance.Views, fanVariance.Channels);
        for (int r = 0; r < rows; r++)
            for (int i = 0; i < rowLength; i++) perSlice.Values[(long)(r / subSlicesPerSlice) * rowLength + i] += fanVariance.Values[(long)r * rowLength + i] / subSlicesPerSlice;
        float[] maps = SiemensStyleIr.NoiseVarianceCoarse(perSlice, geometry, kernelA, grid, maxThreads, cancellationToken);
        var variance = new float[(long)rows * pixels];
        for (int r = 0; r < rows; r++) Array.Copy(maps, (long)(r / subSlicesPerSlice) * pixels, variance, (long)r * pixels, pixels);
        return variance;
    }
}
