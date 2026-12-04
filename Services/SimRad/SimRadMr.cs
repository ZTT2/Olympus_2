using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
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
/// anatomy); until the brain's files are here an MR order has no images.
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

    private readonly Func<CancellationToken, MrHeadModel?> _head;

    /// <summary>An MR modality imaging <paramref name="head"/> (null when not here yet; the app's BrainWeb brain by default); tests pass their own.</summary>
    public SimRadMr(Func<CancellationToken, MrHeadModel?>? head = null)
    {
        _head = head ?? (ct => SimRadBrainWeb.ForApp().LoadOrStartDownload(ct));
    }

    public string Modality => "MR";

    public async Task<SimImagingResult?> MakeAsync(SimRadJob job, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(job);
        if (job.Request.Region != SimImagingRegion.Head) return null;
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
            if (bleed.Kind is BleedKind.Intraparenchymal or BleedKind.Contusion)
            {
                model = MrLesions.WithOedema(model, centre, bleed); // CT's rim round the clot (D205); a contusion's comes with it (D210)
                foreach (var (key, value) in MrLesions.PerihaematomalOedema(field, bleed.AgeHours)) overrides[key] = value;
            }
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