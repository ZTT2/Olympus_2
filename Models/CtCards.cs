using System;
using System.Collections.Generic;
using System.Linq;
using static Olympus_2.Models.ConsoleBuild;

namespace Olympus_2.Models;

/// <summary>
/// The parameter cards of each make's CT console (the CT console cards decision). Siemens syngo as Zack's walkthrough video
/// shows it: a scan list of Topogram, Spiral and Sequence ranges with Contrast and Pause rows between them; Routine, Scan and
/// Recon cards for a range (Trigger for CARE Bolus); the Contrast row's own Routine card; recon jobs 1, 2, 3... with series
/// description, slice, kernel, window, FoV and centre. GE has its scan prescription panels, Philips its tabs, Canon the
/// Siemens arrangement in its words. A site library protocol of no single make uses the Siemens arrangement with plain
/// words. Each make shows only its own make-only values (Siemens quality ref. mAs, GE noise index...).
/// </summary>
public static class CtCards
{
    public const string Siemens = "Siemens";
    public const string Ge = "GE";
    public const string Philips = "Philips";
    public const string Canon = "Canon";
    public const string Plain = "Any make";

    /// <summary>The scan's Recon card: its recon jobs (the editor shows them, not tabs of values).</summary>
    public const string ReconCard = "Recon";

    public static readonly IReadOnlyList<string> Layouts = new[] { Siemens, Ge, Philips, Canon, Plain };

    /// <summary>The layout a unit of <paramref name="make"/> uses (others: the plain one).</summary>
    public static string LayoutFor(string? make) => ClinicalProtocolFields.CtVendor(make) switch
    {
        "Siemens" => Siemens,
        "GE" => Ge,
        "Philips" => Philips,
        "Canon" => Canon,
        _ => Plain
    };

    /// <summary>The cards of the scan list's rows on this console.</summary>
    public static ConsoleLayout For(string? layout) => layout switch
    {
        Siemens => Built.Siemens,
        Ge => Built.Ge,
        Philips => Built.Philips,
        Canon => Built.Canon,
        _ => Built.Plain
    };

    /// <summary>A recon job's values on this console.</summary>
    public static ConsoleLayout ReconFor(string? layout) => layout switch
    {
        Siemens => Built.SiemensRecon,
        Ge => Built.GeRecon,
        Philips => Built.PhilipsRecon,
        Canon => Built.CanonRecon,
        _ => Built.PlainRecon
    };

    private static readonly Func<ConsoleValues, bool> Exposure = v => v.IsExposure;

    /// <summary>The cards that end every scan list row's set: the Contrast row's, the Pause row's and the Recon card.</summary>
    private static IEnumerable<ConsoleCard> RowCards(string contrastCard, string pauseCard) => new[]
    {
        Card(contrastCard, Tab(contrastCard, L("cmName", "iodine", "cmVolume", "cmFlow"), "cmPhase2", "cmVolume2", "cmFlow2", "saline", "salineVolume", "salineFlow"))
            with { ShowWhen = v => v.IsContrastRow },
        Card(pauseCard, Tab(pauseCard, L("pauseTime"))) with { ShowWhen = v => v.IsPauseRow },
        new ConsoleCard(ReconCard, Array.Empty<ConsoleTab>()) { ShowWhen = v => v.IsExposure && !v.IsTopogram }
    };

    /// <summary>The Siemens arrangement, with every make's own values (each layout keeps only its make's).</summary>
    private static readonly IReadOnlyList<ConsoleCard> SiemensCards = new[]
    {
        // As on syngo CT: Routine repeats the main values beside the range; Scan has dose (top left), times (bottom left),
        // slice and table (top right) and how the scan starts (bottom right).
        Card("Routine", Tab("Routine",
            L("effectiveMas", "ma", "kvp", "ctdivol", "dlp", "phantom", "scanTime", "delay", "sliceWidth", "collimation", "tilt", "topogramLength", "tubePosition"),
            "range", "direction", "position", "breathing", "phase")) with { ShowWhen = Exposure },
        Card("Scan", Tab("Scan",
            L("refMas", "effectiveMas", "tcm", "careKv", "kvp", "noiseIndex", "maRange", "sdTarget", "doseRightIndex", "ma", "ctdivol", "scanTime", "rotation", "delay"),
            "sliceWidth", "collimation", "pitch", "feed", "direction", "cycleTime", "scans", "scanStart", "scanTrigger", "api", "apiLanguage")) with { ShowWhen = Exposure },
        Card("Trigger", Tab("Trigger", L("monitoringDelay", "cycleTime", "triggerThreshold", "triggerRoi"), "delay")) with { ShowWhen = v => v.IsBolus }
    }.Concat(RowCards("Routine", "Routine")).ToList();

    private static readonly IReadOnlyList<ConsoleCard> GeCards = new[]
    {
        Card("Scan Type", Tab("Scan Type", L("position", "breathing", "direction", "tilt", "topogramLength", "tubePosition"), "range", "phase", "delay"))
            with { ShowWhen = Exposure },
        Card("Scan Parameters", Tab("Scan Parameters", L("kvp", "tcm", "noiseIndex", "maRange", "ma"),
            "rotation", "pitch", "feed", "collimation", "scanTime", "cycleTime", "scans")) with { ShowWhen = Exposure },
        Card("SmartPrep", Tab("SmartPrep", L("monitoringDelay", "cycleTime", "triggerThreshold", "triggerRoi"), "delay")) with { ShowWhen = v => v.IsBolus },
        Card("Dose", Tab("Dose", L("ctdivol", "dlp", "phantom"))) with { ShowWhen = Exposure }
    }.Concat(RowCards("Contrast", "Pause")).ToList();

    private static readonly IReadOnlyList<ConsoleCard> PhilipsCards = new[]
    {
        Card("Geometry", Tab("Geometry", L("range", "direction", "tilt", "topogramLength", "tubePosition"), "position", "breathing", "phase"))
            with { ShowWhen = Exposure },
        Card("Dose", Tab("Dose", L("kvp", "tcm", "doseRightIndex", "effectiveMas", "ma"), "ctdivol", "dlp", "phantom")) with { ShowWhen = Exposure },
        Card("Scan", Tab("Scan", L("collimation", "rotation", "pitch", "feed", "scanTime"), "cycleTime", "scans", "delay")) with { ShowWhen = Exposure },
        Card("Bolus Tracking", Tab("Bolus Tracking", L("monitoringDelay", "cycleTime", "triggerThreshold", "triggerRoi"), "delay"))
            with { ShowWhen = v => v.IsBolus }
    }.Concat(RowCards("Contrast", "Pause")).ToList();

    private static readonly IReadOnlyList<ConsoleCard> ReconCards = new[]
    {
        // As on syngo CT: slice, kernel and window, then the FoV and its centre (left); the job type, image order and increment (right).
        Card(ReconCard, Tab(ReconCard, L("thickness", "kernel", "iterative", "window", "dfov", "centerX", "centerY", "mirroring", "extendedScale"),
            "plane", "imageOrder", "interval"))
    };

    private static readonly IReadOnlyList<ConsoleCard> GeReconCards = new[]
    {
        Card(ReconCard, Tab(ReconCard, L("thickness", "interval", "kernel", "iterative", "window", "plane"), "dfov", "centerX", "centerY", "imageOrder"))
    };

    /// <summary>The cards with only <paramref name="vendor"/>'s own values (none for null), and no tab left empty.</summary>
    private static IReadOnlyList<ConsoleCard> Own(IEnumerable<ConsoleCard> cards, ConsoleCatalogue catalogue, string? vendor)
    {
        IReadOnlyList<string> Keep(IEnumerable<string> keys) => keys.Where(k => catalogue.Get(k).Vendor is null || catalogue.Get(k).Vendor == vendor).ToList();
        return cards.Select(c => c with
        {
            Tabs = c.Tabs.Select(t => t with { Left = Keep(t.Left), Right = Keep(t.Right) }).Where(t => t.Left.Count + t.Right.Count > 0).ToList()
        }).ToList();
    }

    private static readonly Dictionary<string, string> Directions = Names(("Craniocaudal", "Craniocaudal"), ("Caudocranial", "Caudocranial"));

    /// <summary>The layouts, set in one class so their order of setting is fixed.</summary>
    private static class Built
    {
        private static ConsoleLayout Scan(string name, IReadOnlyList<ConsoleCard> cards, string? vendor, Dictionary<string, ConsoleEntry> entries) =>
            new(name, CtParameters.Scan, new[] { "label", "scanMode" }, Own(cards, CtParameters.Scan, vendor), entries) { Below = new[] { "comments" } };

        private static ConsoleLayout Recon(string name, IReadOnlyList<ConsoleCard> cards, Dictionary<string, ConsoleEntry> entries) =>
            new(name, CtParameters.Recon, new[] { "name" }, cards, entries) { Below = new[] { "notes" } };

        public static readonly ConsoleLayout Siemens = Scan(CtCards.Siemens, SiemensCards, "Siemens", Entries(
            new ConsoleEntry("label", "Name"),
            new ConsoleEntry("scanMode", "Range type", Names: Names((CtParameters.Topogram, "Topogram"), (CtParameters.Helical, "Spiral"),
                (CtParameters.Axial, "Sequence"), (CtParameters.Bolus, "CARE Bolus"), (CtParameters.Dynamic, "Dynamic"), (CtParameters.Contrast, "Contrast"),
                (CtParameters.Pause, "Pause"))),
            new ConsoleEntry("effectiveMas", "Eff. mAs", ""),
            new ConsoleEntry("ma", "mA", ""),
            new ConsoleEntry("kvp", "kV", ""),
            new ConsoleEntry("tcm", "CARE Dose4D", Names: Names(("CARE Dose4D", "On"), ("On", "On"), ("Off", "Off"))) { AsCheckBox = true, CheckedValue = "CARE Dose4D" },
            new ConsoleEntry("refMas", "Quality ref. mAs", ""),
            new ConsoleEntry("rotation", "Rotation time"),
            new ConsoleEntry("sliceWidth", "Slice"),
            new ConsoleEntry("collimation", "Acq.", Hint: "e.g. 16 x 1.2 mm"),
            new ConsoleEntry("api", "API", Hint: "automatic patient instruction, e.g. None"),
            new ConsoleEntry("phantom", "CTDIvol phantom"),
            new ConsoleEntry("range", "Range", Hint: "Begin to End, e.g. dome to symphysis"),
            new ConsoleEntry("direction", Names: Directions),
            new ConsoleEntry("feed", "Feed"),
            new ConsoleEntry("cmName", "Name of CM"),
            new ConsoleEntry("cmVolume", "CM Phase I volume"),
            new ConsoleEntry("cmFlow", "CM Phase I flow"),
            new ConsoleEntry("cmPhase2", "CM Phase II"),
            new ConsoleEntry("saline", "Saline chaser bolus"),
            new ConsoleEntry("comments", "Comments")));

        public static readonly ConsoleLayout Ge = Scan(CtCards.Ge, GeCards, "GE", Entries(
            new ConsoleEntry("label", "Series description"),
            new ConsoleEntry("scanMode", "Scan Type", Names: Names((CtParameters.Topogram, "Scout"), (CtParameters.Helical, "Helical"),
                (CtParameters.Axial, "Axial"), (CtParameters.Bolus, "SmartPrep"), (CtParameters.Dynamic, "Cine"), (CtParameters.Contrast, "Contrast"),
                (CtParameters.Pause, "Pause"))),
            new ConsoleEntry("kvp", "kV", ""),
            new ConsoleEntry("ma", "mA", "", Hint: "manual mA, or as displayed"),
            new ConsoleEntry("tcm", "Tube current", Names: Names(("Smart mA", "Smart mA"), ("Auto mA", "Auto mA"), ("On", "Smart mA"), ("Off", "Manual mA"))),
            new ConsoleEntry("noiseIndex", "Noise Index"),
            new ConsoleEntry("maRange", "Min / max mA"),
            new ConsoleEntry("rotation", "Rotation Time"),
            new ConsoleEntry("collimation", "Detector Coverage", Hint: "e.g. 40 mm (64 x 0.625)"),
            new ConsoleEntry("tubePosition", "Scout plane", Names: Names(("Top", "0 (AP)"), ("Bottom", "180 (PA)"), ("Lateral", "90 (lateral)"),
                ("Top and lateral", "0 and 90"))),
            new ConsoleEntry("topogramLength", "Scout length"),
            new ConsoleEntry("range", "Start / End", Hint: "e.g. S30 to I400"),
            new ConsoleEntry("direction", Names: Directions),
            new ConsoleEntry("cycleTime", "ISD (interscan delay)"),
            new ConsoleEntry("monitoringDelay", "Monitor delay"),
            new ConsoleEntry("triggerThreshold", "Enhancement threshold"),
            new ConsoleEntry("delay", "Prep / scan delay"),
            new ConsoleEntry("comments", "Comments")));

        public static readonly ConsoleLayout Philips = Scan(CtCards.Philips, PhilipsCards, "Philips", Entries(
            new ConsoleEntry("label", "Scan name"),
            new ConsoleEntry("scanMode", "Scan type", Names: Names((CtParameters.Topogram, "Surview"), (CtParameters.Helical, "Helical"),
                (CtParameters.Axial, "Axial"), (CtParameters.Bolus, "Bolus Tracking"), (CtParameters.Dynamic, "Dynamic"), (CtParameters.Contrast, "Contrast"),
                (CtParameters.Pause, "Pause"))),
            new ConsoleEntry("kvp", "kV", ""),
            new ConsoleEntry("tcm", "DoseRight", Names: Names(("DoseRight", "On"), ("On", "On"), ("Off", "Off"))),
            new ConsoleEntry("doseRightIndex", "DoseRight Index"),
            new ConsoleEntry("effectiveMas", "mAs/slice"),
            new ConsoleEntry("ma", "mA", ""),
            new ConsoleEntry("tubePosition", "View", Names: Names(("Top", "AP"), ("Bottom", "PA"), ("Lateral", "Lateral"), ("Top and lateral", "AP and lateral"))),
            new ConsoleEntry("topogramLength", "Scan length"),
            new ConsoleEntry("direction", Names: Directions),
            new ConsoleEntry("rotation", "Rotation Time"),
            new ConsoleEntry("monitoringDelay", "Tracker delay"),
            new ConsoleEntry("triggerThreshold", "Threshold"),
            new ConsoleEntry("comments", "Comments")));

        public static readonly ConsoleLayout Canon = Scan(CtCards.Canon, SiemensCards, "Canon", Entries(
            new ConsoleEntry("scanMode", "Scan mode", Names: Names((CtParameters.Topogram, "Scanogram"), (CtParameters.Helical, "Helical"),
                (CtParameters.Axial, "Volume"), (CtParameters.Bolus, "SureStart"), (CtParameters.Dynamic, "Dynamic volume"), (CtParameters.Contrast, "Contrast"),
                (CtParameters.Pause, "Pause"))),
            new ConsoleEntry("kvp", "kV", ""),
            new ConsoleEntry("tcm", "SUREExposure", Names: Names(("SUREExposure", "On"), ("On", "On"), ("Off", "Off"))),
            new ConsoleEntry("sdTarget", "SD"),
            new ConsoleEntry("ma", "mA", ""),
            new ConsoleEntry("direction", Names: Directions)));

        public static readonly ConsoleLayout Plain = Scan(CtCards.Plain, SiemensCards, null, new Dictionary<string, ConsoleEntry>());

        public static readonly ConsoleLayout SiemensRecon = Recon(CtCards.Siemens, ReconCards, Entries(
            new ConsoleEntry("name", "Series description", Hint: "e.g. Abdomen 5.0 Br40"),
            new ConsoleEntry("thickness", "Slice"),
            new ConsoleEntry("iterative", "ADMIRE / SAFIRE", Hint: "e.g. ADMIRE 3"),
            new ConsoleEntry("plane", "Recon job type", Names: Names(("Axial", "Axial"), ("Coronal", "3D coronal"), ("Sagittal", "3D sagittal"),
                ("Oblique", "3D oblique"), ("MIP", "3D MIP"), ("3D", "3D VRT"))),
            new ConsoleEntry("dfov", "FoV", "mm", ConsoleConvert.MmFromCm),
            new ConsoleEntry("interval", "Recon increment")));

        public static readonly ConsoleLayout GeRecon = Recon(CtCards.Ge, GeReconCards, Entries(
            new ConsoleEntry("name", "Series description"),
            new ConsoleEntry("thickness", "Thickness"),
            new ConsoleEntry("interval", "Interval"),
            new ConsoleEntry("kernel", "Recon Type", Hint: "e.g. STANDARD, LUNG, BONE"),
            new ConsoleEntry("iterative", "ASiR-V", Hint: "e.g. 40%"),
            new ConsoleEntry("plane", "Reformat"),
            new ConsoleEntry("dfov", "DFOV"),
            new ConsoleEntry("centerX", "R/L Center"),
            new ConsoleEntry("centerY", "A/P Center")));

        public static readonly ConsoleLayout PhilipsRecon = Recon(CtCards.Philips, GeReconCards, Entries(
            new ConsoleEntry("name", "Series name"),
            new ConsoleEntry("thickness", "Thickness"),
            new ConsoleEntry("interval", "Increment"),
            new ConsoleEntry("kernel", "Filter", Hint: "e.g. B, C, YB"),
            new ConsoleEntry("iterative", "iDose / IMR", Hint: "e.g. iDose4 level 3"),
            new ConsoleEntry("plane", "Orientation"),
            new ConsoleEntry("dfov", "FOV", "mm", ConsoleConvert.MmFromCm),
            new ConsoleEntry("centerX", "Center X"),
            new ConsoleEntry("centerY", "Center Y")));

        public static readonly ConsoleLayout CanonRecon = Recon(CtCards.Canon, ReconCards, Entries(
            new ConsoleEntry("thickness", "Slice thickness"),
            new ConsoleEntry("kernel", "FC (kernel)", Hint: "e.g. FC18"),
            new ConsoleEntry("iterative", "AIDR 3D", Hint: "e.g. Standard"),
            new ConsoleEntry("dfov", "D-FOV", "mm", ConsoleConvert.MmFromCm)));

        public static readonly ConsoleLayout PlainRecon = Recon(CtCards.Plain, ReconCards, new Dictionary<string, ConsoleEntry>());
    }
}
