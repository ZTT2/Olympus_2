using System.Numerics;

namespace Olympus.Simulation.Physics.Ct;

/// <summary>
/// The water-equivalent diameter of one axial CT image (D_w; AAPM Report 220, 2014, Eq. 2–3), shared by Sim Rad's patient sizing
/// (<c>VoxelBodySize</c>) and the real-image analyses (the CT AEC curve, B4.02). The water-equivalent area is
/// A_w = Σ (CT(x, y)/1000 + 1) · A_pixel over the object, and D_w = 2 √(A_w / π). The object is every pixel not reached from the
/// image's edge through pixels below <see cref="ObjectThresholdHu"/> (so lungs and bowel gas stay inside). With
/// <c>largestObjectOnly</c> only the largest connected part of it counts, which leaves out the table, cables and a pad that does not
/// touch the patient or phantom (AAPM 220 §2.3 asks for the table to be excluded). A negative term (a pixel below −1000 HU) counts 0.
/// </summary>
public static class WaterEquivalentDiameter
{
    /// <summary>The air / object boundary, HU (AAPM 220 uses a threshold between air and soft tissue; −500 HU is half way).</summary>
    public const double ObjectThresholdHu = -500;

    /// <summary>The diameter of a water-equivalent area, mm: 2 √(A / π).</summary>
    public static double FromWaterAreaMm2(double waterAreaMm2) => 2 * Math.Sqrt(Math.Max(0, waterAreaMm2) / Math.PI);

    /// <summary>One image's measurement: the water-equivalent area and diameter, the object's geometric area and whether it touches the image edge.</summary>
    /// <param name="WaterAreaMm2">A_w, mm².</param>
    /// <param name="WedMm">D_w, mm.</param>
    /// <param name="ObjectAreaMm2">The object's area, mm² (its geometric, not water-equivalent, size).</param>
    /// <param name="ObjectPixels">The number of pixels in the object.</param>
    /// <param name="TouchesEdge">The object reaches the image's border: it is cut off by the field of view and D_w is too small (AAPM 220 §2.4).</param>
    public sealed record Measurement(double WaterAreaMm2, double WedMm, double ObjectAreaMm2, int ObjectPixels, bool TouchesEdge);

    /// <summary>D_w of an image of 16-bit CT numbers, mm.</summary>
    public static double OfImage(ReadOnlySpan<short> hu, int columns, int rows, double dxMm, double dyMm, bool largestObjectOnly = false) =>
        Measure(hu, columns, rows, dxMm, dyMm, largestObjectOnly).WedMm;

    /// <summary>D_w of an image of CT numbers, mm.</summary>
    public static double OfImage(ReadOnlySpan<float> hu, int columns, int rows, double dxMm, double dyMm, bool largestObjectOnly = false) =>
        Measure(hu, columns, rows, dxMm, dyMm, largestObjectOnly).WedMm;

    /// <summary>The measurement of an image of CT numbers (row by row, <paramref name="columns"/> wide).</summary>
    public static Measurement Measure<T>(ReadOnlySpan<T> hu, int columns, int rows, double dxMm, double dyMm, bool largestObjectOnly = false)
        where T : unmanaged, INumberBase<T>
    {
        if (columns <= 0 || rows <= 0) throw new ArgumentOutOfRangeException(nameof(columns), "The image needs at least one pixel.");
        if (hu.Length < columns * rows) throw new ArgumentException("The image holds fewer values than its size.", nameof(hu));
        if (!(dxMm > 0) || !(dyMm > 0)) throw new ArgumentOutOfRangeException(nameof(dxMm), "The pixel spacing must be positive.");
        bool[] outside = Outside(hu, columns, rows);
        bool[]? keep = largestObjectOnly ? LargestPart(outside, columns, rows) : null;
        double sum = 0;
        int count = 0;
        bool edge = false;
        for (int p = 0; p < columns * rows; p++)
        {
            if (outside[p] || keep is not null && !keep[p]) continue;
            count++;
            sum += Math.Max(0, double.CreateTruncating(hu[p]) / 1000.0 + 1);
            int i = p % columns, j = p / columns;
            edge |= i == 0 || j == 0 || i == columns - 1 || j == rows - 1;
        }
        double pixel = dxMm * dyMm, area = sum * pixel;
        return new Measurement(area, FromWaterAreaMm2(area), count * pixel, count, edge);
    }

    /// <summary>The air round the object: pixels below <see cref="ObjectThresholdHu"/> reached from the image's edge (4-connected).</summary>
    public static bool[] Outside<T>(ReadOnlySpan<T> hu, int columns, int rows) where T : unmanaged, INumberBase<T>
    {
        var below = new bool[columns * rows];
        for (int p = 0; p < below.Length; p++) below[p] = double.CreateTruncating(hu[p]) < ObjectThresholdHu;
        var outside = new bool[below.Length];
        var stack = new Stack<int>();
        void Seed(int p)
        {
            if (outside[p] || !below[p]) return;
            outside[p] = true;
            stack.Push(p);
        }
        for (int i = 0; i < columns; i++) { Seed(i); Seed((rows - 1) * columns + i); }
        for (int j = 0; j < rows; j++) { Seed(j * columns); Seed(j * columns + columns - 1); }
        while (stack.Count > 0)
        {
            int p = stack.Pop(), i = p % columns, j = p / columns;
            if (i > 0) Seed(p - 1);
            if (i < columns - 1) Seed(p + 1);
            if (j > 0) Seed(p - columns);
            if (j < rows - 1) Seed(p + columns);
        }
        return outside;
    }

    // The largest 4-connected part of the pixels not outside.
    private static bool[] LargestPart(bool[] outside, int columns, int rows)
    {
        var label = new int[outside.Length];
        var stack = new Stack<int>();
        int best = 0, bestSize = 0, next = 0;
        for (int start = 0; start < outside.Length; start++)
        {
            if (outside[start] || label[start] != 0) continue;
            int id = ++next, size = 0;
            label[start] = id;
            stack.Push(start);
            while (stack.Count > 0)
            {
                int p = stack.Pop(), i = p % columns, j = p / columns;
                size++;
                void Visit(int q)
                {
                    if (outside[q] || label[q] != 0) return;
                    label[q] = id;
                    stack.Push(q);
                }
                if (i > 0) Visit(p - 1);
                if (i < columns - 1) Visit(p + 1);
                if (j > 0) Visit(p - columns);
                if (j < rows - 1) Visit(p + columns);
            }
            if (size > bestSize) (best, bestSize) = (id, size);
        }
        var keep = new bool[outside.Length];
        for (int p = 0; p < keep.Length; p++) keep[p] = best != 0 && label[p] == best;
        return keep;
    }
}
