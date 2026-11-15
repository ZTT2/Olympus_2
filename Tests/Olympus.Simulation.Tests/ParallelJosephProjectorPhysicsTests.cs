using System.Globalization;
using Olympus.Simulation.Physics.Ct;
using static Olympus.Simulation.Tests.CtTestHelpers;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Step 5.5 (amended, explicit): <see cref="ParallelJosephProjector"/>, the projector the Siemens-style iterative engine reuses, projects a
/// pixelated disc (each pixel holds μ × the fraction of its area inside the disc, from 16 × 16 sub-samples) to the analytic chord
/// sinogram μ·2√(r² − (s − s_c)²) within 0.5 % on every line at least <see cref="RelativeMarginPixels"/> pixels inside the disc edge, within
/// 0.5 % of the central chord on every line at least <see cref="AbsoluteMarginPixels"/> pixels from the edge, and to exactly 0 on lines more than
/// <see cref="OutsideMarginPixels"/> pixels outside it. Near the edge the pixelation itself (not the projector) dominates: a chord a few pixels long is only resolved
/// to a fraction of a pixel. Report: %TEMP%/olympus-joseph-disc-report.txt.
/// </summary>
public class ParallelJosephProjectorPhysicsTests
{
    private const double MuPerMm = 0.02;
    private const int SubSamples = 16;
    private const double Tolerance = 0.005;
    private const double RelativeMarginPixels = 16.0, AbsoluteMarginPixels = 4.0;
    private const double OutsideMarginPixels = 2.0; // the line interpolates pixels within one pixel of it; edge pixels reach half a diagonal out
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory(Explicit = true)]
    [InlineData(256, 0.5, 7.3, -4.1, 45.0, 180, 400, 0.35, 0.0)]
    [InlineData(256, 0.5, -12.5, 9.1, 38.0, 97, 260, 0.6, 0.37)]
    [InlineData(512, 0.25, 3.1, 2.2, 50.0, 240, 640, 0.25, 0.11)]
    public void Joseph_projection_of_a_pixelated_disc_matches_the_analytic_chord_sinogram(int matrix, double pixelMm, double cx, double cy,
        double radiusMm, int views, int bins, double binMm, double firstAngleRad)
    {
        var grid = new ReconstructionGrid(matrix, pixelMm);
        var disc = new Disc(cx, cy, radiusMm, MuPerMm);
        double[] image = PixelatedDisc(grid, disc);
        var layout = new ParallelSinogram([0.0], views, bins, binMm, firstAngleRad);
        var projector = new ParallelJosephProjector(layout, grid, cancellationToken: Ct);
        double centralChord = MuPerMm * 2.0 * radiusMm;
        double worstRelative = 0.0, worstNearEdge = 0.0, worstOutside = 0.0;
        int relativeLines = 0;
        var row = new double[bins];
        for (int j = 0; j < views; j++)
        {
            projector.ForwardView(image, j, row);
            double theta = layout.AngleRad(j);
            for (int i = 0; i < bins; i++)
            {
                double s = layout.FirstBinMm + i * binMm, analytic = ParallelValue(theta, s, disc), edge = DistanceToEdges(theta, s, disc);
                double error = Math.Abs(row[i] - analytic);
                if (analytic == 0.0)
                {
                    if (edge > OutsideMarginPixels * pixelMm) worstOutside = Math.Max(worstOutside, Math.Abs(row[i]));
                    continue;
                }
                if (edge >= RelativeMarginPixels * pixelMm)
                {
                    worstRelative = Math.Max(worstRelative, error / analytic);
                    relativeLines++;
                }
                if (edge >= AbsoluteMarginPixels * pixelMm) worstNearEdge = Math.Max(worstNearEdge, error / centralChord);
            }
        }
        string line = string.Create(CultureInfo.InvariantCulture,
            $"{matrix}^2 at {pixelMm} mm, disc r {radiusMm} mm at ({cx}, {cy}), {views} views x {bins} bins of {binMm} mm: worst |A x - p|/p {worstRelative:P3} over {relativeLines} lines >= {RelativeMarginPixels} px inside; worst |A x - p|/p_centre {worstNearEdge:P3} >= {AbsoluteMarginPixels} px from the edge; worst outside {worstOutside:E2}");
        File.AppendAllLines(Path.Combine(Path.GetTempPath(), "olympus-joseph-disc-report.txt"), [line]);
        Assert.True(relativeLines > views * 10, line);
        Assert.True(worstRelative <= Tolerance, line);
        Assert.True(worstNearEdge <= Tolerance, line);
        Assert.Equal(0.0, worstOutside);
    }

    /// <summary>μ × the area fraction of each pixel inside <paramref name="disc"/> (sub-sampled only where the edge can cross the pixel).</summary>
    private static double[] PixelatedDisc(ReconstructionGrid grid, Disc disc)
    {
        int m = grid.Matrix;
        double ps = grid.PixelSpacingMm, r2 = disc.RadiusMm * disc.RadiusMm, halfDiagonal = ps / Math.Sqrt(2.0);
        var image = new double[m * m];
        for (int row = 0; row < m; row++)
            for (int col = 0; col < m; col++)
            {
                double dx = grid.X(col) - disc.X, dy = grid.Y(row) - disc.Y, d = Math.Sqrt(dx * dx + dy * dy);
                double fraction;
                if (d <= disc.RadiusMm - halfDiagonal) fraction = 1.0;
                else if (d >= disc.RadiusMm + halfDiagonal) fraction = 0.0;
                else
                {
                    int inside = 0;
                    for (int a = 0; a < SubSamples; a++)
                        for (int b = 0; b < SubSamples; b++)
                        {
                            double x = dx + ((a + 0.5) / SubSamples - 0.5) * ps, y = dy + ((b + 0.5) / SubSamples - 0.5) * ps;
                            if (x * x + y * y < r2) inside++;
                        }
                    fraction = inside / (double)(SubSamples * SubSamples);
                }
                image[row * m + col] = disc.MuPerMm * fraction;
            }
        return image;
    }
}
