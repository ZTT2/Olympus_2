using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models;

/// <summary>A CT scan's values: the CT consoles' own rules for what the scan is (glossary: CT scan).</summary>
public sealed partial class ConsoleValues
{
    /// <summary>A scan whose type isn't picked yet (it shows the values of a spiral).</summary>
    public bool HasNoScanType => this["scanMode"] is null;

    public bool IsTopogram => Is("scanMode", CtParameters.Topogram);
    public bool IsSpiral => Is("scanMode", CtParameters.Helical);
    public bool IsSequence => Is("scanMode", CtParameters.Axial, CtParameters.Dynamic);
    public bool IsBolus => Is("scanMode", CtParameters.Bolus);

    /// <summary>A Contrast row of the scan list: the injection, not a scan.</summary>
    public bool IsContrastRow => Is("scanMode", CtParameters.Contrast);

    /// <summary>A Pause row of the scan list.</summary>
    public bool IsPauseRow => Is("scanMode", CtParameters.Pause);

    /// <summary>A scan that exposes the patient (any row but Contrast and Pause; a scan of no type yet counts).</summary>
    public bool IsExposure => !IsContrastRow && !IsPauseRow;

    /// <summary>The tube current follows the patient (CARE Dose4D, Smart mA, SUREExposure, DoseRight...).</summary>
    public bool IsModulated => this["tcm"] is not { } t || t != Off;   // not set: shown, as an old protocol's ref. mAs must be
}

/// <summary>
/// The CT parameter catalogues (the CT console cards decision): every value a CT scan or recon job can hold, stored once
/// (kV, mA, CTDIvol in mGy, display FoV in cm), with the rules for when a console shows it. The keys of the ACR protocol
/// forms (kvp, ma, pitch, ctdivol...) are kept, so protocols saved before the cards read the same. Each make's cards
/// (<see cref="CtCards"/>) say where its console shows them, in its words and units.
/// </summary>
public static class CtParameters
{
    // Rows of the scan list (canonical names; each console's names are in its layout)
    public const string Topogram = "Topogram";
    public const string Helical = "Helical";
    public const string Axial = "Axial";
    public const string Bolus = "Bolus tracking";
    public const string Dynamic = "Dynamic";
    public const string Contrast = "Contrast";
    public const string Pause = "Pause";

    /// <summary>What a row of the scan list can be: a scan, or the injection (Contrast) or a wait (Pause) between scans.</summary>
    public static readonly IReadOnlyList<string> RowTypes = new[] { Topogram, Helical, Axial, Bolus, Dynamic, Contrast, Pause };

    private const ConsoleParamKind Text = ConsoleParamKind.Text;
    private const ConsoleParamKind Choice = ConsoleParamKind.Choice;
    private const ConsoleParamKind Toggle = ConsoleParamKind.Toggle;

    private static ConsoleParam Exposure(ConsoleParam p) => p with { ShowWhen = v => v.IsExposure };

    /// <summary>Every value a row of a CT protocol's scan list can hold.</summary>
    public static readonly ConsoleCatalogue Scan = new(new[]
    {
        new ConsoleParam("label", "Scan name", Text, Hint: "e.g. Arterial, Inspiration"),
        new ConsoleParam("scanMode", "Scan type", Choice, Choices: RowTypes),

        // Where and how
        Exposure(new("range", "Range", Text, Hint: "e.g. lung apices to adrenals")),
        Exposure(new("direction", "Direction", Choice, Choices: new[] { "Craniocaudal", "Caudocranial" })),
        Exposure(new("position", "Patient position", Choice, Choices: new[] { "Supine", "Prone", "Decubitus" })),
        Exposure(new("breathing", "Breathing", Choice, Choices: new[] { "Inspiration", "Expiration", "Free breathing", "Not applicable" })),
        Exposure(new("phase", "Contrast phase", Choice,
            Choices: new[] { "Non-contrast", "Arterial", "Portal venous", "Nephrographic", "Delayed", "Bolus triggered" })),
        new ConsoleParam("delay", "Delay", Unit: "s", Hint: "after the injection, trigger or last scan") { ShowWhen = v => v.IsExposure && !v.IsTopogram },
        new ConsoleParam("tilt", "Tilt", Unit: "°") { ShowWhen = v => v.IsExposure && !v.IsTopogram },
        new ConsoleParam("topogramLength", "Topogram length", Unit: "mm") { ShowWhen = v => v.IsTopogram },
        new ConsoleParam("tubePosition", "Tube position", Choice, Choices: new[] { "Top", "Bottom", "Lateral", "Top and lateral" }) { ShowWhen = v => v.IsTopogram },

        // Technique
        Exposure(new("kvp", "Tube potential", Unit: "kV")),
        new ConsoleParam("careKv", "CARE kV", Choice, Choices: new[] { "Off", "Semi", "On" }) { Vendor = "Siemens", ShowWhen = v => v.IsExposure && !v.IsTopogram },
        new ConsoleParam("tcm", "Dose modulation", Choice, Choices: ClinicalProtocolFields.DoseModulation) { ShowWhen = v => v.IsExposure && !v.IsTopogram },
        new ConsoleParam("refMas", "Quality ref. mAs", Unit: "mAs") { Vendor = "Siemens", ShowWhen = v => v.IsExposure && !v.IsTopogram && v.IsModulated },
        new ConsoleParam("noiseIndex", "Noise index") { Vendor = "GE", ShowWhen = v => v.IsExposure && !v.IsTopogram && v.IsModulated },
        new ConsoleParam("maRange", "mA range", Unit: "mA", Hint: "e.g. 100-450") { Vendor = "GE", ShowWhen = v => v.IsExposure && !v.IsTopogram && v.IsModulated },
        new ConsoleParam("sdTarget", "Target SD", Unit: "HU") { Vendor = "Canon", ShowWhen = v => v.IsExposure && !v.IsTopogram && v.IsModulated },
        new ConsoleParam("doseRightIndex", "DoseRight index") { Vendor = "Philips", ShowWhen = v => v.IsExposure && !v.IsTopogram && v.IsModulated },
        new ConsoleParam("ma", "Tube current", Unit: "mA", Hint: "fixed, or as displayed") { ShowWhen = v => v.IsExposure },
        new ConsoleParam("effectiveMas", "Effective mAs", Unit: "mAs", Hint: "mA × rotation time ÷ pitch") { ShowWhen = v => v.IsExposure && !v.IsTopogram },
        new ConsoleParam("rotation", "Rotation time", Unit: "s") { ShowWhen = v => v.IsExposure && !v.IsTopogram },
        new ConsoleParam("pitch", "Pitch") { ShowWhen = v => v.IsSpiral || v.HasNoScanType },
        new ConsoleParam("feed", "Table feed", Unit: "mm", Hint: "per scan") { ShowWhen = v => v.IsSequence },
        new ConsoleParam("sliceWidth", "Slice", Unit: "mm", Hint: "the images' slice, as the console shows beside the acquisition")
            { ShowWhen = v => v.IsExposure && !v.IsTopogram },
        Exposure(new("collimation", "Collimation", Text, Hint: "e.g. 64 x 0.6 mm")),
        Exposure(new("scanStart", "Scan start", Choice, Choices: new[] { "Start button", "Automatic" }) { Vendor = "Siemens" }),
        new ConsoleParam("scanTrigger", "Scan trigger", Choice, Choices: new[] { "None", "ECG" }) { Vendor = "Siemens", ShowWhen = v => v.IsExposure && !v.IsTopogram },
        Exposure(new("api", "Patient instruction", Text, Hint: "e.g. Breathe in and hold, None") { Vendor = "Siemens" }),
        Exposure(new("apiLanguage", "Language", Text, Hint: "e.g. English") { Vendor = "Siemens" }),
        Exposure(new("scanTime", "Scan time", Unit: "s")),
        new ConsoleParam("cycleTime", "Cycle time", Unit: "s") { ShowWhen = v => v.IsSequence || v.IsBolus },
        new ConsoleParam("scans", "No. of scans") { ShowWhen = v => v.Is("scanMode", Dynamic) },

        // Bolus tracking
        new ConsoleParam("monitoringDelay", "Monitoring delay", Unit: "s", Hint: "from the injection to the first monitoring scan") { ShowWhen = v => v.IsBolus },
        new ConsoleParam("triggerThreshold", "Trigger level", Unit: "HU") { ShowWhen = v => v.IsBolus },
        new ConsoleParam("triggerRoi", "ROI", Text, Hint: "e.g. descending aorta") { ShowWhen = v => v.IsBolus },

        // Dose as the console displays it
        new ConsoleParam("ctdivol", "CTDIvol", Unit: "mGy", Hint: "as displayed") { ShowWhen = v => v.IsExposure },
        new ConsoleParam("dlp", "DLP", Unit: "mGy·cm") { ShowWhen = v => v.IsExposure },
        new ConsoleParam("phantom", "CTDIvol phantom", Choice, Choices: new[] { CtProtocols.Phantom16, CtProtocols.Phantom32 }) { ShowWhen = v => v.IsExposure },

        // The Contrast row: the injection
        new ConsoleParam("cmName", "Contrast medium", Text, Hint: "e.g. Omnipaque 350") { ShowWhen = v => v.IsContrastRow },
        new ConsoleParam("iodine", "Iodine concentration", Unit: "mg/ml") { ShowWhen = v => v.IsContrastRow },
        new ConsoleParam("cmVolume", "Phase I volume", Unit: "ml") { ShowWhen = v => v.IsContrastRow },
        new ConsoleParam("cmFlow", "Phase I flow", Unit: "ml/s") { ShowWhen = v => v.IsContrastRow },
        new ConsoleParam("cmPhase2", "Phase II", Toggle) { ShowWhen = v => v.IsContrastRow },
        new ConsoleParam("cmVolume2", "Phase II volume", Unit: "ml") { ShowWhen = v => v.IsContrastRow && v.IsOn("cmPhase2") },
        new ConsoleParam("cmFlow2", "Phase II flow", Unit: "ml/s") { ShowWhen = v => v.IsContrastRow && v.IsOn("cmPhase2") },
        new ConsoleParam("saline", "Saline chaser", Toggle) { ShowWhen = v => v.IsContrastRow },
        new ConsoleParam("salineVolume", "Saline volume", Unit: "ml") { ShowWhen = v => v.IsContrastRow && v.IsOn("saline") },
        new ConsoleParam("salineFlow", "Saline flow", Unit: "ml/s") { ShowWhen = v => v.IsContrastRow && v.IsOn("saline") },

        // The Pause row
        new ConsoleParam("pauseTime", "Pause", Unit: "s", Hint: "empty: until the next scan is started") { ShowWhen = v => v.IsPauseRow },

        new ConsoleParam("comments", "Comments", Text, Hint: "printed on the images")
    });

    public static readonly IReadOnlyList<string> Planes = new[] { "Axial", "Coronal", "Sagittal", "Oblique", "MIP", "3D" };
    public static readonly IReadOnlyList<string> Windows = new[] { "Brain", "Soft tissue", "Abdomen", "Lung", "Bone", "Mediastinum", "Liver", "Angio" };

    /// <summary>Every value a recon job of a CT scan can hold. The keys are those of the recon table before the cards.</summary>
    public static readonly ConsoleCatalogue Recon = new(new[]
    {
        new ConsoleParam("name", "Series description", Text, Hint: "e.g. Abdomen 5.0 Br40"),
        new ConsoleParam("plane", "Plane", Choice, Choices: Planes),
        new ConsoleParam("thickness", "Slice", Unit: "mm"),
        new ConsoleParam("interval", "Increment", Unit: "mm"),
        new ConsoleParam("kernel", "Kernel", Text, Hint: "e.g. Br40, STANDARD"),
        new ConsoleParam("iterative", "Iterative", Text, Hint: "method and strength, e.g. ADMIRE 3"),
        new ConsoleParam("window", "Window", Choice, Choices: Windows),
        new ConsoleParam("dfov", "Display FoV", Unit: "cm"),
        new ConsoleParam("centerX", "Center X", Unit: "mm"),
        new ConsoleParam("centerY", "Center Y", Unit: "mm"),
        new ConsoleParam("mirroring", "Mirroring", Choice, Choices: new[] { "None", "Left-right", "Top-bottom" }),
        new ConsoleParam("extendedScale", "Extended CT scale", Toggle),
        new ConsoleParam("imageOrder", "Image order", Choice, Choices: new[] { "Craniocaudal", "Caudocranial" }),
        new ConsoleParam("notes", "Comments", Text)
    });

    /// <summary>Every key a scan or recon row can hold.</summary>
    public static IEnumerable<string> Keys => Scan.All.Select(p => p.Key).Concat(Recon.All.Select(p => p.Key));
}
