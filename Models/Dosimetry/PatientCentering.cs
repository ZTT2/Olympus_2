using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.Dosimetry;

/// <summary>What the patient centering measurement found on one axial image (numbers only: no pixels are kept).</summary>
/// <param name="VerticalMm">Patient centroid below (+) or above (−) the image centre, mm: positive means too low, towards the table.</param>
/// <param name="LateralMm">Patient centroid to the right (+) or left (−) of the image centre in the image, mm.</param>
/// <param name="ApMm">The patient's front-to-back extent, mm.</param>
/// <param name="LateralExtentMm">The patient's side-to-side extent, mm (the field of view may cut it off: <see cref="LateralClipped"/>).</param>
public sealed record CenteringMeasure(double VerticalMm, double LateralMm, double ApMm, double LateralExtentMm, bool LateralClipped);

/// <summary>
/// Patient centering from one axial CT image (B5.21, pure). The patient is the largest connected region above −300 HU after an
/// opening of 8 mm, which removes the table top and thin supports but not a head holder or a thick cushion (a head scan can read a few mm
/// low). Its centroid is compared with the centre of the image: on a CT image reconstructed about the isocentre (the usual case, a
/// reconstruction centre of 0, 0) the image centre is the isocentre in the plane, so the difference is the off-centre distance. The pixel
/// rows run towards the table in every patient position, so a positive vertical offset is always "too low". A scanner that reconstructs
/// about another centre reads wrong: those series are best switched off for that unit. An image whose patient reaches the top or the bottom
/// of the image is not measured.
/// </summary>
public static class PatientCentering
{
    /// <summary>The patient is above this, HU.</summary>
    public const float ThresholdHu = -300f;

    /// <summary>The opening that removes the table, mm.</summary>
    public const double OpeningMm = 8;

    /// <summary>Work on a grid about this coarse, mm (a 512 matrix is reduced to about 2 mm pixels).</summary>
    public const double GridMm = 2;

    /// <summary>The measurement of the image (<paramref name="hu"/> row-major, <paramref name="rows"/> × <paramref name="columns"/>); null when no patient is found or it reaches the top or bottom edge.</summary>
    public static CenteringMeasure? Measure(float[] hu, int rows, int columns, double pixelMm)
    {
        if (rows < 16 || columns < 16 || hu.Length != rows * columns || !(pixelMm > 0)) return null;
        var k = Math.Max(1, (int)Math.Round(GridMm / pixelMm));
        int gr = rows / k, gc = columns / k;
        var mask = new bool[gr * gc];
        for (var r = 0; r < gr; r++)
            for (var c = 0; c < gc; c++)
            {
                double sum = 0;
                for (var dr = 0; dr < k; dr++)
                    for (var dc = 0; dc < k; dc++) sum += hu[(r * k + dr) * columns + c * k + dc];
                mask[r * gc + c] = sum / (k * k) > ThresholdHu;
            }

        var radius = Math.Max(1, (int)Math.Round(OpeningMm / (k * pixelMm)));
        var opened = Dilate(Erode(mask, gr, gc, radius), gr, gc, radius);
        var component = LargestComponent(opened, gr, gc);
        if (component.Count < 50) return null;

        double sr = 0, sc = 0;
        int minR = int.MaxValue, maxR = int.MinValue, minC = int.MaxValue, maxC = int.MinValue;
        foreach (var i in component)
        {
            int r = i / gc, c = i % gc;
            sr += r;
            sc += c;
            minR = Math.Min(minR, r);
            maxR = Math.Max(maxR, r);
            minC = Math.Min(minC, c);
            maxC = Math.Max(maxC, c);
        }

        if (minR == 0 || maxR == gr - 1) return null;
        var step = k * pixelMm;
        // Pixel centres of the reduced grid sit at (index + 0.5) × k − 0.5 full-size pixels; the image centre is (n − 1) ÷ 2.
        double RowCentre(double index) => (index + 0.5) * k - 0.5;
        var vertical = (RowCentre(sr / component.Count) - (rows - 1) / 2.0) * pixelMm;
        var lateral = (RowCentre(sc / component.Count) - (columns - 1) / 2.0) * pixelMm;
        return new CenteringMeasure(vertical, lateral, (maxR - minR + 1) * step, (maxC - minC + 1) * step, minC == 0 || maxC == gc - 1);
    }

    /// <summary>The median of the measures' numbers: a series is measured on a few slices and the middle value kept; null for none.</summary>
    public static CenteringMeasure? Median(IReadOnlyList<CenteringMeasure> measures)
    {
        if (measures.Count == 0) return null;
        double M(Func<CenteringMeasure, double> pick) => DoseMonitoringStats.Percentile(measures.Select(pick).ToList(), 50)!.Value;
        return new CenteringMeasure(M(m => m.VerticalMm), M(m => m.LateralMm), M(m => m.ApMm), M(m => m.LateralExtentMm), measures.Count(m => m.LateralClipped) * 2 > measures.Count);
    }

    private static bool[] Erode(bool[] m, int rows, int cols, int radius) => Filter(m, rows, cols, radius, all: true);

    private static bool[] Dilate(bool[] m, int rows, int cols, int radius) => Filter(m, rows, cols, radius, all: false);

    // A square structuring element in two passes: a pixel is kept when every (erosion) or any (dilation) pixel within the radius is set;
    // outside the image counts as not set.
    private static bool[] Filter(bool[] m, int rows, int cols, int radius, bool all)
    {
        var pass1 = new bool[m.Length];
        for (var r = 0; r < rows; r++)
            for (var c = 0; c < cols; c++)
            {
                bool any = false, every = true;
                for (var d = -radius; d <= radius; d++)
                {
                    var cc = c + d;
                    var v = cc >= 0 && cc < cols && m[r * cols + cc];
                    any |= v;
                    every &= v;
                }

                pass1[r * cols + c] = all ? every : any;
            }

        var result = new bool[m.Length];
        for (var r = 0; r < rows; r++)
            for (var c = 0; c < cols; c++)
            {
                bool any = false, every = true;
                for (var d = -radius; d <= radius; d++)
                {
                    var rr = r + d;
                    var v = rr >= 0 && rr < rows && pass1[rr * cols + c];
                    any |= v;
                    every &= v;
                }

                result[r * cols + c] = all ? every : any;
            }

        return result;
    }

    private static List<int> LargestComponent(bool[] m, int rows, int cols)
    {
        var seen = new bool[m.Length];
        List<int> best = [];
        var stack = new Stack<int>();
        for (var start = 0; start < m.Length; start++)
        {
            if (!m[start] || seen[start]) continue;
            var found = new List<int>();
            stack.Push(start);
            seen[start] = true;
            while (stack.Count > 0)
            {
                var i = stack.Pop();
                found.Add(i);
                int r = i / cols, c = i % cols;
                void Visit(int rr, int cc)
                {
                    if (rr < 0 || rr >= rows || cc < 0 || cc >= cols) return;
                    var j = rr * cols + cc;
                    if (!m[j] || seen[j]) return;
                    seen[j] = true;
                    stack.Push(j);
                }

                Visit(r - 1, c);
                Visit(r + 1, c);
                Visit(r, c - 1);
                Visit(r, c + 1);
            }

            if (found.Count > best.Count) best = found;
        }

        return best;
    }
}
