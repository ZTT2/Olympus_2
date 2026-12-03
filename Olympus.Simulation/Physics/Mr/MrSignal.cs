namespace Olympus.Simulation.Physics.Mr;

/// <summary>
/// Steady-state magnitude signal of the water protons of one tissue for the sequences of the stroke protocol, in units of the
/// proton density (a voxel of pure water with infinite TR and zero TE gives 1). These are the standard Bloch-equation solutions for
/// ideal pulses and perfect spoiling (Bernstein, King and Zhou, Handbook of MRI Pulse Sequences, 2004; Haacke et al., Magnetic
/// Resonance Imaging: Physical Principles and Sequence Design, 1999). Fat, off-resonance, flow and imperfect slice profiles are
/// handled elsewhere or not at all. All times are in ms.
/// </summary>
public static class MrSignal
{
    /// <summary>
    /// A single spin echo: PD·(1 − 2·e^(−(TR − TE/2)/T1) + e^(−TR/T1))·e^(−TE/T2), the full form that keeps the longitudinal
    /// recovery between the 90° and the 180° pulses.
    /// </summary>
    public static double SpinEcho(MrTissue t, double trMs, double teMs)
    {
        CheckTimes(trMs, teMs);
        if (t.ProtonDensity == 0) return 0;
        double mz = 1 - 2 * Math.Exp(-(trMs - teMs / 2) / t.T1Ms) + Math.Exp(-trMs / t.T1Ms);
        return t.ProtonDensity * mz * Math.Exp(-teMs / t.T2Ms);
    }

    /// <summary>
    /// A turbo (fast) spin echo with effective echo time <paramref name="teEffMs"/>: the longitudinal magnetisation is taken as
    /// saturated at the end of the echo train, so it recovers only for TR − ETL·ESP before the next excitation; the centre of k-space
    /// is weighted by e^(−TEeff/T2). Stimulated echoes and the T2 blur along the phase-encode direction are not modelled here.
    /// </summary>
    public static double TurboSpinEcho(MrTissue t, double trMs, double teEffMs, int echoTrainLength, double echoSpacingMs)
    {
        double recovery = RecoveryMs(trMs, echoTrainLength, echoSpacingMs);
        CheckTimes(trMs, teEffMs);
        if (t.ProtonDensity == 0) return 0;
        return t.ProtonDensity * (1 - Math.Exp(-recovery / t.T1Ms)) * Math.Exp(-teEffMs / t.T2Ms);
    }

    /// <summary>
    /// Inversion recovery with a turbo-spin-echo readout (FLAIR, STIR), magnitude reconstruction: the longitudinal magnetisation at the
    /// inversion time is 1 − 2·e^(−TI/T1) + e^(−TR'/T1), where TR' = TR − ETL·ESP is the recovery time left after the echo train,
    /// and the echo is weighted by e^(−TEeff/T2).
    /// </summary>
    public static double InversionRecovery(MrTissue t, double trMs, double tiMs, double teEffMs, int echoTrainLength, double echoSpacingMs)
    {
        double recovery = RecoveryMs(trMs, echoTrainLength, echoSpacingMs);
        CheckTimes(trMs, teEffMs);
        if (!(tiMs > 0) || !(tiMs < recovery)) throw new ArgumentOutOfRangeException(nameof(tiMs), tiMs, "TI must be positive and shorter than the recovery time.");
        if (t.ProtonDensity == 0) return 0;
        double mz = 1 - 2 * Math.Exp(-tiMs / t.T1Ms) + Math.Exp(-recovery / t.T1Ms);
        return t.ProtonDensity * Math.Abs(mz) * Math.Exp(-teEffMs / t.T2Ms);
    }

    /// <summary>
    /// The inversion time that nulls a tissue of <paramref name="t1Ms"/> for a recovery time <paramref name="recoveryMs"/>:
    /// TI = T1·ln(2 / (1 + e^(−TR'/T1))), which tends to T1·ln 2 for a long recovery.
    /// </summary>
    public static double InversionNullTimeMs(double t1Ms, double recoveryMs)
    {
        if (!(t1Ms > 0) || !(recoveryMs > 0)) throw new ArgumentOutOfRangeException(nameof(t1Ms), "T1 and the recovery time must be positive.");
        return t1Ms * Math.Log(2 / (1 + Math.Exp(-recoveryMs / t1Ms)));
    }

    /// <summary>
    /// A spoiled gradient echo (FLASH, SPGR) in the steady state: PD·sin α·(1 − E1)/(1 − cos α·E1)·e^(−TE/T2*), E1 = e^(−TR/T1).
    /// </summary>
    public static double SpoiledGradientEcho(MrTissue t, double trMs, double teMs, double flipDeg)
    {
        CheckTimes(trMs, teMs);
        if (!(flipDeg is >= 0 and <= 180)) throw new ArgumentOutOfRangeException(nameof(flipDeg), flipDeg, "The flip angle must be 0–180°.");
        if (t.ProtonDensity == 0) return 0;
        double a = flipDeg * Math.PI / 180, e1 = Math.Exp(-trMs / t.T1Ms);
        return t.ProtonDensity * Math.Sin(a) * (1 - e1) / (1 - Math.Cos(a) * e1) * Math.Exp(-teMs / t.T2StarMs);
    }

    /// <summary>The flip angle that maximises the spoiled gradient-echo signal: acos(e^(−TR/T1)), in degrees.</summary>
    public static double ErnstAngleDeg(double t1Ms, double trMs)
    {
        if (!(t1Ms > 0) || !(trMs > 0)) throw new ArgumentOutOfRangeException(nameof(t1Ms), "T1 and TR must be positive.");
        return Math.Acos(Math.Exp(-trMs / t1Ms)) * 180 / Math.PI;
    }

    /// <summary>The diffusion-weighted signal for b-value <paramref name="bSPerMm2"/>: S0·e^(−b·ADC) (isotropic, mono-exponential).</summary>
    public static double DiffusionWeighted(double s0, double bSPerMm2, double adcMm2PerS)
    {
        if (!(bSPerMm2 >= 0) || !(adcMm2PerS >= 0)) throw new ArgumentOutOfRangeException(nameof(bSPerMm2), "b and the ADC must be non-negative.");
        return s0 * Math.Exp(-bSPerMm2 * adcMm2PerS);
    }

    /// <summary>
    /// The two-point ADC fit ln(S0/Sb)/b, as a scanner computes the ADC map from b = 0 and one b-value. A pixel with no signal at
    /// either b gives 0 (the scanner's masked background); a pixel brighter at b than at b = 0 (noise) gives 0 as well.
    /// </summary>
    public static double FitAdc(double s0, double sb, double bSPerMm2)
    {
        if (!(bSPerMm2 > 0)) throw new ArgumentOutOfRangeException(nameof(bSPerMm2), bSPerMm2, "b must be positive.");
        if (!(s0 > 0) || !(sb > 0) || sb >= s0) return 0;
        return Math.Log(s0 / sb) / bSPerMm2;
    }

    private static double RecoveryMs(double trMs, int echoTrainLength, double echoSpacingMs)
    {
        if (echoTrainLength < 1) throw new ArgumentOutOfRangeException(nameof(echoTrainLength), echoTrainLength, "The echo train needs at least one echo.");
        if (!(echoSpacingMs > 0)) throw new ArgumentOutOfRangeException(nameof(echoSpacingMs), echoSpacingMs, "The echo spacing must be positive.");
        double recovery = trMs - echoTrainLength * echoSpacingMs;
        if (!(recovery > 0)) throw new ArgumentOutOfRangeException(nameof(trMs), trMs, "TR must be longer than the echo train.");
        return recovery;
    }

    private static void CheckTimes(double trMs, double teMs)
    {
        if (!(trMs > 0)) throw new ArgumentOutOfRangeException(nameof(trMs), trMs, "TR must be positive.");
        if (!(teMs >= 0) || !(teMs < trMs)) throw new ArgumentOutOfRangeException(nameof(teMs), teMs, "TE must be non-negative and shorter than TR.");
    }
}
