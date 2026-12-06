using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Olympus.Simulation.Compute;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Phantoms.Voxel;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Pipeline;
using Olympus_2.Models.SimMed;
using Olympus_2.Services.Dicom;

namespace Olympus_2.Services.SimRad;

/// <summary>
/// One series of a study on the whole-body phantom (D231), before its volume is made: what it is called, its sub-folder, the stretch of the
/// body it covers (phantom z, mm), its technique (head: the voxel head's mAs, recipe and kernel, no scatter, as validated in D178-D185;
/// body: the voxel body's mAs with the scatter recipe of D221), its contrast phase (null: imaged as the source is, no phasing), its display
/// field and the water path of its anchors.
/// </summary>
public sealed record SimRadPersonSeries(string Description, string Folder, double ZMinMm, double ZMaxMm, bool HeadTechnique,
    ContrastPhase? Phase, double FieldOfViewMm, double AnchorWaterMm)
{
    /// <summary>The scanner console's technique (D279; null: the validated Sim Rad technique).</summary>
    public SimRadScanTechnique? Technique { get; init; }
}

/// <summary>
/// The scanner console's technique as the image engine takes it (D279): the tube voltage, the effective mAs as a factor of the validated
/// Sim Rad mAs (the noise follows it), and the reconstruction kernel (null: the validated one).
/// </summary>
public sealed record SimRadScanTechnique(double Kv, double MasFactor, FbpKernel? Kernel);

/// <summary>
/// One series a CT acquisition writes (D256): its name, the plane of a reformat (null: axial), and its slice thickness and spacing, mm.
/// </summary>
public sealed record SimRadCtOutput(string Name, ReformatPlane? Plane, double ThicknessMm, double SpacingMm);

public sealed partial class SimRadCt
{
    /// <summary>
    /// The water path hardening the whole-body phantom's body series anchors (D231), measured as D208 did for the 12358 body (its portal-venous
    /// abdomen at five heights against the phantom's own CT numbers): 175 mm (the 12358 body's, <see cref="VoxelBodyAnchorWaterMm"/>) read her
    /// enhanced organs 6-22 HU high; 130 mm brings liver, spleen, aorta, kidney, muscle and bone within 3 HU (fat +8, as on the 12358 body). She
    /// is smaller (a 50-year-old woman against a 41-year-old man).
    /// </summary>
    public const double PersonBodyAnchorWaterMm = 130.0;

    /// <summary>The display field of the whole-body phantom's chest, abdomen and trauma series, mm: the phantom is 42 cm wide at the shoulders.</summary>
    public const double PersonBodyFovMm = 420.0;

    /// <summary>Body beyond each end of a series that is still projected (scatter from outside the slab, the slice profile's tails), mm.</summary>
    public const double PersonSlabMarginMm = 30.0;

    /// <summary>How the whole-body phantom's findings start (D231).</summary>
    public const string PersonNoteStart = "Simulated ";

    /// <summary>
    /// The water path hardening the male whole-body phantom's body series anchors (D261), measured as for <see cref="PersonBodyAnchorWaterMm"/>
    /// (his portal-venous abdomen at five heights): 150 mm reads liver, spleen, aorta, kidney and muscle within 4 HU (fat +8); 175 mm (the
    /// 12358 body's) reads his kidney +5, 200 mm +9.
    /// </summary>
    public const double ManBodyAnchorWaterMm = 150.0;

    /// <summary>The display field of the male whole-body phantom's chest, abdomen and trauma series, mm: he is 44 cm wide (D261).</summary>
    public const double ManBodyFovMm = 460.0;

    /// <summary>The body series' display field of <paramref name="order"/>'s whole-body phantom, mm (D261).</summary>
    public static double PersonFovMm(SimImagingRequest order) => IsMan(order) ? ManBodyFovMm : PersonBodyFovMm;

    /// <summary>
    /// True when <paramref name="order"/>'s patient is imaged on a whole-body phantom: a woman on the female one (D231), a man on the male one
    /// (D261). An intersex patient keeps the voxel head and body.
    /// </summary>
    public static bool UsesPerson(SimImagingRequest order)
    {
        ArgumentNullException.ThrowIfNull(order);
        return order.Patient.Sex is PatientSex.Female or PatientSex.Male;
    }

    /// <summary>True when <paramref name="order"/>'s whole-body phantom is the male one (D261).</summary>
    public static bool IsMan(SimImagingRequest order)
    {
        ArgumentNullException.ThrowIfNull(order);
        return order.Patient.Sex == PatientSex.Male;
    }

    /// <summary>The whole-body phantom file of <paramref name="order"/>'s patient (D261): <see cref="SimRadVoxelPhantoms.Man"/> or <see cref="SimRadVoxelPhantoms.Person"/>.</summary>
    public static SimRadPhantomFile PersonFile(SimImagingRequest order) => IsMan(order) ? SimRadVoxelPhantoms.Man : SimRadVoxelPhantoms.Person;

    /// <summary>The anchor water path of <paramref name="order"/>'s whole-body phantom's body series (D261).</summary>
    public static double PersonAnchorWaterMm(SimImagingRequest order) => IsMan(order) ? ManBodyAnchorWaterMm : PersonBodyAnchorWaterMm;

    /// <summary>"woman" or "man": whose CT the whole-body phantom is, for the findings (D261).</summary>
    public static string PersonWord(SimImagingRequest order) => IsMan(order) ? "man" : "woman";

    /// <summary>"her" or "him", for the findings (D261).</summary>
    public static string PersonObject(SimImagingRequest order) => IsMan(order) ? "him" : "her";

    /// <summary>Where the two people of the whole-body phantom meet, for the findings (D261): the man's join is lower, at T5-T6.</summary>
    public static string PersonJoinWords(SimImagingRequest order) => IsMan(order)
        ? " The head, neck and upper chest and the body are two different people's, joined in the upper chest (T5-T6)."
        : " The head and neck and the body are two different people's, joined at the thoracic inlet.";

    /// <summary>
    /// The series of <paramref name="order"/> on the whole-body phantom (D231): one series over the region's range from the labels
    /// (<see cref="SimRadVoxelRegions"/>), except a trauma CT: a non-contrast head (C1 to vertex, head technique) and a contrast-enhanced
    /// neck, chest, abdomen and pelvis (below the ischia to the top of C1), as a whole-body trauma protocol does. A head study keeps the head
    /// technique and the source's own (non-contrast) head; the CT angiogram of the head and neck is imaged with the body technique, a head
    /// field and the order's (arterial) phase.
    /// </summary>
    public static IReadOnlyList<SimRadPersonSeries> PersonPlan(SimImagingRequest order, CtVoxelVolume person, BodyLabels labels)
    {
        ArgumentNullException.ThrowIfNull(order);
        (double lo, double hi) = SimRadVoxelRegions.ZRange(person, labels, order.Region);
        string name = order.Study.Name;
        ContrastPhase phase = PhaseFor(order);
        return order.Region switch
        {
            SimImagingRegion.Head => [HeadSeries(name, "1-Series", lo, hi)],
            SimImagingRegion.HeadAndNeck => [new(name, "1-Series", lo, hi, false, phase, HeadFovMm, CtNumberReference.HardeningWaterMm)],
            SimImagingRegion.WholeBody =>
            [
                HeadSeries("Head", "1-Head", SimRadVoxelRegions.ZRange(person, labels, SimImagingRegion.Head).ZMinMm, hi),
                new("Neck, chest, abdomen and pelvis", "2-Body", lo, SimRadVoxelRegions.Span(person, labels, "vertebrae_C1").Max, false, phase,
                    PersonFovMm(order), PersonAnchorWaterMm(order)),
            ],
            _ => [new(name, "1-Series", lo, hi, false, phase, PersonFovMm(order), PersonAnchorWaterMm(order))],
        };
    }

    private static SimRadPersonSeries HeadSeries(string name, string folder, double lo, double hi) =>
        new(name, folder, lo, hi, true, null, HeadFovMm, CtNumberReference.HardeningWaterMm);

    /// <summary>
    /// The volume <paramref name="series"/> projects (D231): the order's liver injuries painted into the whole body first (their free blood
    /// spreads through the whole abdomen, D209), then the series' slab (<see cref="SimRadVoxelRegions.SlabFor"/>), the order's brain bleeds and
    /// fractures painted into the head when the slab holds it (D186, D198), and the slab taken to the series' phase (D217, D219) with its iodine.
    /// The labels returned fit the slab.
    /// </summary>
    public static (CtVoxelVolume Volume, IodineMap? Iodine, BodyLabels Labels) PersonVolume(CtVoxelVolume person, BodyLabels labels,
        SimImagingRequest order, SimRadPersonSeries series)
    {
        ArgumentNullException.ThrowIfNull(person);
        ArgumentNullException.ThrowIfNull(labels);
        ArgumentNullException.ThrowIfNull(series);
        PaintedBody painted = !series.HeadTechnique && BodyInjuriesFor(order).Count > 0
            ? BodyLesions.Paint(person, labels, BodyInjuriesFor(order)) : new PaintedBody(person, []);
        (int k0, int count, int c0) = SimRadVoxelRegions.SlabFor(person, labels, series.ZMinMm, series.ZMaxMm, PersonSlabMarginMm);
        PaintedBody slab = painted.Slab(k0, count);
        BodyLabels slabLabels = labels.Slab(c0, (int)Math.Ceiling((count - 1) * person.DzMm / labels.DzMm) + 2);
        CtVoxelVolume volume = PaintHead(slab.Volume, slabLabels, order);
        if (!ReferenceEquals(volume, slab.Volume)) slab = new PaintedBody(volume, slab.Measures) { Blush = slab.Blush };
        if (series.Phase is not { } phase) return (slab.Volume, null, slabLabels);
        ContrastPhantom phased = ContrastPhases.At(slab, slabLabels, phase, series.AnchorWaterMm);
        return (phased.Volume, phased.Iodine, slabLabels);
    }

    /// <summary>
    /// <paramref name="slab"/> with the order's brain bleeds and fractures painted into its head: the skull's span (down to its lowest label
    /// slice, the mandible) is cut out, painted on its own (the painter finds the vault from the top of the skull) and put back; the slab
    /// itself without a bleed or when it does not reach the top of the skull.
    /// </summary>
    private static CtVoxelVolume PaintHead(CtVoxelVolume slab, BodyLabels slabLabels, SimImagingRequest order)
    {
        IReadOnlyList<IntracranialBleed> bleeds = BleedsFor(order);
        if (bleeds.Count == 0 || SimRadVoxelRegions.TrySpan(slab, slabLabels, "skull") is not (var skullMin, var skullMax)) return slab;
        if (skullMax > slab.Bounds.Max.Z - SliceMm) return slab;   // the vertex is not in the slab: no whole head to paint
        int k0 = Math.Clamp((int)Math.Floor((skullMin - slab.OriginMm.Z) / slab.DzMm), 0, slab.Nz - 1);
        CtVoxelVolume head = slab.Slab(k0, slab.Nz - k0);
        return slab.WithSlab(k0, CtLesions.Paint(head, bleeds, FracturesFor(order)).Volume);
    }

    /// <summary>The acquisition of <paramref name="series"/> on <paramref name="volume"/> (its slab, painted and phased; D231).</summary>
    public static CtAcquisitionRequest PersonAcquisition(CtVoxelVolume volume, IodineMap? iodine, BodyLabels labels, SimRadPersonSeries series,
        int orderId)
    {
        ArgumentNullException.ThrowIfNull(volume);
        ArgumentNullException.ThrowIfNull(series);
        // D256: one thin acquisition, wider than the series by the thickest derived slice's reach, so every derived series covers the range
        double reach = CtSeriesDerivation.ProfileReachMm(CtOutputs.Max(o => o.ThicknessMm), VoxelHeadRecipe.GaussianSliceFwhmRatio);
        double z0 = Math.Max(series.ZMinMm - reach, volume.Bounds.Min.Z + ThinSliceMm / 2), z1 = Math.Min(series.ZMaxMm + reach, volume.Bounds.Max.Z - ThinSliceMm / 2);
        double middle = (z0 + z1) / 2;
        int count = Math.Max(1, (int)Math.Floor((z1 - z0) / ThinSliceMm) + 1);
        double first = middle - (count - 1) * ThinSliceMm / 2;
        string name = "Real person (" + volume.KeyAtVersion + (series.Phase is { } p ? ", " + SimRadContrastPhases.Words(p) : "") + ")";
        return new CtAcquisitionRequest
        {
            Phantom = new PhantomDefinition(1, volume.Key, volume.Version, name, "", [new PhantomModule("patient", [])]),
            VoxelBase = volume,
            VoxelIodine = iodine,
            VoxelLabels = series.HeadTechnique ? null : labels,
            VoxelAnchorHardeningWaterMm = series.HeadTechnique ? null : series.AnchorWaterMm,
            Unit = BuiltInDefinitions.Units.Get(UnitKey),
            Kv = series.Technique is { } tk ? Math.Clamp(tk.Kv, BuiltInDefinitions.Units.Get(UnitKey).Ct!.Technique.KvMin, BuiltInDefinitions.Units.Get(UnitKey).Ct!.Technique.KvMax) : Kv,
            MAs = (series.HeadTechnique ? VoxelHeadMas : VoxelBodyMas) * Math.Clamp(series.Technique?.MasFactor ?? 1, 0.1, 5),
            Recipe = series.HeadTechnique ? VoxelHeadRecipe : VoxelBodyScatterRecipe,
            SliceZMm = [.. Enumerable.Range(0, count).Select(k => first + k * ThinSliceMm)],
            SliceThicknessMm = ThinSliceMm,
            FieldOfViewMm = series.FieldOfViewMm,
            Kernel = series.Technique?.Kernel ?? (series.HeadTechnique ? FbpKernel.HeadStandard : FbpKernel.Standard),
            Seed = (ulong)Math.Max(1, orderId),
        };
    }

    /// <summary>The series of <paramref name="job"/> on the whole-body phantom, made ready (D231; tests and the montage harness).</summary>
    public static IReadOnlyList<SimRadCtSeries> PersonSeries(SimRadJob job, CtVoxelVolume person, BodyLabels labels)
    {
        ArgumentNullException.ThrowIfNull(job);
        return [.. PersonPlan(job.Request, person, labels).Select(s => MakePersonSeries(job, person, labels, s))];
    }

    private static SimRadCtSeries MakePersonSeries(SimRadJob job, CtVoxelVolume person, BodyLabels labels, SimRadPersonSeries s)
    {
        (CtVoxelVolume volume, IodineMap? iodine, BodyLabels slabLabels) = PersonVolume(person, labels, job.Request, s);
        string anatomy = "real person " + person.KeyAtVersion + (s.Phase is { } p ? ", " + SimRadContrastPhases.Words(p) : ", as acquired")
            + FormattableString.Invariant($", z {s.ZMinMm:0} to {s.ZMaxMm:0} mm");
        return new SimRadCtSeries(PersonAcquisition(volume, iodine, slabLabels, s, job.Request.OrderId), s.Description, anatomy, s.Folder);
    }

    /// <summary>The thickness of the whole-body phantom's one acquisition per series (D256): 2 detector rows of 0.625 mm, the scanner's usual thin recon.</summary>
    public const double ThinSliceMm = 1.25;

    /// <summary>
    /// The series made from each acquisition (D256), as a scanner's protocol makes them from one thin scan: 5 mm axial (as before), the thin
    /// axial itself, and 3 mm coronal and sagittal reformats.
    /// </summary>
    public static IReadOnlyList<SimRadCtOutput> CtOutputs { get; } =
    [
        new("Axial 5 mm", null, SliceMm, SliceMm),
        new("Axial 1.25 mm", null, ThinSliceMm, ThinSliceMm),
        new("Coronal 3 mm", ReformatPlane.Coronal, 3.0, 3.0),
        new("Sagittal 3 mm", ReformatPlane.Sagittal, 3.0, 3.0),
    ];

    /// <summary>
    /// The images of <paramref name="output"/> from <paramref name="thin"/> (the acquisition) over <paramref name="zMinMm"/> to
    /// <paramref name="zMaxMm"/>: thicker axial slices (<see cref="CtSeriesDerivation.Thicker"/>) or the thin ones in the range, or a reformat
    /// of the thin slices in the range (its geometry with it).
    /// </summary>
    public static (CtImageVolume Images, CtReformatGeometry? Reformat) DeriveOutput(CtImageVolume thin, SimRadCtOutput output, double zMinMm, double zMaxMm)
    {
        ArgumentNullException.ThrowIfNull(thin);
        ArgumentNullException.ThrowIfNull(output);
        CtImageVolume inRange = Within(thin, zMinMm, zMaxMm);
        if (output.Plane is { } plane)
        {
            CtReformat r = CtSeriesDerivation.Reformat(inRange, plane, output.ThicknessMm, output.SpacingMm);
            return (r.Images, CtReformatGeometry.Of(r));
        }
        if (Math.Abs(output.ThicknessMm - thin.SliceThicknessMm) < 1e-9) return (inRange, null);
        CtImageVolume thick = CtSeriesDerivation.Thicker(thin, output.ThicknessMm, output.SpacingMm, VoxelHeadRecipe.GaussianSliceFwhmRatio);
        return (Within(thick, zMinMm - output.ThicknessMm / 2, zMaxMm + output.ThicknessMm / 2), null);
    }

    /// <summary>The slices of <paramref name="v"/> whose centres lie in [<paramref name="lo"/>, <paramref name="hi"/>] (at least the one nearest the middle).</summary>
    private static CtImageVolume Within(CtImageVolume v, double lo, double hi)
    {
        int[] keep = [.. Enumerable.Range(0, v.SliceCount).Where(k => v.SliceCentresZMm[k] >= lo - 1e-6 && v.SliceCentresZMm[k] <= hi + 1e-6)];
        if (keep.Length == v.SliceCount) return v;
        if (keep.Length == 0) keep = [Enumerable.Range(0, v.SliceCount).MinBy(k => Math.Abs(v.SliceCentresZMm[k] - (lo + hi) / 2))];
        int pixels = v.Columns * v.Rows;
        var hu = new float[(long)keep.Length * pixels];
        for (int n = 0; n < keep.Length; n++) Array.Copy(v.Hu, (long)keep[n] * pixels, hu, (long)n * pixels, pixels);
        return v with { SliceCentresZMm = [.. keep.Select(k => v.SliceCentresZMm[k])], Hu = hu };
    }

    /// <summary>
    /// A study on the whole-body phantom (D231): its acquisitions made side by side (D222), each slab painted and phased in the background
    /// before its own pipeline runs; one failing cancels the others. D256: each acquisition is thin and writes every
    /// <see cref="CtOutputs"/> series, numbered through the study.
    /// </summary>
    private async Task<SimImagingResult?> MakePersonAsync(SimRadJob job, CtVoxelVolume person, BodyLabels labels, CancellationToken cancellationToken)
    {
        IReadOnlyList<SimRadPersonSeries> plan = PersonPlan(job.Request, person, labels);
        string studyKey = "simmed-ct-" + Path.GetFileName(job.OutputFolder);
        OperatorSet operators = ComputeResolver.Resolve(_compute());
        using var failed = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        async Task MakeSeriesAsync(int i)
        {
            try
            {
                SimRadCtSeries s = await Task.Run(() => MakePersonSeries(job, person, labels, plan[i]), failed.Token).ConfigureAwait(false);
                await RunDerivedSeriesAsync(job, s, plan[i].ZMinMm, plan[i].ZMaxMm, i * CtOutputs.Count, plan.Count * CtOutputs.Count, operators, studyKey, failed.Token)
                    .ConfigureAwait(false);
            }
            catch
            {
                await failed.CancelAsync().ConfigureAwait(false);
                throw;
            }
        }
        await Task.WhenAll(Enumerable.Range(0, plan.Count).Select(MakeSeriesAsync)).ConfigureAwait(false);
        return new SimImagingResult(job.OutputFolder, PersonFindings(job.Request, person, labels));
    }

    /// <summary>
    /// The findings of <paramref name="order"/> on the whole-body phantom (D231): what was scanned and in which phase, the brain bleed and
    /// liver injuries painted where the scan covers them, what is not shown, how the phase was made and where the anatomy comes from.
    /// </summary>
    public static string PersonFindings(SimImagingRequest order, CtVoxelVolume person, BodyLabels labels)
    {
        ArgumentNullException.ThrowIfNull(order);
        IReadOnlyList<SimRadPersonSeries> plan = PersonPlan(order, person, labels);
        string scan = order.Region == SimImagingRegion.WholeBody
            ? "whole-body trauma CT of a real adult " + PersonWord(order) + ": a non-contrast head, then the neck, chest, abdomen and pelvis in the "
                + SimRadContrastPhases.Words(PhaseFor(order))
            : ScanWords(plan[0].Phase) + " of a real adult " + PersonWord(order) + "'s " + RegionWords(order.Region);
        var text = new System.Text.StringBuilder(PersonNoteStart + scan + " (a normal scan unless shown below).");
        bool headScanned = plan.Any(s => s.HeadTechnique || order.Region == SimImagingRegion.HeadAndNeck);
        if (headScanned && HeadBleedFor(order) is { } bleed) text.Append(" This patient's brain bleed is shown as ").Append(BleedWords(bleed)).Append('.');
        (double liverLo, double liverHi) = SimRadVoxelRegions.Span(person, labels, "liver");
        SimRadPersonSeries? liverSeries = plan.FirstOrDefault(s => !s.HeadTechnique && s.ZMinMm < liverHi && s.ZMaxMm > liverLo);
        if (LiverInjuriesOf(order).Count > 0 && liverSeries is not null)
            text.Append(" This patient's liver injury is shown as ").Append(LiverShownWords(order, liverSeries.Phase ?? ContrastPhase.PortalVenous)).Append('.');
        text.Append(" Other injuries and body size are not shown yet.");
        if (plan.Any(s => s.Phase is { } p && p != ContrastPhase.PortalVenous && !s.HeadTechnique))
            text.Append(MadeFromSource(plan.First(s => s.Phase is not null).Phase!.Value));
        double neck = SimRadVoxelRegions.Span(person, labels, "vertebrae_C7").Min;
        if (plan.Any(s => s.Phase is { } p && p != ContrastPhase.NonContrast && s.ZMaxMm > neck))
            text.Append(" The head and neck come from a non-contrast scan: contrast was added to the neck's labelled arteries (carotid and "
                + "subclavian) at this phase's published values; the arteries inside the skull and the neck's veins are not labelled and show none.");
        text.Append(PersonJoinWords(order)).Append(" Anatomy: ")
            .Append(PersonFile(order).Source).Append('.');
        return text.ToString();
    }

    private static string ScanWords(ContrastPhase? phase) => phase switch
    {
        null or ContrastPhase.NonContrast => "non-contrast CT",
        _ => "contrast-enhanced CT (" + SimRadContrastPhases.Words(phase.Value) + ")",
    };

    private static string RegionWords(SimImagingRegion region) => region switch
    {
        SimImagingRegion.Head => "head",
        SimImagingRegion.HeadAndNeck => "head and neck, aortic arch to vertex",
        SimImagingRegion.Chest => "chest",
        SimImagingRegion.AbdomenAndPelvis => "abdomen and pelvis",
        SimImagingRegion.Pelvis => "pelvis",
        _ => "body",
    };
}
