namespace Olympus.Simulation.Geometry.Scanner;

/// <summary>A body region along the patient, from the vertex down.</summary>
public enum BodyRegion
{
    Head,
    Neck,
    Chest,
    Abdomen,
    Pelvis,
    Legs,
}

/// <summary>
/// The outline of a patient lying on the table, for positioning (D258): half-width and half-thickness (anterior–posterior) at each
/// distance from the vertex, from a template scaled to the patient's height, build (body mass index) and sex. A drawing and centring
/// aid, not anatomy: the images come from the phantoms. Widths include the arms lying at the sides.
/// </summary>
public sealed class PatientBodyProfile
{
    // Template: distance from the vertex, half-width and half-thickness, all as fractions of height (an adult of BMI 22).
    private static readonly (double D, double W, double T, bool Trunk)[] Template =
    {
        (0.000, 0.020, 0.025, false), (0.030, 0.040, 0.050, false), (0.070, 0.044, 0.056, false), (0.120, 0.036, 0.048, false),
        (0.130, 0.030, 0.034, false), (0.155, 0.034, 0.036, false), (0.170, 0.100, 0.055, true), (0.240, 0.095, 0.068, true),
        (0.330, 0.088, 0.064, true), (0.420, 0.092, 0.066, true), (0.480, 0.096, 0.060, true), (0.550, 0.085, 0.050, true),
        (0.720, 0.065, 0.040, false), (0.950, 0.050, 0.035, false), (1.000, 0.050, 0.030, false),
    };

    /// <summary>
    /// Where each region ends, as a fraction of height from the vertex: chin 0.13, C7 and the lung apices about 0.16, the xiphoid and
    /// lung bases about 0.30, the iliac crest about 0.42, the symphysis about 0.50 (segment proportions of stature after Drillis and
    /// Contini 1966, as tabulated in Winter, Biomechanics and Motor Control of Human Movement, 4th ed., fig. 4.1).
    /// </summary>
    private static readonly (double End, BodyRegion Region)[] Regions =
    {
        (0.13, BodyRegion.Head), (0.16, BodyRegion.Neck), (0.31, BodyRegion.Chest), (0.42, BodyRegion.Abdomen),
        (0.50, BodyRegion.Pelvis), (1.01, BodyRegion.Legs),
    };

    private readonly double _trunkScale;
    private readonly bool _female;

    public PatientBodyProfile(double heightCm, double weightKg, bool female)
    {
        if (!(heightCm > 0) || !(weightKg > 0)) throw new ArgumentOutOfRangeException(nameof(heightCm), "Height and weight must be positive.");
        HeightMm = heightCm * 10;
        WeightKg = weightKg;
        _female = female;
        var bmi = weightKg / Math.Pow(heightCm / 100, 2);
        _trunkScale = Math.Sqrt(Math.Clamp(bmi, 12, 60) / 22);
    }

    public double HeightMm { get; }
    public double WeightKg { get; }

    /// <summary>Half-width and half-thickness (mm) at <paramref name="fromVertexMm"/>; zero off the body.</summary>
    public (double HalfWidthMm, double HalfThicknessMm) At(double fromVertexMm)
    {
        var f = fromVertexMm / HeightMm;
        if (f < 0 || f > 1) return (0, 0);
        var i = 1;
        while (i < Template.Length - 1 && Template[i].D < f) i++;
        var (a, b) = (Template[i - 1], Template[i]);
        var t = b.D > a.D ? (f - a.D) / (b.D - a.D) : 0;
        double W((double D, double W, double T, bool Trunk) p) => p.W * Scale(p);
        double T((double D, double W, double T, bool Trunk) p) => p.T * (p.Trunk ? _trunkScale : 1);
        return ((W(a) + (W(b) - W(a)) * t) * HeightMm, (T(a) + (T(b) - T(a)) * t) * HeightMm);
    }

    private double Scale((double D, double W, double T, bool Trunk) p)
    {
        var s = p.Trunk ? _trunkScale : 1;
        if (!_female) return s;
        if (p.D is >= 0.17 and < 0.25) return s * 0.92;   // narrower shoulders
        if (p.D is >= 0.42 and <= 0.55) return s * 1.06;  // wider hips
        return s;
    }

    /// <summary>The body region at <paramref name="fromVertexMm"/>, or null off the body.</summary>
    public BodyRegion? RegionAt(double fromVertexMm)
    {
        var f = fromVertexMm / HeightMm;
        if (f < 0 || f > 1) return null;
        foreach (var (end, region) in Regions)
            if (f < end) return region;
        return BodyRegion.Legs;
    }

    /// <summary>The distance from the vertex where <paramref name="region"/> is centred, mm.</summary>
    public double CentreOf(BodyRegion region)
    {
        var start = 0.0;
        foreach (var (end, r) in Regions)
        {
            if (r == region) return (start + Math.Min(end, 1)) / 2 * HeightMm;
            start = end;
        }
        return HeightMm / 2;
    }

    /// <summary>The patient as the table sees them at <paramref name="fromVertexMm"/>: centre height above the table, thickness, weight.</summary>
    public CtTablePatient TablePatientAt(double fromVertexMm)
    {
        var (_, half) = At(fromVertexMm);
        return new CtTablePatient(CentreAboveTableMm: half, ThicknessMm: 2 * half, WeightKg: WeightKg);
    }

    /// <summary>The thickest the body gets anywhere, mm (the bore clearance check uses it while any of the body is in the gantry).</summary>
    public double MaxThicknessMm => Enumerable.Range(0, 101).Max(i => At(i / 100.0 * HeightMm).HalfThicknessMm) * 2;
}
