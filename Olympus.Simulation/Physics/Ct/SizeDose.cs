using Olympus.Simulation.Geometry;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Raster;

namespace Olympus.Simulation.Physics.Ct;

/// <summary>Body region of an SSDE: the head conversion (AAPM Report 293) or the body conversions (AAPM Reports 204 and 220).</summary>
public enum SsdeRegion
{
    /// <summary>Torso (AAPM 204 / 220).</summary>
    Body,

    /// <summary>Head (AAPM 293).</summary>
    Head,
}

/// <summary>An SSDE conversion f(Dw) = a·exp(−b·Dw) with Dw in cm (AAPM Report 204 App. Eq. A-1; AAPM Report 293 Eq. 1).</summary>
public sealed record SsdeConversion(string Name, double A, double BPerCm)
{
    /// <summary>
    /// f^B32 for CTDIvol,32: a = 3.704369, b = 0.03671937 /cm, the 120 kV fit behind AAPM 204 Table 1 (AAPM 220 App., coefficient table,
    /// Figure 4; digest B §1). Reproduces AAPM 204 Table 1D within ±0.01.
    /// </summary>
    public static SsdeConversion Body32 { get; } = new("f^B32 (AAPM 204/220, 32 cm)", 3.704369, 0.03671937);

    /// <summary>f^B16 for a body CTDIvol,16: a = 1.874799, b = 0.03871313 /cm (AAPM 220 App., Figure 6; AAPM 204 Table 2).</summary>
    public static SsdeConversion Body16 { get; } = new("f^B16 (AAPM 204/220, 16 cm)", 1.874799, 0.03871313);

    /// <summary>f^H16 for a head CTDIvol,16: a = 1.9852, b = 0.0486 /cm, one fit for all kV, R² 0.83 (AAPM 293 Eq. 1).</summary>
    public static SsdeConversion Head16 { get; } = new("f^H16 (AAPM 293, 16 cm head)", 1.9852, 0.0486);

    /// <summary>The conversion factor at a water-equivalent diameter of <paramref name="dwCm"/> cm.</summary>
    public double Factor(double dwCm)
    {
        if (!(dwCm > 0) || !double.IsFinite(dwCm)) throw new ArgumentOutOfRangeException(nameof(dwCm), dwCm, "Dw must be a positive length (cm).");
        return A * Math.Exp(-BPerCm * dwCm);
    }

    /// <summary>
    /// The conversion that applies to a CTDIvol of <paramref name="phantom"/> in <paramref name="region"/> (AAPM 293 Eq. 2a–c): body with
    /// CTDIvol,32 → f^B32, body with CTDIvol,16 → f^B16, head with CTDIvol,16 → f^H16. A head SSDE from a CTDIvol,32 is not defined.
    /// </summary>
    public static SsdeConversion For(CtdiPhantomSize phantom, SsdeRegion region) => (phantom, region) switch
    {
        (CtdiPhantomSize.Body32, SsdeRegion.Body) => Body32,
        (CtdiPhantomSize.Head16, SsdeRegion.Body) => Body16,
        (CtdiPhantomSize.Head16, SsdeRegion.Head) => Head16,
        _ => throw new ArgumentException("A head SSDE needs a CTDIvol,16 (AAPM Report 293).", nameof(phantom)),
    };
}

/// <summary>
/// Patient-size dose (plan step 5.4b): the water-equivalent diameter Dw and the size-specific dose estimate SSDE = f(Dw) × CTDIvol.
/// Dw from an image follows AAPM Report 220 Eq. 3a/4a: A_w = Σ (CT/1000 + 1)·A_pixel over the pixels at or above a threshold
/// (−900 HU, §2.1: air is ignored), Dw = 2·√(A_w/π). The report asks for the patient table to be removed; the synthetic phantoms have no
/// table, so nothing is removed. SSDE caveats (digest B §1, AAPM 204 §5, AAPM 246 Table 3): ≈ ±20 %, torso fits from 15–30 cm scans,
/// not for stationary scans.
/// </summary>
public static class SizeDose
{
    /// <summary>Pixels below this CT number are air and ignored, HU (AAPM 220 §2.1 example).</summary>
    public const double AirThresholdHu = -900.0;

    /// <summary>HU per unit relative attenuation (Hounsfield scale).</summary>
    private const double HuScale = 1000.0;

    /// <summary>mm per cm.</summary>
    private const double MmPerCm = 10.0;

    /// <summary>Default sampling step of the expected Dw, mm.</summary>
    public const double DefaultSampleStepMm = 0.5;

    /// <summary>Dw (mm) of slice <paramref name="slice"/> of <paramref name="volume"/> (AAPM 220 Eq. 3a, 4a; no table to remove).</summary>
    public static double WaterEquivalentDiameterMm(CtImageVolume volume, int slice, double thresholdHu = AirThresholdHu)
    {
        ArgumentNullException.ThrowIfNull(volume);
        if (slice < 0 || slice >= volume.SliceCount) throw new ArgumentOutOfRangeException(nameof(slice), slice, "No such slice.");
        int n = volume.Columns * volume.Rows;
        return WaterEquivalentDiameterMm(volume.Hu.AsSpan(slice * n, n), volume.PixelSpacingMm, thresholdHu);
    }

    /// <summary>Dw (mm) of one image of CT numbers <paramref name="hu"/> with square pixels of <paramref name="pixelSpacingMm"/>.</summary>
    public static double WaterEquivalentDiameterMm(ReadOnlySpan<float> hu, double pixelSpacingMm, double thresholdHu = AirThresholdHu)
    {
        if (!(pixelSpacingMm > 0)) throw new ArgumentOutOfRangeException(nameof(pixelSpacingMm), pixelSpacingMm, "Pixel spacing must be positive (mm).");
        double sum = 0.0;
        foreach (float v in hu)
            if (v >= thresholdHu) sum += v / HuScale + 1.0;
        double aw = sum * pixelSpacingMm * pixelSpacingMm;
        return 2.0 * Math.Sqrt(aw / Math.PI);
    }

    /// <summary>
    /// The expected Dw (mm) of the synthetic phantom at z = <paramref name="zMm"/>: A_w = Σ (μ̄_m/μ̄_water)·A over the phantom regions on a
    /// grid of <paramref name="stepMm"/>, with μ̄ the effective attenuation under the Phase 3 reference spectrum at <paramref name="kv"/>
    /// (<see cref="CtNumberReference"/>), i.e. the ground-truth CT numbers; materials below <see cref="AirThresholdHu"/> are left out like
    /// the image's air.
    /// </summary>
    public static double ExpectedWaterEquivalentDiameterMm(CompiledPhantom phantom, PhantomMaterialLibrary materials, double zMm, double kv,
        double stepMm = DefaultSampleStepMm)
    {
        ArgumentNullException.ThrowIfNull(phantom);
        ArgumentNullException.ThrowIfNull(materials);
        if (!(stepMm > 0)) throw new ArgumentOutOfRangeException(nameof(stepMm), stepMm, "Step must be positive (mm).");
        var spectrum = CtNumberReference.Spectrum(kv);
        double muWater = CtNumberReference.EffectiveMuPerCm(BuiltInMaterials.Water, spectrum);
        var relative = new double[phantom.Labels.Count];
        for (int l = 1; l < relative.Length; l++)
        {
            PhantomMaterial m = materials.Resolve(phantom.Labels[l].MaterialKey);
            double r = CtNumberReference.EffectiveMuPerCm(m, spectrum) * phantom.Labels[l].DensityScale / muWater;
            relative[l] = (r - 1.0) * HuScale >= AirThresholdHu ? r : 0.0;
        }
        Box3 bounds = Box3.Empty;
        foreach (CompiledRegion r in phantom.ByPriority) bounds = bounds.Union(r.Bounds);
        if (bounds.IsEmpty) return 0.0;
        int nx = (int)Math.Ceiling((bounds.Max.X - bounds.Min.X) / stepMm), ny = (int)Math.Ceiling((bounds.Max.Y - bounds.Min.Y) / stepMm);
        double sum = 0.0;
        for (int j = 0; j < ny; j++)
        {
            double y = bounds.Min.Y + (j + 0.5) * stepMm;
            for (int i = 0; i < nx; i++)
                sum += relative[phantom.LabelAt(new Vec3(bounds.Min.X + (i + 0.5) * stepMm, y, zMm))];
        }
        return 2.0 * Math.Sqrt(sum * stepMm * stepMm / Math.PI);
    }

    /// <summary>SSDE (mGy) = f(Dw) × CTDIvol, with the conversion for the CTDIvol's phantom and <paramref name="region"/>.</summary>
    public static double Ssde(CtdiVolume ctdiVol, double dwMm, SsdeRegion region = SsdeRegion.Body)
    {
        ArgumentNullException.ThrowIfNull(ctdiVol);
        return SsdeConversion.For(ctdiVol.Phantom, region).Factor(dwMm / MmPerCm) * ctdiVol.ValueMGy;
    }
}
