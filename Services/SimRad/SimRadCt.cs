using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Olympus.Simulation.Compute;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Phantoms.Anatomy;
using Olympus.Simulation.Phantoms.Voxel;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Transport;
using Olympus.Simulation.Pipeline;
using Olympus_2.Models.SimMed;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Simulation;

namespace Olympus_2.Services.SimRad;

/// <summary>
/// One series of a Sim Med CT order (D208): its acquisition, series description, the anatomy it images (for Image Comments) and the
/// sub-folder it goes into when the order has more than one series.
/// </summary>
public sealed record SimRadCtSeries(CtAcquisitionRequest Request, string Description, string Anatomy, string Folder);

/// <summary>
/// CT for Sim Med (D162): the study's region of the anatomy as an axial series, 5 mm slices, 120 kV, on the generic 64-slice
/// unit, with a fast recipe (Preview with every slice reconstructed, one sub-ray, more views) so a whole-body trauma scan stays
/// well inside Sim Med's CT wait (5 minutes). Written as simulated DICOM (the "SIMULATED" band) into the job's folder.
/// Head studies image a real patient's head (the voxel phantom, D178) when its file is here, else the mesh anatomy.
/// </summary>
public sealed partial class SimRadCt : ISimRadModality
{
    public const string UnitKey = "generic-ct-64@1";
    public const double Kv = 120.0;
    public const double SliceMm = 5.0;
    public const double HeadMas = 300.0, BodyMas = 200.0;
    public const double HeadFovMm = 250.0, BodyFovMm = 500.0;

    /// <summary>
    /// The voxel head's mAs (D180, D182, D185): the quantum noise of CQ500-CT-98's own 5 mm series (2.2 HU in the brain, GE at 126 effective
    /// mAs; the generic unit is noisier per mAs) on top of what the phantom keeps of the source's noise (below the sulcal band, @6). 480 with
    /// linear rebinning and backprojection; the D185 reconstruction smooths less (+15 % noise SD), so 480 × 1.34 = 640 keeps the same noise.
    /// </summary>
    public const double VoxelHeadMas = 640.0;

    /// <summary>
    /// What the findings say until patient state is imaged. Honest about the gap so nobody reads a normal scan as this patient's.
    /// </summary>
    public const string BaselineNote =
        "Simulated CT of the baseline adult male phantom. This patient's injuries, bleeding, contrast and body size are not shown yet.";

    /// <summary>The findings of a head imaged on the voxel phantom (<see cref="VoxelHeadNote"/> adds the source).</summary>
    public const string VoxelHeadNoteStart =
        "Simulated CT of a real adult head (normal scan). This patient's injuries, bleeding, contrast and head size are not shown yet.";

    /// <summary>The findings for a head imaged on <paramref name="file"/>.</summary>
    public static string VoxelHeadNote(SimRadPhantomFile file) => VoxelHeadNoteStart + " Anatomy: " + file.Source + ".";

    /// <summary>
    /// The bleed Sim Med's intracranial haemorrhage puts in the real head when the order has no neuro picture (D186, contract v1): an acute
    /// left subdural haematoma over the frontoparietal convexity, 12 mm at its thickest.
    /// </summary>
    public static readonly IntracranialBleed HeadBleed = new(BleedKind.AcuteSubdural, BleedSide.Left, 12.0, AzimuthDeg: 85.0, ElevationDeg: 15.0);

    /// <summary>
    /// Greatest thickness of a fully grown bleed at GCS 15 and GCS 3, mm (contract v2): CQ500's acute subdurals measure 7-22 mm and its
    /// epidurals up to 25 mm.
    /// </summary>
    public const double SubduralMinMm = 7.0, SubduralMaxMm = 22.0, EpiduralMinMm = 8.0, EpiduralMaxMm = 25.0;

    /// <summary>How much of its GCS thickness above the minimum a bleed shows as the scan starts it (it grows to all of it over the complication's onset).</summary>
    public const double NewBleedFraction = 0.6;

    /// <summary>Below this age a head injury bleeds epidurally (the dura still peels off the skull); from it, and after lytics, subdurally.</summary>
    public const int EpiduralBelowAgeYears = 60;

    /// <summary>Where an epidural sits: over the temporal squama, under the middle meningeal artery (azimuth, elevation, degrees).</summary>
    public const double EpiduralAzimuthDeg = 90.0, EpiduralElevationDeg = 5.0;

    /// <summary>The GCS assumed when the neuro picture has none (the complication's own finding).</summary>
    public const int DefaultGcs = 9;

    /// <summary>The findings of a real head with <see cref="HeadBleed"/> painted in.</summary>
    public static readonly string VoxelHeadBleedNoteStart = BleedNote(HeadBleed);

    /// <summary>
    /// Fully grown size of the other kinds at GCS 15 and GCS 3 (D198): intraparenchymal and contusion blood in mL (an intraparenchymal
    /// bleed of 30 mL or more scores on the ICH score; CQ500's unanimous cases 30–42 mL), the subarachnoid clot layer in mm (Fisher:
    /// thin under 1 mm), and the depth of the intraventricular layer in mm (25 mm ≈ 4 mL in this head).
    /// </summary>
    public const double IphMinMl = 8.0, IphMaxMl = 80.0, ContusionMinMl = 4.0, ContusionMaxMl = 40.0,
        SubarachnoidMinMm = 1.0, SubarachnoidMaxMm = 4.0, IntraventricularMinMm = 10.0, IntraventricularMaxMm = 35.0;

    private static string F(double v) => v.ToString("0.#", CultureInfo.InvariantCulture);

    /// <summary>The findings of a real head with <paramref name="bleed"/> painted in: its type, side and size.</summary>
    public static string BleedNote(IntracranialBleed bleed) =>
        "Simulated CT of a real adult head with this patient's brain bleed shown as " + BleedWords(bleed) + ". "
        + "Other injuries, contrast and head size are not shown yet.";

    /// <summary>The bleed in words: "an acute left subdural haematoma, up to 12 mm thick, with mass effect (midline shift to the other side)".</summary>
    public static string BleedWords(IntracranialBleed bleed)
    {
        ArgumentNullException.ThrowIfNull(bleed);
        string side = bleed.Side == BleedSide.Left ? "left" : "right";
        return bleed.Kind switch
        {
            BleedKind.Epidural => "an acute " + side + " epidural (extradural) haematoma, up to " + F(bleed.ThicknessMm)
                + " mm thick, under a " + side + " skull fracture, with mass effect (midline shift to the other side)",
            BleedKind.Intraparenchymal => "an acute " + side + " intraparenchymal haematoma of about " + F(Math.Round(bleed.VolumeMl))
                + " mL with oedema around it and mass effect",
            BleedKind.Contusion => side + " frontal contusions, about " + F(Math.Round(bleed.VolumeMl)) + " mL of blood with oedema around them",
            BleedKind.Subarachnoid => "traumatic subarachnoid haemorrhage in the " + side + " convexity sulci (no mass effect)",
            BleedKind.SubarachnoidBasal => "subarachnoid haemorrhage in the basal cisterns and Sylvian fissures, fuller on the " + side
                + " (the pattern of a burst aneurysm; no mass effect)",
            BleedKind.Intraventricular => "intraventricular haemorrhage layering in the occipital horns, " + F(bleed.ThicknessMm)
                + " mm deep (no mass effect)",
            _ => "an acute " + side + " subdural haematoma, up to " + F(bleed.ThicknessMm)
                + " mm thick, with mass effect (midline shift to the other side)",
        };
    }

    /// <summary>The skull fractures to cut for <paramref name="order"/>: one over an epidural (D198), else none.</summary>
    public static IReadOnlyList<SkullFracture> FracturesFor(SimImagingRequest order) =>
        HeadBleedFor(order) is { Kind: BleedKind.Epidural } bleed ? [SkullFracture.Over(bleed)] : [];

    /// <summary>The bleeds to paint into the real head for <paramref name="order"/>: <see cref="HeadBleedFor"/>, when there is one.</summary>
    public static IReadOnlyList<IntracranialBleed> BleedsFor(SimImagingRequest order) => HeadBleedFor(order) is { } bleed ? [bleed] : [];

    /// <summary>
    /// The brain bleed for <paramref name="order"/>, or null without an intracranial haemorrhage. Without a neuro picture (contract v1)
    /// it is <see cref="HeadBleed"/>. With one (v2): epidural after a head injury (a scalp bleed) below <see cref="EpiduralBelowAgeYears"/>
    /// and without lytics, else acute subdural; on the blown pupil's side (the bleed pushes the uncus onto the same side's third nerve),
    /// else opposite the weak side, else left; thickness from the GCS, linear from the type's minimum at 15 to its maximum at 3, of which
    /// a new bleed shows <see cref="NewBleedFraction"/> above the minimum and all of it once the complication has fully developed; rounded
    /// to 0.5 mm. The same order always gives the same bleed. v3 (D193): the scenario's bleed type and side win over the rule, and the
    /// bleed's own GCS (<see cref="SimImagingNeuro.BleedGcs"/>) sizes it in place of the patient's, so a sedated or overdosed patient's
    /// bleed keeps the size its haemorrhage implies; a v2 order still sizes from the patient's GCS.
    /// </summary>
    public static IntracranialBleed? HeadBleedFor(SimImagingRequest order)
    {
        ArgumentNullException.ThrowIfNull(order);
        if (!order.Complications.Contains(ComplicationKind.IntracranialHaemorrhage)) return null;
        if (order.Neuro is not { HaemorrhageSeconds: { } seconds } neuro) return HeadBleed;
        bool headInjury = order.Bleeds.Any(b => b.Site == BleedSite.Scalp);
        BleedKind kind = neuro.BleedType switch
        {
            SimBrainBleedType.AcuteSubdural => BleedKind.AcuteSubdural,
            SimBrainBleedType.Epidural => BleedKind.Epidural,
            SimBrainBleedType.Intraparenchymal => BleedKind.Intraparenchymal,
            SimBrainBleedType.Contusion => BleedKind.Contusion,
            // Without a head injury a subarachnoid bleed is a burst aneurysm's, in the basal cisterns (D198).
            SimBrainBleedType.Subarachnoid => headInjury ? BleedKind.Subarachnoid : BleedKind.SubarachnoidBasal,
            SimBrainBleedType.Intraventricular => BleedKind.Intraventricular,
            _ => RuleKind(order),
        };
        BleedSide side = neuro.BleedSide is { } chosen ? Side(chosen)
            : neuro.BlownPupil is { } pupil ? Side(pupil)
            : neuro.WeakSide is { } weak ? (Side(weak) == BleedSide.Left ? BleedSide.Right : BleedSide.Left)
            : BleedSide.Left;
        double severity = (15 - Math.Clamp(neuro.BleedGcs ?? neuro.Gcs ?? DefaultGcs, 3, 15)) / 12.0;
        double onset = Complications.Info(ComplicationKind.IntracranialHaemorrhage).OnsetSeconds;
        double grown = NewBleedFraction + (1 - NewBleedFraction) * Math.Clamp(seconds / onset, 0, 1);
        double Size(double min, double max, double step) =>
            Math.Round((min + (max - min) * severity * grown) / step, MidpointRounding.AwayFromZero) * step;
        return kind switch
        {
            BleedKind.Epidural => new IntracranialBleed(kind, side, Size(EpiduralMinMm, EpiduralMaxMm, 0.5), EpiduralAzimuthDeg, EpiduralElevationDeg),
            // After a lytic the bleed is lobar (amyloid-like); otherwise a spontaneous bleed is deep (hypertensive).
            BleedKind.Intraparenchymal => IntracranialBleed.Intraparenchymal(side, Size(IphMinMl, IphMaxMl, 1),
                order.LyticGiven ? ParenchymalSite.Lobar : ParenchymalSite.Deep),
            BleedKind.Contusion => IntracranialBleed.Contusion(side, Size(ContusionMinMl, ContusionMaxMl, 1)),
            BleedKind.Subarachnoid or BleedKind.SubarachnoidBasal =>
                HeadBleed with { Kind = kind, Side = side, ThicknessMm = Size(SubarachnoidMinMm, SubarachnoidMaxMm, 0.5) },
            BleedKind.Intraventricular =>
                HeadBleed with { Kind = kind, Side = side, ThicknessMm = Size(IntraventricularMinMm, IntraventricularMaxMm, 0.5) },
            _ => HeadBleed with { Side = side, ThicknessMm = Size(SubduralMinMm, SubduralMaxMm, 0.5) },
        };
    }

    /// <summary>
    /// The bleed type when the scenario chose none: epidural after a head injury (a scalp bleed) below <see cref="EpiduralBelowAgeYears"/>
    /// without lytics; a bleed after lytics is <see cref="LyticBleedKind"/>; else acute subdural.
    /// </summary>
    private static BleedKind RuleKind(SimImagingRequest order)
    {
        if (order.LyticGiven) return LyticBleedKind;
        bool headInjury = order.Bleeds.Any(b => b.Site == BleedSite.Scalp);
        return headInjury && order.Patient.AgeYears < EpiduralBelowAgeYears ? BleedKind.Epidural : BleedKind.AcuteSubdural;
    }

    /// <summary>The bleed a lytic causes: an intraparenchymal haematoma, lobar (D198; an acute subdural before).</summary>
    private const BleedKind LyticBleedKind = BleedKind.Intraparenchymal;

    private static BleedSide Side(SimBodySide side) => side == SimBodySide.Left ? BleedSide.Left : BleedSide.Right;

    /// <summary>
    /// Views per rotation: with one sub-ray, 360 views leave moiré across the brain (1 mm pixels against the skull) and over the
    /// liver; 720 (head) and 540 (body, 2 mm pixels) clear it, measured on the anatomy (D162).
    /// </summary>
    public const int HeadViews = 720, BodyViews = 540;

    /// <summary>Preview with every requested slice reconstructed, one sub-ray and the region's views (D162: ~0.2-0.3 s a slice on 16 cores).</summary>
    public static SimulationRecipe RecipeFor(SimImagingRegion region) => SimulationRecipe.Preview with
    {
        Name = "Sim Med", CentralSliceOnly = false, DetectorSubRays = 1, FocalSpotSubRays = 1,
        Views = region == SimImagingRegion.Head ? HeadViews : BodyViews,
    };

    /// <summary>
    /// The voxel head's recipe (D178): the head recipe with the scanner's slice profile, thin rows combined after the log with a
    /// Gaussian of FWHM 1.05 x 5 mm (D170), because a real patient changes from row to row and one centre row per slice reads like a
    /// thin slice (noisy bone edges, no partial volume). Scatter stays off (voxel runs refuse it). D185: Keys cubic rebinning and filtered
    /// views upsampled 4 times before backprojection, which remove the fringes linear interpolation drew across the posterior fossa.
    /// </summary>
    public static SimulationRecipe VoxelHeadRecipe { get; } = RecipeFor(SimImagingRegion.Head) with
    {
        Name = "Sim Med (real head)", Matrix = 512, SliceProfileSamples = null, SliceProfile = SliceProfileShape.Gaussian, SliceProfileInBasis = true,
        Rebinning = RebinInterpolation.Cubic, FilteredUpsampling = 4,
    };

    /// <summary>
    /// The voxel body's recipe (D208): the voxel head's (512², Gaussian slice profile on the basis images, Keys cubic rebinning, filtered
    /// views upsampled) with <see cref="VoxelBodyViews"/> views, measured against RATIC 12358's own series.
    /// </summary>
    public static SimulationRecipe VoxelBodyRecipe { get; } = VoxelHeadRecipe with { Name = "Sim Med (real body)", Views = VoxelBodyViews };

    /// <summary>
    /// The voxel body's recipe once its organ labels are here (D218, D221): <see cref="VoxelBodyRecipe"/> with the scanner's scatter, a
    /// Monte Carlo through the labelled body (24 sparse views, 1.3-8 x 10^5 histories each, stopping at 1 HU of reconstructed scatter
    /// noise, smoothed along the kernel model's shape) and the kernel scatter correction, which leaves the realistic slightly
    /// over-corrected residue (+5 to +7 HU at the centre, as D218's 2-8 x 10^5 at 0.5 HU, in under half the histories). Without the labels
    /// enhanced organs would be transported as bone, so a body without them keeps <see cref="VoxelBodyRecipe"/>.
    /// </summary>
    public static SimulationRecipe VoxelBodyScatterRecipe { get; } = VoxelBodyRecipe with
    {
        Name = "Sim Med (real body, scatter)",
        Scatter = ScatterModel.MonteCarlo,
        ScatterOptions = new CtScatterOptions
        {
            SparseViews = 24, MinHistoriesPerView = 130_000, MaxHistoriesPerView = 800_000, TargetHu = 1.0, RatioSmoothing = true, RowSmoothingAspect = 1.5,
        },
        ScatterCorrection = VoxelBodyRecipe.ScatterCorrection with { Enabled = true },
    };

    /// <summary>Views per rotation of the voxel body (D208).</summary>
    public const int VoxelBodyViews = 720;

    /// <summary>
    /// The voxel body's mAs (D208): the noise of RATIC 12358's own series averaged to 5 mm (liver, fat, muscle), on top of what the phantom
    /// keeps of the source's noise.
    /// </summary>
    public const double VoxelBodyMas = 100.0;

    /// <summary>
    /// The water path hardening the voxel body's anchor tissues (D208): measured against RATIC 12358's own series, where the default 100 mm
    /// (a head) read enhanced organs and bone 6-11 % low and fat 7 HU high; 175 mm (about half this body's water-equivalent diameter and a
    /// little more) brings them within a few HU.
    /// </summary>
    public const double VoxelBodyAnchorWaterMm = 175.0;

    /// <summary>
    /// The voxel body's display field (D208): the source's own (512 × 0.702 mm = 359 mm), which the phantom fills from side to side at the hips.
    /// </summary>
    public const double VoxelBodyFovMm = 360.0;

    /// <summary>The findings of a body imaged on the voxel body (<see cref="VoxelBodyNote"/> adds the source).</summary>
    public const string VoxelBodyNoteStart =
        "Simulated contrast-enhanced CT (portal venous phase) of a real adult abdomen and pelvis, lower chest to upper thighs (a trauma scan read as "
        + "normal). This patient's injuries, bleeding and body size are not shown yet; the hips' outer edges are cut flat where the source scan's "
        + "field of view ended.";

    /// <summary>What a trauma series adds: the part above the real body is the baseline phantom.</summary>
    public const string TraumaUpperNote = " Head, neck and chest: simulated CT of the baseline adult male phantom (a separate series).";

    /// <summary>The findings for a body imaged on <paramref name="file"/> as acquired (portal venous phase).</summary>
    public static string VoxelBodyNote(SimRadPhantomFile file) => VoxelBodyNoteStart + " Anatomy: " + file.Source + ".";

    /// <summary>The findings for a body imaged on <paramref name="file"/> at <paramref name="phase"/> (D219): <see cref="VoxelBodyNote(SimRadPhantomFile)"/> naming the phase.</summary>
    public static string VoxelBodyNote(SimRadPhantomFile file, ContrastPhase phase)
    {
        ArgumentNullException.ThrowIfNull(file);
        return InPhase(VoxelBodyNoteStart, phase) + MadeFromSource(phase) + " Anatomy: " + file.Source + ".";
    }

    /// <summary>How the findings name the source's own phase; <see cref="InPhase"/> swaps it for another.</summary>
    private const string PortalVenousScan = "contrast-enhanced CT (portal venous phase)";

    /// <summary><paramref name="text"/> (written for the portal venous phase) naming <paramref name="phase"/> instead.</summary>
    private static string InPhase(string text, ContrastPhase phase) => phase == ContrastPhase.PortalVenous ? text
        : text.Replace(PortalVenousScan, phase == ContrastPhase.NonContrast ? "non-contrast CT" : "contrast-enhanced CT (" + SimRadContrastPhases.Words(phase) + ")",
            StringComparison.Ordinal);

    /// <summary>What a phase other than the source's adds: how it was made (D217).</summary>
    private static string MadeFromSource(ContrastPhase phase) => phase switch
    {
        ContrastPhase.PortalVenous => "",
        ContrastPhase.NonContrast => " The contrast was taken out of the source's portal venous scan (each organ and vessel set to its published unenhanced CT number).",
        _ => " The " + SimRadContrastPhases.Words(phase) + " was made from the source's portal venous scan (each organ's and vessel's iodine scaled to published values).",
    };

    /// <summary>The contrast phase <paramref name="order"/> is imaged in on the voxel body (<see cref="SimRadContrastPhases"/>, D219).</summary>
    public static ContrastPhase PhaseFor(SimImagingRequest order)
    {
        ArgumentNullException.ThrowIfNull(order);
        return SimRadContrastPhases.For(order.Study);
    }

    /// <summary>
    /// True when <paramref name="order"/> is imaged on the voxel body here (D208, D219): it covers the order's region
    /// (<see cref="UsesVoxelBody"/>), the body is here, and either its organ labels are (any phase) or the order is portal venous (the
    /// source as acquired, before the labels arrive). A non-contrast body order waits for the labels on the mesh.
    /// </summary>
    public static bool ImagesVoxelBody(SimImagingRequest order, CtVoxelVolume? body, BodyLabels? labels) =>
        body is not null && UsesVoxelBody(order) && (labels is not null || PhaseFor(order) == ContrastPhase.PortalVenous);

    /// <summary>
    /// The voxel body for <paramref name="order"/> (D219): its liver injuries painted into the source first (<see cref="PaintedBodyFor"/>:
    /// the painter's CT numbers are calibrated on portal-venous injuries), then the whole body taken to the order's phase
    /// (<see cref="ContrastPhases.At(PaintedBody, BodyLabels, ContrastPhase, double)"/>): painted blood carries no iodine at any phase, a
    /// contrast blush follows the phase. Even portal venous is a new volume (its iodine as iodine, D217).
    /// </summary>
    public static ContrastPhantom PhasedBody(CtVoxelVolume body, BodyLabels labels, SimImagingRequest order)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(labels);
        return ContrastPhases.At(PaintedBodyFor(body, labels, order), labels, PhaseFor(order), VoxelBodyAnchorWaterMm);
    }

    /// <summary>The liver injuries of <paramref name="order"/> (contract v4, D207); none on a v1-v3 order.</summary>
    public static IReadOnlyList<SimImagingInjury> LiverInjuriesOf(SimImagingRequest order)
    {
        ArgumentNullException.ThrowIfNull(order);
        return order.Injuries?.Where(i => i.Kind == InternalInjuryKind.LiverLaceration).ToList() ?? [];
    }

    /// <summary>
    /// What to paint into the real body for <paramref name="order"/> (D209, D215): one <see cref="LiverLaceration"/> per liver injury
    /// (its grade, a contrast blush while it actively bleeds) and one <see cref="Haemoperitoneum"/> of all the blood they have lost (from
    /// 1 mL), as <see cref="BodyLesions.LiverInjury"/> gives for one injury. Seeded from the order id, so the same order paints the same
    /// injury. The liver's bleed is also in the order's <c>Bleeds</c> (<see cref="BleedSite.Liver"/>); that one is not painted again.
    /// </summary>
    public static IReadOnlyList<BodyInjury> BodyInjuriesFor(SimImagingRequest order)
    {
        IReadOnlyList<SimImagingInjury> liver = LiverInjuriesOf(order);
        if (liver.Count == 0) return [];
        int seed = Math.Max(1, order.OrderId);
        var injuries = new List<BodyInjury>();
        for (int n = 0; n < liver.Count; n++)
            injuries.Add(new LiverLaceration(Math.Clamp(liver[n].Grade, 1, 5), seed + n, liver[n].ActivelyBleeding));
        double blood = liver.Sum(i => Math.Max(0, i.BloodLostMl));
        if (blood >= 1 && double.IsFinite(blood)) injuries.Add(new Haemoperitoneum(blood, seed));
        return injuries;
    }

    /// <summary>
    /// <paramref name="body"/> with <paramref name="order"/>'s liver injuries painted in (<see cref="BodyInjuriesFor"/>); the body itself
    /// when there are none or the organ labels are not here yet (so its cache keys are unchanged).
    /// </summary>
    public static CtVoxelVolume PaintBody(CtVoxelVolume body, BodyLabels? labels, SimImagingRequest order)
    {
        ArgumentNullException.ThrowIfNull(body);
        return labels is null ? body : PaintedBodyFor(body, labels, order).Volume;
    }

    /// <summary>
    /// <paramref name="body"/> with <paramref name="order"/>'s liver injuries painted in and any contrast blush listed (D219); the body
    /// itself and no blush without injuries.
    /// </summary>
    public static PaintedBody PaintedBodyFor(CtVoxelVolume body, BodyLabels labels, SimImagingRequest order)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(labels);
        IReadOnlyList<BodyInjury> injuries = BodyInjuriesFor(order);
        return injuries.Count == 0 ? new PaintedBody(body, []) : BodyLesions.Paint(body, labels, injuries);
    }

    private static string Roman(int grade) => Math.Clamp(grade, 1, 5) switch { 1 => "I", 2 => "II", 3 => "III", 4 => "IV", _ => "V" };

    /// <summary>About <paramref name="ml"/> mL, rounded to 10 mL below 100 and to 50 mL from it.</summary>
    private static string AboutMl(double ml) =>
        (ml < 100 ? Math.Round(ml / 10) * 10 : Math.Round(ml / 50) * 50).ToString("0", CultureInfo.InvariantCulture) + " mL";

    /// <summary>The liver injuries in words: "an AAST grade III liver laceration, about 600 mL of free blood (haemoperitoneum), still bleeding".</summary>
    private static string LiverInjuryWords(SimImagingRequest order)
    {
        IReadOnlyList<SimImagingInjury> liver = LiverInjuriesOf(order);
        string grades = string.Join(" and ", liver.Select(i => "an AAST grade " + Roman(i.Grade) + " liver laceration"));
        double blood = liver.Sum(i => Math.Max(0, i.BloodLostMl));
        return grades + (blood >= 1 ? ", about " + AboutMl(blood) + " of free blood (haemoperitoneum)" : ", no free blood yet")
            + (liver.Any(i => i.ActivelyBleeding) ? ", still bleeding" : "");
    }

    /// <summary>The findings of a real body with <paramref name="order"/>'s liver injuries painted in (<see cref="VoxelBodyInjuryNoteStart"/> first).</summary>
    public static string VoxelBodyInjuryNote(SimImagingRequest order, SimRadPhantomFile file) =>
        VoxelBodyInjuryNote(order, file, ContrastPhase.PortalVenous);

    /// <summary>
    /// <see cref="VoxelBodyInjuryNote(SimImagingRequest, SimRadPhantomFile)"/> at <paramref name="phase"/> (D219): the phase named, and
    /// active bleeding as that phase shows it (no blush without contrast, a pooled blush on a delayed phase).
    /// </summary>
    public static string VoxelBodyInjuryNote(SimImagingRequest order, SimRadPhantomFile file, ContrastPhase phase)
    {
        ArgumentNullException.ThrowIfNull(file);
        string shown = LiverShownWords(order, phase);
        string liverWords = phase == ContrastPhase.NonContrast
            ? ". The source patient's fatty liver was brightened to a typical liver so the injury shows as it would; without contrast a fresh laceration "
                + "is hard to tell from the liver around it. "
            : ". The source patient's fatty liver was brightened to a typical enhancing liver (about 98 HU) so the injury shows as it would. ";
        return InPhase(VoxelBodyInjuryNoteStart, phase) + shown + liverWords
            + "Other injuries and body size are not shown yet; the hips' outer edges are cut flat where the source scan's field of view ended."
            + MadeFromSource(phase) + " Anatomy: " + file.Source + ".";
    }

    /// <summary>
    /// The painted liver injuries of <paramref name="order"/> as <paramref name="phase"/> shows them: "an AAST grade III laceration of the right
    /// lobe of the liver, haemoperitoneum of about 600 mL (…), and active contrast extravasation (…)".
    /// </summary>
    public static string LiverShownWords(SimImagingRequest order, ContrastPhase phase)
    {
        IReadOnlyList<SimImagingInjury> liver = LiverInjuriesOf(order);
        double blood = liver.Sum(i => Math.Max(0, i.BloodLostMl));
        string bleeding = !liver.Any(i => i.ActivelyBleeding) ? ", no active extravasation"
            : phase switch
            {
                ContrastPhase.NonContrast => ", and active bleeding, which shows no blush without contrast",
                ContrastPhase.Delayed => ", and active contrast extravasation (a blush that has pooled into the haematoma by this delayed phase: it is still bleeding)",
                _ => ", and active contrast extravasation (a blush: it is still bleeding)",
            };
        return string.Join(" and ", liver.Select(i => "an AAST grade " + Roman(i.Grade) + " laceration of the right lobe of the liver"))
            + (blood >= 1 ? ", haemoperitoneum of about " + AboutMl(blood) + " (perihepatic space and Morison's pouch first, then the right gutter and pelvis)" : "")
            + bleeding;
    }

    /// <summary>How <see cref="VoxelBodyInjuryNote"/> starts.</summary>
    public const string VoxelBodyInjuryNoteStart =
        "Simulated contrast-enhanced CT (portal venous phase) of a real adult abdomen and pelvis, lower chest to upper thighs, with this patient's "
        + "liver injury shown as ";

    /// <summary>
    /// What the findings add when <paramref name="order"/> has a liver injury the scan does not show (the mesh anatomy, or the real body
    /// before its organ labels are here); empty without one or for a head study.
    /// </summary>
    public static string InjuryNotShownNote(SimImagingRequest order, bool realBody = false)
    {
        ArgumentNullException.ThrowIfNull(order);
        if (LiverInjuriesOf(order).Count == 0 || order.Region is SimImagingRegion.Head or SimImagingRegion.HeadAndNeck) return "";
        return " This patient's liver injury (" + LiverInjuryWords(order) + ") is not shown on this scan: "
            + (realBody ? "the real body's organ labels are still being downloaded."
                : "injuries are painted only into the real body, which abdomen-and-pelvis and trauma CTs use.");
    }

    /// <summary>What a non-contrast body order on the mesh says while the real body's organ labels are downloaded (D219).</summary>
    public const string BodyWaitsForLabelsNote =
        " The real body is used for this non-contrast scan once its organ labels have downloaded (they take its contrast out).";

    /// <summary>
    /// True when the voxel body covers <paramref name="order"/>'s region (D208, D219): studies of the abdomen and pelvis and trauma CTs,
    /// with or without contrast (the phase comes from <see cref="PhaseFor"/>; user 2026-12-03: non-contrast orders kept the mesh until the
    /// body could be de-enhanced, which D217 added). Chest-only, head and head-and-neck orders keep the mesh or the head: the source stops
    /// below the lung apices. Whether the body is actually used also depends on what is here (<see cref="ImagesVoxelBody"/>).
    /// </summary>
    public static bool UsesVoxelBody(SimImagingRequest order)
    {
        ArgumentNullException.ThrowIfNull(order);
        return order.Region is SimImagingRegion.AbdomenAndPelvis or SimImagingRegion.WholeBody;
    }

    private readonly Func<ComputeOptions> _compute;
    private readonly Func<CtVoxelVolume?> _voxelHead;
    private readonly Func<CtVoxelVolume?> _voxelBody;
    private readonly Func<BodyLabels?> _bodyLabels;
    private readonly Func<CtVoxelVolume?> _person;
    private readonly Func<BodyLabels?> _personLabels;
    private readonly Func<CtVoxelVolume?> _man;
    private readonly Func<BodyLabels?> _manLabels;

    /// <summary>
    /// A CT modality using this computer's compute choice (<paramref name="compute"/>), the voxel head (<paramref name="voxelHead"/>),
    /// the voxel body (<paramref name="voxelBody"/>) and its organ labels (<paramref name="bodyLabels"/>, D215), and the female whole-body
    /// phantom (<paramref name="person"/>) and its labels (<paramref name="personLabels"/>, D231), and the male one (<paramref name="man"/>,
    /// <paramref name="manLabels"/>, D261), each null when not here yet; tests pass
    /// their own. The app's compute choice keeps the scatter kernel tables in the simulation cache (as Studies' jobs do), so the body's
    /// scatter correction builds them once per computer, not once per session (D221).
    /// </summary>
    public SimRadCt(Func<ComputeOptions>? compute = null, Func<CtVoxelVolume?>? voxelHead = null, Func<CtVoxelVolume?>? voxelBody = null,
        Func<BodyLabels?>? bodyLabels = null, Func<CtVoxelVolume?>? person = null, Func<BodyLabels?>? personLabels = null,
        Func<CtVoxelVolume?>? man = null, Func<BodyLabels?>? manLabels = null)
    {
        _compute = compute ?? (() => ComputeSetup.Options() with
        {
            ScatterKernels = new DirectoryScatterKernelCache(SimulationStore.Default.ScatterKernelsRoot),
        });
        _voxelHead = voxelHead ?? (() => SimRadVoxelPhantoms.ForApp().LoadOrStartDownload(SimRadVoxelPhantoms.Head));
        _voxelBody = voxelBody ?? (() => SimRadVoxelPhantoms.ForApp().LoadOrStartDownload(SimRadVoxelPhantoms.Body));
        _bodyLabels = bodyLabels ?? (() => SimRadVoxelPhantoms.ForApp().LoadBodyLabelsOrStartDownload());
        _person = person ?? (() => SimRadVoxelPhantoms.ForApp().LoadOrStartDownload(SimRadVoxelPhantoms.Person));
        _personLabels = personLabels ?? (() => SimRadVoxelPhantoms.ForApp().LoadPersonLabelsOrStartDownload());
        _man = man ?? (() => SimRadVoxelPhantoms.ForApp().LoadOrStartDownload(SimRadVoxelPhantoms.Man));
        _manLabels = manLabels ?? (() => SimRadVoxelPhantoms.ForApp().LoadManLabelsOrStartDownload());
    }

    public string Modality => "CT";

    public async Task<SimImagingResult?> MakeAsync(SimRadJob job, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(job);
        // D231: a woman's studies all come from the female whole-body phantom once it and its labels are here (both are asked for, so both
        // downloads start); until then, and for every other patient, the male setup below.
        // D261: a man's from the male one the same way.
        (Func<CtVoxelVolume?> load, Func<BodyLabels?> loadLabels) = IsMan(job.Request) ? (_man, _manLabels) : (_person, _personLabels);
        if (UsesPerson(job.Request) && load() is { } person && loadLabels() is { } personLabels && SimRadVoxelRegions.HasLandmarks(personLabels))
            return await MakePersonAsync(job, person, personLabels, cancellationToken).ConfigureAwait(false);
        CtVoxelVolume? head = job.Request.Region == SimImagingRegion.Head ? _voxelHead() : null;
        CtVoxelVolume? body = UsesVoxelBody(job.Request) ? _voxelBody() : null;
        // Every body order needs the labels now (D219: they take the body to its phase); asking starts their download when missing.
        BodyLabels? labels = body is not null ? _bodyLabels() : null;
        bool onBody = ImagesVoxelBody(job.Request, body, labels);
        // Painting and phasing take seconds (D215, D219): they run in the background while a trauma CT's first (mesh) series is made, and
        // the body's series takes the phased volume and its iodine (same key, version and extent, so the same acquisition as Series gives).
        Task<ContrastPhantom>? phasing = onBody && labels is not null
            ? Task.Run(() => PhasedBody(body!, labels, job.Request), cancellationToken) : null;
        IReadOnlyList<SimRadCtSeries> series = Plan(job, head, onBody ? body : null, labels);
        string studyKey = "simmed-ct-" + Path.GetFileName(job.OutputFolder);
        OperatorSet operators = ComputeResolver.Resolve(_compute());
        // D222: a trauma CT's series are made side by side (the mesh series mostly on the GPU while the body's primary is projected on
        // the CPU), each with its own pipeline and cache, so each image is the one it would be alone; one failing cancels the other.
        using var failed = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        async Task MakeSeriesAsync(int i)
        {
            try
            {
                SimRadCtSeries s = series[i];
                if (phasing is not null && ReferenceEquals(s.Request.VoxelBase, body))
                    s = WithPhantom(s, await phasing.ConfigureAwait(false), labels!);
                // D256: one thin acquisition per series, every output series made from it
                (CtAcquisitionRequest thin, double zMin, double zMax) = ThinOf(s.Request);
                await RunDerivedSeriesAsync(job, s with { Request = thin }, zMin, zMax, i * CtOutputs.Count, series.Count * CtOutputs.Count, operators, studyKey,
                    failed.Token).ConfigureAwait(false);
            }
            catch
            {
                await failed.CancelAsync().ConfigureAwait(false);
                throw;
            }
        }
        // a series cancelled because the other failed ends Canceled, so the failure is the exception that surfaces
        await Task.WhenAll(Enumerable.Range(0, series.Count).Select(MakeSeriesAsync)).ConfigureAwait(false);
        return new SimImagingResult(job.OutputFolder, Findings(job.Request, head, body, labels));
    }

    /// <summary>
    /// <paramref name="request"/> (5 mm slices over a range) as the thin acquisition every series is made from (D256): <see cref="ThinSliceMm"/>
    /// slices covering the range and the thickest output's profile beyond each end (inside a voxel phantom's grid), with the range itself.
    /// </summary>
    public static (CtAcquisitionRequest Thin, double ZMinMm, double ZMaxMm) ThinOf(CtAcquisitionRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        double zMin = request.SliceZMm.Min() - SliceMm / 2, zMax = request.SliceZMm.Max() + SliceMm / 2;
        double reach = CtSeriesDerivation.ProfileReachMm(CtOutputs.Max(o => o.ThicknessMm), VoxelHeadRecipe.GaussianSliceFwhmRatio);
        double lo = zMin - reach, hi = zMax + reach;
        if (request.VoxelBase is { } v) { lo = Math.Max(lo, v.Bounds.Min.Z + ThinSliceMm / 2); hi = Math.Min(hi, v.Bounds.Max.Z - ThinSliceMm / 2); }
        int count = Math.Max(1, (int)Math.Floor((hi - lo) / ThinSliceMm) + 1);
        double first = (lo + hi) / 2 - (count - 1) * ThinSliceMm / 2;
        return (request with { SliceZMm = [.. Enumerable.Range(0, count).Select(k => first + k * ThinSliceMm)], SliceThicknessMm = ThinSliceMm }, zMin, zMax);
    }

    /// <summary>
    /// Simulates <paramref name="s"/> (a thin acquisition, D256) with its own pipeline and cache and writes every <see cref="CtOutputs"/>
    /// series made from it over <paramref name="zMinMm"/> to <paramref name="zMaxMm"/>, as series <paramref name="firstIndex"/> + 1 … of
    /// <paramref name="total"/> in one study, each in its own numbered sub-folder.
    /// </summary>
    private static async Task RunDerivedSeriesAsync(SimRadJob job, SimRadCtSeries s, double zMinMm, double zMaxMm, int firstIndex, int total,
        OperatorSet operators, string studyKey, CancellationToken token)
    {
        var pipeline = new CtAcquisitionPipeline(operators, new InMemoryStageCache());
        CtAcquisitionResult result = await Task.Run(() => pipeline.Run(s.Request, null, token), token).ConfigureAwait(false);
        string prefix = total > CtOutputs.Count ? s.Description + " " : "";
        // the series are made and written side by side (each its own folder and files)
        await Task.WhenAll(Enumerable.Range(0, CtOutputs.Count).Select(o => Task.Run(async () =>
        {
            token.ThrowIfCancellationRequested();
            SimRadCtOutput output = CtOutputs[o];
            (CtImageVolume images, CtReformatGeometry? reformat) = DeriveOutput(result.Volume, output, zMinMm, zMaxMm);
            int index = firstIndex + o;
            string folder = Path.Combine(job.OutputFolder, (index + 1).ToString(CultureInfo.InvariantCulture) + "-"
                + string.Concat((prefix + output.Name).Select(ch => char.IsLetterOrDigit(ch) || ch == '.' ? ch : '-')));
            var dicom = new SimulationDicomRequest(images, s.Request.Unit.Name, s.Request.Kv, s.Request.MAs, images.Kernel, "HFS",
                job.Request.Study.Name, prefix + output.Name, result.Fingerprint.ToJson(), folder)
            {
                ImageComments = "Sim Med order " + job.Request.OrderId.ToString(CultureInfo.InvariantCulture) + ": " + s.Anatomy,
                StudyKey = studyKey,
                SeriesNumber = index + 1,
                Reformat = reformat,
            };
            await DicomSimulationWriter.WriteAsync(dicom, null, token).ConfigureAwait(false);
        }, token))).ConfigureAwait(false);
    }
    /// <summary>
    /// The findings of <paramref name="order"/> imaged on <paramref name="head"/> or <paramref name="body"/> (each null when the mesh is
    /// used) with <paramref name="labels"/> (the body's organ labels, null when not here): what is real, what is painted, what is not shown.
    /// </summary>
    public static string Findings(SimImagingRequest order, CtVoxelVolume? head, CtVoxelVolume? body, BodyLabels? labels)
    {
        ArgumentNullException.ThrowIfNull(order);
        string trauma = order.Region == SimImagingRegion.WholeBody ? TraumaUpperNote : "";
        if (ImagesVoxelBody(order, body, labels))
        {
            if (labels is null) return VoxelBodyNote(SimRadVoxelPhantoms.Body) + trauma + InjuryNotShownNote(order, realBody: true);
            ContrastPhase phase = PhaseFor(order);
            return BodyInjuriesFor(order).Count > 0
                ? VoxelBodyInjuryNote(order, SimRadVoxelPhantoms.Body, phase) + trauma
                : VoxelBodyNote(SimRadVoxelPhantoms.Body, phase) + trauma;
        }
        if (body is not null && UsesVoxelBody(order)) return BaselineNote + BodyWaitsForLabelsNote + InjuryNotShownNote(order, realBody: true);
        if (head is null || order.Region != SimImagingRegion.Head) return BaselineNote + InjuryNotShownNote(order);
        return HeadBleedFor(order) is { } bleed ? BleedNote(bleed) + " Anatomy: " + SimRadVoxelPhantoms.Head.Source + "."
            : VoxelHeadNote(SimRadVoxelPhantoms.Head);
    }

    /// <summary>
    /// The series of <paramref name="job"/>: one (<see cref="Acquisition"/>), unless the order images the real body (D208): then the voxel
    /// body, and for a trauma CT first the baseline phantom from the vertex down to below the lung bases (the part the real body lacks).
    /// With the body's organ labels (<paramref name="bodyLabels"/>) the order's liver injuries are painted into the body first and the body
    /// is taken to the order's contrast phase (<see cref="PhasedBody"/>, D215, D219); without them only a portal-venous order images the
    /// body (as acquired, unpainted) and a non-contrast one keeps the mesh.
    /// </summary>
    public static IReadOnlyList<SimRadCtSeries> Series(SimRadJob job, CtVoxelVolume? voxelHead = null, CtVoxelVolume? voxelBody = null,
        BodyLabels? bodyLabels = null)
    {
        ArgumentNullException.ThrowIfNull(job);
        IReadOnlyList<SimRadCtSeries> plan = Plan(job, voxelHead, voxelBody, bodyLabels);
        if (bodyLabels is null || !ImagesVoxelBody(job.Request, voxelBody, bodyLabels)) return plan;
        ContrastPhantom phased = PhasedBody(voxelBody!, bodyLabels, job.Request);
        return [.. plan.Select(s => ReferenceEquals(s.Request.VoxelBase, voxelBody) ? WithPhantom(s, phased, bodyLabels) : s)];
    }

    /// <summary>
    /// The body series of a plan with its phased volume and iodine in place of the unphased body (D219), and its scatter (D221): the
    /// <see cref="VoxelBodyScatterRecipe"/> with the organ labels and the iodine that the scatter's tissue map reads.
    /// </summary>
    private static SimRadCtSeries WithPhantom(SimRadCtSeries series, ContrastPhantom phased, BodyLabels labels) =>
        series with
        {
            Request = series.Request with
            {
                VoxelBase = phased.Volume, VoxelIodine = phased.Iodine, VoxelLabels = labels, Recipe = VoxelBodyScatterRecipe,
            },
        };

    /// <summary>
    /// <see cref="Series"/> before the body is painted and phased: the body series holds <paramref name="voxelBody"/> itself (MakeAsync swaps
    /// in the phased volume when the background work is done). Its phantom name and image comments name the phase when the labels are here.
    /// </summary>
    private static IReadOnlyList<SimRadCtSeries> Plan(SimRadJob job, CtVoxelVolume? voxelHead, CtVoxelVolume? voxelBody, BodyLabels? bodyLabels)
    {
        SimImagingRequest r = job.Request;
        string name = r.Study.Name;
        if (!ImagesVoxelBody(r, voxelBody, bodyLabels))
            return [new SimRadCtSeries(Acquisition(job, voxelHead), name,
                voxelHead is not null && r.Region == SimImagingRegion.Head ? "real head " + voxelHead.KeyAtVersion : "baseline phantom", "1-Series")];
        ContrastPhase? phase = bodyLabels is null ? null : PhaseFor(r);
        string anatomy = "real body " + voxelBody!.KeyAtVersion + (phase is { } p ? ", " + SimRadContrastPhases.Words(p) : "");
        var body = new SimRadCtSeries(VoxelBodyAcquisition(voxelBody, r.OrderId, phase), "Chest, abdomen and pelvis", anatomy, "2-Body");
        if (r.Region != SimImagingRegion.WholeBody) return [body with { Description = name }];
        double top = SimRadRegions.ZRange(job.Anatomy, SimImagingRegion.WholeBody).ZMaxMm;
        double bottom = SimRadRegions.ZRange(job.Anatomy, SimImagingRegion.Chest).ZMinMm;
        return [new SimRadCtSeries(MeshAcquisition(job, bottom, top), "Head, neck and chest", "baseline phantom", "1-HeadNeckChest"), body];
    }

    /// <summary>
    /// The acquisition for <paramref name="job"/>: the region's crop, slice centres every 5 mm across it, head or body technique; a head
    /// on <paramref name="voxelHead"/> when given (D178).
    /// </summary>
    public static CtAcquisitionRequest Acquisition(SimRadJob job, CtVoxelVolume? voxelHead = null)
    {
        ArgumentNullException.ThrowIfNull(job);
        SimImagingRequest r = job.Request;
        bool head = r.Region == SimImagingRegion.Head;
        if (head && voxelHead is not null) return VoxelHeadAcquisition(CtLesions.Paint(voxelHead, BleedsFor(r), FracturesFor(r)).Volume, r.OrderId); // D186, D198
        (double z0, double z1) = SimRadRegions.ZRange(job.Anatomy, r.Region);
        return MeshAcquisition(job, z0, z1);
    }

    /// <summary>The mesh anatomy from <paramref name="z0"/> to <paramref name="z1"/> (anatomy mm) with the region's technique.</summary>
    private static CtAcquisitionRequest MeshAcquisition(SimRadJob job, double z0, double z1)
    {
        SimImagingRequest r = job.Request;
        bool head = r.Region == SimImagingRegion.Head;
        PhantomDefinition phantom = AnatomicalPhantoms.ToPhantomDefinition(job.Anatomy, z0, z1);
        return new CtAcquisitionRequest
        {
            Phantom = phantom,
            Unit = BuiltInDefinitions.Units.Get(UnitKey),
            Kv = Kv,
            MAs = head ? HeadMas : BodyMas,
            Recipe = RecipeFor(r.Region),
            SliceZMm = SliceCentres(z1 - z0),
            SliceThicknessMm = SliceMm,
            FieldOfViewMm = head ? HeadFovMm : BodyFovMm,
            Kernel = head ? FbpKernel.HeadStandard : FbpKernel.Standard, // D171: heads read with a head kernel, as scanners do
            Seed = (ulong)Math.Max(1, r.OrderId),
        };
    }

    /// <summary>
    /// A head study on the voxel phantom (D178): 5 mm slices across the scanned head (a half-slice in from each end, so the end slices'
    /// profiles stay inside the scan), head technique, HeadStandard kernel, the slice-profile recipe.
    /// </summary>
    public static CtAcquisitionRequest VoxelHeadAcquisition(CtVoxelVolume head, int orderId)
    {
        ArgumentNullException.ThrowIfNull(head);
        double z0 = head.Bounds.Min.Z + SliceMm / 2, z1 = head.Bounds.Max.Z - SliceMm / 2;
        double middle = (z0 + z1) / 2;
        return new CtAcquisitionRequest
        {
            Phantom = new PhantomDefinition(1, head.Key, head.Version, "Real head (" + head.KeyAtVersion + ")", "", [new PhantomModule("patient", [])]),
            VoxelBase = head,
            Unit = BuiltInDefinitions.Units.Get(UnitKey),
            Kv = Kv,
            MAs = VoxelHeadMas,
            Recipe = VoxelHeadRecipe,
            SliceZMm = SliceCentres(z1 - z0).Select(z => z + middle).ToArray(),
            SliceThicknessMm = SliceMm,
            FieldOfViewMm = HeadFovMm,
            Kernel = FbpKernel.HeadStandard,
            Seed = (ulong)Math.Max(1, orderId),
        };
    }

    /// <summary>
    /// A body study on the voxel body (D208): 5 mm slices across the scanned body (a half-slice in from each end), the voxel body's
    /// technique, Standard kernel and field. <paramref name="body"/> may carry painted injuries. With <paramref name="phase"/> (D219: the
    /// body was taken to that contrast phase) the phantom's name says so; the caller sets <c>VoxelIodine</c>.
    /// </summary>
    public static CtAcquisitionRequest VoxelBodyAcquisition(CtVoxelVolume body, int orderId, ContrastPhase? phase = null)
    {
        ArgumentNullException.ThrowIfNull(body);
        double z0 = body.Bounds.Min.Z + SliceMm / 2, z1 = body.Bounds.Max.Z - SliceMm / 2;
        double middle = (z0 + z1) / 2;
        string name = "Real body (" + body.KeyAtVersion + (phase is { } p ? ", " + SimRadContrastPhases.Words(p) : "") + ")";
        return new CtAcquisitionRequest
        {
            Phantom = new PhantomDefinition(1, body.Key, body.Version, name, "", [new PhantomModule("patient", [])]),
            VoxelBase = body,
            VoxelAnchorHardeningWaterMm = VoxelBodyAnchorWaterMm,
            Unit = BuiltInDefinitions.Units.Get(UnitKey),
            Kv = Kv,
            MAs = VoxelBodyMas,
            Recipe = VoxelBodyRecipe,
            SliceZMm = SliceCentres(z1 - z0).Select(z => z + middle).ToArray(),
            SliceThicknessMm = SliceMm,
            FieldOfViewMm = VoxelBodyFovMm,
            Kernel = FbpKernel.Standard,
            Seed = (ulong)Math.Max(1, orderId),
        };
    }

    /// <summary>Contiguous 5 mm slice centres covering a crop of <paramref name="lengthMm"/> centred on z = 0 (the crop is centred).</summary>
    public static IReadOnlyList<double> SliceCentres(double lengthMm)
    {
        int n = Math.Max(1, (int)Math.Floor(lengthMm / SliceMm));
        double first = -(n - 1) * SliceMm / 2.0;
        var z = new double[n];
        for (int i = 0; i < n; i++) z[i] = first + i * SliceMm;
        return z;
    }
}
