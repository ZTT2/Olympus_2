using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.Cbt;

/// <summary>
/// The icons a CBT section may show in place of the folder (glossary: CBT section icon): Lucide icon names, each with the words the
/// editor's icon search matches. A name not in this list is refused on save; one that arrives by sync shows as the folder.
/// </summary>
public static class CbtIcons
{
    public sealed record Entry(string Name, string Words);

    public static IReadOnlyList<Entry> All { get; } =
    [
        new("FolderOpen", "folder section default"),
        new("BookOpen", "book reading course"),
        new("GraduationCap", "training course learning"),
        new("Lightbulb", "idea tip concept"),
        new("ClipboardCheck", "check test survey qc"),
        new("ClipboardList", "list protocol procedure"),
        new("FileText", "document text notes"),
        new("Presentation", "lecture slides talk"),
        new("Video", "video film recording"),
        new("Camera", "photo picture camera"),
        new("Image", "picture image"),
        new("Monitor", "screen display workstation"),
        new("Scan", "scan imaging ct mr tomography computed"),
        new("ScanLine", "scan line detector mammography dexa"),
        new("Radiation", "radiation dose x-ray xray radiography radiology fluoroscopy nuclear"),
        new("Zap", "energy electricity x-ray"),
        new("Atom", "physics atom nuclear medicine pet spect"),
        new("Magnet", "mri magnetic resonance magnet field"),
        new("WavesHorizontal", "ultrasound sonography waves sound"),
        new("Activity", "signal ecg monitor"),
        new("Gauge", "meter measurement dosimeter"),
        new("Ruler", "measure distance length"),
        new("Calculator", "calculation maths"),
        new("ChartLine", "chart trend graph"),
        new("ShieldCheck", "safety protection shielding"),
        new("ShieldExclamationPoint", "risk warning safety"),
        new("TriangleExclamationPoint", "warning hazard caution"),
        new("Siren", "emergency alarm"),
        new("Biohazard", "infection biohazard"),
        new("HardHat", "construction site safety"),
        new("Stethoscope", "medical clinical doctor"),
        new("HeartPulse", "cardiac heart cardiology"),
        new("Heart", "heart care"),
        new("Brain", "neuro brain head"),
        new("Bone", "bone skeleton msk"),
        new("Eye", "eye vision"),
        new("Hand", "hand"),
        new("Baby", "paediatric pediatric child pregnancy"),
        new("Syringe", "injection contrast"),
        new("Pill", "drug medicine"),
        new("Droplet", "contrast fluid blood"),
        new("Thermometer", "temperature"),
        new("Microscope", "laboratory research"),
        new("FlaskConical", "chemistry laboratory"),
        new("Dna", "genetics biology"),
        new("Hospital", "hospital site"),
        new("Ambulance", "emergency patient transport"),
        new("Users", "team staff people"),
        new("User", "patient person"),
        new("Wrench", "service repair maintenance"),
        new("Settings", "settings configuration"),
        new("Cpu", "computer software"),
        new("Clock", "time schedule"),
        new("Scale", "law regulation compliance"),
        new("Target", "goal objective"),
        new("Star", "important favourite"),
        new("Flag", "milestone flag"),
        new("Puzzle", "quiz exercise"),
        new("Layers", "layers stack"),
        new("Box", "equipment box"),
    ];

    /// <summary>Names saved before Lucide 0.2.34 renamed the icons, with their names today (stored sections keep the old name).</summary>
    private static readonly Dictionary<string, string> Renamed = new(StringComparer.Ordinal)
    {
        ["ShieldAlert"] = "ShieldExclamationPoint",
        ["TriangleAlert"] = "TriangleExclamationPoint",
    };

    /// <summary>The icon's name today: an old name (<see cref="Renamed"/>) becomes the new one; any other name stays as it is.</summary>
    public static string? Current(string? name) => name is not null && Renamed.TryGetValue(name, out var now) ? now : name;

    public static bool IsKnown(string? name) => Current(name) is { } current && All.Any(e => e.Name == current);

    /// <summary>
    /// Icons that fit a section's title (the editor's suggestions): each title word of two letters or more ("CT") is matched by its first
    /// five letters against the icons' names and words ("Radiography" finds Radiation). The folder is never suggested.
    /// </summary>
    public static IReadOnlyList<Entry> Suggest(string? title, int count = 6)
    {
        var stems = (title ?? string.Empty).Split([' ', '-', '/', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(w => w.Length >= 2).Select(w => w.Length > 5 ? w[..5] : w).ToList();
        if (stems.Count == 0) return [];
        return All.Where(e => e.Name != "FolderOpen")
            .Select(e => (Entry: e, Hits: stems.Count(s => e.Name.StartsWith(s, StringComparison.OrdinalIgnoreCase) ||
                                                          e.Words.Split(' ').Any(w => w.StartsWith(s, StringComparison.OrdinalIgnoreCase)))))
            .Where(x => x.Hits > 0).OrderByDescending(x => x.Hits).Select(x => x.Entry).Take(count).ToList();
    }

    /// <summary>The icons whose name or words hold every word of <paramref name="search"/> (all of them for a blank search).</summary>
    public static IReadOnlyList<Entry> Find(string? search)
    {
        var words = (search ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return All.Where(e => words.All(w => e.Name.Contains(w, StringComparison.OrdinalIgnoreCase) ||
                                              e.Words.Contains(w, StringComparison.OrdinalIgnoreCase))).ToList();
    }
}
