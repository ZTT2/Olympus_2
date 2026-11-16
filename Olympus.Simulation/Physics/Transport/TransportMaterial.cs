using System.Runtime.CompilerServices;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Reference;

namespace Olympus.Simulation.Physics.Transport;

/// <summary>
/// One phantom material prepared for Monte Carlo photon transport: XCOM partial mass attenuation coefficients (cm²/g) on a uniform
/// energy grid, and the bound-electron angular model of the independent-atom approximation: Rayleigh ∝ (1 + cos²θ)·F²(x) and
/// Compton ∝ Klein–Nishina·S(x), with molecular F² = Σ (w_Z/A_Z)·F(x, Z)² and S = Σ (w_Z/A_Z)·S(x, Z) (Hubbell et al. 1975 tables;
/// the free-electron model reads 10–30 % low in the scatter-to-primary checks, so it is not offered). Compton kinematics are those of a
/// free electron at rest (no Doppler broadening); photoelectric absorption ends the photon (no fluorescence is followed).
/// </summary>
public sealed class TransportMaterial
{
    /// <summary>Energy grid step, keV.</summary>
    public const double EnergyStepKeV = 0.25;

    /// <summary>Highest energy on the grid, keV (above the 150 kVp spectra).</summary>
    public const double MaxEnergyKeV = 150.0;

    /// <summary>Energy grid points (0 to <see cref="MaxEnergyKeV"/>); the 0 keV point holds the 1 keV values.</summary>
    public const int EnergyCount = (int)(MaxEnergyKeV / EnergyStepKeV) + 1;

    /// <summary>Momentum-transfer grid step, 1/Å.</summary>
    public const double XStep = 0.002;

    /// <summary>Momentum-transfer grid points: x from 0 to 15 1/Å (backscatter at 150 keV is x = 12.1 1/Å).</summary>
    public const int XCount = 7501;

    /// <summary>Electron rest energy m_e c², keV (CODATA 2018).</summary>
    public const double ElectronRestEnergyKeV = 510.99895;

    /// <summary>Polar-angle steps of the numerical normalisation of the angular distributions.</summary>
    private const int NormalisationSteps = 2000;

    /// <summary>Lowest XCOM energy, keV; grid points below use its values.</summary>
    private const double TableMinKeV = 1.0;

    private readonly double[] _coherent = new double[EnergyCount];
    private readonly double[] _incoherent = new double[EnergyCount];
    private readonly double[] _photoelectric = new double[EnergyCount];
    private readonly double[] _total = new double[EnergyCount];
    private readonly double[] _f2 = new double[XCount];
    private readonly double[] _s = new double[XCount];
    private readonly double[] _f2Cumulative = new double[XCount]; // ∫₀^{x²} F²(√u) du on the x grid
    private readonly double[] _cohNorm = new double[EnergyCount];
    private readonly double[] _incNorm = new double[EnergyCount];
    private readonly double _sMax;

    /// <summary>Prepares <paramref name="material"/> from the shipped cross-section and scattering-factor tables.</summary>
    public TransportMaterial(PhantomMaterial material) : this(material, CrossSectionTables.Load(), ScatteringFactorTables.Load())
    {
    }

    /// <summary>Prepares <paramref name="material"/> from the given tables.</summary>
    public TransportMaterial(PhantomMaterial material, CrossSectionTables xcom, ScatteringFactorTables factors)
    {
        ArgumentNullException.ThrowIfNull(material);
        ArgumentNullException.ThrowIfNull(xcom);
        ArgumentNullException.ThrowIfNull(factors);
        Key = material.Key;
        DensityGPerCm3 = material.DensityGPerCm3.Value;
        for (int i = 0; i < EnergyCount; i++)
        {
            double e = Math.Max(TableMinKeV, i * EnergyStepKeV);
            _coherent[i] = MaterialMixing.MassAttenuation(material.MassFractions, e, PhotonProcess.Coherent, xcom);
            _incoherent[i] = MaterialMixing.MassAttenuation(material.MassFractions, e, PhotonProcess.Incoherent, xcom);
            _photoelectric[i] = MaterialMixing.MassAttenuation(material.MassFractions, e, PhotonProcess.Photoelectric, xcom);
            _total[i] = _coherent[i] + _incoherent[i] + _photoelectric[i];
        }
        foreach (var (z, w) in material.MassFractions)
        {
            double perA = w / xcom.Element(z).AtomicWeight;
            _sMax += perA * z;
            for (int i = 0; i < XCount; i++)
            {
                double x = i * XStep, f = factors.FormFactor(z, x);
                _f2[i] += perA * f * f;
                _s[i] += perA * factors.IncoherentFunction(z, x);
            }
        }
        for (int i = 1; i < XCount; i++)
        {
            double u0 = (i - 1) * XStep * ((i - 1) * XStep), u1 = i * XStep * (i * XStep);
            _f2Cumulative[i] = _f2Cumulative[i - 1] + 0.5 * (_f2[i - 1] + _f2[i]) * (u1 - u0);
        }
        Normalise();
    }

    /// <summary>The phantom material key.</summary>
    public string Key { get; }

    /// <summary>Nominal density of the material, g/cm³.</summary>
    public double DensityGPerCm3 { get; }

    /// <summary>Total mass attenuation coefficient (with coherent), cm²/g, at <paramref name="keV"/> (linear on the grid).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public double Total(double keV) => Lerp(_total, keV);

    /// <summary>Coherent (Rayleigh) mass attenuation coefficient, cm²/g.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public double Coherent(double keV) => Lerp(_coherent, keV);

    /// <summary>Incoherent (Compton) mass attenuation coefficient, cm²/g.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public double Incoherent(double keV) => Lerp(_incoherent, keV);

    /// <summary>Photoelectric mass attenuation coefficient, cm²/g.</summary>
    public double Photoelectric(double keV) => Lerp(_photoelectric, keV);

    /// <summary>Total mass attenuation coefficient at grid point <paramref name="index"/> (energy = index · <see cref="EnergyStepKeV"/>).</summary>
    internal double TotalAtGridPoint(int index) => _total[index];

    /// <summary>
    /// The tables the transport interpolates (read by the GPU twin to upload them): total, coherent and incoherent mass attenuation
    /// (cm²/g) and the coherent and incoherent angular norms on the energy grid; F², S and the F² cumulative on the x grid; and S_max.
    /// </summary>
    internal (double[] Total, double[] Coherent, double[] Incoherent, double[] CoherentNorm, double[] IncoherentNorm, double[] F2, double[] S,
        double[] F2Cumulative, double SMax) Tables => (_total, _coherent, _incoherent, _cohNorm, _incNorm, _f2, _s, _f2Cumulative, _sMax);

    /// <summary>Klein–Nishina dσ/dΩ per free electron in units of r_e², and the energy ratio q = E'/E.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double KleinNishina(double cosTheta, double k, out double q)
    {
        q = 1.0 / (1.0 + k * (1.0 - cosTheta));
        return 0.5 * q * q * (q + 1.0 / q - (1.0 - cosTheta * cosTheta));
    }

    /// <summary>Angular probability densities per steradian of a Compton and a Rayleigh event at <paramref name="keV"/> into cos θ, and E'/E.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void AngularDensities(double keV, double cosTheta, out double compton, out double rayleigh, out double q)
    {
        double kn = KleinNishina(cosTheta, keV / ElectronRestEnergyKeV, out q);
        double x = keV / ScatteringFactorTables.HcKeVAngstrom * Math.Sqrt(Math.Max(0.0, 0.5 * (1.0 - cosTheta)));
        compton = kn * XLerp(_s, x) / Lerp(_incNorm, keV);
        rayleigh = (1.0 + cosTheta * cosTheta) * XLerp(_f2, x) / Lerp(_cohNorm, keV);
    }

    /// <summary>Samples cos θ of a Compton event (Kahn's Klein–Nishina sampler, then rejection on S(x)/S_max); returns E'/E in <paramref name="q"/>.</summary>
    public double SampleCompton(double keV, ref TransportRandom rng, out double q)
    {
        double k = keV / ElectronRestEnergyKeV, inv = 1.0 / ScatteringFactorTables.HcKeVAngstrom;
        while (true)
        {
            double c = SampleKleinNishina(k, ref rng, out q);
            double x = keV * inv * Math.Sqrt(Math.Max(0.0, 0.5 * (1.0 - c)));
            if (rng.Next() * _sMax <= XLerp(_s, x)) return c;
        }
    }

    /// <summary>
    /// Samples cos θ of a Rayleigh event: x² from the cumulative of F²(x) up to x²_max = (E/hc)², cos θ = 1 − 2x²/x²_max, accepted
    /// with probability (1 + cos²θ)/2 (the method of PENELOPE).
    /// </summary>
    public double SampleRayleigh(double keV, ref TransportRandom rng)
    {
        double xMax = keV / ScatteringFactorTables.HcKeVAngstrom, u2Max = xMax * xMax;
        double cumMax = CumulativeAt(xMax);
        while (true)
        {
            double target = rng.Next() * cumMax;
            int hi = Array.BinarySearch(_f2Cumulative, target);
            if (hi < 0) hi = ~hi;
            hi = Math.Clamp(hi, 1, XCount - 1);
            int lo = hi - 1;
            double c0 = _f2Cumulative[lo], c1 = _f2Cumulative[hi];
            double ua = lo * XStep * (lo * XStep), ub = hi * XStep * (hi * XStep);
            double u = c1 > c0 ? ua + (ub - ua) * (target - c0) / (c1 - c0) : ua;
            double c = 1.0 - 2.0 * Math.Min(u, u2Max) / u2Max;
            if (2.0 * rng.Next() <= 1.0 + c * c) return c;
        }
    }

    /// <summary>Kahn (1954) rejection sampler of the free-electron Klein–Nishina distribution; k = E / m_e c².</summary>
    public static double SampleKleinNishina(double k, ref TransportRandom rng, out double q)
    {
        double threshold = (1.0 + 2.0 * k) / (9.0 + 2.0 * k);
        while (true)
        {
            double r1 = rng.Next(), r2 = rng.Next(), r3 = rng.Next();
            if (r1 <= threshold)
            {
                double eta = 1.0 + 2.0 * k * r2;
                if (r3 <= 4.0 * (1.0 / eta - 1.0 / (eta * eta)))
                {
                    q = 1.0 / eta;
                    return 1.0 - (eta - 1.0) / k;
                }
            }
            else
            {
                double eta = (1.0 + 2.0 * k) / (1.0 + 2.0 * k * r2);
                double c = 1.0 - (eta - 1.0) / k;
                if (r3 <= 0.5 * (c * c + 1.0 / eta))
                {
                    q = 1.0 / eta;
                    return c;
                }
            }
        }
    }

    private double CumulativeAt(double x)
    {
        double t = x / XStep;
        int i = (int)t;
        if (i >= XCount - 1) return _f2Cumulative[XCount - 1];
        double ua = i * XStep * (i * XStep), u = x * x;
        return _f2Cumulative[i] + 0.5 * (_f2[i] + XLerp(_f2, x)) * (u - ua);
    }

    private void Normalise()
    {
        double dTheta = Math.PI / NormalisationSteps;
        for (int e = 0; e < EnergyCount; e++)
        {
            double keV = Math.Max(TableMinKeV, e * EnergyStepKeV), k = keV / ElectronRestEnergyKeV, sc = 0.0, sr = 0.0;
            for (int t = 0; t < NormalisationSteps; t++)
            {
                double th = (t + 0.5) * dTheta, c = Math.Cos(th), w = 2.0 * Math.PI * Math.Sin(th) * dTheta;
                double x = keV / ScatteringFactorTables.HcKeVAngstrom * Math.Sin(th / 2.0);
                sr += w * (1.0 + c * c) * XLerp(_f2, x);
                sc += w * KleinNishina(c, k, out _) * XLerp(_s, x);
            }
            _cohNorm[e] = sr;
            _incNorm[e] = sc;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static double Lerp(double[] a, double keV)
    {
        double t = keV * (1.0 / EnergyStepKeV);
        if (t <= 0.0) return a[0];
        int i = (int)t;
        if (i >= EnergyCount - 1) return a[EnergyCount - 1];
        double f = t - i;
        return a[i] + f * (a[i + 1] - a[i]);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static double XLerp(double[] a, double x)
    {
        double t = x * (1.0 / XStep);
        int i = (int)t;
        if (i >= XCount - 1) return a[XCount - 1];
        double f = t - i;
        return a[i] + f * (a[i + 1] - a[i]);
    }
}

/// <summary>A Philox4x32-10 stream as a value type for the transport inner loop: key = seed, counter = (block, stream id), optionally one substream per history (<see cref="StartHistory"/>); doubles in (0, 1].</summary>
public struct TransportRandom
{
    private readonly uint _k0, _k1, _s0, _s1;
    private ulong _block;
    private uint _w0, _w1, _w2, _w3;
    private int _next;

    /// <summary>Creates the stream of (<paramref name="seed"/>, <paramref name="streamId"/>) for <paramref name="domain"/>; same words as <see cref="Rng.PhiloxStream"/>.</summary>
    public TransportRandom(ulong seed, ulong streamId, Rng.PhiloxDomain domain)
    {
        (_k0, _k1) = Rng.Philox4x32.Key(seed, domain);
        _s0 = (uint)streamId;
        _s1 = (uint)(streamId >> 32);
        _block = 0;
        _w0 = _w1 = _w2 = _w3 = 0;
        _next = 4;
    }

    /// <summary>
    /// Starts the substream of history <paramref name="history"/>: counter blocks (k, history) for k = 0, 1, …, so every history draws
    /// the same numbers whatever the histories before it consumed (correlated sampling: an A/B with the same seed keeps each history's
    /// numbers even where the other arm's histories took more or fewer draws).
    /// </summary>
    public void StartHistory(uint history)
    {
        _block = (ulong)history << 32;
        _next = 4;
    }

    /// <summary>Next double in (0, 1] with 53-bit resolution (never 0, so −ln u is finite).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public double Next()
    {
        if (_next >= 4) Refill();
        uint hi, lo;
        if (_next == 0) { hi = _w0; lo = _w1; }
        else { hi = _w2; lo = _w3; }
        _next += 2;
        return Rng.Philox4x32.ToUnitDouble(hi, lo);
    }

    private void Refill()
    {
        Rng.PhiloxBlock b = Rng.Philox4x32.Block((uint)_block, (uint)(_block >> 32), _s0, _s1, _k0, _k1);
        _w0 = b.X0; _w1 = b.X1; _w2 = b.X2; _w3 = b.X3;
        _block++;
        _next = 0;
    }
}
