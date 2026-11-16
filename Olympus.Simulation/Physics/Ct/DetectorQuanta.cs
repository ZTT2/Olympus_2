using Olympus.Simulation.Materials;
using Olympus.Simulation.Physics.Xray;

namespace Olympus.Simulation.Physics.Ct;

/// <summary>
/// Photon fluence and noise-equivalent quanta per detector channel, for <see cref="QuantumNoise"/>.
/// <para><b>Fluence.</b> The tube output is the SpekPy table itself (photons/cm²/keV/mAs at 100 cm, <see cref="TungstenSpectra"/>),
/// filtered by the unit's filtration and the channel's bowtie path (<see cref="CtBeam.ChannelSpectrum"/>); the photons incident on a
/// channel per view are Φ_c·(1000/SID)²·(SID·Δγ_a)·T / 100 per mAs/view, with Φ_c the channel spectrum's total (photons/cm²/mAs at 1 m),
/// SID·Δγ_a the channel's aperture (the unit's apertureMm, at most the pitch SID·Δγ: a fill factor below 1 lowers the dose efficiency;
/// left out, the pitch) and T the slice thickness at the isocentre (mm; mm² → cm² by 1/100), i.e. the fluence at the isocentre
/// through the channel's aperture there. <see cref="TubeOutput"/> reports the matching air kerma per mAs at 1 m (the CTDI step checks dose).</para>
/// <para><b>Quanta.</b> Behind L mm of water (air-calibrated) the channel's mean signal per incident photon is Σ φ T_g M1 e^(−Δμ L) and
/// its variance Σ φ T_g M2 e^(−Δμ L) (T_g the grid's primary transmission, M1, M2 the detector's moments,
/// <see cref="EnergyIntegratingDetector"/>; φ normalised to one photon), so the noise-equivalent quanta per incident photon are
/// q(L) = (Σ φ T_g M1 e^(−Δμ L))² / Σ φ T_g M2 e^(−Δμ L). With p(L) the matching line integral, q is tabulated against p every
/// <see cref="StepMm"/> to <see cref="MaxWaterMm"/> (linear interpolation of ln q in p, linear extrapolation beyond): a ray of
/// line integral p is given the quanta of the water path with the same p (the water-equivalent approximation of its spectrum).</para>
/// </summary>
public sealed class DetectorQuanta
{
    /// <summary>Longest tabulated water path, mm.</summary>
    public const double MaxWaterMm = 600.0;

    /// <summary>Table step, mm.</summary>
    public const double StepMm = 4.0;

    /// <summary>Distance of the SpekPy fluence, mm.</summary>
    public const double SpectrumDistanceMm = 1000.0;

    private const double Mm2PerCm2 = 100.0;
    private const double MmPerCm = 10.0;

    private readonly double[][] _p; // [channel][k]
    private readonly double[][] _lnQ;
    private readonly double[] _incident; // photons per channel per view per mAs per mm of slice

    /// <summary>Tables as built (or read back from a stage file): per channel the line integrals p and ln q at each step, and the incident photons.</summary>
    internal DetectorQuanta(double[][] p, double[][] lnQ, double[] incident)
    {
        if (p.Length != incident.Length || lnQ.Length != incident.Length || p.Zip(lnQ).Any(x => x.First.Length != x.Second.Length || x.First.Length < 2))
            throw new ArgumentException("One p and one ln q table of at least two steps per channel are needed.", nameof(p));
        _p = p;
        _lnQ = lnQ;
        _incident = incident;
    }

    /// <summary>Per channel, the line integral at each tabulated water path (for the stage file).</summary>
    internal double[][] LineIntegralTable => _p;

    /// <summary>Per channel, ln q at each tabulated water path (for the stage file).</summary>
    internal double[][] LnQuantaTable => _lnQ;

    /// <summary>Photons incident per channel per view per mAs per mm of slice (for the stage file).</summary>
    internal double[] IncidentTable => _incident;

    /// <summary>Approximate size in memory, bytes.</summary>
    internal long SizeBytes => sizeof(double) * (_incident.Length + _p.Sum(t => (long)t.Length) + _lnQ.Sum(t => (long)t.Length));

    /// <summary>Channels.</summary>
    public int Channels => _incident.Length;

    /// <summary>
    /// Builds the tables for <paramref name="beam"/> on <paramref name="geometry"/> (its views per rotation) with <paramref name="detector"/>
    /// behind <paramref name="grid"/> (none when null), using at most <paramref name="maxThreads"/> threads (0 = all).
    /// </summary>
    public static DetectorQuanta Build(CtBeam beam, FanBeamGeometry geometry, EnergyIntegratingDetector detector, AntiScatterGrid? grid, int maxThreads = 0)
    {
        ArgumentNullException.ThrowIfNull(beam);
        ArgumentNullException.ThrowIfNull(geometry);
        ArgumentNullException.ThrowIfNull(detector);
        IReadOnlyList<double> energies = beam.BeforeBowtie.EnergiesKeV;
        int n = energies.Count, steps = (int)Math.Round(MaxWaterMm / StepMm);
        var m1 = new double[n];
        var m2 = new double[n];
        var dmu = new double[n];
        for (int i = 0; i < n; i++)
        {
            double tg = grid?.PrimaryTransmission(energies[i]) ?? 1.0;
            DetectorPhotonResponse r = detector.Response(energies[i]);
            m1[i] = tg * r.FirstMomentKeV;
            m2[i] = tg * r.SecondMomentKeV2;
            dmu[i] = (MaterialMixing.LinearAttenuationPerCm(BuiltInMaterials.Water, energies[i]) - MaterialMixing.LinearAttenuationPerCm(BuiltInMaterials.Air, energies[i])) / MmPerCm;
        }
        int channels = geometry.Channels;
        var p = new double[channels][];
        var lnQ = new double[channels][];
        var incident = new double[channels];
        // cm² per mm of slice: the channel's aperture at the isocentre, at most its pitch (the fill factor ≤ 1 of a unit's apertureMm)
        double area = geometry.SourceToIsocentreMm * Math.Min(geometry.DetectorApertureRad, geometry.ChannelPitchRad) / Mm2PerCm2;
        double toIso = Math.Pow(SpectrumDistanceMm / geometry.SourceToIsocentreMm, 2);
        Parallel.For(0, channels, new ParallelOptions { MaxDegreeOfParallelism = maxThreads > 0 ? maxThreads : Environment.ProcessorCount }, c =>
        {
            XraySpectrum s = beam.ChannelSpectrum(c);
            double total = s.TotalFluence;
            incident[c] = total * toIso * area / geometry.ViewsPerRotation;
            var pc = new double[steps + 1];
            var qc = new double[steps + 1];
            double s10 = 0.0;
            for (int i = 0; i < n; i++) s10 += s.Fluence[i] * m1[i];
            for (int k = 0; k <= steps; k++)
            {
                double l = k * StepMm, s1 = 0.0, s2 = 0.0;
                for (int i = 0; i < n; i++)
                {
                    if (s.Fluence[i] == 0.0) continue;
                    double a = s.Fluence[i] * Math.Exp(-dmu[i] * l);
                    s1 += a * m1[i];
                    s2 += a * m2[i];
                }
                pc[k] = -Math.Log(s1 / s10);
                qc[k] = Math.Log(s1 * s1 / s2 / total);
            }
            p[c] = pc;
            lnQ[c] = qc;
        });
        return new DetectorQuanta(p, lnQ, incident);
    }

    /// <summary>The detected weights per channel for the projector: φ_c(E)·T_g(E)·M1(E) (see <see cref="ProjectorSpectrum.Detected"/>).</summary>
    public static ProjectorSpectrum DetectedSpectrum(CtBeam beam, EnergyIntegratingDetector detector, AntiScatterGrid? grid)
    {
        ArgumentNullException.ThrowIfNull(detector);
        return ProjectorSpectrum.Detected(beam, e => (grid?.PrimaryTransmission(e) ?? 1.0) * detector.Response(e).FirstMomentKeV);
    }

    /// <summary>Photons incident on <paramref name="channel"/> per view, per mAs (per rotation) and per mm of slice thickness.</summary>
    public double IncidentPhotonsPerMasPerMm(int channel) => _incident[channel];

    /// <summary>Noise-equivalent quanta per incident photon of <paramref name="channel"/> for a ray of line integral <paramref name="p"/>.</summary>
    public double QuantaPerIncidentPhoton(int channel, double p) => Math.Exp(LnQ(channel, p));

    private double LnQ(int channel, double p)
    {
        double[] t = _p[channel], q = _lnQ[channel];
        int hi = t.Length - 1;
        if (p <= t[0]) return q[0] + (p - t[0]) * (q[1] - q[0]) / (t[1] - t[0]);
        if (p >= t[hi]) return q[hi] + (p - t[hi]) * (q[hi] - q[hi - 1]) / (t[hi] - t[hi - 1]);
        int lo = 0;
        while (hi - lo > 1)
        {
            int mid = (lo + hi) / 2;
            if (t[mid] <= p) lo = mid; else hi = mid;
        }
        return q[lo] + (p - t[lo]) / (t[hi] - t[lo]) * (q[hi] - q[lo]);
    }
}

/// <summary>Tube output of a spectrum in absolute units.</summary>
public static class TubeOutput
{
    /// <summary>keV/g to mGy: 1.602176634e-16 J/keV × 1000 g/kg × 1000 mGy/Gy (the elementary charge is exact in the SI).</summary>
    public const double KevPerGramToMilliGray = 1.602176634e-10;

    /// <summary>
    /// Air kerma per mAs at 1 m (mGy) of a spectrum in SpekPy units (photons/cm²/keV/mAs at 100 cm, 1 keV bins): Σ φ E (μen/ρ)_air.
    /// </summary>
    public static double AirKermaMilliGrayPerMasAt1m(XraySpectrum spectrum)
    {
        ArgumentNullException.ThrowIfNull(spectrum);
        return spectrum.AirKerma() * KevPerGramToMilliGray;
    }
}
