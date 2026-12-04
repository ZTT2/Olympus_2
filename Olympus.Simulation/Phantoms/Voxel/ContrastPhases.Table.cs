namespace Olympus.Simulation.Phantoms.Voxel;

public static partial class ContrastPhases
{
    private const string Taguchi = "Taguchi N et al., Br J Radiol 2018;91:20170285 (120 kVp, scanner A: unenhanced HU; enhancement AP aorta, PVP organs, EP liver and IVC)";
    private const string LateArterial = "Radiopaedia 'Late arterial phase' (Bae, Radiology 2010;256:32; Sultana 2007; Yamashita 2000; Fujigai 2012): aorta 290-360 HU, portal vein 145 +/- 20 HU, liver +20-30 HU";
    private const string Ertekin = "Ertekin E et al., Pol J Radiol 2017;82 (PMC5530140): aorta 250 / 120 / 90 HU corticomedullary / nephrographic / urographic";

    /// <summary>
    /// <see cref="ContrastEnhancementRow.IodineReading"/> of vessels: the aorta's, measured at two levels (0.896, 0.927;
    /// ContrastPhaseMontageTests.Iodine_reading_in_the_simulated_body, RATIC 12358 at 120 kV); the veins are taken as the aorta.
    /// </summary>
    public const double VesselReading = 0.91;

    /// <summary>
    /// <see cref="ContrastEnhancementRow.IodineReading"/> of organs without their own measurement: the mean of liver 0.794, spleen 0.815 and
    /// kidney 0.829 (large iodinated organs harden their own beam more than a vessel does).
    /// </summary>
    public const double OrganReading = 0.81;

    /// <summary>
    /// The phase table (D217). Classes not listed (bones, lungs, airway, gallbladder, muscles, spinal cord, kidney cysts, thyroid) get no
    /// iodine: their CT numbers, including any small enhancement (muscle ~+10 HU), stay as they are at every phase. Unlabelled voxels at
    /// 100–150 HU and above that are not within 3 mm of a bone label are "other vessels" (mesenteric, renal, intercostal): see
    /// <see cref="OtherVessels"/>.
    /// </summary>
    public static IReadOnlyList<ContrastEnhancementRow> Rows { get; } =
    [
        new("arteries", ["aorta", "brachiocephalic_trunk", "subclavian_artery_*", "common_carotid_artery_*", "iliac_artery_*", "pulmonary_vein",
                "atrial_appendage_left"],
            41.6, Absolute: true, Arterial: 317.0, Delayed: 48.4,
            $"{Taguchi}: unenhanced aorta 41.6, AP aorta +316.9; delayed {Ertekin} (90 - 41.6)")
        { IodineReading = VesselReading },
        new("heart", ["heart"],
            41.6, Absolute: true, Arterial: 317.0, Delayed: 48.4,
            "scaled as the arteries (the chambers' blood is the aorta's; the label's myocardium is not separated, so its own median would overscale)")
        { ScaleAs = "arteries", IodineReading = VesselReading },
        new("portal venous system", ["portal_vein_and_splenic_vein"],
            40.8, Absolute: false, Arterial: 104.2 / 137.8, Delayed: 68.1 / 137.8,
            $"{Taguchi}: unenhanced 40.8, PVP +137.8, EP IVC +68.1 (systemic venous equilibrium); arterial 145 HU, {LateArterial}")
        { IodineReading = VesselReading },
        new("systemic veins", ["inferior_vena_cava", "iliac_vena_*"],
            40.5, Absolute: true, Arterial: 20.0, Delayed: 68.1,
            $"{Taguchi}: unenhanced IVC 40.5, EP IVC +68.1; arterial +20 assumed (infrarenal IVC and iliac veins unopacified at 30-40 s; renal return not modelled)")
        { IodineReading = VesselReading },
        new("upper veins", ["superior_vena_cava", "brachiocephalic_vein_*"],
            40.5, Absolute: true, Arterial: 300.0, Delayed: 68.1,
            $"{Taguchi}: unenhanced 40.5, EP +68.1; arterial +300 assumed (the injected bolus still passing)")
        { IodineReading = VesselReading },
        new("liver", ["liver"],
            60.8, Absolute: false, Arterial: 25.0 / 55.9, Delayed: 36.3 / 55.9,
            $"{Taguchi}: unenhanced 60.8, PVP +55.9, EP +36.3; arterial +25 ({LateArterial})")
        { IodineReading = 0.79 },
        new("spleen", ["spleen"],
            50.4, Absolute: false, Arterial: 1.0, Delayed: 36.3 / 55.9,
            $"{Taguchi}: unenhanced 50.4, PVP +81.2; arterial assumed equal to PVP (arciform heterogeneity not modelled); delayed assumed the liver's EP/PVP ratio")
        { IodineReading = 0.815 },
        new("pancreas", ["pancreas"],
            44.0, Absolute: false, Arterial: 1.3, Delayed: 36.3 / 55.9,
            $"{Taguchi}: unenhanced 44.0, PVP +58.4; arterial assumed 1.3 x PVP (pancreatic-phase peak, Lu et al., Radiology 1996;199:697); delayed assumed the liver's EP/PVP ratio")
        { IodineReading = OrganReading },
        new("kidneys", ["kidney_left", "kidney_right"],
            35.4, Absolute: false, Arterial: 0.7, Delayed: 36.3 / 55.9,
            $"{Taguchi}: unenhanced 35.4, PVP +158.7; arterial assumed 0.7 x PVP (corticomedullary: cortex near PVP, medulla far below; no cortex/medulla labels); delayed assumed the liver's EP/PVP ratio (excretion into the collecting system not modelled)")
        { IodineReading = 0.83 },
        new("other soft tissue", ["adrenal_gland_*", "stomach", "small_bowel", "duodenum", "colon", "esophagus", "prostate"],
            40.0, Absolute: false, Arterial: 25.0 / 55.9, Delayed: 36.3 / 55.9,
            "unenhanced 40 HU assumed (soft tissue); bowel wall, adrenals and prostate follow the liver's phase ratios (assumed); bowel contents below 40 HU carry no iodine")
        { IodineReading = OrganReading },
        new("urinary bladder", ["urinary_bladder"],
            10.0, Absolute: false, Arterial: 0.0, Delayed: 1.0,
            "excreted contrast: urine 10 HU assumed; none in an arterial phase, as acquired in the delayed phase")
        { IodineReading = 0.84 },
    ];

    /// <summary>
    /// Unlabelled vessels (D217): unlabelled voxels not within <see cref="BoneMarginLabelVoxels"/> label voxels of a bone, with CT numbers from
    /// <see cref="OtherVesselsFromHu"/> (none) ramping to <see cref="OtherVesselsFullHu"/> (full) above the portal vein's unenhanced 40.8 HU,
    /// capped like the arteries; at the arterial and delayed phases they take the mean of the arteries' and the portal system's scale
    /// (mesenteric arteries and veins are not told apart).
    /// </summary>
    public static ContrastEnhancementRow OtherVessels { get; } = new("other vessels", [], 40.8, Absolute: false, Arterial: double.NaN, Delayed: double.NaN,
        $"unlabelled vessels; unenhanced as the portal vein ({Taguchi}); scale = mean of the arteries' and the portal system's")
    { IodineReading = VesselReading };

    /// <summary>Unlabelled voxels below this CT number carry no iodine.</summary>
    public const double OtherVesselsFromHu = 100.0;

    /// <summary>Unlabelled voxels from this CT number on are fully vessel.</summary>
    public const double OtherVesselsFullHu = 150.0;

    /// <summary>Unlabelled voxels this close to a bone label (label voxels, 1.5 mm each) are bone edges, not vessels.</summary>
    public const int BoneMarginLabelVoxels = 2;

    /// <summary>Label classes that are bone (prefixes): their neighbourhood is excluded from <see cref="OtherVessels"/>.</summary>
    public static IReadOnlyList<string> BoneClasses { get; } =
        ["vertebrae_", "rib_", "sacrum", "hip_", "femur_", "humerus_", "scapula_", "clavicula_", "sternum", "skull", "costal_cartilages"];
}
