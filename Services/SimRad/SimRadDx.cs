using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Olympus.Simulation.Compute;
using Olympus.Simulation.Phantoms.Anatomy;
using Olympus.Simulation.Phantoms.Voxel;
using Olympus.Simulation.Physics.Radiography;
using Olympus.Simulation.Pipeline;
using Olympus_2.Models.SimMed;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Simulation;

namespace Olympus_2.Services.SimRad;

/// <summary>A woman's films' anatomy on the whole-body phantom (D232, <see cref="SimRadDx.PersonAnatomy"/>) and how it was sized.</summary>
/// <param name="Anatomy">The CT anatomy the film is traced through: the phantom's slab, non-contrast, sized.</param>
/// <param name="Size">How it was sized (<see cref="VoxelBodySize.Fit"/>).</param>
public sealed record SimRadDxPerson(CtVoxelAnatomy Anatomy, BodySizeResult Size);

/// <summary>
/// Radiographs for Sim Med (D183): each ordered view of the anatomy through <see cref="RadiographPipeline"/> (primary traced at
/// 0.15 mm, Monte Carlo scatter and organ doses on this computer's photon transport, so the GPU when it has one, D181), written by
/// <see cref="DicomDxWriter"/> as one study: per view a sub-folder with the image for presentation, the image for processing and the
/// dose report (D14). Portable chest on the mobile unit, room views on the room unit. A woman's films image the female whole-body
/// phantom's CT (D232: without its contrast, sized to her weight and height, <see cref="PersonAnatomy"/>) once it is here, unless a chest
/// film must show a chest lesion (those are drawn on the mesh only); every other film images the mesh anatomy.
/// </summary>
public sealed class SimRadDx : ISimRadModality
{
    public const string MobileUnit = "Mobile DX", RoomUnit = "Room DX";

    /// <summary>What the findings say until patient state is imaged. Honest about the gap so nobody reads a normal film as this patient's.</summary>
    public const string BaselineNote =
        "Simulated radiograph of the baseline adult male phantom. This patient's injuries, IV lines and body size are not shown yet.";

    /// <summary>
    /// Body beyond the film's region (lung apices to bases, or the hip bones) at each end of the slab a real-CT film is traced through, mm:
    /// a 43 cm detector (17 in, the long side) centred on the region reaches about 150 mm past a 13 cm pelvis, the femurs a pelvis film
    /// needs lie ~80 mm under the ischia (D220), and the Monte Carlo scatter needs body beyond the field: 250 mm
    /// covers both (times as at 150 mm).
    /// </summary>
    public const double PersonSlabMarginMm = 250.0;

    private readonly Func<ComputeOptions> _compute;
    private readonly Func<CtVoxelVolume?> _person;
    private readonly Func<BodyLabels?> _personLabels;
    private readonly Func<CtVoxelVolume?> _man;
    private readonly Func<BodyLabels?> _manLabels;

    /// <summary>
    /// A DX modality using this computer's compute choice (<paramref name="compute"/>) and the female whole-body phantom with its labels
    /// (<paramref name="person"/>, <paramref name="personLabels"/>: loaded, or their download started, from the app's phantom folder); tests
    /// pass their own.
    /// </summary>
    public SimRadDx(Func<ComputeOptions>? compute = null, Func<CtVoxelVolume?>? person = null, Func<BodyLabels?>? personLabels = null,
        Func<CtVoxelVolume?>? man = null, Func<BodyLabels?>? manLabels = null)
    {
        _compute = compute ?? ComputeSetup.Options;
        _person = person ?? (() => SimRadVoxelPhantoms.ForApp().LoadOrStartDownload(SimRadVoxelPhantoms.Person));
        _personLabels = personLabels ?? (() => SimRadVoxelPhantoms.ForApp().LoadPersonLabelsOrStartDownload());
        _man = man ?? (() => SimRadVoxelPhantoms.ForApp().LoadOrStartDownload(SimRadVoxelPhantoms.Man));
        _manLabels = manLabels ?? (() => SimRadVoxelPhantoms.ForApp().LoadManLabelsOrStartDownload());
    }

    public string Modality => "DX";

    /// <summary>
    /// The views of <paramref name="study"/>: Sim Med's chest film is the portable AP, "PA and lateral" is both room views, the pelvis is
    /// an AP; another DX study of the chest or pelvis gets that region's view, anything else none.
    /// </summary>
    public static IReadOnlyList<RadiographView> ViewsFor(ImagingStudy study)
    {
        ArgumentNullException.ThrowIfNull(study);
        return study.Key switch
        {
            "cxr" => [RadiographView.ChestApPortable],
            "cxr-pa-lat" => [RadiographView.ChestPa, RadiographView.ChestLateral],
            "pelvis-xr" => [RadiographView.PelvisAp],
            _ => study.Region switch
            {
                SimImagingRegion.Chest => [RadiographView.ChestApPortable],
                SimImagingRegion.Pelvis => [RadiographView.PelvisAp],
                _ => [],
            },
        };
    }

    /// <summary>The unit a view is taken on.</summary>
    public static string UnitFor(RadiographView view) => view == RadiographView.ChestApPortable ? MobileUnit : RoomUnit;

    public async Task<SimImagingResult?> MakeAsync(SimRadJob job, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(job);
        IReadOnlyList<RadiographView> views = ViewsFor(job.Request.Study);
        if (views.Count == 0) return null;
        IPhotonTransport transport = ComputeResolver.Resolve(_compute()).PhotonTransport;
        long histories = ScatterHistoriesFor(transport);
        var pipeline = new RadiographPipeline(transport: transport);
        var cache = new InMemoryStageCache(); // the views of one study share the anatomy's voxelisation
        string studyKey = "simmed-dx-" + Path.GetFileName(job.OutputFolder);
        // D232: a woman's films on the whole-body phantom once it and its labels are here (asking starts their download); one anatomy for
        // every view of the study (they are all of one region).
        (Func<CtVoxelVolume?> load, Func<BodyLabels?> loadLabels) = SimRadCt.IsMan(job.Request) ? (_man, _manLabels) : (_person, _personLabels);
        SimRadDxPerson? person = UsesPerson(job.Request, views) && load() is { } body && loadLabels() is { } labels
            && SimRadVoxelRegions.HasLandmarks(labels)
            ? await Task.Run(() => PersonAnatomy(body, labels, job.Request, views[0]), cancellationToken).ConfigureAwait(false)
            : null;
        // D237: the tubes and catheters Sim Med put in, on the chest films, placed on this anatomy's airway and ribs
        IReadOnlyList<ChestDevice> devices = DevicesFor(job.Request);
        (ChestDeviceShapes placed, IReadOnlyList<ChestDevice> drawn) = devices.Count == 0 || views.All(v => v == RadiographView.PelvisAp)
            ? (new ChestDeviceShapes([], []), devices)
            : await Task.Run(() => TryPlace(devices, () => Shifted(person is null ? ChestDevices.FromMesh(job.Anatomy)
                : ChestDevices.FromCt(person.Anatomy.Volume, person.Anatomy.Labels), ChestLesionsFor(job.Request))), cancellationToken).ConfigureAwait(false);
        // the findings name only what was drawn (a device the anatomy has no landmark for is left out, the rest still drawn)
        SimImagingRequest shown = drawn.Count == devices.Count ? job.Request
            : job.Request with { Interventions = job.Request.Interventions?.Where(i => drawn.Any(d => InterventionOf(d.Kind) == i.Kind)).ToList() };
        for (int i = 0; i < views.Count; i++)
        {
            RadiographRequest request = (person is null ? Request(job, views[i], i, cache) : PersonRequest(job, views[i], i, person, cache))
                with
                {
                    ScatterHistories = histories,
                    Devices = views[i] == RadiographView.PelvisAp ? [] : placed.Tubes,
                    Plates = views[i] == RadiographView.PelvisAp ? [] : placed.Plates,
                };
            RadiographResult result = await Task.Run(() => pipeline.Run(request, cancellationToken), cancellationToken).ConfigureAwait(false);
            string folder = Path.Combine(job.OutputFolder, FolderFor(views[i], i));
            var dicom = new DxDicomRequest(result, UnitFor(views[i]), job.Request.Study.Name, folder) { StudyKey = studyKey, FirstSeriesNumber = 1 + 3 * i };
            await DicomDxWriter.WriteAsync(dicom, cancellationToken).ConfigureAwait(false);
        }
        return new SimImagingResult(job.OutputFolder, person is null ? Findings(shown) : PersonFindings(shown, person));
    }

    /// <summary>
    /// The tubes and catheters of <paramref name="order"/>'s interventions (contract v5, D237): intubation → an oral endotracheal tube
    /// (inner diameter 7.0 mm for a woman, 8.0 for a man: the usual adult choices; a stand-in, Sim Med does not say); a surgical airway → a
    /// 6.0 mm tube through the cricothyroid membrane; a chest tube and a needle decompression → a drain and a catheter on the side Sim Med
    /// sends (<see cref="SimImagingIntervention.Side"/>; without it, the drain on the haemothorax's side, left, when one is active, else
    /// the tension pneumothorax's, right, and the catheter right); a central line, defib pads and ECG electrodes (D247) → a right internal
    /// jugular catheter to the cavoatrial junction, anterolateral pads, three torso electrodes. Each only when it was done: nothing by default.
    /// IV and IO lines (outside every film's field), pacing and collars are not drawn.
    /// </summary>
    public static IReadOnlyList<ChestDevice> DevicesFor(SimImagingRequest order)
    {
        ArgumentNullException.ThrowIfNull(order);
        var devices = new List<ChestDevice>();
        if (order.Interventions is not { } done) return devices;
        bool Did(InterventionKind k) => done.Any(d => d.Kind == k);
        double ett = order.Patient.Sex == PatientSex.Female ? 7.0 : 8.0;
        if (Did(InterventionKind.Intubation)) devices.Add(new ChestDevice(ChestDeviceKind.EndotrachealTube, TubeInnerDiameterMm: ett));
        else if (Did(InterventionKind.SurgicalAirway)) devices.Add(new ChestDevice(ChestDeviceKind.CricothyroidotomyTube, TubeInnerDiameterMm: 6.0));
        bool Left(InterventionKind k, bool otherwise) => done.First(d => d.Kind == k).Side is { } s ? s == SimBodySide.Left : otherwise;
        if (Did(InterventionKind.ChestTube))
            devices.Add(new ChestDevice(ChestDeviceKind.ChestDrain, PatientLeft: Left(InterventionKind.ChestTube, order.Complications.Contains(ComplicationKind.Haemothorax))));
        if (Did(InterventionKind.NeedleDecompression))
            devices.Add(new ChestDevice(ChestDeviceKind.NeedleDecompression, PatientLeft: Left(InterventionKind.NeedleDecompression, false)));
        if (Did(InterventionKind.CentralLine)) devices.Add(new ChestDevice(ChestDeviceKind.CentralLine));
        if (Did(InterventionKind.DefibPads)) devices.Add(new ChestDevice(ChestDeviceKind.DefibPads));
        if (Did(InterventionKind.EcgElectrodes)) devices.Add(new ChestDevice(ChestDeviceKind.EcgElectrodes));
        return devices;
    }

    /// <summary>
    /// The mesh anatomy's device landmarks (<see cref="ChestDevices.FromMesh"/>), with the trachea moved as the chest lesions move it: a
    /// tension pneumothorax pushes the mediastinum, trachea included, <see cref="ChestLesions.MediastinalShiftMm"/> away from its side (D224).
    /// </summary>
    public static ChestLandmarks Landmarks(AnatomicalPhantom anatomy, IReadOnlyList<ChestLesion> lesions)
    {
        ArgumentNullException.ThrowIfNull(anatomy);
        return Shifted(ChestDevices.FromMesh(anatomy), lesions);
    }

    /// <summary>
    /// <paramref name="m"/> with the trachea moved as the chest lesions move it (mesh D224, voxel D246): a tension pneumothorax pushes it
    /// <see cref="ChestLesions.MediastinalShiftMm"/> away from its side.
    /// </summary>
    public static ChestLandmarks Shifted(ChestLandmarks m, IReadOnlyList<ChestLesion> lesions)
    {
        ArgumentNullException.ThrowIfNull(m);
        ArgumentNullException.ThrowIfNull(lesions);
        double shift = lesions.Where(l => l.Kind == ChestLesionKind.Pneumothorax).Sum(l => l.PatientLeft ? -ChestLesions.MediastinalShiftMm : ChestLesions.MediastinalShiftMm);
        if (shift == 0) return m;
        var by = new Olympus.Simulation.Geometry.Vec3(shift, 0, 0); // LPS +x = patient's left
        double lungTop = Math.Max(m.RightLung.Max.Z, m.LeftLung.Max.Z);
        // the trachea moves whole; the veins (SVC, brachiocephalic) within the lungs' height, the jugular in the neck less and less over 40 mm
        Olympus.Simulation.Geometry.Vec3 Vein(Olympus.Simulation.Geometry.Vec3 p) => p + by * Math.Clamp(1 - (p.Z - lungTop) / 40, 0, 1);
        return m with { Trachea = m.Trachea.Select(p => p + by).ToList(), RightVein = m.RightVein.Select(Vein).ToList() };
    }

    /// <summary>
    /// The devices placed on the landmarks one by one, and those that could be: a device whose landmark the anatomy lacks (no trachea, lung
    /// or vein label) is left out, the others are still drawn; none when the landmarks themselves cannot be found.
    /// </summary>
    private static (ChestDeviceShapes Shapes, IReadOnlyList<ChestDevice> Drawn) TryPlace(IReadOnlyList<ChestDevice> devices, Func<ChestLandmarks> landmarks)
    {
        ChestLandmarks m;
        try { m = landmarks(); }
        catch (InvalidOperationException) { return (new ChestDeviceShapes([], []), []); }
        var tubes = new List<RadiographDevice>();
        var plates = new List<RadiographPlate>();
        var drawn = new List<ChestDevice>();
        foreach (ChestDevice d in devices)
        {
            try
            {
                ChestDeviceShapes s = ChestDevices.Shapes(d, m);
                tubes.AddRange(s.Tubes);
                plates.AddRange(s.Plates);
                drawn.Add(d);
            }
            catch (InvalidOperationException) { /* this one's landmark is missing: leave it out */ }
        }
        return (new ChestDeviceShapes(tubes, plates), drawn);
    }

    /// <summary>The Sim Med intervention that puts in a device of <paramref name="kind"/>.</summary>
    public static InterventionKind InterventionOf(ChestDeviceKind kind) => kind switch
    {
        ChestDeviceKind.EndotrachealTube => InterventionKind.Intubation,
        ChestDeviceKind.CricothyroidotomyTube => InterventionKind.SurgicalAirway,
        ChestDeviceKind.ChestDrain => InterventionKind.ChestTube,
        ChestDeviceKind.NeedleDecompression => InterventionKind.NeedleDecompression,
        ChestDeviceKind.CentralLine => InterventionKind.CentralLine,
        ChestDeviceKind.DefibPads => InterventionKind.DefibPads,
        _ => InterventionKind.EcgElectrodes,
    };

    /// <summary>The <paramref name="devices"/> placed on <paramref name="landmarks"/> (<see cref="ChestDevices.Shapes"/>), all their tubes and plates.</summary>
    public static ChestDeviceShapes Place(IReadOnlyList<ChestDevice> devices, ChestLandmarks landmarks)
    {
        var shapes = devices.Select(d => ChestDevices.Shapes(d, landmarks)).ToList();
        return new ChestDeviceShapes(shapes.SelectMany(s => s.Tubes).ToList(), shapes.SelectMany(s => s.Plates).ToList());
    }

    /// <summary>The words for the films' tubes and catheters: " It shows a … ." or "" when there are none.</summary>
    public static string DeviceWords(SimImagingRequest order)
    {
        ArgumentNullException.ThrowIfNull(order);
        if (ViewsFor(order.Study).All(v => v == RadiographView.PelvisAp)) return "";
        var words = DevicesFor(order).Select(d => d.Kind switch
        {
            ChestDeviceKind.EndotrachealTube => string.Create(CultureInfo.InvariantCulture,
                $"an endotracheal tube ({d.TubeInnerDiameterMm:0.0} mm, tip {ChestDevices.EndotrachealTipAboveCarinaMm / 10:0} cm above the carina)"),
            ChestDeviceKind.CricothyroidotomyTube => "a cricothyroidotomy tube",
            ChestDeviceKind.ChestDrain => string.Create(CultureInfo.InvariantCulture,
                $"a {(d.PatientLeft ? "left" : "right")} chest drain ({ChestDevices.ChestDrainFrench:0} Fr, tip toward the apex)"),
            ChestDeviceKind.NeedleDecompression => $"a {(d.PatientLeft ? "left" : "right")} needle decompression catheter (14 G, 5th intercostal space, anterior axillary line)",
            ChestDeviceKind.CentralLine => "a right internal jugular central line (7 Fr, tip at the cavoatrial junction)",
            ChestDeviceKind.DefibPads => "defibrillation pads (anterolateral: right infraclavicular and apical)",
            _ => "ECG electrodes (under each clavicle and the left lower chest) with their leads",
        }).ToList();
        return words.Count == 0 ? "" : " It shows " + string.Join(" and ", words) + ".";
    }

    /// <summary>
    /// True when <paramref name="order"/>'s <paramref name="views"/> are imaged on the whole-body phantom (D232): a woman's, as her CT
    /// (<see cref="SimRadCt.UsesPerson"/>); her chest lesions are painted into its CT numbers (<see cref="VoxelChestLesions"/>, D246).
    /// </summary>
    public static bool UsesPerson(SimImagingRequest order, IReadOnlyList<RadiographView> views)
    {
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(views);
        return SimRadCt.UsesPerson(order);
    }

    /// <summary>
    /// The CT anatomy of <paramref name="view"/> on the whole-body phantom (D232): the slab of its region (<see cref="SimRadVoxelRegions"/>,
    /// chest or pelvis) with <see cref="PersonSlabMarginMm"/> beyond each end, without its contrast (<see cref="ContrastPhases"/> at the
    /// non-contrast phase, anchors as her CT's body, <see cref="SimRadCt.PersonBodyAnchorWaterMm"/>: a plain film has none), sized to the
    /// patient (<see cref="VoxelBodySize.Fit"/>: the chest's WED for chest films, the abdomen and pelvis's for a pelvis film, D226), and on
    /// a chest film with her chest lesions painted in (<see cref="VoxelChestLesions"/>, D246; supine for the portable film, erect otherwise).
    /// </summary>
    public static SimRadDxPerson PersonAnatomy(CtVoxelVolume person, BodyLabels labels, SimImagingRequest order, RadiographView view)
    {
        ArgumentNullException.ThrowIfNull(person);
        ArgumentNullException.ThrowIfNull(labels);
        ArgumentNullException.ThrowIfNull(order);
        bool pelvis = view == RadiographView.PelvisAp;
        (double lo, double hi) = SimRadVoxelRegions.ZRange(person, labels, pelvis ? SimImagingRegion.Pelvis : SimImagingRegion.Chest);
        (int k0, int count, int c0) = SimRadVoxelRegions.SlabFor(person, labels, lo, hi, PersonSlabMarginMm);
        CtVoxelVolume slab = person.Slab(k0, count);
        BodyLabels slabLabels = labels.Slab(c0, (int)Math.Ceiling((count - 1) * person.DzMm / labels.DzMm) + 2);
        CtVoxelVolume plain = ContrastPhases.At(slab, slabLabels, ContrastPhase.NonContrast, SimRadCt.PersonAnchorWaterMm(order)).Volume;
        BodySizeResult size = VoxelBodySize.Fit(plain, slabLabels, pelvis ? BodySizeRegion.AbdomenPelvis : BodySizeRegion.Chest,
            order.Patient.WeightKg, order.Patient.HeightCm);
        CtVoxelVolume shown = pelvis ? size.Body
            : VoxelChestLesions.Apply(size.Body, size.Labels, ChestLesionsFor(order), supine: view == RadiographView.ChestApPortable);
        return new SimRadDxPerson(new CtVoxelAnatomy(shown, size.Labels), size);
    }

    /// <summary>View <paramref name="index"/> of the job on <paramref name="person"/>'s CT anatomy, with a seed of its own (as <see cref="Request"/>).</summary>
    public static RadiographRequest PersonRequest(SimRadJob job, RadiographView view, int index, SimRadDxPerson person, IStageCache? cache = null)
    {
        ArgumentNullException.ThrowIfNull(job);
        ArgumentNullException.ThrowIfNull(person);
        return new RadiographRequest(null, view)
        {
            CtVoxels = person.Anatomy,
            Seed = (ulong)Math.Max(1, job.Request.OrderId) * 4 + (ulong)index,
            Cache = cache,
            TubeEffects = true, // D250: the heel effect and focal-spot blur
        };
    }

    /// <summary>The note that goes with a woman's films on the whole-body phantom (D232): what they show, how she was sized, what is left out.</summary>
    public static string PersonFindings(SimImagingRequest order, SimRadDxPerson person)
    {
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(person);
        BodySizeResult s = person.Size;
        string how = s.ShellMm > 0 ? string.Create(CultureInfo.InvariantCulture, $"{s.ShellMm:0} mm of fat added round {SimRadCt.PersonObject(order)}")
            : s.Scale < 1 ? string.Create(CultureInfo.InvariantCulture, $"scaled to {s.Scale:0.00} of the source's width and depth")
            : "the source's size";
        var text = new System.Text.StringBuilder(string.Create(CultureInfo.InvariantCulture,
            $"Simulated radiograph of a real adult {SimRadCt.PersonWord(order)}'s CT, without its contrast, sized to this patient ({order.Patient.WeightKg:0.#} kg, "
            + $"{order.Patient.HeightCm:0} cm: a water-equivalent diameter of {s.TargetWedMm:0} mm, Hoerner 2022; {how})."));
        if (s.Capped) text.Append(string.Create(CultureInfo.InvariantCulture, $" {(SimRadCt.IsMan(order) ? "He" : "She")} could only be sized to {s.ResultWedMm:0} mm."));
        text.Append(LesionWords(order)).Append(DeviceWords(order)).Append(" This patient's other injuries and IV lines are not shown yet.");
        if (!ViewsFor(order.Study).All(v => v == RadiographView.PelvisAp))
            text.Append(SimRadCt.PersonJoinWords(order));
        text.Append(" Anatomy: ").Append(SimRadCt.PersonFile(order).Source).Append('.');
        return text.ToString();
    }

    /// <summary>
    /// Scatter histories on the CPU: half the pipeline's 600k, so a PA and lateral (46-51 s a PA chest on 16 cores, 28 s of it scatter)
    /// stays inside the DX wait (5 min, D243) on slower computers. The scatter's mottle in the lungs at 1 cm is 0.35 % at 300k against 0.25 %
    /// at 600k (explicit DxScatterHistoriesPhysicsTests, noise-free PA chests that differ only in the Monte Carlo seed).
    /// </summary>
    public const long CpuScatterHistories = 300_000;

    /// <summary>The scatter histories for <paramref name="transport"/>: the pipeline's default on the GPU, <see cref="CpuScatterHistories"/> on the CPU.</summary>
    public static long ScatterHistoriesFor(IPhotonTransport transport)
    {
        ArgumentNullException.ThrowIfNull(transport);
        return transport.Backend == ComputeBackend.Gpu ? new RadiographRequest(null, RadiographView.ChestPa).ScatterHistories : CpuScatterHistories;
    }

    /// <summary>
    /// View <paramref name="index"/> of the job: its anatomy and view, a seed of its own from the order, and on a chest view the patient's
    /// chest lesions (<see cref="ChestLesionsFor"/>).
    /// </summary>
    public static RadiographRequest Request(SimRadJob job, RadiographView view, int index, IStageCache? cache = null)
    {
        ArgumentNullException.ThrowIfNull(job);
        return new RadiographRequest(job.Anatomy, view)
        {
            Seed = (ulong)Math.Max(1, job.Request.OrderId) * 4 + (ulong)index,
            Cache = cache,
            TubeEffects = true, // D250: the heel effect and focal-spot blur
            ChestLesions = view == RadiographView.PelvisAp ? [] : ChestLesionsFor(job.Request),
        };
    }

    /// <summary>
    /// The chest lesions of Sim Med's complications (D223), on the sides Sim Med names them: a tension pneumothorax is right-sided
    /// ("Tension pneumothorax (right)"), a haemothorax left-sided ("Haemothorax (left)", <see cref="ChestLesions.HaemothoraxVisibleMl"/>).
    /// </summary>
    public static IReadOnlyList<ChestLesion> ChestLesionsFor(SimImagingRequest order)
    {
        ArgumentNullException.ThrowIfNull(order);
        var lesions = new List<ChestLesion>();
        if (order.Complications.Contains(ComplicationKind.TensionPneumothorax)) lesions.Add(ChestLesion.Pneumothorax(patientLeft: false));
        if (order.Complications.Contains(ComplicationKind.Haemothorax)) lesions.Add(ChestLesion.Haemothorax(patientLeft: true));
        return lesions;
    }

    /// <summary>The words for a chest film's lesions: " It shows a … ." or "" (none, or a pelvis film).</summary>
    public static string LesionWords(SimImagingRequest order)
    {
        ArgumentNullException.ThrowIfNull(order);
        IReadOnlyList<ChestLesion> lesions = ViewsFor(order.Study).Contains(RadiographView.PelvisAp) ? [] : ChestLesionsFor(order);
        if (lesions.Count == 0) return "";
        return " It shows " + string.Join(" and ", lesions.Select(l => l.Kind == ChestLesionKind.Pneumothorax
            ? "a right tension pneumothorax (lung collapsed to the hilum, the mediastinum pushed 20 mm to the left)"
            : string.Create(CultureInfo.InvariantCulture, $"a left haemothorax ({l.VolumeMl:0} mL)"))) + ".";
    }

    /// <summary>The note that goes with the images: the baseline note, or which chest lesions the chest films show and what they leave out.</summary>
    public static string Findings(SimImagingRequest order)
    {
        ArgumentNullException.ThrowIfNull(order);
        IReadOnlyList<ChestLesion> lesions = ViewsFor(order.Study).Contains(RadiographView.PelvisAp) ? [] : ChestLesionsFor(order);
        string tubes = DeviceWords(order);
        if (lesions.Count == 0 && tubes.Length == 0) return BaselineNote;
        if (lesions.Count == 0)
            return "Simulated radiograph of the baseline adult male phantom." + tubes + " This patient's injuries, IV lines and body size are not shown yet.";
        var shown = lesions.Select(l => l.Kind == ChestLesionKind.Pneumothorax
            ? "a right tension pneumothorax (lung collapsed to the hilum, the mediastinum pushed 20 mm to the left)"
            : string.Create(CultureInfo.InvariantCulture, $"a left haemothorax ({l.VolumeMl:0} mL)"));
        return "Simulated radiograph of the adult male phantom showing " + string.Join(" and ", shown) + "." + tubes
            + " This patient's other injuries, IV lines and body size are not shown yet.";
    }

    /// <summary>The sub-folder of view <paramref name="index"/>, e.g. "1-ChestPa".</summary>
    public static string FolderFor(RadiographView view, int index) => (index + 1).ToString(CultureInfo.InvariantCulture) + "-" + view;
}
