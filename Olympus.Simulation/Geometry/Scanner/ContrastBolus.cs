using Olympus.Simulation.Phantoms.Voxel;

namespace Olympus.Simulation.Geometry.Scanner;

/// <summary>Where bolus tracking reads the contrast (D265): the pulmonary trunk for a pulmonary angiogram, else the descending aorta.</summary>
public enum BolusTrackingSite
{
    PulmonaryTrunk,
    DescendingAorta,
}

/// <summary>How the scan's start is timed after the injection starts (D265).</summary>
public enum ScanTiming
{
    /// <summary>The scan starts a fixed time after the injection starts.</summary>
    FixedDelay,

    /// <summary>Low-dose monitoring scans at one level; the scan starts a set time after the ROI reaches the threshold.</summary>
    BolusTracking,
}

/// <summary>
/// A power injection (D265): iodine concentration (mg I/mL), contrast volume and rate, and the saline flush after it.
/// </summary>
public sealed record ContrastInjection(double ConcentrationMgPerMl, double VolumeMl, double RateMlPerS, double SalineMl)
{
    /// <summary>A routine body injection: 350 mg I/mL, 100 mL at 3 mL/s, 40 mL saline.</summary>
    public static ContrastInjection RoutineBody { get; } = new(350, 100, 3, 40);

    /// <summary>A routine CT angiogram injection: 350 mg I/mL, 70 mL at 4.5 mL/s, 40 mL saline.</summary>
    public static ContrastInjection Angiogram { get; } = new(350, 70, 4.5, 40);

    /// <summary>How long the contrast runs, s.</summary>
    public double DurationS => RateMlPerS > 0 ? VolumeMl / RateMlPerS : 0;

    /// <summary>Iodine delivery rate, g I/s.</summary>
    public double IodineDeliveryRateGPerS => ConcentrationMgPerMl * RateMlPerS / 1000;

    /// <summary>Total iodine, g.</summary>
    public double IodineG => ConcentrationMgPerMl * VolumeMl / 1000;
}

/// <summary>
/// A teaching model of vascular enhancement after a power injection (D265), after the relations reviewed by Bae (Radiology 2010;256:32-61):
/// the contrast arrives after a circulation delay, enhancement rises to a plateau proportional to the iodine delivery rate and inversely to
/// body weight, holds while the injection runs (the saline flush pushes the tail through), then falls to a recirculation level set by the
/// total iodine over the blood volume. The numbers are typical adult values, not a fit to one patient.
/// </summary>
public sealed class ContrastBolus
{
    /// <summary>Unenhanced blood, HU.</summary>
    public const double BloodHu = 40;

    /// <summary>Arrival in the descending aorta after the injection starts, s (typical adult 12-20 s).</summary>
    public const double AortaArrivalS = 16;

    /// <summary>The pulmonary trunk fills this much earlier than the aorta, s.</summary>
    public const double PulmonaryLeadS = 6;

    /// <summary>Plateau enhancement per g I/s for a 70 kg adult, HU (about 340 HU above blood at 1.4 g I/s).</summary>
    public const double PlateauHuPerGPerS70Kg = 240;

    /// <summary>Recirculation (equilibrium) enhancement per g of iodine for a 70 kg adult, HU.</summary>
    public const double EquilibriumHuPerG70Kg = 2.6;

    private const double RiseS = 7, FallTauS = 9;

    public ContrastBolus(ContrastInjection injection, double weightKg, int ageYears)
    {
        ArgumentNullException.ThrowIfNull(injection);
        Injection = injection;
        WeightKg = Math.Clamp(weightKg, 3, 300);
        // Cardiac output falls with age: the bolus arrives later (a few seconds by the 70s).
        AgeDelayS = Math.Clamp((ageYears - 50) * 0.1, 0, 4);
    }

    public ContrastInjection Injection { get; }
    public double WeightKg { get; }
    public double AgeDelayS { get; }

    /// <summary>When contrast reaches <paramref name="site"/>, s after the injection starts.</summary>
    public double ArrivalS(BolusTrackingSite site) =>
        AortaArrivalS + AgeDelayS - (site == BolusTrackingSite.PulmonaryTrunk ? PulmonaryLeadS : 0);

    /// <summary>The plateau enhancement above blood, HU.</summary>
    public double PlateauHu => PlateauHuPerGPerS70Kg * Injection.IodineDeliveryRateGPerS * 70 / WeightKg;

    /// <summary>The recirculation enhancement above blood, HU.</summary>
    public double EquilibriumHu => EquilibriumHuPerG70Kg * Injection.IodineG * 70 / WeightKg;

    /// <summary>The CT number at <paramref name="site"/> at <paramref name="tS"/> s after the injection starts.</summary>
    public double HuAt(BolusTrackingSite site, double tS)
    {
        double u = tS - ArrivalS(site);
        if (u <= 0 || Injection.VolumeMl <= 0) return BloodHu;
        double d = Injection.DurationS, plateau = PlateauHu, eq = Math.Min(EquilibriumHu, plateau);
        double rise = 1 - Math.Exp(-u / (RiseS / 3));
        if (u <= d) return BloodHu + plateau * rise;
        double atEnd = plateau * (1 - Math.Exp(-d / (RiseS / 3)));
        // After the bolus: down to recirculation within a few tens of seconds, then a slow washout (half-life about 10 min).
        double tail = eq * Math.Exp(-(u - d) / 900);
        return BloodHu + tail + (atEnd - tail) * Math.Exp(-(u - d) / FallTauS);
    }

    /// <summary>The time the CT number at <paramref name="site"/> first reaches <paramref name="thresholdHu"/>, read every <paramref name="everyS"/> s from <paramref name="firstS"/>; null when it never does within 90 s.</summary>
    public double? TriggerS(BolusTrackingSite site, double thresholdHu, double firstS, double everyS)
    {
        for (double t = firstS; t <= 90; t += everyS)
            if (HuAt(site, t) >= thresholdHu) return t;
        return null;
    }

    /// <summary>
    /// The contrast phase the voxel body is imaged in for a scan whose middle is <paramref name="midS"/> s after the injection starts:
    /// before the bolus reaches the vessels the study targets (<paramref name="target"/>: the pulmonary arteries for a pulmonary angiogram,
    /// else the aorta), non-contrast (missed); while it runs and just after, arterial; to two minutes, portal venous; later, delayed.
    /// </summary>
    public ContrastPhase PhaseAt(double midS, BolusTrackingSite target = BolusTrackingSite.DescendingAorta)
    {
        double aorta = ArrivalS(BolusTrackingSite.DescendingAorta);
        if (Injection.VolumeMl <= 0 || midS < ArrivalS(target) + 2) return ContrastPhase.NonContrast;
        if (midS < aorta + Injection.DurationS + 10) return ContrastPhase.Arterial;
        return midS < 120 ? ContrastPhase.PortalVenous : ContrastPhase.Delayed;
    }
}
