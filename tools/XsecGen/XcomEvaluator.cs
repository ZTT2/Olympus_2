namespace Olympus.Tools.XsecGen;

/// <summary>
/// Evaluates an element's cross sections (barns/atom) at any energy exactly as XCOM 3.1 (XCOM.f) does for "additional energies":
/// scattering by a cubic spline in log-log over the grid without the below-edge entries; photoelectric above the K edge by the same
/// spline over the above-K points only, and below the K edge by log-log linear interpolation in the per-subshell tables. At an edge the
/// tabulated below- and above-edge entries are used directly.
/// </summary>
internal sealed class XcomEvaluator
{
    private readonly XcomElementFile _f;
    private readonly Spline _coherent;
    private readonly Spline _incoherent;
    private readonly Spline _photoAboveK;
    private readonly double[] _edgesAscendingEv;

    public XcomEvaluator(XcomElementFile f)
    {
        _f = f;
        // XCOM.f labels 340-395: drop each below-edge entry (index IDG-1), reverse to descending energy, take logs.
        var belowEdge = new HashSet<int>(f.EdgeIndex.Select(i => i - 2)); // 0-based position of the below-edge entry
        int[] keep = Enumerable.Range(0, f.EnergyEv.Length).Where(i => !belowEdge.Contains(i)).Reverse().ToArray();
        double[] logE = keep.Select(i => Math.Log(f.EnergyEv[i])).ToArray();
        _coherent = new Spline(logE, keep.Select(i => Math.Log(f.Coherent[i])).ToArray());
        _incoherent = new Spline(logE, keep.Select(i => Math.Log(f.Incoherent[i])).ToArray());
        double[] logPhoto = keep.Select(i => Math.Log(f.Photoelectric[i])).ToArray();
        // MAXK = MAXE - IDG(K) + 1: the points from the K edge (above) up to the top of the grid.
        int aboveK = f.EdgeIndex.Length == 0 ? keep.Length : f.EnergyEv.Length - f.EdgeIndex[0] + 1;
        _photoAboveK = new Spline(logE[..aboveK], logPhoto[..aboveK]);
        _edgesAscendingEv = f.EdgeEnergyEv.Reverse().ToArray();
        if (f.SubshellEnergyMeV.Length != f.EdgeIndex.Length)
            throw new InvalidDataException($"Z={f.Z}: {f.SubshellEnergyMeV.Length} subshell tables for {f.EdgeIndex.Length} edges.");
    }

    /// <summary>Coherent scattering cross section, barns/atom, at <paramref name="ev"/>.</summary>
    public double Coherent(double ev) => Math.Exp(_coherent.Evaluate(Math.Log(ev)));

    /// <summary>Incoherent scattering cross section, barns/atom, at <paramref name="ev"/>.</summary>
    public double Incoherent(double ev) => Math.Exp(_incoherent.Evaluate(Math.Log(ev)));

    /// <summary>Photoelectric cross section, barns/atom, off an edge (XCOM.f labels 530-592).</summary>
    public double Photoelectric(double ev)
    {
        if (_edgesAscendingEv.Length == 0 || ev >= _edgesAscendingEv[^1])
            return Math.Exp(_photoAboveK.Evaluate(Math.Log(ev)));
        int seg = 0;
        while (ev >= _edgesAscendingEv[seg]) seg++;
        double[] logE = _f.SubshellEnergyMeV[seg].Select(m => Math.Log(1.0e6) + Math.Log(m)).ToArray();
        double[] logV = _f.SubshellPhotoelectric[seg].Select(v => Math.Log(v)).ToArray();
        return Math.Exp(Blin(Math.Log(ev), logE, logV));
    }

    /// <summary>XCOM.f BLIN: linear interpolation on an ascending or descending grid, extrapolating from the end segments.</summary>
    internal static double Blin(double s, double[] x, double[] y)
    {
        int mu = Spline.Locate(s, x);
        return y[mu] + (s - x[mu]) * (y[mu + 1] - y[mu]) / (x[mu + 1] - x[mu]);
    }

    /// <summary>XCOM.f SCOF/BSPOL: natural cubic spline (second derivative zero at both ends), coefficients per segment.</summary>
    internal sealed class Spline
    {
        private readonly double[] _x, _a, _b, _c, _d;

        public Spline(double[] x, double[] f)
        {
            int n = x.Length;
            if (n < 3 || f.Length != n) throw new ArgumentException("A spline needs at least three points and matching values.");
            _x = x;
            // Port of SCOF with 1-based indexing kept (arrays of length n + 1, index 0 unused) so it can be checked line by line.
            double[] X = new double[n + 1], F = new double[n + 1], A = new double[n + 1], B = new double[n + 1], C = new double[n + 1], D = new double[n + 1];
            for (int i = 0; i < n; i++) { X[i + 1] = x[i]; F[i + 1] = f[i]; }
            int m1 = 2, m2 = n - 1;
            double s = 0.0, r;
            for (int m = 1; m <= m2; m++)
            {
                D[m] = X[m + 1] - X[m];
                r = (F[m + 1] - F[m]) / D[m];
                C[m] = r - s;
                s = r;
            }
            s = 0.0;
            r = 0.0;
            C[1] = 0.0;
            C[n] = 0.0;
            for (int m = m1; m <= m2; m++)
            {
                C[m] += r * C[m - 1];
                B[m] = (X[m - 1] - X[m + 1]) * 2.0 - r * s;
                s = D[m];
                r = s / B[m];
            }
            int mr = m2;
            for (int m = m1; m <= m2; m++)
            {
                C[mr] = (D[mr] * C[mr + 1] - C[mr]) / B[mr];
                mr--;
            }
            for (int m = 1; m <= m2; m++)
            {
                s = D[m];
                r = C[m + 1] - C[m];
                D[m] = r / s;
                C[m] *= 3.0;
                B[m] = (F[m + 1] - F[m]) / s - (C[m] + r) * s;
                A[m] = F[m];
            }
            _a = A[1..n]; _b = B[1..n]; _c = C[1..n]; _d = D[1..n];
        }

        /// <summary>BSPOL: value of the spline at <paramref name="s"/> (extrapolates with the end polynomials).</summary>
        public double Evaluate(double s)
        {
            int mu = Locate(s, _x);
            double q = s - _x[mu];
            return ((_d[mu] * q + _c[mu]) * q + _b[mu]) * q + _a[mu];
        }

        /// <summary>
        /// The 0-based segment index BSPOL/BLIN use for <paramref name="s"/>: the segment [mu, mu+1] containing s, or the first/last
        /// segment when s lies outside the grid. Works for ascending and descending grids.
        /// </summary>
        public static int Locate(double s, double[] x)
        {
            int n = x.Length;
            bool descending = x[0] > x[n - 1];
            double lo = descending ? x[n - 1] : x[0], hi = descending ? x[0] : x[n - 1];
            if (s >= hi) return descending ? 0 : n - 2;
            if (s <= lo) return descending ? n - 2 : 0;
            int a = 0, b = n - 1; // invariant: s lies between x[a] and x[b]
            while (b - a > 1)
            {
                int mid = (a + b) / 2;
                bool beforeMid = descending ? s >= x[mid] : s < x[mid]; // ties resolved as BSPOL does
                if (beforeMid) b = mid; else a = mid;
            }
            return a;
        }
    }
}
