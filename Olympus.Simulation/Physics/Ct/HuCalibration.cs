namespace Olympus.Simulation.Physics.Ct;

/// <summary>
/// The CT-number calibration of one reconstruction recipe (same simulated unit, kV, bowtie, kernel and processing): the reconstructed
/// value of water <see cref="WaterPerMm"/> and of air <see cref="AirPerMm"/> (1/mm, relative to the air calibration), measured on a
/// simulated water cylinder. HU = 1000·(v − v_water)/(v_water − v_air), so water reads 0 and air −1000 by construction. For a
/// monoenergetic beam this is 1000·(μ − μ_w)/(μ_w − μ_air), which differs from 1000·(μ − μ_w)/μ_w by the factor μ_w/(μ_w − μ_air)
/// ≈ 1.0012 (about 1 HU at ±1000 HU).
/// </summary>
public sealed record HuCalibration(double WaterPerMm, double AirPerMm)
{
    /// <summary>HU per unit relative attenuation difference.</summary>
    public const double HuScale = 1000.0;

    /// <summary>Radius of the central water ROI of <see cref="Measure"/>, mm.</summary>
    public const double WaterRoiRadiusMm = 40.0;

    /// <summary>Inner and outer radius of the air annulus of <see cref="Measure"/>, mm (outside a 200 mm cylinder, inside a 250 mm field of view).</summary>
    public const double AirRoiInnerMm = 110.0, AirRoiOuterMm = 120.0;

    /// <summary>CT number (HU) of a reconstructed value (1/mm).</summary>
    public double ToHu(double valuePerMm) => HuScale * (valuePerMm - WaterPerMm) / (WaterPerMm - AirPerMm);

    /// <summary>Converts a reconstructed image (1/mm) to HU in place.</summary>
    public void ApplyInPlace(float[] values)
    {
        ArgumentNullException.ThrowIfNull(values);
        for (int i = 0; i < values.Length; i++) values[i] = (float)ToHu(values[i]);
    }

    /// <summary>
    /// Measures the calibration on slice 0 of <paramref name="mu"/> (1/mm on <paramref name="grid"/>), a reconstruction of a centred
    /// water cylinder of 200 mm or more in air: mean in a central disc of <see cref="WaterRoiRadiusMm"/> and in the annulus between
    /// <see cref="AirRoiInnerMm"/> and <see cref="AirRoiOuterMm"/> (which must fit in the grid and lie outside the cylinder).
    /// </summary>
    public static HuCalibration Measure(float[] mu, ReconstructionGrid grid)
    {
        ArgumentNullException.ThrowIfNull(mu);
        ArgumentNullException.ThrowIfNull(grid);
        if (grid.FieldOfViewMm / 2.0 < AirRoiOuterMm) throw new ArgumentException($"The grid must reach {AirRoiOuterMm} mm from its centre.", nameof(grid));
        double water = RoiMean(mu, grid, 0.0, WaterRoiRadiusMm), air = RoiMean(mu, grid, AirRoiInnerMm, AirRoiOuterMm);
        if (!(water > air)) throw new InvalidOperationException($"HU calibration: water ({water:G4}/mm) does not exceed air ({air:G4}/mm).");
        return new HuCalibration(water, air);
    }

    /// <summary>Mean of slice 0 over pixels whose centre lies at a radius in [<paramref name="rMin"/>, <paramref name="rMax"/>) mm from the isocentre.</summary>
    public static double RoiMean(float[] values, ReconstructionGrid grid, double rMin, double rMax, double centreXMm = 0.0, double centreYMm = 0.0)
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(grid);
        double sum = 0.0;
        int n = 0;
        for (int row = 0; row < grid.Matrix; row++)
            for (int col = 0; col < grid.Matrix; col++)
            {
                double dx = grid.X(col) - centreXMm, dy = grid.Y(row) - centreYMm, r = Math.Sqrt(dx * dx + dy * dy);
                if (r < rMin || r >= rMax) continue;
                sum += values[row * grid.Matrix + col];
                n++;
            }
        if (n == 0) throw new ArgumentException("The ROI holds no pixel centre.", nameof(rMax));
        return sum / n;
    }
}
