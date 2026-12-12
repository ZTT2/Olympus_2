using System;

namespace Olympus_2.Models.Training;

/// <summary>The faults a Sim Physics training image can show (glossary: training image).</summary>
public enum ArtifactKind
{
    /// <summary>A clean water phantom slice.</summary>
    None,

    /// <summary>Centre darker than the edge (beam hardening, or a wrong calibration): the CT uniformity fault.</summary>
    Cupping,

    /// <summary>Concentric rings (a bad or miscalibrated detector channel).</summary>
    Ring,

    /// <summary>Straight dark and bright streaks through the centre (a dense object, a tube spit, photon starvation).</summary>
    Streak,

    /// <summary>More noise than the unit should have (low tube output, a wrong mA).</summary>
    Noise,

    /// <summary>Fine parallel lines over the image (a stationary or misaligned anti-scatter grid).</summary>
    GridLines,

    /// <summary>A dead detector line (a flat-panel row that reads nothing).</summary>
    DeadLine,

    /// <summary>Brighter at one side than the other (heel effect, or an off-centre or tilted beam).</summary>
    Gradient,

    /// <summary>Wrong CT number of water (a calibration offset).</summary>
    Offset
}

/// <summary>A grey-scale training image: CT numbers (or detector values) on a square grid, and the window it is shown in.</summary>
public sealed record TrainingImage(int Size, float[] Pixels, double Level, double Width)
{
    public float this[int x, int y] => Pixels[y * Size + x];

    /// <summary>The radius of the phantom disk in pixels (the image has air around it).</summary>
    public double PhantomRadius => Size * 0.42;
}

/// <summary>The mean and standard deviation of the pixels in a circular region of interest.</summary>
public sealed record RoiReading(double Mean, double Sd, int Count);

/// <summary>
/// Procedural training images for Sim Physics (pure, seeded): a water phantom slice with one <see cref="ArtifactKind"/> of a set
/// strength, fast enough to draw on the UI thread (128 × 128 by default). Not the Sim Rad simulation (that traces a phantom through a
/// simulated unit); these show the look of a fault for drills, flashcards and the QC bench, at a known truth.
/// </summary>
public static class TrainingImages
{
    public const int DefaultSize = 128;

    /// <summary>The noise SD (HU) of a clean image.</summary>
    public const double BaseNoise = 4;

    /// <summary>
    /// A phantom slice with <paramref name="kind"/> at <paramref name="strength"/>. Strength is in the fault's own unit: HU of
    /// edge-minus-centre for <see cref="ArtifactKind.Cupping"/> and of the water offset for <see cref="ArtifactKind.Offset"/>, HU of
    /// noise SD for <see cref="ArtifactKind.Noise"/>, HU of amplitude for the others. The same seed gives the same image.
    /// </summary>
    public static TrainingImage Make(ArtifactKind kind, double strength, int seed = 1, int size = DefaultSize)
    {
        var random = new Random(seed);
        var pixels = new float[size * size];
        var c = (size - 1) / 2.0;
        var radius = size * 0.42;
        var noise = kind == ArtifactKind.Noise ? Math.Max(BaseNoise, strength) : BaseNoise;
        for (var y = 0; y < size; y++)
        for (var x = 0; x < size; x++)
        {
            var dx = x - c;
            var dy = y - c;
            var r = Math.Sqrt(dx * dx + dy * dy);
            if (r > radius)
            {
                pixels[y * size + x] = (float)(-1000 + Gaussian(random) * 2);
                continue;
            }

            var u = r / radius; // 0 at the centre, 1 at the edge
            double value = kind switch
            {
                // Edge minus centre = strength: a bowl, −strength at the centre and 0 from 70 % of the radius out (where the
                // uniformity procedure's edge ROIs sit, RoiDrill).
                ArtifactKind.Cupping => -strength * Math.Max(0, 1 - u * u / 0.49),
                ArtifactKind.Ring => RingValue(r, strength),
                ArtifactKind.Streak => StreakValue(dx, dy, strength),
                ArtifactKind.GridLines => (x % 4 < 2 ? 1 : -1) * strength / 2,
                ArtifactKind.DeadLine => Math.Abs(y - Math.Round(c * 0.6)) < 1 ? -strength : 0,
                ArtifactKind.Gradient => strength * dx / radius,
                ArtifactKind.Offset => strength,
                _ => 0
            };
            pixels[y * size + x] = (float)(value + Gaussian(random) * noise);
        }

        return new TrainingImage(size, pixels, 0, 160);
    }

    private static double RingValue(double r, double strength)
    {
        // Three rings at fixed radii, each two pixels wide.
        foreach (var ring in new[] { 12.0, 23.0, 37.0 })
            if (Math.Abs(r - ring) < 1.0) return strength;
        return 0;
    }

    private static double StreakValue(double dx, double dy, double strength)
    {
        // Two thin streaks crossing the centre: dark along one line, bright along the other.
        var a = Math.Abs(dy - 0.3 * dx);
        var b = Math.Abs(dx + 0.25 * dy);
        return a < 1.2 ? -strength : b < 1.2 ? strength * 0.7 : 0;
    }

    private static double Gaussian(Random random)
    {
        var u1 = 1.0 - random.NextDouble();
        var u2 = random.NextDouble();
        return Math.Sqrt(-2 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2);
    }

    /// <summary>A seed that is the same for a text on every run (string hash codes change between runs).</summary>
    public static int SeedOf(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        var seed = 17;
        foreach (var ch in key) seed = unchecked(seed * 31 + ch);
        return (seed & 0x7FFFFFFF) % 100000 + 1;
    }

    /// <summary>The mean and SD of the pixels within <paramref name="radius"/> of (<paramref name="cx"/>, <paramref name="cy"/>), in image pixels.</summary>
    public static RoiReading Measure(TrainingImage image, double cx, double cy, double radius)
    {
        ArgumentNullException.ThrowIfNull(image);
        double sum = 0, sumSq = 0;
        var n = 0;
        var r2 = radius * radius;
        for (var y = (int)Math.Max(0, Math.Floor(cy - radius)); y <= Math.Min(image.Size - 1, Math.Ceiling(cy + radius)); y++)
        for (var x = (int)Math.Max(0, Math.Floor(cx - radius)); x <= Math.Min(image.Size - 1, Math.Ceiling(cx + radius)); x++)
        {
            if ((x - cx) * (x - cx) + (y - cy) * (y - cy) > r2) continue;
            double v = image[x, y];
            sum += v;
            sumSq += v * v;
            n++;
        }

        if (n == 0) return new RoiReading(0, 0, 0);
        var mean = sum / n;
        var sd = n > 1 ? Math.Sqrt(Math.Max(0, (sumSq - n * mean * mean) / (n - 1))) : 0;
        return new RoiReading(mean, sd, n);
    }

    /// <summary>The 8-bit grey of a value in the image's window (black below, white above).</summary>
    public static byte Grey(TrainingImage image, float value)
    {
        ArgumentNullException.ThrowIfNull(image);
        var low = image.Level - image.Width / 2;
        var t = (value - low) / image.Width;
        return (byte)Math.Clamp(Math.Round(t * 255), 0, 255);
    }
}
