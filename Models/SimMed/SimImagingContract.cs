using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Olympus_2.Models.SimMed;

/// <summary>The part of the body a study covers; Sim Rad picks the phantom section from it.</summary>
public enum SimImagingRegion { Head, HeadAndNeck, Chest, AbdomenAndPelvis, Pelvis, WholeBody }

/// <summary>One bleed as Sim Rad needs it: where, how fast now (mL/min) and what has been done to it.</summary>
public sealed record SimImagingBleed(BleedSite Site, double RateMlPerMin, BleedControl Control);

/// <summary>
/// What Sim Med sends Sim Rad when a scan ends (the Sim Rad contract, D155): everything a phantom needs to show the
/// patient as they are now - who they are, what is bleeding, what has gone wrong, and what contrast and lytics they had.
/// </summary>
/// <param name="Version">The contract version (<see cref="SimImagingContract.Version"/>); a provider refuses a newer one.</param>
/// <param name="OrderId">The order's number in this run, so a provider can make repeatable images.</param>
/// <param name="Study">The study ordered; <see cref="Region"/> and <see cref="WithContrast"/> come from it.</param>
/// <param name="Patient">Age, sex, size and comorbidities (custom ones included).</param>
/// <param name="SecondsIntoRun">When the scan ended, seconds from the start of the run.</param>
/// <param name="BloodLossMl">Blood lost so far, mL.</param>
/// <param name="Bleeds">Every bleed, including the ones that have stopped (rate 0).</param>
/// <param name="Complications">The complications active when the scan ended.</param>
/// <param name="ContrastEarlier">True when an earlier contrast study in this run already gave contrast.</param>
/// <param name="LyticGiven">True when a thrombolytic was given in this run.</param>
public sealed record SimImagingRequest(
    int Version,
    int OrderId,
    ImagingStudy Study,
    SimPatient Patient,
    double SecondsIntoRun,
    double BloodLossMl,
    IReadOnlyList<SimImagingBleed> Bleeds,
    IReadOnlyList<ComplicationKind> Complications,
    bool ContrastEarlier,
    bool LyticGiven)
{
    public SimImagingRegion Region => Study.Region;
    public bool WithContrast => Study.WithContrast;

    /// <summary>
    /// The neuro picture when the scan ended (contract v2); null on a v1 request, and Sim Rad then shows its default brain bleed.
    /// </summary>
    public SimImagingNeuro? Neuro { get; init; }

    /// <summary>
    /// Every internal injury of the run (contract v4, D207), including those whose bleeding has stopped; null on a v1-v3 request, and
    /// Sim Rad then paints no organ injury.
    /// </summary>
    public IReadOnlyList<SimImagingInjury>? Injuries { get; init; }

    /// <summary>
    /// The interventions done once in the run so far, each with how long ago (contract v5, D237): what Sim Rad draws as tubes and
    /// catheters (an endotracheal or cricothyroidotomy tube, a chest drain, a needle decompression catheter). Null on a v1-v4 request,
    /// and Sim Rad then draws none.
    /// </summary>
    public IReadOnlyList<SimImagingIntervention>? Interventions { get; init; }
}

/// <summary>
/// An intervention done once in the run (contract v5, D237): which, how many seconds before the end of the scan, and for a chest drain or
/// a needle decompression the side Sim Med meant it for (the side of the haemothorax or tension pneumothorax it treats, even once that
/// has resolved); null for the rest.
/// </summary>
public sealed record SimImagingIntervention(InterventionKind Kind, double SecondsSinceDone, SimBodySide? Side = null);

/// <summary>
/// One internal injury as Sim Rad needs it (contract v4, D207): what and where, how bad, how long ago, how much blood it has lost and
/// whether it still bleeds. The laceration's size on CT follows <see cref="Grade"/>; for an intraperitoneal organ (liver, spleen) the
/// haemoperitoneum is <see cref="BloodLostMl"/>.
/// </summary>
/// <param name="Kind">The injury (<see cref="InternalInjuryKind.LiverLaceration"/>).</param>
/// <param name="Organ">The organ it is in.</param>
/// <param name="Side">The patient's side for a paired organ (a kidney); null for the liver or spleen.</param>
/// <param name="Grade">The AAST grade, 1 (I) to 5 (V).</param>
/// <param name="SecondsSinceOnset">Seconds from the injury's start to the end of the scan.</param>
/// <param name="BloodLostMl">Blood lost from this injury's bleed so far, mL.</param>
/// <param name="ActivelyBleeding">True while its bleed flows at or above <see cref="InternalInjuries.ActiveBleedMlPerMin"/> (a contrast blush).</param>
public sealed record SimImagingInjury(
    InternalInjuryKind Kind,
    SimOrgan Organ,
    SimBodySide? Side,
    int Grade,
    double SecondsSinceOnset,
    double BloodLostMl,
    bool ActivelyBleeding);

/// <summary>The patient's side (their own left or right).</summary>
public enum SimBodySide { Left, Right }

/// <summary>
/// The kind of brain bleed a scenario asks for (Sim Rad contract v3). Written by name in scenarios, so new kinds go at the end.
/// The scenario editor offers only <see cref="SimBrainBleedTypes.Offered"/>, the kinds Sim Rad paints today; a provider shows a
/// kind it can't paint as its own choice would.
/// </summary>
public enum SimBrainBleedType { AcuteSubdural, Epidural, Intraparenchymal, Contusion, Subarachnoid, Intraventricular }

public static class SimBrainBleedTypes
{
    /// <summary>The kinds the scenario editor offers: the ones Sim Rad paints today (all of them since D198).</summary>
    public static readonly IReadOnlyList<SimBrainBleedType> Offered =
    [
        SimBrainBleedType.AcuteSubdural, SimBrainBleedType.Epidural, SimBrainBleedType.Intraparenchymal, SimBrainBleedType.Contusion,
        SimBrainBleedType.Subarachnoid, SimBrainBleedType.Intraventricular,
    ];

    public static string Name(SimBrainBleedType type) => type switch
    {
        SimBrainBleedType.AcuteSubdural => "Acute subdural",
        SimBrainBleedType.Epidural => "Epidural",
        SimBrainBleedType.Intraparenchymal => "Intraparenchymal",
        SimBrainBleedType.Contusion => "Contusion",
        SimBrainBleedType.Subarachnoid => "Subarachnoid",
        _ => "Intraventricular",
    };
}

/// <summary>
/// The neuro picture Sim Rad needs to place and size a brain bleed (contract v2): the GCS and pupils and motor findings as the team
/// would find them now (null when a finding is normal or not a number), and how long the intracranial haemorrhage has been under way.
/// </summary>
/// <param name="Gcs">The GCS finding, 3-15; null when the instructor wrote something that is not a number.</param>
/// <param name="BlownPupil">The side of a blown pupil, or null.</param>
/// <param name="WeakSide">The side of a weakness, or null.</param>
/// <param name="HaemorrhageSeconds">Seconds since the active intracranial haemorrhage started; null when there is none.</param>
public sealed record SimImagingNeuro(int? Gcs, SimBodySide? BlownPupil, SimBodySide? WeakSide, double? HaemorrhageSeconds)
{
    /// <summary>
    /// The GCS the intracranial haemorrhage alone causes (contract v3): its own finding, or the scenario's, before sedatives,
    /// opioids or other complications lower the patient's <see cref="Gcs"/>; null without a brain bleed, and on v2, where Sim Rad
    /// sizes the bleed from <see cref="Gcs"/>.
    /// </summary>
    public int? BleedGcs { get; init; }

    /// <summary>The brain bleed type the scenario chose (contract v3); null lets Sim Rad pick it (age, head injury, lytics).</summary>
    public SimBrainBleedType? BleedType { get; init; }

    /// <summary>The brain bleed's side the scenario chose (contract v3); null lets Sim Rad pick it (blown pupil, weak side).</summary>
    public SimBodySide? BleedSide { get; init; }

    /// <summary>The GCS in a finding's value ("9", "GCS 9", "9 (E2 V2 M5)"), or null; clamped to 3-15.</summary>
    public static int? ParseGcs(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        int i = 0;
        while (i < value.Length && !char.IsDigit(value[i])) i++;
        int start = i;
        while (i < value.Length && char.IsDigit(value[i]) && i - start < 2) i++;
        return i > start && int.TryParse(value.AsSpan(start, i - start), System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture, out int gcs) ? Math.Clamp(gcs, 3, 15) : null;
    }

    /// <summary>
    /// The side a finding names when it also says <paramref name="what"/> ("Left blown" with "blown" is Left; "Equal, reactive" is null).
    /// </summary>
    public static SimBodySide? ParseSide(string? value, string what)
    {
        if (string.IsNullOrWhiteSpace(value) || !value.Contains(what, StringComparison.OrdinalIgnoreCase)) return null;
        bool left = value.Contains("left", StringComparison.OrdinalIgnoreCase), right = value.Contains("right", StringComparison.OrdinalIgnoreCase);
        return left == right ? null : left ? SimBodySide.Left : SimBodySide.Right;
    }
}

/// <summary>What Sim Rad sends back: where the series is (a DICOM Viewer reference) and a short report.</summary>
public sealed record SimImagingResult(string SeriesReference, string? Findings = null);

public static class SimImagingContract
{
    /// <summary>
    /// Raise when a field is added or its meaning changes; providers refuse requests newer than they know. 2: the neuro picture
    /// (<see cref="SimImagingRequest.Neuro"/>), so the brain bleed's type, side and size follow the patient. 3: the bleed's own GCS
    /// and the scenario's bleed type and side (<see cref="SimImagingNeuro.BleedGcs"/>, <see cref="SimImagingNeuro.BleedType"/>,
    /// <see cref="SimImagingNeuro.BleedSide"/>); a v2 request still reads as before. 4: the internal injuries
    /// (<see cref="SimImagingRequest.Injuries"/>: a liver laceration's AAST grade, age, blood lost and active bleeding, D207); a v3
    /// request (no injuries) reads as before. 5: the interventions done (<see cref="SimImagingRequest.Interventions"/>: tubes and
    /// catheters on the films, D237); a v4 request (no interventions) reads as before.
    /// </summary>
    public const int Version = 5;

    /// <summary>How long Sim Med waits for a provider when a modality is not listed in <see cref="TimeoutFor"/>.</summary>
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromMinutes(5);

    /// <summary>
    /// How long Sim Med waits for a provider after the scan ends before it records "no images yet", by DICOM modality code
    /// (D162): radiographs and CT 5 minutes, MR 10 (a stroke protocol is several series), anything else 5. Radiographs were 3 until
    /// D243: a man's PA and lateral chest on the mesh takes about 200 s on a busy computer, which the user accepts.
    /// </summary>
    public static TimeSpan TimeoutFor(string modality) => modality?.ToUpperInvariant() switch
    {
        "DX" or "CR" => TimeSpan.FromMinutes(5),
        "CT" => TimeSpan.FromMinutes(5),
        "MR" => TimeSpan.FromMinutes(10),
        _ => DefaultTimeout,
    };
}

/// <summary>
/// The Sim Rad tie-in: makes the images for an order from a phantom that matches the patient's state. The engine calls
/// it when the scan ends and keeps the patient "on the table" until the task finishes, so a provider may take its time
/// off the UI thread. Return null (or fail) when no images can be made; the order then ends at "no images yet".
/// </summary>
public interface ISimImagingProvider
{
    Task<SimImagingResult?> MakeImagesAsync(SimImagingRequest request, CancellationToken cancellationToken = default);
}

/// <summary>The imaging provider before Sim Rad phantoms exist: never has images.</summary>
public sealed class PendingSimImaging : ISimImagingProvider
{
    public Task<SimImagingResult?> MakeImagesAsync(SimImagingRequest request, CancellationToken cancellationToken = default) =>
        Task.FromResult<SimImagingResult?>(null);
}
