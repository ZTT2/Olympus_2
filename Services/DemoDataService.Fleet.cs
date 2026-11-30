using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Olympus_2.Data;
using Olympus_2.Models;

namespace Olympus_2.Services;

/// <summary>
/// The demonstration fleet: five made-up facilities in different states (a regional medical center, a community hospital, an
/// outpatient imaging center, a women's imaging center and a multi-specialty clinic with dental) and their units, every
/// canonical modality, with makes and models from the reference catalogue and the practice suites' make and model layers.
/// Each model names the practice golden cases (<c>DemoData/demo-readings.json</c>) its readings and capability fields come
/// from. The facility and unit photos are stylised illustrations (<c>DemoData/photos</c>, made by
/// <c>DemoData/make-photos.py</c>) copied into Assets/Sites/Demo and Assets/Units/Demo.
/// </summary>
public static partial class DemoDataService
{
    /// <summary>
    /// False in the test run: Demonstration Data then adds only the original 17 units (their records are what most tests
    /// check), not the whole fleet of 200 and more. The fleet tests turn it on.
    /// </summary>
    internal static bool FullFleet { get; set; } = true;

    /// <summary>The <c>AppSettings</c> key listing the blank reference-model fields Demonstration Data filled in (removed again by <see cref="Remove"/>).</summary>
    internal const string FilledFieldsSetting = "DemoDataFilledReferenceFields";

    /// <summary>The folder under Assets/Sites and Assets/Units that holds the demonstration photos.</summary>
    public const string PhotoFolder = "Demo";

    internal sealed record DemoFacility(string Name, string FacilityName, string Address, string City, string State, string Zip,
        string Shortcode, string Code, string Photo);

    internal static readonly DemoFacility[] Facilities =
    {
        new(MainSite, "Cedar Ridge Health", "2400 Riverbend Parkway", "Fort Collins", "Colorado", "80525", "CRMC", "CR",
            "site-regional-medical-center.jpg"),
        new("Lakeshore Community Hospital", "Lakeshore Health Partners", "615 Harbor View Drive", "Traverse City", "Michigan", "49684",
            "LCH", "LS", "site-community-hospital.jpg"),
        new(SecondSite, "Summit Diagnostic Group", "88 Commerce Park Boulevard", "Chattanooga", "Tennessee", "37421", "SOI", "SU",
            "site-outpatient-imaging.jpg"),
        new("Bellwether Women's Imaging Center", "Bellwether Women's Health", "1200 Magnolia Avenue", "Savannah", "Georgia", "31401",
            "BWIC", "BW", "site-womens-imaging.jpg"),
        new("Pinecrest Multi-Specialty Clinic", "Pinecrest Medical & Dental Group", "3150 Mesa Verde Road NE", "Albuquerque", "New Mexico",
            "87110", "PMSC", "PC", "site-clinic-dental.jpg")
    };

    /// <summary>
    /// A make and model of the fleet: its unit type, the photo set (<c>unit-&lt;Photo&gt;-n.jpg</c>) and the variants it may show,
    /// the golden cases its readings come from (the first one's unit fields are the model's capability fields), and other
    /// reference-model values.
    /// </summary>
    internal sealed record DemoSpec(string Key, string UnitType, string Make, string Model, string Photo, int[] Variants, string[] Cases,
        (string Key, string Value)[] Extra);

    private static DemoSpec Spec(string key, string type, string make, string model, string photo, int[] variants, string[] cases,
        params (string, string)[] extra) => new(key, type, make, model, photo, variants, cases, extra);

    private static readonly int[] All3 = { 1, 2, 3 };
    private static readonly int[] V12 = { 1, 2 };
    private static readonly int[] V3 = { 3 };

    internal static readonly DemoSpec[] Specs =
    {
        // X-ray
        Spec("xr-ysio", Modalities.XRayRoom, "Siemens Healthineers", "Ysio Max", "xray-room", V12, new[] { "rad-13" }, ("detectorType", "DR flat panel"), ("maxKvp", "150")),
        Spec("xr-drx", Modalities.XRayRoom, "Carestream", "DRX-Evolution Plus", "xray-room", All3, new[] { "rad-01", "rad-11", "rad-12" }, ("detectorType", "DR flat panel")),
        Spec("xr-ge656", Modalities.XRayRoom, "GE HealthCare", "Definium 656 HD", "xray-room", All3, new[] { "rad-12", "rad-01" }, ("detectorType", "DR flat panel")),
        Spec("xr-shimadzu", Modalities.XRayRoom, "Shimadzu", "RADspeed Pro style MF", "xray-room", All3, new[] { "rad-11" }),
        Spec("xr-philips", Modalities.XRayRoom, "Philips", "Radiography 7300 C", "xray-room", V12, new[] { "rad-14" }),
        Spec("px-amx", Modalities.XRayPortable, "GE HealthCare", "AMX Navigate", "xray-portable", All3, new[] { "rad-02", "rad-03" }, ("powerSource", "Battery")),
        Spec("px-mobilett", Modalities.XRayPortable, "Siemens Healthineers", "Mobilett Elara Max", "xray-portable", All3, new[] { "rad-04", "rad-05", "rad-06" }),
        Spec("px-drx", Modalities.XRayPortable, "Carestream", "DRX-Revolution", "xray-portable", All3, new[] { "rad-07", "rad-08" }),
        Spec("px-fdr", Modalities.XRayPortable, "Fujifilm", "FDR Go PLUS", "xray-portable", All3, new[] { "rad-04", "rad-06", "rad-08" }),
        Spec("cab-faxitron", Modalities.XRayCabinet, "Faxitron", "BioVision", "xray-cabinet", V12, new[] { "cab-01", "cab-02" }),
        Spec("cab-brevera", Modalities.XRayCabinet, "Hologic", "Brevera", "xray-cabinet", V12, new[] { "cab-03" }),
        Spec("cab-rapiscan", Modalities.XRayCabinet, "Rapiscan", "620DV", "xray-cabinet", V3, new[] { "cab-07-synthetic" }),
        Spec("cab-smiths", Modalities.XRayCabinet, "Smiths Detection", "HI-SCAN 6040i", "xray-cabinet", V3, new[] { "cab-04" }),
        // Fluoroscopy
        Spec("rf-luminos", Modalities.FluoroRoom, "Siemens Healthineers", "Luminos dRF Max", "fluoro-room", All3, new[] { "fl-room-01" }, ("detectorType", "Flat panel")),
        Spec("rf-qnamix", Modalities.FluoroRoom, "Siemens Healthineers", "LUMINOS Q.namix T", "fluoro-room", All3, new[] { "fl-room-02" }),
        Spec("rf-precision", Modalities.FluoroRoom, "GE HealthCare", "Precision 600", "fluoro-room", All3, new[] { "fl-room-03" }),
        Spec("ca-oec", Modalities.FluoroCArm, "GE HealthCare", "OEC Elite CFD", "fluoro-c-arm", V12, new[] { "fl-carm-01", "fl-carm-02" }, ("kapMeter", "Built-in chamber")),
        Spec("ca-oec9900", Modalities.FluoroCArm, "GE HealthCare", "OEC 9900 Elite", "fluoro-c-arm", V12, new[] { "fl-carm-03" }),
        Spec("ca-pulsera", Modalities.FluoroCArm, "Philips", "BV Pulsera", "fluoro-c-arm", V12, new[] { "fl-carm-04" }),
        Spec("ca-zenition", Modalities.FluoroCArm, "Philips", "Zenition 70", "fluoro-c-arm", V12, new[] { "fl-carm-05", "fl-carm-06" }),
        Spec("ca-cios", Modalities.FluoroCArm, "Siemens Healthineers", "Cios Alpha", "fluoro-c-arm", V12, new[] { "fl-carm-01", "fl-carm-02" }),
        Spec("ca-oarm", Modalities.FluoroCArm, "Medtronic", "O-arm O2", "fluoro-c-arm", V3, new[] { "fl-oarm-02" }),
        Spec("mini-insight", Modalities.FluoroMiniCArm, "Hologic", "Fluoroscan InSight FD", "fluoro-mini-c-arm", All3, new[] { "fl-mini-01", "fl-mini-02", "fl-mini-03" }),
        Spec("mini-orthoscan", Modalities.FluoroMiniCArm, "Orthoscan", "Orthoscan TAU 1515", "fluoro-mini-c-arm", All3, new[] { "fl-mini-02", "fl-mini-03" }),
        Spec("mini-miniview", Modalities.FluoroMiniCArm, "GE HealthCare", "OEC MiniView MAX", "fluoro-mini-c-arm", All3, new[] { "fl-mini-03", "fl-mini-01" }),
        Spec("cath-azurion", Modalities.FluoroCathLab, "Philips", "Azurion 7 M20", "fluoro-cath-lab", All3, new[] { "fl-cath-06", "fl-cath-07", "fl-cath-09" }, ("planes", "Single plane")),
        Spec("cath-allura", Modalities.FluoroCathLab, "Philips", "Allura Xper FD20", "fluoro-cath-lab", All3, new[] { "fl-cath-05" }),
        Spec("cath-artis", Modalities.FluoroCathLab, "Siemens Healthineers", "ARTIS icono floor", "fluoro-cath-lab", All3, new[] { "fl-cath-02", "fl-cath-03", "fl-cath-04" }),
        Spec("cath-allia", Modalities.FluoroCathLab, "GE HealthCare", "Allia IGS 5", "fluoro-cath-lab", All3, new[] { "fl-cath-08" }),
        // CT
        Spec("ct-ge-evo", Modalities.CT, "GE HealthCare", "Revolution EVO", "ct", All3, new[] { "ct-11" }, ("detectorRows", "64"), ("bore", "70")),
        Spec("ct-sie-goup", Modalities.CT, "Siemens Healthineers", "SOMATOM go.Up", "ct", All3, new[] { "ct-01", "ct-04", "ct-07" }, ("detectorRows", "32"), ("bore", "70")),
        Spec("ct-sie-edge", Modalities.CT, "Siemens Healthineers", "SOMATOM Definition Edge", "ct", All3, new[] { "ct-03", "ct-06" }),
        Spec("ct-sie-as", Modalities.CT, "Siemens Healthineers", "SOMATOM Definition AS", "ct", All3, new[] { "ct-05", "ct-10", "ct-13", "ct-02" }),
        Spec("ct-canon", Modalities.CT, "Canon Medical Systems", "Aquilion Serve SP", "ct", All3, new[] { "ct-08", "ct-14", "ct-15" }),
        Spec("ct-fuji", Modalities.CT, "Fujifilm", "SCENARIA View", "ct", All3, new[] { "ct-09" }),
        Spec("ct-philips", Modalities.CT, "Philips", "Brilliance Big Bore", "ct", All3, new[] { "ct-12" }),
        // MRI
        Spec("mr-altea", Modalities.MRI, "Siemens Healthineers", "MAGNETOM Altea", "mri", V12, new[] { "mri-03", "mri-05" }, ("bore", "70")),
        Spec("mr-sola", Modalities.MRI, "Siemens Healthineers", "MAGNETOM Sola", "mri", V12, new[] { "mri-05", "mri-03" }),
        Spec("mr-vida", Modalities.MRI, "Siemens Healthineers", "MAGNETOM Vida", "mri", V12, new[] { "mri-07" }),
        Spec("mr-freemax", Modalities.MRI, "Siemens Healthineers", "MAGNETOM Free.Max", "mri", V12, new[] { "mri-02", "mri-04", "mri-01" }, ("bore", "80")),
        Spec("mr-artist", Modalities.MRI, "GE HealthCare", "SIGNA Artist", "mri", V12, new[] { "mri-06", "mri-08" }),
        // Ultrasound
        Spec("us-logiq", Modalities.Ultrasound, "GE HealthCare", "LOGIQ E10", "ultrasound", All3, new[] { "us-ge-01", "us-philips-01" }, ("formFactor", "Cart")),
        Spec("us-epiq", Modalities.Ultrasound, "Philips", "EPIQ Elite", "ultrasound", All3, new[] { "us-philips-02", "us-philips-03", "us-philips-04" }),
        Spec("us-aplio", Modalities.Ultrasound, "Canon Medical Systems", "Aplio i800", "ultrasound", All3, new[] { "us-philips-04", "us-ge-01" }),
        Spec("us-sonosite", Modalities.Ultrasound, "Fujifilm Sonosite", "Sonosite PX", "ultrasound", All3, new[] { "us-philips-03", "us-philips-02" }),
        Spec("us-voluson", Modalities.Ultrasound, "GE HealthCare", "Voluson Expert 22", "ultrasound", All3, new[] { "us-philips-02", "us-ge-01" }),
        // Mammography
        Spec("mg-hologic", Modalities.MammoRoom, "Hologic", "Selenia Dimensions 5000", "mammo-room", All3, new[] { "mam-01", "mam-03" }, ("targetFilter", "W/Rh; W/Ag")),
        Spec("mg-3d", Modalities.MammoRoom, "Hologic", "3Dimensions", "mammo-room", All3, new[] { "mam-03", "mam-01" }),
        Spec("mg-hologic-2d", Modalities.MammoRoom, "Hologic", "Selenia Dimensions 3000", "mammo-room", All3, new[] { "mam-02" }),
        Spec("mg-siemens", Modalities.MammoRoom, "Siemens Healthineers", "MAMMOMAT Revelation", "mammo-room", All3, new[] { "mam-sie-01" }),
        Spec("mg-pristina", Modalities.MammoRoom, "GE HealthCare", "Senographe Pristina", "mammo-room", All3, new[] { "mam-ge-02" }),
        Spec("stx-affirm", Modalities.MammoStereotactic, "Hologic", "Affirm", "mammo-stereo", All3, new[] { "stx-upright-01", "stx-upright-02", "stx-upright-01-dcf" }),
        Spec("stx-prone", Modalities.MammoStereotactic, "Hologic", "Affirm Prone Biopsy System", "mammo-stereo", All3, new[] { "stx-prone-01" }),
        Spec("stx-serena", Modalities.MammoStereotactic, "GE HealthCare", "Pristina Serena", "mammo-stereo", All3, new[] { "stx-ge-01", "stx-ge-02" }),
        Spec("mon-barco", Modalities.MammoMonitor, "Barco", "MDMC-12133", "mammo-monitor", All3, new[] { "barco-v9-2026", "barco-v6-2025", "barco-v5-2025", "barco-v3-2024" }),
        Spec("mon-hologic", Modalities.MammoMonitor, "Hologic", "MDMC-12133", "mammo-monitor", All3, new[] { "hologic-v8-2025" }),
        Spec("mon-eizo", Modalities.MammoMonitor, "Eizo", "RadiForce RX850-BK", "mammo-monitor", All3, new[] { "eizo-synth-pass", "eizo-synth-inside" }),
        Spec("mon-dbi", Modalities.MammoMonitor, "Double Black Imaging", "C5MPn", "mammo-monitor", All3, new[] { "dbi-synth-pass" }),
        Spec("mon-dbi-acr", Modalities.MammoMonitor, "Double Black Imaging", "31HN713D", "mammo-monitor", All3, new[] { "acr-dbi-2024", "acr-synth-two-monitors-pass" }),
        Spec("mon-jvc", Modalities.MammoMonitor, "JVC", "CL-S1200", "mammo-monitor", All3, new[] { "jvc-synth-pass", "jvc-synth-limit" }),
        // Nuclear medicine
        Spec("nm-intevo", Modalities.NMGammaCamera, "Siemens Healthineers", "Symbia Intevo", "nm-gamma-camera", V12, new[] { "nm-gc-09", "nm-gc-11" }, ("heads", "2"), ("ctOption", "Diagnostic CT")),
        Spec("nm-850", Modalities.NMGammaCamera, "GE HealthCare", "NM/CT 850", "nm-gamma-camera", V12, new[] { "nm-gc-02", "nm-gc-04" }, ("heads", "2")),
        Spec("nm-hawkeye", Modalities.NMGammaCamera, "GE HealthCare", "Infinia Hawkeye 4", "nm-gamma-camera", V12, new[] { "nm-gc-01", "nm-gc-03" }, ("heads", "2")),
        Spec("nm-myospect", Modalities.NMGammaCamera, "GE HealthCare", "MyoSPECT", "nm-gamma-camera", V3, new[] { "nm-gc-06" }),
        Spec("nm-cardiomd", Modalities.NMGammaCamera, "Philips", "CardioMD", "nm-gamma-camera", V3, new[] { "nm-gc-10", "nm-gc-12" }),
        Spec("nm-dspect", Modalities.NMGammaCamera, "Spectrum Dynamics", "D-SPECT", "nm-gamma-camera", V3, new[] { "nm-gc-08" }),
        Spec("nm-750b", Modalities.NMGammaCamera, "GE HealthCare", "Discovery NM 750b", "nm-gamma-camera", V3, new[] { "nm-gc-07" }),
        Spec("pet-dmi", Modalities.NMPET, "GE HealthCare", "Discovery MI", "nm-pet", All3, new[] { "nm-pet-05", "nm-pet-01" }),
        Spec("pet-dst", Modalities.NMPET, "GE HealthCare", "Discovery ST", "nm-pet", All3, new[] { "nm-pet-01", "nm-pet-05" }),
        Spec("pet-mct", Modalities.NMPET, "Siemens Healthineers", "Biograph mCT", "nm-pet", All3, new[] { "nm-pet-06" }),
        // Bone densitometry
        Spec("dexa-horizon", Modalities.DEXA, "Hologic", "Horizon W", "dexa", All3, new[] { "dexa-hologic-02", "dexa-hologic-01", "dexa-hologic-03" }),
        Spec("dexa-prodigy", Modalities.DEXA, "GE Healthcare", "Lunar Prodigy", "dexa", All3, new[] { "dexa-ge-01", "dexa-ge-04" }),
        Spec("dexa-idxa", Modalities.DEXA, "GE Healthcare", "Lunar iDXA", "dexa", All3, new[] { "dexa-ge-05" }),
        // Dental
        Spec("dent-dexcowin", Modalities.DentalIntraoral, "Dexcowin", "Cocoon DX-7017", "dental-intraoral", V3, new[] { "dental-dex-2025" }),
        Spec("dent-nomad", Modalities.DentalIntraoral, "KaVo", "NOMAD Pro2", "dental-intraoral", V3, new[] { "dental-kavo-sample", "dental-syn-kvp-minus-7-passes-at-10", "dental-syn-hvl-interpolated-70.5kv" }),
        Spec("dent-preva", Modalities.DentalIntraoral, "Midmark", "Preva", "dental-intraoral", V12, new[] { "dental-midmark-sample" }),
        Spec("dent-prox", Modalities.DentalIntraoral, "Planmeca", "ProX", "dental-intraoral", V12, new[] { "dental-kavo-sample" }),
        Spec("dent-heliodent", Modalities.DentalIntraoral, "Dentsply Sirona", "Heliodent Plus", "dental-intraoral", V12, new[] { "dental-nomad-2026" }),
        Spec("pano-promax", Modalities.DentalPanoramic, "Planmeca", "ProMax", "dental-panoramic", All3, new[] { "dental-pano-syn-pass" }),
        Spec("pano-cs8100", Modalities.DentalPanoramic, "Carestream", "CS 8100", "dental-panoramic", All3, new[] { "dental-pano-syn-pass" }),
        Spec("pano-orthophos", Modalities.DentalPanoramic, "Dentsply Sirona", "Orthophos XG", "dental-panoramic", All3, new[] { "dental-pano-syn-fixed-time" }),
        Spec("cbct-cs8100", Modalities.DentalCBCT, "Carestream", "CS 8100 3D", "dental-cbct", All3, new[] { "dental-cbct-cs8100-2020" }),
        Spec("cbct-icat", Modalities.DentalCBCT, "iCAT", "FLX", "dental-cbct", All3, new[] { "dental-cbct-icat-flx-2019" })
    };

    private static readonly Dictionary<string, DemoSpec> SpecByKey = Specs.ToDictionary(s => s.Key, StringComparer.Ordinal);

    /// <summary>One unit of the fleet: where it is, its serial and labels, and the model it is.</summary>
    internal sealed record FleetUnit(string Site, string Serial, string SpecKey, string Room, string Department, string LocalId,
        double Quality = 0, int? IntervalMonths = null, bool Original = false)
    {
        public DemoSpec Spec => SpecByKey[SpecKey];
    }

    /// <summary>The original 17 units (the image series, QC, shielding, dosimetry, overdue and due-soon examples are theirs).</summary>
    private static readonly FleetUnit[] OriginalUnits =
    {
        new(MainSite, "DEMO-XR-101", "xr-ysio", "101", "Radiology", "XR 1", Original: true),
        new(MainSite, "DEMO-XR-102", "xr-drx", "102", "Radiology", "XR 2", Original: true),
        new(MainSite, "DEMO-XR-103", "xr-ysio", "103", "Emergency", "XR ED", Quality: -1.2, Original: true),
        new(MainSite, "DEMO-PX-201", "px-amx", "—", "Radiology", "Portable 1", Original: true),
        new(MainSite, "DEMO-RF-110", "rf-luminos", "110", "Radiology", "R/F 1", Original: true),
        new(MainSite, "DEMO-CA-301", "ca-oec", "OR 3", "Surgery", "C-arm 1", Original: true),
        new(MainSite, "DEMO-CT-401", "ct-ge-evo", "120", "Radiology", "CT 1", Original: true),
        new(MainSite, "DEMO-CT-402", "ct-sie-goup", "121", "Emergency", "CT 2", Original: true),
        new(MainSite, "DEMO-MR-501", "mr-altea", "130", "Radiology", "MR 1", Original: true),
        new(MainSite, "DEMO-US-601", "us-logiq", "140", "Radiology", "US 1", Original: true),
        new(MainSite, "DEMO-MG-701", "mg-hologic", "150", "Breast Imaging", "Mammo 1", Original: true),
        new(MainSite, "DEMO-NM-801", "nm-intevo", "160", "Nuclear Medicine", "NM 1", IntervalMonths: 6, Original: true),
        // A second site, so each model has other units to be compared with.
        new(SecondSite, "DEMO-XR-901", "xr-ysio", "1", "Imaging", "SOI XR 1", Original: true),
        new(SecondSite, "DEMO-XR-902", "xr-ysio", "2", "Imaging", "SOI XR 2", Quality: 0.6, Original: true),
        new(SecondSite, "DEMO-PX-903", "px-amx", "—", "Imaging", "SOI Portable", Original: true),
        new(SecondSite, "DEMO-CT-904", "ct-ge-evo", "5", "Imaging", "SOI CT", Original: true),
        new(SecondSite, "DEMO-MG-905", "mg-hologic", "7", "Imaging", "SOI Mammo", Original: true)
    };

    /// <summary>How many units of a model a facility has, in which department, and how their rooms are numbered.</summary>
    private sealed record FleetLine(string SpecKey, int Count, string Department, string RoomPrefix, int FirstRoom);

    private static FleetLine L(string spec, int count, string department, string roomPrefix = "", int firstRoom = 1) =>
        new(spec, count, department, roomPrefix, firstRoom);

    private static readonly (string Site, FleetLine[] Lines)[] FleetLines =
    {
        (MainSite, new[]
        {
            L("xr-ysio", 2, "Radiology", "", 104), L("xr-drx", 1, "Radiology", "", 106), L("xr-ge656", 2, "Orthopedics", "OC-", 1),
            L("px-amx", 4, "Radiology", "—"), L("px-mobilett", 4, "Intensive Care", "—"), L("rf-qnamix", 1, "Radiology", "", 111),
            L("ca-oec", 2, "Surgery", "OR ", 4), L("ca-zenition", 2, "Surgery", "OR ", 6), L("ca-oarm", 1, "Surgery", "OR ", 9),
            L("ca-cios", 1, "Pain Management", "PM-", 2), L("mini-insight", 1, "Orthopedics", "OC-", 5), L("mini-orthoscan", 1, "Hand Surgery", "HS-", 1),
            L("cath-azurion", 2, "Cardiac Cath Lab", "CL-", 1), L("cath-artis", 1, "Interventional Radiology", "IR-", 1),
            L("cath-allia", 1, "Electrophysiology", "EP-", 1), L("ct-sie-edge", 1, "Radiology", "", 122), L("ct-canon", 1, "Cancer Center", "CC-", 3),
            L("mr-vida", 1, "Radiology", "", 131), L("mr-artist", 1, "Radiology", "", 132), L("us-epiq", 4, "Radiology", "", 141),
            L("us-logiq", 3, "Vascular Lab", "VL-", 1), L("us-sonosite", 3, "Emergency", "ED-", 11), L("mg-hologic", 2, "Breast Imaging", "", 151),
            L("stx-affirm", 1, "Breast Imaging", "", 155), L("mon-barco", 4, "Breast Imaging", "RR-", 1), L("mon-eizo", 2, "Breast Imaging", "RR-", 5),
            L("nm-850", 1, "Nuclear Medicine", "", 161), L("nm-myospect", 1, "Cardiology", "CV-", 4), L("pet-dmi", 1, "Nuclear Medicine", "", 165),
            L("cab-faxitron", 1, "Surgical Pathology", "SP-", 2), L("cab-brevera", 1, "Breast Imaging", "", 156),
            L("cab-rapiscan", 1, "Security", "MR-", 1), L("dexa-horizon", 1, "Radiology", "", 170)
        }),
        ("Lakeshore Community Hospital", new[]
        {
            L("xr-shimadzu", 3, "Imaging", "X", 1), L("xr-philips", 2, "Emergency", "ER-X", 1), L("px-drx", 3, "Imaging", "—"),
            L("px-fdr", 2, "Intensive Care", "—"), L("rf-precision", 1, "Imaging", "F", 1), L("ca-oec9900", 2, "Surgery", "OR ", 1),
            L("ca-pulsera", 1, "Surgery", "OR ", 3), L("mini-miniview", 1, "Surgery", "OR ", 4), L("cath-allura", 1, "Cardiac Cath Lab", "CL-", 1),
            L("ct-sie-as", 1, "Imaging", "CT", 1), L("ct-canon", 1, "Emergency", "ER-CT", 1), L("ct-fuji", 1, "Imaging", "CT", 2),
            L("mr-sola", 1, "Imaging", "MR", 1), L("us-logiq", 3, "Imaging", "US", 1), L("us-aplio", 2, "Imaging", "US", 4),
            L("us-epiq", 1, "Cardiology", "ECHO-", 1), L("mg-siemens", 2, "Women's Imaging", "M", 1), L("stx-prone", 1, "Women's Imaging", "M", 3),
            L("mon-barco", 2, "Women's Imaging", "RR-", 1), L("mon-jvc", 2, "Women's Imaging", "RR-", 3), L("nm-hawkeye", 1, "Nuclear Medicine", "NM", 1),
            L("nm-cardiomd", 1, "Cardiology", "NC-", 1), L("pet-dst", 1, "Nuclear Medicine", "NM", 2), L("dexa-prodigy", 1, "Imaging", "BD", 1),
            L("cab-smiths", 1, "Security", "LD-", 1)
        }),
        (SecondSite, new[]
        {
            L("xr-ge656", 2, "Imaging", "", 3), L("xr-drx", 1, "Imaging", "", 4), L("rf-luminos", 1, "Imaging", "", 6),
            L("ct-sie-goup", 1, "Imaging", "", 8), L("ct-philips", 1, "Imaging", "", 9), L("mr-sola", 1, "Imaging", "", 10),
            L("mr-freemax", 1, "Imaging", "", 11), L("us-logiq", 3, "Imaging", "", 12), L("us-aplio", 2, "Imaging", "", 15),
            L("mg-hologic", 2, "Imaging", "", 17), L("stx-affirm", 1, "Imaging", "", 19), L("mon-barco", 2, "Imaging", "RR-", 1),
            L("mon-dbi", 2, "Imaging", "RR-", 3), L("nm-intevo", 1, "Imaging", "", 20), L("nm-dspect", 1, "Imaging", "", 21),
            L("pet-mct", 1, "Imaging", "", 22), L("dexa-horizon", 1, "Imaging", "", 23), L("dexa-idxa", 1, "Imaging", "", 24)
        }),
        ("Bellwether Women's Imaging Center", new[]
        {
            L("mg-hologic", 2, "Mammography", "M", 1), L("mg-3d", 2, "Mammography", "M", 3), L("mg-hologic-2d", 1, "Mammography", "M", 5),
            L("mg-pristina", 2, "Mammography", "M", 6), L("mg-siemens", 1, "Mammography", "M", 8), L("stx-affirm", 1, "Breast Biopsy", "B", 1),
            L("stx-prone", 1, "Breast Biopsy", "B", 2), L("stx-serena", 1, "Breast Biopsy", "B", 3), L("mon-barco", 6, "Reading Room", "RR-", 1),
            L("mon-eizo", 2, "Reading Room", "RR-", 7), L("mon-dbi-acr", 2, "Reading Room", "RR-", 9), L("mon-hologic", 2, "Technologist Stations", "TS-", 1),
            L("us-epiq", 4, "Breast Ultrasound", "U", 1), L("us-voluson", 2, "Obstetrics", "OB-", 1), L("dexa-horizon", 2, "Bone Health", "D", 1),
            L("dexa-idxa", 1, "Bone Health", "D", 3), L("nm-750b", 1, "Molecular Breast Imaging", "MBI-", 1), L("cab-brevera", 1, "Breast Biopsy", "B", 4),
            L("cab-faxitron", 1, "Breast Biopsy", "B", 5), L("xr-drx", 1, "General Imaging", "X", 1)
        }),
        ("Pinecrest Multi-Specialty Clinic", new[]
        {
            L("xr-shimadzu", 2, "Family Medicine", "FM-X", 1), L("xr-ge656", 1, "Orthopedics", "OR-X", 1), L("px-fdr", 1, "Urgent Care", "—"),
            L("mini-insight", 1, "Orthopedics", "OR-", 3), L("ca-cios", 1, "Pain Management", "PM-", 1), L("ct-sie-goup", 1, "Imaging", "IM-", 1),
            L("mr-freemax", 1, "Imaging", "IM-", 2), L("us-logiq", 2, "Imaging", "IM-", 3), L("us-sonosite", 2, "Urgent Care", "UC-", 1),
            L("dexa-prodigy", 1, "Women's Health", "WH-", 1), L("dent-dexcowin", 4, "Dental", "Op ", 1), L("dent-nomad", 3, "Pediatric Dental", "Op ", 5),
            L("dent-preva", 4, "Dental", "Op ", 8), L("dent-prox", 3, "Oral Surgery", "OS-", 1), L("dent-heliodent", 2, "Orthodontics", "Ortho ", 1),
            L("pano-promax", 1, "Dental", "Pano ", 1), L("pano-cs8100", 1, "Orthodontics", "Pano ", 2), L("pano-orthophos", 1, "Oral Surgery", "Pano ", 3),
            L("cbct-cs8100", 1, "Oral Surgery", "CBCT ", 1), L("cbct-icat", 1, "Dental", "CBCT ", 2)
        })
    };

    /// <summary>Short codes used in generated serial numbers and local ids, by unit type.</summary>
    private static readonly Dictionary<string, (string Serial, string Label)> TypeCodes = new(StringComparer.Ordinal)
    {
        [Modalities.XRayRoom] = ("XR", "XR"), [Modalities.XRayPortable] = ("PX", "Portable"), [Modalities.XRayCabinet] = ("CB", "Cabinet"),
        [Modalities.FluoroRoom] = ("RF", "R/F"), [Modalities.FluoroCArm] = ("CA", "C-arm"), [Modalities.FluoroMiniCArm] = ("MC", "Mini C-arm"),
        [Modalities.FluoroCathLab] = ("CL", "Cath"), [Modalities.CT] = ("CT", "CT"), [Modalities.MRI] = ("MR", "MR"),
        [Modalities.Ultrasound] = ("US", "US"), [Modalities.MammoRoom] = ("MG", "Mammo"), [Modalities.MammoStereotactic] = ("SX", "Stereo"),
        [Modalities.MammoMonitor] = ("MM", "Monitor"), [Modalities.NMGammaCamera] = ("NM", "NM"), [Modalities.NMPET] = ("PT", "PET"),
        [Modalities.DentalIntraoral] = ("DI", "Intraoral"), [Modalities.DentalPanoramic] = ("DP", "Pano"), [Modalities.DentalCBCT] = ("DC", "CBCT"),
        [Modalities.DEXA] = ("BD", "DEXA")
    };

    /// <summary>
    /// Every unit of the demonstration data: the original 17, then (when <see cref="FullFleet"/>) the rest of the fleet, with
    /// serial numbers DEMO-&lt;facility&gt;-&lt;type&gt;&lt;nn&gt; and local ids numbered per facility and unit type.
    /// </summary>
    internal static IReadOnlyList<FleetUnit> Fleet(bool full)
    {
        var units = new List<FleetUnit>(OriginalUnits);
        if (!full) return units;
        foreach (var (site, lines) in FleetLines)
        {
            var code = Facilities.Single(f => f.Name == site).Code;
            var numbers = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var original in OriginalUnits.Where(u => u.Site == site))
                numbers[original.Spec.UnitType] = numbers.GetValueOrDefault(original.Spec.UnitType) + 1;
            foreach (var line in lines)
            {
                var spec = SpecByKey[line.SpecKey];
                var (serialCode, label) = TypeCodes[spec.UnitType];
                for (var i = 0; i < line.Count; i++)
                {
                    var n = numbers[spec.UnitType] = numbers.GetValueOrDefault(spec.UnitType) + 1;
                    var room = line.RoomPrefix == "—" ? "—" : line.RoomPrefix + (line.FirstRoom + i).ToString(CultureInfo.InvariantCulture);
                    units.Add(new FleetUnit(site, $"{SerialPrefix}{code}-{serialCode}{n:00}", line.SpecKey, room, line.Department,
                        $"{label} {n}"));
                }
            }
        }
        return units;
    }

    // ------------------------------------------------------------------ facilities and photos

    /// <summary>
    /// The demonstration facilities the fleet has units at, added when missing (an existing site of the same name is used as it
    /// is); their ids join <paramref name="siteIds"/>. Returns how many sites were added.
    /// </summary>
    private static int EnsureFacilities(Dictionary<string, int> siteIds, ISet<string> needed)
    {
        var added = 0;
        foreach (var f in Facilities)
        {
            if (siteIds.ContainsKey(f.Name) || !needed.Contains(f.Name)) continue;
            var site = new Sites
            {
                Name = f.Name, FacilityName = f.FacilityName, AddressLine1 = f.Address, City = f.City, State = f.State, ZIP = f.Zip,
                Shortcode = f.Shortcode, Owner = DemoPhysicist, PhotoPath = CopyPhoto(f.Photo, GlobalConfig.assetPath_Sites)
            };
            if (!EquipmentManager.AddSite(site) || site.SiteID is not { } id) continue;
            siteIds[f.Name] = id;
            added++;
        }
        return added;
    }

    /// <summary>
    /// The demonstration sites still standing: a facility of the demonstration list at its demonstration address (a site of the
    /// same name that someone else made has another address and is left alone).
    /// </summary>
    private static List<Sites> DemoSites() =>
        EquipmentManager.GetSites().Where(s => Facilities.Any(f => string.Equals(f.Name, s.Name?.Trim(), StringComparison.OrdinalIgnoreCase)
                                                                    && string.Equals(f.Address, s.AddressLine1?.Trim(), StringComparison.OrdinalIgnoreCase)))
            .ToList();

    /// <summary>Deletes the demonstration sites that no longer have units or dose reports; returns how many.</summary>
    private static int RemoveDemoSites()
    {
        var removed = 0;
        foreach (var site in DemoSites())
        {
            var id = site.SiteID!.Value;
            var units = Db.Query("SELECT COUNT(*) FROM Units WHERE CAST(SiteID AS INTEGER) = $id", r => r.Int(0) ?? 0, ("$id", id)).FirstOrDefault();
            var reports = Db.Query("SELECT COUNT(*) FROM DoseReports WHERE SiteID = $id", r => r.Int(0) ?? 0, ("$id", id)).FirstOrDefault();
            if (units + reports > 0) continue;
            EquipmentManager.DeleteSite(id);
            removed++;
        }
        return removed;
    }

    /// <summary>The photo a unit shows: one of its model's variants, the same for the same serial number every time.</summary>
    internal static string PhotoFileFor(FleetUnit unit)
    {
        var variants = unit.Spec.Variants;
        var variant = variants[(int)(StableHash(unit.Serial) % (uint)variants.Length)];
        return $"unit-{unit.Spec.Photo}-{variant}.jpg";
    }

    /// <summary>
    /// Copies a built-in photo (embedded as <c>DemoData.&lt;file&gt;</c>) into <paramref name="assetFolder"/>/Demo, once, and returns
    /// its stored path; null when it can't be written (the unit or site is then added without a photo).
    /// </summary>
    internal static string? CopyPhoto(string file, string assetFolder)
    {
        try
        {
            var folder = Path.Combine(assetFolder, PhotoFolder);
            var path = Path.Combine(folder, file);
            if (!File.Exists(path))
            {
                Directory.CreateDirectory(folder);
                using var stream = typeof(DemoDataService).Assembly.GetManifestResourceStream("DemoData." + file)
                                   ?? throw new FileNotFoundException($"The built-in demonstration photo {file} is missing.", file);
                var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                using (var target = File.Create(temp)) stream.CopyTo(target);
                File.Move(temp, path, overwrite: true);
            }
            return GlobalConfig.ToStoredAssetPath(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            LogService.Warn($"The demonstration photo {file} could not be copied.", e);
            return null;
        }
    }

    /// <summary>Deletes the demonstration photos no unit or site shows any more, and their folders when empty.</summary>
    private static void RemoveDemoPhotos()
    {
        var used = EquipmentManager.GetUnits().Select(u => u.PhotoPath).Concat(EquipmentManager.GetSites().Select(s => s.PhotoPath))
            .Where(p => p is not null).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var assetFolder in new[] { GlobalConfig.assetPath_Units, GlobalConfig.assetPath_Sites })
        {
            var folder = Path.Combine(assetFolder, PhotoFolder);
            if (!Directory.Exists(folder)) continue;
            foreach (var file in Directory.GetFiles(folder, "*.jpg"))
                if (!used.Contains(GlobalConfig.ToStoredAssetPath(file)))
                    Cleanup.TryDeleteFile(file);
            Cleanup.TryDeleteFolder(folder, recursive: false, log: false);
        }
    }

    // ------------------------------------------------------------------ reference models

    /// <summary>
    /// The reference model of each make and model the fleet uses: an existing one of the same make and model is used, and its
    /// blank capability fields are filled from the model's golden case (recorded in <see cref="FilledFieldsSetting"/>, so Remove
    /// can blank them again); a missing one is created with them (marked). Returns the ids by spec key and how many were created.
    /// </summary>
    private static Dictionary<string, int> EnsureReferenceModels(IEnumerable<DemoSpec> specs, out int created)
    {
        created = 0;
        var ids = new Dictionary<string, int>(StringComparer.Ordinal);
        var existing = ReferenceDataManager.GetReferenceModels();
        var filled = ReadFilledFields();
        var anyFilled = false;
        foreach (var spec in specs.Distinct())
        {
            var group = ModalityGroup.ForModality(spec.UnitType)!.Name;
            var values = CapabilityValues(spec);
            var match = existing.FirstOrDefault(r => string.Equals(r.Modality, group, StringComparison.OrdinalIgnoreCase) &&
                                                     Same(r.Make, spec.Make) && Same(r.Model, spec.Model));
            if (match?.Id is { } id)
            {
                var changed = false;
                foreach (var (key, value) in values)
                {
                    if (!string.IsNullOrWhiteSpace(match[key])) continue;
                    match[key] = value;
                    filled.Add(new FilledField(id, key, value));
                    changed = anyFilled = true;
                }
                if (changed) ReferenceDataManager.UpdateReferenceModel(match);
                ids[spec.Key] = id;
                continue;
            }

            var model = new ReferenceModel
            {
                Modality = group, Make = spec.Make, Model = spec.Model, UnitType = spec.UnitType,
                Notes = $"{Marker} Sample reference model for demonstrating testing and comparisons."
            };
            foreach (var (key, value) in values) model[key] = value;
            ids[spec.Key] = ReferenceDataManager.AddReferenceModel(model);
            existing.Add(model);
            created++;
        }
        if (anyFilled) WriteFilledFields(filled);
        return ids;
    }

    /// <summary>The model's capability fields (from its first golden case) and other values; ACR numbers are made up per model.</summary>
    internal static List<(string Key, string Value)> CapabilityValues(DemoSpec spec)
    {
        var values = new List<(string, string)>();
        if (DemoReadings.Case(spec.Cases[0]) is { } c)
            foreach (var (key, value) in c.Unit)
                values.Add((key, key switch
                {
                    "mrapNumber" => $"{1000 + StableHash(spec.Key) % 9000:0000}-{StableHash(spec.Key + "r") % 90 + 10:00}",
                    "usapNumber" => $"{10000 + StableHash(spec.Key) % 90000:00000}",
                    "phantomSerial" => $"J{1000 + StableHash(spec.Key + "p") % 9000:0000}",
                    _ => value
                }));
        foreach (var (key, value) in spec.Extra)
            if (values.All(v => v.Item1 != key)) values.Add((key, value));
        return values;
    }

    internal sealed record FilledField(int ModelId, string Key, string Value);

    private static List<FilledField> ReadFilledFields()
    {
        var json = AppSettings.Get(FilledFieldsSetting);
        if (string.IsNullOrWhiteSpace(json)) return new List<FilledField>();
        try
        {
            return JsonSerializer.Deserialize<List<FilledField>>(json) ?? new List<FilledField>();
        }
        catch (JsonException)
        {
            return new List<FilledField>();
        }
    }

    private static void WriteFilledFields(List<FilledField> filled)
    {
        using var connection = Db.Open();
        if (filled.Count == 0) AppSettings.Remove(connection, FilledFieldsSetting);
        else AppSettings.Set(connection, FilledFieldsSetting, JsonSerializer.Serialize(filled));
    }

    /// <summary>Blanks the reference-model fields Demonstration Data filled in, where they still hold its value.</summary>
    private static void ClearFilledFields()
    {
        var filled = ReadFilledFields();
        if (filled.Count == 0) return;
        foreach (var group in filled.GroupBy(f => f.ModelId))
        {
            if (ReferenceDataManager.GetReferenceModel(group.Key) is not { } model) continue;
            var changed = false;
            foreach (var f in group)
            {
                if (!string.Equals(model[f.Key], f.Value, StringComparison.Ordinal)) continue;
                model[f.Key] = null;
                changed = true;
            }
            if (changed) ReferenceDataManager.UpdateReferenceModel(model);
        }
        WriteFilledFields(new List<FilledField>());
    }

    /// <summary>FNV-1a: the same number for the same text in every run (string.GetHashCode is not).</summary>
    internal static uint StableHash(string text)
    {
        var hash = 2166136261u;
        foreach (var ch in text)
        {
            hash ^= ch;
            hash *= 16777619u;
        }
        return hash;
    }
}
