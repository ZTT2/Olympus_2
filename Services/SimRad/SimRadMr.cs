using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Olympus.Simulation.Phantoms.Anatomy;
using Olympus.Simulation.Phantoms.Voxel;
using Olympus.Simulation.Physics.Mr;
using Olympus.Simulation.Pipeline;
using Olympus_2.Models.SimMed;
using Olympus_2.Services.Dicom;

namespace Olympus_2.Services.SimRad;

/// <summary>
/// MR for Sim Med (D183): a head study is the 1.5 T stroke protocol (<see cref="MrProtocols.Stroke1p5T"/>: DWI with its ADC map, FLAIR,
/// T2 TSE, T2* GRE and T1 SE; plan D7, Sim Med at 1.5 T) on BrainWeb's normal subject 04 (<see cref="SimRadBrainWeb"/>), slices centred
/// on the brain, written as simulated MR DICOM (the "SIMULATED" band), one sub-folder per series. A patient with an ischaemic stroke
/// gets a hyperacute MCA infarct on the side opposite the weakness (left when no side is known) (<see cref="MrLesions"/>). MR images heads only (the only brain
/// anatomy); until the brain's files are here an MR order has no images. A woman's abdomen and pelvis or pelvis study (D253, <see cref="BodyRegions"/>) is the 1.5 T
/// abdomen protocol (<see cref="MrProtocols.Abdomen1p5T"/>) on the whole-body phantom, without its contrast and sized to her, made an MR
/// model by <see cref="MrBodyModel"/>; a man's on the male whole-body phantom (an intersex patient's has no images yet).
/// </summary>
public sealed class SimRadMr : ISimRadModality
{
    /// <summary>The unit's name in the files (Manufacturer's Model Name gets "Simulated " in front).</summary>
    public const string UnitName = "1.5 T MR";

    /// <summary>The findings' first sentence: the brain is a normal volunteer's, not this patient's.</summary>
    public const string BaseNote = "Simulated MR of a normal adult brain (" + SimRadBrainWeb.Source + ").";

    /// <summary>What the findings add for an ischaemic stroke on the patient's left (<paramref name="patientLeft"/>) or right.</summary>
    public static string StrokeNote(bool patientLeft) =>
        "Shows this patient's " + (patientLeft ? "left" : "right") + " MCA ischaemic stroke as in the first hours: restricted diffusion " +
        "(bright on DWI b 1000, dark on the ADC map), FLAIR and T2 still normal. The infarct's shape is approximate.";

    /// <summary>Voxel edge of a body study's MR model, mm (the protocol's finest pixel is 380 / 320 = 1.2 mm; 1.5 mm keeps a trunk's maps in memory).</summary>
    public const double BodyModelMm = 1.5;

    /// <summary>Voxel edge of a body study's field map, mm (a trunk's padded Fourier grid at 1 mm does not fit in memory).</summary>
    public const double BodyFieldMapMm = 3.0;

    /// <summary>The regions a body study images (D253): the abdomen protocol's; a chest or whole-body MR has no protocol yet.</summary>
    public static IReadOnlySet<SimImagingRegion> BodyRegions { get; } = new HashSet<SimImagingRegion> { SimImagingRegion.AbdomenAndPelvis, SimImagingRegion.Pelvis, SimImagingRegion.Chest };

    private readonly Func<CancellationToken, MrHeadModel?> _head;
    private readonly Func<CtVoxelVolume?> _person;
    private readonly Func<BodyLabels?> _personLabels;
    private readonly Func<CtVoxelVolume?> _man;
    private readonly Func<BodyLabels?> _manLabels;

    /// <summary>
    /// An MR modality imaging <paramref name="head"/> (null when not here yet; the app's BrainWeb brain by default) and a body study on
    /// <paramref name="person"/> with <paramref name="personLabels"/> (the app's whole-body phantom by default); tests pass their own.
    /// </summary>
    public SimRadMr(Func<CancellationToken, MrHeadModel?>? head = null, Func<CtVoxelVolume?>? person = null, Func<BodyLabels?>? personLabels = null,
        Func<CtVoxelVolume?>? man = null, Func<BodyLabels?>? manLabels = null)
    {
        _head = head ?? (ct => SimRadBrainWeb.ForApp().LoadOrStartDownload(ct));
        _person = person ?? (() => SimRadVoxelPhantoms.ForApp().LoadOrStartDownload(SimRadVoxelPhantoms.Person));
        _personLabels = personLabels ?? (() => SimRadVoxelPhantoms.ForApp().LoadPersonLabelsOrStartDownload());
        _man = man ?? (() => SimRadVoxelPhantoms.ForApp().LoadOrStartDownload(SimRadVoxelPhantoms.Man));
        _manLabels = manLabels ?? (() => SimRadVoxelPhantoms.ForApp().LoadManLabelsOrStartDownload());
    }

    public string Modality => "MR";

    public async Task<SimImagingResult?> MakeAsync(SimRadJob job, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(job);
        if (job.Request.Region != SimImagingRegion.Head) return await MakeBodyAsync(job, cancellationToken).ConfigureAwait(false);
        MrHeadModel? head = await Task.Run(() => _head(cancellationToken), cancellationToken).ConfigureAwait(false);
        if (head is null)
        {
            LogService.Info($"Sim Rad: no MR images for Sim Med order {job.Request.OrderId} yet; the brain model is still downloading");
            return null;
        }
        MrStudyResult study = await Task.Run(() => MrStudyPipeline.Run(Request(head, job.Request), cancellationToken), cancellationToken)
            .ConfigureAwait(false);
        await DicomMrWriter.WriteAsync(new MrDicomRequest(study, UnitName, job.Request.Study.Name, job.OutputFolder), cancellationToken)
            .ConfigureAwait(false);
        return new SimImagingResult(job.OutputFolder, Findings(job.Request));
    }

    private async Task<SimImagingResult?> MakeBodyAsync(SimRadJob job, CancellationToken cancellationToken)
    {
        if (!BodyRegions.Contains(job.Request.Region))
        {
            LogService.Info($"Sim Rad: no MR images for Sim Med order {job.Request.OrderId}; body MR has an abdomen protocol only ({job.Request.Region} has none yet)");
            return null;
        }
        if (!SimRadCt.UsesPerson(job.Request))
        {
            LogService.Info($"Sim Rad: no MR images for Sim Med order {job.Request.OrderId}; body MR needs a whole-body phantom (none for an intersex patient yet)");
            return null;
        }
        bool man = SimRadCt.IsMan(job.Request);
        CtVoxelVolume? body = man ? _man() : _person();
        BodyLabels? labels = body is null ? null : man ? _manLabels() : _personLabels();
        if (body is null || labels is null)
        {
            LogService.Info($"Sim Rad: no MR images for Sim Med order {job.Request.OrderId} yet; the whole-body phantom is still downloading");
            return null;
        }
        if (!SimRadVoxelRegions.HasLandmarks(labels))
        {
            LogService.Info($"Sim Rad: no MR images for Sim Med order {job.Request.OrderId}; the whole-body phantom's labels lack the region landmarks");
            return null;
        }
        SimRadMrBody model = await Task.Run(() => BodyModel(body, labels, job.Request, cancellationToken), cancellationToken).ConfigureAwait(false);
        MrStudyResult study = await Task.Run(() => MrStudyPipeline.Run(BodyRequest(model, job.Request), cancellationToken), cancellationToken)
            .ConfigureAwait(false);
        await DicomMrWriter.WriteAsync(new MrDicomRequest(study, UnitName, job.Request.Study.Name, job.OutputFolder), cancellationToken)
            .ConfigureAwait(false);
        return new SimImagingResult(job.OutputFolder, BodyFindings(job.Request, model));
    }

    /// <summary>
    /// A body study's MR model (D253): the order's region on the whole-body phantom (<see cref="SimRadVoxelRegions"/>), without its contrast
    /// (<see cref="ContrastPhases"/>, anchored as her CT's body), sized to the patient (<see cref="VoxelBodySize.Fit"/>: the chest's WED for
    /// a chest study, the abdomen and pelvis's otherwise), on <see cref="BodyModelMm"/> voxels (<see cref="MrBodyModel.FromCt"/>). An abdomen
    /// and pelvis study shows the order's liver injuries (D264): CT's painter (<see cref="SimRadCt.BodyInjuriesFor"/>, <see cref="BodyLesions"/>)
    /// paints them into the sized body and records where it put blood, and that blood becomes hyperacute blood in the MR model.
    /// </summary>
    public static SimRadMrBody BodyModel(CtVoxelVolume person, BodyLabels labels, SimImagingRequest order, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(person);
        ArgumentNullException.ThrowIfNull(labels);
        ArgumentNullException.ThrowIfNull(order);
        bool chest = order.Region == SimImagingRegion.Chest;
        (double lo, double hi) = SimRadVoxelRegions.ZRange(person, labels, order.Region);
        (int k0, int count, int c0) = SimRadVoxelRegions.SlabFor(person, labels, lo, hi, SimRadCt.PersonSlabMarginMm);
        CtVoxelVolume slab = person.Slab(k0, count);
        BodyLabels slabLabels = labels.Slab(c0, (int)Math.Ceiling((count - 1) * person.DzMm / labels.DzMm) + 2);
        CtVoxelVolume plain = ContrastPhases.At(slab, slabLabels, ContrastPhase.NonContrast, SimRadCt.PersonAnchorWaterMm(order)).Volume;
        BodySizeResult size = VoxelBodySize.Fit(plain, slabLabels, chest ? BodySizeRegion.Chest : BodySizeRegion.AbdomenPelvis,
            order.Patient.WeightKg, order.Patient.HeightCm);
        IReadOnlyList<BodyInjury> injuries = order.Region == SimImagingRegion.AbdomenAndPelvis ? SimRadCt.BodyInjuriesFor(order) : [];
        PaintedBody? painted = injuries.Count == 0 ? null : BodyLesions.Paint(size.Body, size.Labels, injuries, recordBlood: true);
        // D275: a chest study shows the chest lesions the films do (supine, as on the table)
        IReadOnlyList<ChestLesion> chestLesions = chest ? SimRadDx.ChestLesionsFor(order) : [];
        CtVoxelVolume volume = painted?.Volume ?? size.Body;
        if (chestLesions.Count > 0) volume = VoxelChestLesions.Apply(volume, size.Labels, chestLesions, supine: true);
        MrHeadModel model = MrBodyModel.FromCt(volume, size.Labels, BodyModelMm, lo, hi, cancellationToken: cancellationToken,
            blood: painted?.Blood, chestLesions: chestLesions.Count > 0);
        return new SimRadMrBody(model, lo, hi, size) { ShowsInjuries = painted is not null, ChestLesions = chestLesions };
    }

    /// <summary>
    /// The body study for <paramref name="order"/> (D253): the abdomen protocol with as many slices as cover the region (8 mm apart),
    /// centred on the body across and on the region along, the field map on <see cref="BodyFieldMapMm"/> voxels, noise seeded by the order.
    /// </summary>
    public static MrStudyRequest BodyRequest(SimRadMrBody body, SimImagingRequest order)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(order);
        double coverage = body.ZMaxMm - body.ZMinMm;
        MrProtocol protocol = order.Region == SimImagingRegion.Chest ? MrProtocols.Chest1p5T(coverage) // D268
            : MrProtocols.Abdomen1p5T(Math.Max(1, (int)Math.Ceiling(coverage / MrProtocols.Abdomen1p5T().Series[0].SliceSpacingMm)));
        MrHeadModel m = body.Model;
        var centre = (m.OriginMm.X + (m.Nx - 1) * m.SpacingMm / 2, m.OriginMm.Y + (m.Ny - 1) * m.SpacingMm / 2, (body.ZMinMm + body.ZMaxMm) / 2);
        return new MrStudyRequest(m, protocol.Series)
        {
            Seed = Math.Max(1, order.OrderId), CentreMm = centre, FieldMapMm = BodyFieldMapMm, FlowVoids = true, // D266
            Breathing = BreathesFreely(order) ? MrBreathing.QuietFreeBreathing : null, // D267
            // D264: painted blood is hyperacute (oxygenated) blood, as the head's bleeds
            Overrides = m.TissueKeys.Contains(MrLesions.ClotCore) ? MrLesions.HyperacuteClot(protocol.FieldTesla) : new Dictionary<string, TissueOverride>(),
        };
    }

    /// <summary>
    /// True when the patient cannot hold their breath or follow breathing commands for the scan (D267): a GCS of 8 or less, the usual line
    /// for a patient who cannot protect their airway. Their series are free-breathing, with ghosts of the abdominal wall.
    /// </summary>
    public static bool BreathesFreely(SimImagingRequest order)
    {
        ArgumentNullException.ThrowIfNull(order);
        return order.Neuro?.Gcs is <= 8;
    }

    /// <summary>A body study's findings: whose body, how it was sized, what of this patient is not shown.</summary>
    public static string BodyFindings(SimImagingRequest order, SimRadMrBody body)
    {
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(body);
        BodySizeResult s = body.Size;
        string how = s.ShellMm > 0 ? string.Create(CultureInfo.InvariantCulture, $"{s.ShellMm:0} mm of fat added round {SimRadCt.PersonObject(order)}")
            : s.Scale < 1 ? string.Create(CultureInfo.InvariantCulture, $"scaled to {s.Scale:0.00} of the source's width and depth")
            : "the source's size";
        var text = new StringBuilder(string.Create(CultureInfo.InvariantCulture,
            $"Simulated MR of a real adult {SimRadCt.PersonWord(order)}'s CT made into MR tissues, before contrast, sized to this patient ({order.Patient.WeightKg:0.#} kg, "
            + $"{order.Patient.HeightCm:0} cm: a water-equivalent diameter of {s.TargetWedMm:0} mm, Hoerner 2022; {how})."));
        text.Append(BreathesFreely(order)
            ? " Flowing blood in the large vessels is dark on the spin-echo series (flow voids). The patient could not hold their breath (GCS 8 or less): the abdominal wall's breathing puts ghosts across the images."
            : " Flowing blood in the large vessels is dark on the spin-echo series (flow voids). The series are breath-held or triggered, so breathing shows no ghosts.");
        if (body.ShowsInjuries)
            text.Append(" Shows this patient's liver injury: ").Append(SimRadCt.LiverShownWords(order, ContrastPhase.NonContrast))
                .Append(". The blood has the MR values of hyperacute (oxygenated) blood, as the head's bleeds (a stand-in for blood a few hours old).")
                .Append(" Other injuries and lines are not shown yet.");
        else if (body.ChestLesions.Count > 0)
            text.Append(" Shows ").Append(string.Join(" and ", body.ChestLesions.Select(l => l.Kind == ChestLesionKind.Pneumothorax
                    ? "a right tension pneumothorax (lung collapsed to the hilum, the mediastinum pushed to the left)"
                    : string.Create(CultureInfo.InvariantCulture, $"a left haemothorax ({l.VolumeMl:0} mL, hyperacute blood's MR values as a stand-in)"))))
                .Append(", as the chest films do. Other injuries and lines are not shown yet.");
        else text.Append(" This patient's injuries, bleeding and lines are not shown yet.");
        text.Append(" Anatomy: ").Append(SimRadCt.PersonFile(order).Source).Append('.');
        return text.ToString();
    }

    /// <summary>True when the patient has an ischaemic stroke when the scan ends.</summary>
    public static bool HasStroke(SimImagingRequest order)
    {
        ArgumentNullException.ThrowIfNull(order);
        return order.Complications.Contains(ComplicationKind.IschaemicStroke);
    }

    /// <summary>
    /// True when the infarct is in the patient's left hemisphere: a weakness on the right, or no side known (Sim Med's stroke is the left
    /// MCA); a weakness on the left puts it on the right (the motor pathways cross).
    /// </summary>
    public static bool InfarctOnLeft(SimImagingRequest order)
    {
        ArgumentNullException.ThrowIfNull(order);
        return order.Neuro?.WeakSide != SimBodySide.Left;
    }

    /// <summary>
    /// The brain bleed to show on MR for <paramref name="order"/>: the CT head's (<see cref="SimRadCt.HeadBleedFor"/>: type, side, size),
    /// when it is a kind the MR painter draws (<see cref="MrLesions.Draws"/>: subdural, epidural, intraparenchymal), else null.
    /// </summary>
    public static IntracranialBleed? BleedFor(SimImagingRequest order) =>
        SimRadCt.HeadBleedFor(order) is { } bleed && MrLesions.Draws(bleed.Kind) ? bleed : null;

    /// <summary>
    /// The study for <paramref name="order"/>: the stroke protocol on <paramref name="head"/>, noise seeded by the order; with an ischaemic
    /// stroke, the hyperacute MCA infarct painted in on the side <see cref="InfarctOnLeft"/> gives; with a brain bleed, the CT head's bleed
    /// (<see cref="BleedFor"/>) where CT has it, with stand-in hyperacute values (<see cref="MrLesions.WithBleed"/>). Slices stay
    /// centred on the brain as without the lesions.
    /// </summary>
    public static MrStudyRequest Request(MrHeadModel head, SimImagingRequest order)
    {
        ArgumentNullException.ThrowIfNull(head);
        ArgumentNullException.ThrowIfNull(order);
        var request = new MrStudyRequest(head, MrProtocols.Stroke1p5T.Series) { Seed = Math.Max(1, order.OrderId) };
        IntracranialBleed? bleed = BleedFor(order);
        if (!HasStroke(order) && bleed is null) return request;
        var centre = MrStudyPipeline.BrainCentroid(head);
        double field = MrProtocols.Stroke1p5T.FieldTesla;
        MrHeadModel model = head;
        var overrides = new Dictionary<string, TissueOverride>();
        if (HasStroke(order))
        {
            (model, _) = MrLesions.WithMcaInfarct(model, centre, InfarctOnLeft(order));
            foreach (var (key, value) in MrLesions.HyperacuteInfarct(field)) overrides[key] = value;
        }
        if (bleed is not null)
        {
            model = MrLesions.WithMassEffect(model, centre, bleed); // the brain pushed aside first, as on CT
            (model, _) = MrLesions.WithBleed(model, centre, bleed);
            foreach (var (key, value) in MrLesions.HyperacuteClot(field)) overrides[key] = value;
            if (CtLesions.IsCsfKind(bleed.Kind))
                foreach (var (key, value) in MrLesions.BloodyCsfOverride(field, bleed)) overrides[key] = value; // blood in the CSF (D206)
            if (bleed.Kind is BleedKind.Intraparenchymal or BleedKind.Contusion) // painted with its clot by CT's painter (D211)
                foreach (var (key, value) in MrLesions.PerihaematomalOedema(field, bleed.AgeHours)) overrides[key] = value;
        }
        return request with { Model = model, CentreMm = centre, Overrides = overrides };
    }

    /// <summary>
    /// What the findings say for a bleed shown on MR: as on CT; a haematoma pushed aside as on CT (D204), an intraparenchymal clot with its
    /// oedema (D205), blood in the CSF bright on FLAIR (D206); the MR appearance a stand-in.
    /// </summary>
    public static string BleedNote(IntracranialBleed bleed)
    {
        ArgumentNullException.ThrowIfNull(bleed);
        string side = bleed.Side == BleedSide.Left ? "left" : "right";
        string mm = bleed.ThicknessMm.ToString("0.#", CultureInfo.InvariantCulture);
        string what = bleed.Kind switch
        {
            BleedKind.Epidural => "an acute " + side + " epidural (extradural) haematoma, up to " + mm + " mm thick",
            BleedKind.Intraparenchymal => "an acute " + side + " intracerebral (intraparenchymal) haematoma, about "
                + bleed.VolumeMl.ToString("0", CultureInfo.InvariantCulture) + " mL",
            BleedKind.Contusion => side + " frontal contusions, about " + bleed.VolumeMl.ToString("0", CultureInfo.InvariantCulture)
                + " mL of blood with oedema around them",
            BleedKind.Subarachnoid => "traumatic subarachnoid haemorrhage in the " + side + " convexity sulci",
            BleedKind.SubarachnoidBasal => "subarachnoid haemorrhage in the basal cisterns and Sylvian fissures, fuller on the " + side
                + " (the pattern of a burst aneurysm)",
            BleedKind.Intraventricular => "intraventricular haemorrhage layering in the occipital horns, " + mm + " mm deep",
            _ => "an acute " + side + " subdural haematoma, up to " + mm + " mm thick",
        };
        string look = CtLesions.IsCsfKind(bleed.Kind)
            ? " Its MR appearance is a stand-in for blood of a few hours mixed into the CSF: bright on FLAIR, where CSF is dark. No mass effect."
            : " Its MR appearance is a stand-in for a bleed of a few hours (bright on T2, FLAIR and DWI"
              + (bleed.Kind == BleedKind.Contusion ? "" : " with a dark rim") + "). The brain is pushed aside as on CT ("
              + (bleed.Kind is BleedKind.Intraparenchymal or BleedKind.Contusion ? "mass effect; the oedema round the clot as CT has it, with MR values from a water-mixing model" : "midline shift to the other side")
              + ").";
        return "Shows this patient's brain bleed as on CT: " + what + "." + look;
    }

    /// <summary>The findings: whose brain, what of this patient is shown, what is not.</summary>
    public static string Findings(SimImagingRequest order)
    {
        var text = new StringBuilder(BaseNote);
        if (HasStroke(order)) text.Append(' ').Append(StrokeNote(InfarctOnLeft(order)));
        bool bleeding = order.Complications.Contains(ComplicationKind.IntracranialHaemorrhage);
        if (BleedFor(order) is { } bleed) text.Append(' ').Append(BleedNote(bleed));
        text.Append(bleeding && BleedFor(order) is null
            ? " This patient's brain bleed, injuries and head size are not shown yet."
            : " This patient's injuries and head size are not shown yet.");
        return text.ToString();
    }
}

/// <summary>A body study's MR model (D253) over phantom z <paramref name="ZMinMm"/> to <paramref name="ZMaxMm"/> mm, and how the body was sized.</summary>
public sealed record SimRadMrBody(MrHeadModel Model, double ZMinMm, double ZMaxMm, BodySizeResult Size)
{
    /// <summary>True when the order's liver injuries are painted into the model (D264).</summary>
    public bool ShowsInjuries { get; init; }

    /// <summary>The chest lesions painted into the model (D275); empty for none.</summary>
    public IReadOnlyList<ChestLesion> ChestLesions { get; init; } = [];
}
