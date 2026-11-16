namespace Olympus.Simulation.Physics.Ct;

/// <summary>
/// The fit forms of <see cref="IrStrengthGroup"/>. The calibration grid showed (step 5.9c) that κ·Ni (the image loops' total step) is
/// smooth in ρ50 × pixel where κ alone jumps with the image-loop rule's whole-number Ni, and that at equal ρ50 × pixel fine pixels with
/// sharp kernels need a few per cent more than coarse pixels with soft kernels; so ln(κ·Ni) is fitted over u = ln(x / <see cref="ReferenceX"/>),
/// x = ρ50 × pixel (cycles/mm × mm), and v = ln(pixel / <see cref="ReferencePixelMm"/>), with one offset per extra shape of a group.
/// </summary>
public static class IrStrengthFit
{
    /// <summary>The reference ρ50 × pixel (the image-loop rule's knee, <see cref="SiemensStyleIr.ReferenceRho50TimesPixel"/>).</summary>
    public const double ReferenceX = SiemensStyleIr.ReferenceRho50TimesPixel;

    /// <summary>The reference pixel size (mm): the geometric middle of the calibration grid's 0.4–1.0 mm, rounded.</summary>
    public const double ReferencePixelMm = 0.7;

    /// <summary>
    /// ln(κ·Ni) = c0 + c1·u + c2·u² + c3·u³ + c4·v + c5·u·v + c6·u²·v + c7·v² (+ one offset per shape after a group's first): the form
    /// with the smallest leave-one-out error on the grid that kept every group's fitted κ rising with strength.
    /// </summary>
    public const string CubicInXQuadraticInPixel = "ln-kappa-ni-cubic-x-pixel@1";

    /// <summary>Basis functions of <see cref="CubicInXQuadraticInPixel"/> before the shape offsets.</summary>
    private const int CubicBase = 8;

    /// <summary>
    /// ln(κ·Ni) = c0 + c1·u + c2·u² + c3·v + c4·u·v + c5·v² (+ one offset per shape after a group's first). With the pixel limit at ρ50 ×
    /// pixel 0.3 (5.9b follow-up) the unlimited points span u over 0.12–0.3 with only 12–14 points per group, and the cubic overfitted
    /// (leave-one-out 0.017–0.035 in noise ratio against 0.006–0.032 for this form, SAFIRE-style).
    /// </summary>
    public const string QuadraticInXAndPixel = "ln-kappa-ni-quadratic-x-pixel@1";

    /// <summary>Basis functions of <see cref="QuadraticInXAndPixel"/> before the shape offsets.</summary>
    private const int QuadraticBase = 6;

    /// <summary>ρ50 × pixel (cycles/mm × mm) of ρ50 in lp/cm and a pixel in mm.</summary>
    public static double Rho50TimesPixel(double rho50LpPerCm, double pixelMm) => rho50LpPerCm / FbpKernel.MmPerCm * pixelMm;

    /// <summary>Number of basis functions of <paramref name="form"/> for a group of <paramref name="shapes"/> shapes; throws <see cref="InvalidDataException"/> for an unknown form.</summary>
    public static int BasisSize(string form, int shapes) => form switch
    {
        CubicInXQuadraticInPixel => CubicBase + Math.Max(0, shapes - 1),
        QuadraticInXAndPixel => QuadraticBase + Math.Max(0, shapes - 1),
        _ => throw new InvalidDataException($"Unknown strength fit form '{form}'."),
    };

    /// <summary>The basis functions of <paramref name="form"/> at ρ50 × pixel <paramref name="x"/>, pixel <paramref name="pixelMm"/>, shape <paramref name="shapeIndex"/> of <paramref name="shapes"/>.</summary>
    public static double[] Basis(string form, double x, double pixelMm, int shapeIndex, int shapes)
    {
        if (!(x > 0) || !(pixelMm > 0)) throw new ArgumentOutOfRangeException(nameof(x), "ρ50 × pixel and the pixel must be positive.");
        if (shapeIndex < 0 || shapeIndex >= shapes) throw new ArgumentOutOfRangeException(nameof(shapeIndex), shapeIndex, "The shape is not in the group.");
        var phi = new double[BasisSize(form, shapes)];
        double u = Math.Log(x / ReferenceX), v = Math.Log(pixelMm / ReferencePixelMm);
        phi[0] = 1.0;
        phi[1] = u;
        phi[2] = u * u;
        if (form == QuadraticInXAndPixel)
        {
            phi[3] = v;
            phi[4] = u * v;
            phi[5] = v * v;
            if (shapeIndex > 0) phi[QuadraticBase + shapeIndex - 1] = 1.0;
            return phi;
        }
        phi[3] = u * u * u;
        phi[4] = v;
        phi[5] = u * v;
        phi[6] = u * u * v;
        phi[7] = v * v;
        if (shapeIndex > 0) phi[CubicBase + shapeIndex - 1] = 1.0;
        return phi;
    }

    /// <summary>Σ c_j φ_j.</summary>
    public static double Dot(IReadOnlyList<double> coefficients, double[] phi)
    {
        ArgumentNullException.ThrowIfNull(coefficients);
        ArgumentNullException.ThrowIfNull(phi);
        if (coefficients.Count != phi.Length) throw new ArgumentException("Coefficient count does not match the fit form.", nameof(coefficients));
        double s = 0.0;
        for (int j = 0; j < phi.Length; j++) s += coefficients[j] * phi[j];
        return s;
    }

    /// <summary>Least-squares coefficients of the values <c>Y</c> over basis rows <c>Phi</c> (the normal equations; rows with a non-finite value are skipped).</summary>
    public static double[] Fit(IReadOnlyList<(double[] Phi, double Y)> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var usable = rows.Where(r => double.IsFinite(r.Y)).ToList();
        if (usable.Count == 0) throw new ArgumentException("The fit needs points.", nameof(rows));
        int n = usable[0].Phi.Length;
        if (usable.Count < n) throw new ArgumentException($"The fit needs at least {n} points; {usable.Count} given.", nameof(rows));
        var a = new double[n, n];
        var b = new double[n];
        foreach ((double[] phi, double y) in usable)
            for (int i = 0; i < n; i++)
            {
                b[i] += phi[i] * y;
                for (int j = 0; j < n; j++) a[i, j] += phi[i] * phi[j];
            }
        return Solve(a, b);
    }

    /// <summary>Gaussian elimination with partial pivoting (n ≤ a dozen).</summary>
    private static double[] Solve(double[,] a, double[] b)
    {
        int n = b.Length;
        for (int col = 0; col < n; col++)
        {
            int pivot = col;
            for (int r = col + 1; r < n; r++) if (Math.Abs(a[r, col]) > Math.Abs(a[pivot, col])) pivot = r;
            if (!(Math.Abs(a[pivot, col]) > SingularPivot)) throw new ArgumentException("The fit's points do not determine every coefficient (singular system).");
            if (pivot != col)
            {
                for (int c = 0; c < n; c++) (a[col, c], a[pivot, c]) = (a[pivot, c], a[col, c]);
                (b[col], b[pivot]) = (b[pivot], b[col]);
            }
            for (int r = col + 1; r < n; r++)
            {
                double f = a[r, col] / a[col, col];
                for (int c = col; c < n; c++) a[r, c] -= f * a[col, c];
                b[r] -= f * b[col];
            }
        }
        var x = new double[n];
        for (int r = n - 1; r >= 0; r--)
        {
            double s = b[r];
            for (int c = r + 1; c < n; c++) s -= a[r, c] * x[c];
            x[r] = s / a[r, r];
        }
        return x;
    }

    /// <summary>A pivot at or below this is taken as singular (the normal equations' entries are of order 1–100).</summary>
    private const double SingularPivot = 1e-12;
}
