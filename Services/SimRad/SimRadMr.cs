using System;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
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
    /// The study for <paramref name="order"/>: the stroke protocol on <paramref name="head"/>, noise seeded by the order; with an ischaemic
    /// stroke, the hyperacute MCA infarct painted in on the side <see cref="InfarctOnLeft"/> gives (slices centred on the brain as without it).
    /// </summary>
    public static MrStudyRequest Request(MrHeadModel head, SimImagingRequest order)
    {
        ArgumentNullException.ThrowIfNull(head);
        ArgumentNullException.ThrowIfNull(order);
        var request = new MrStudyRequest(head, MrProtocols.Stroke1p5T.Series) { Seed = Math.Max(1, order.OrderId) };
        if (!HasStroke(order)) return request;
        var centre = MrStudyPipeline.BrainCentroid(head);
        (MrHeadModel lesioned, _) = MrLesions.WithMcaInfarct(head, centre, InfarctOnLeft(order));
        return request with { Model = lesioned, CentreMm = centre, Overrides = MrLesions.HyperacuteInfarct(MrProtocols.Stroke1p5T.FieldTesla) };
    }

    /// <summary>The findings: whose brain, what of this patient is shown, what is not.</summary>
    public static string Findings(SimImagingRequest order)
    {
        var text = new StringBuilder(BaseNote);
        if (HasStroke(order)) text.Append(' ').Append(StrokeNote(InfarctOnLeft(order)));
        text.Append(order.Complications.Contains(ComplicationKind.IntracranialHaemorrhage)
            ? " This patient's brain bleed, injuries and head size are not shown yet."
            : " This patient's injuries and head size are not shown yet.");
        return text.ToString();
    }
}
