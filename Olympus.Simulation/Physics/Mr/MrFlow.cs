namespace Olympus.Simulation.Physics.Mr;

/// <summary>
/// Flow voids (D266): blood that moves through the slice between the excitation and the refocusing pulse of a spin echo leaves before it
/// is refocused and gives no echo ("washout", high-velocity signal loss; Bradley WG Jr, Waluch V, Lai KS, Fernandez EJ, Spalter C, AJR
/// 1984;143:1167-1174: total loss when the blood crosses one slice thickness in TE/2). The share of a slice's blood still there at the
/// echo is 1 − v·(TE/2)/thickness, from 1 at rest to 0 at the threshold velocity thickness/(TE/2). Spin echo, turbo spin echo, inversion
/// recovery and spin-echo EPI (DWI) lose it; a gradient echo has no refocusing pulse and keeps it (its inflow brightening is not modelled).
/// The large vessels run head to foot, so only the velocity's share along the slice normal's z counts: an axial slice sees all of it, a
/// coronal or sagittal one none. Velocities are one per blood kind (<see cref="ArterialVelocityMmPerS"/>, <see cref="VenousVelocityMmPerS"/>).
/// </summary>
public static class MrFlow
{
    /// <summary>
    /// Arterial blood's velocity, mm/s: 465, the descending aorta's 4D flow velocity of healthy women aged 60-70 (46.5 ± 5.5 cm/s; Ramaekers
    /// MJFG et al., J Cardiovasc Magn Reson 2024, doi:10.1016/j.jocmr.2024.101083, abstract; men 55.9). Used for the heart, the aorta and
    /// every labelled artery.
    /// </summary>
    public const double ArterialVelocityMmPerS = 465;

    /// <summary>
    /// Venous blood's velocity, mm/s: 184, the portal vein's time-averaged mean velocity in healthy adults (18.37 ± 2.04 cm/s, n = 62;
    /// J Med Ultrasound 2022;30(3):184-188, doi:10.4103/jmu.jmu_142_21, Results). Used for every labelled large vein (a proxy for the venae
    /// cavae and iliac veins).
    /// </summary>
    public const double VenousVelocityMmPerS = 184;

    /// <summary>The flowing blood of a model key: arterial or venous blood itself (a lesion map such as a clot does not flow), else null.</summary>
    public static double? VelocityOf(string modelTissueKey) => modelTissueKey switch
    {
        "blood-arterial" => ArterialVelocityMmPerS,
        "blood-venous" => VenousVelocityMmPerS,
        _ => null,
    };

    /// <summary>
    /// The share of blood moving at <paramref name="velocityMmPerS"/> still in a slice of <paramref name="thicknessMm"/> at a spin echo's
    /// echo <paramref name="teMs"/> later, when <paramref name="normalZ"/> of the slice normal lies along the flow: 1 − v·(TE/2)/thickness,
    /// clamped to 0–1. 1 for a gradient echo (<paramref name="spinEcho"/> false).
    /// </summary>
    public static double Remaining(bool spinEcho, double teMs, double thicknessMm, double velocityMmPerS, double normalZ)
    {
        if (!spinEcho || !(thicknessMm > 0)) return 1;
        double through = Math.Abs(velocityMmPerS * normalZ);
        return Math.Clamp(1 - through * (teMs / 2 / 1000) / thicknessMm, 0, 1);
    }

    /// <summary>True for the kinds whose echo is a spin echo (they wash out).</summary>
    public static bool IsSpinEcho(MrSequenceKind kind) =>
        kind is MrSequenceKind.SpinEcho or MrSequenceKind.TurboSpinEcho or MrSequenceKind.InversionRecoveryTse or MrSequenceKind.DiffusionEpi;
}
