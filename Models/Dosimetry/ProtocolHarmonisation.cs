using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Olympus_2.Models.Dosimetry;

/// <summary>Where the numbers of a harmonisation are set (all editable; the defaults are this practice's starting points, not published limits).</summary>
public sealed record HarmonisationSettings
{
    /// <summary>The CTDIvol is read at this patient size (cm, water-equivalent diameter as in AAPM Report 220) for a head protocol.</summary>
    public double HeadCm { get; init; } = 16;

    /// <summary>... for an adult body protocol.</summary>
    public double AdultBodyCm { get; init; } = 30;

    /// <summary>... for a paediatric protocol that is not a head.</summary>
    public double PaediatricBodyCm { get; init; } = 20;

    /// <summary>A protocol is an outlier when its output differs from the cluster's target by more than this (percent).</summary>
    public double OutlierPercent { get; init; } = 25;

    /// <summary>Studies with a patient size that a protocol needs before its size curve is fitted.</summary>
    public int MinSizedStudies { get; init; } = 6;

    /// <summary>The sized studies must span at least this many cm, else a curve says nothing about the reference size.</summary>
    public double MinSpanCm { get; init; } = 4;

    /// <summary>Words of two protocol names that count as the same wording (Jaccard share of the words left after the body part, age and contrast words).</summary>
    public double NameSimilarity { get; init; } = 0.5;

    public double ReferenceCm(string region, bool paediatric) => region == ProtocolHarmonisation.Head ? HeadCm : paediatric ? PaediatricBodyCm : AdultBodyCm;
}

/// <summary>One protocol on one scanner and CTDI phantom, with the output worked out from its dose reports.</summary>
public sealed record ProtocolOutput(
    int UnitId, string Scanner, string Site, string Protocol, int Studies, int SizedStudies, double? CtdivolAtReference, string Basis, double? NoiseSd = null,
    int? PhantomCm = null)
{
    /// <summary>Percent from the cluster's target; null without an output or a target.</summary>
    public double? DeviationPercent { get; init; }
    public bool IsOutlier { get; init; }
}

/// <summary>
/// Protocols that are the same examination on different scanners: same body part, age group, contrast and CTDI phantom (16 or 32 cm; a
/// CTDIvol from one phantom is never compared with one from the other), similar names.
/// </summary>
public sealed record ProtocolCluster(
    string Key, string Region, string AgeGroup, string Contrast, double ReferenceCm, IReadOnlyList<ProtocolOutput> Members, double? DefaultTarget,
    int? PhantomCm = null)
{
    public string Title => $"{Region}, {AgeGroup.ToLowerInvariant()}, {(Contrast == ProtocolHarmonisation.ContrastUnknown ? "contrast not named" : Contrast.ToLowerInvariant())}, {PhantomText}";

    /// <summary>"32 cm phantom", or "phantom not given" when the dose reports do not name it.</summary>
    public string PhantomText => PhantomCm is { } p ? $"{p.ToString(CultureInfo.CurrentCulture)} cm phantom" : "phantom not given";

    /// <summary>At least two scanners: only these can be compared.</summary>
    public bool IsComparable => Members.Select(m => m.UnitId).Distinct().Count() >= 2;

    public int Outliers => Members.Count(m => m.IsOutlier);

    /// <summary>The members with <paramref name="target"/> (mGy) as the cluster's target.</summary>
    public ProtocolCluster WithTarget(double? target, double outlierPercent) => this with
    {
        Members = Members.Select(m =>
        {
            double? dev = m.CtdivolAtReference is { } v && target is > 0 ? 100 * (v - target.Value) / target.Value : null;
            return m with { DeviationPercent = dev, IsOutlier = dev is { } d && Math.Abs(d) > outlierPercent };
        }).ToList()
    };
}

/// <summary>
/// Protocol harmonisation across a health system (B4.10, glossary "Harmonisation"): clusters the CT protocols that scanners of a site group
/// run for the same examination, compares what they deliver (the CTDIvol each protocol's dose reports give at a reference patient size,
/// and noise where it is known), not the vendors' parameters, flags the outliers and proposes a target per cluster (the median output).
/// <para>
/// <b>Clusters</b>: protocols are put in one bucket by body part (the report's target region, else words of the name), age group (words
/// of the name, else the median patient age of the studies), contrast (words of the name; "not named" is its own bucket) and the CTDI
/// phantom of the dose reports (16 or 32 cm; "not given" is its own bucket), so CTDIvol values from different phantoms are never mixed. Inside a bucket,
/// protocols whose remaining words are alike (<see cref="HarmonisationSettings.NameSimilarity"/>, single link) form one cluster.
/// <b>Output at the reference size</b>: ln(CTDIvol) is fitted to the patient size by least squares when a protocol has enough sized studies
/// across a wide enough range (patient size as in <see cref="PatientSize"/>; the log-linear form is the usual shape of an automatic exposure
/// control's size response, AAPM Reports 204 and 220), and read at the reference size; a size outside the studies' range, or too few
/// sized studies, give the median CTDIvol instead and say so. Pure.
/// </para>
/// </summary>
public static class ProtocolHarmonisation
{
    public const string Head = "Head", Neck = "Neck", Chest = "Chest", Cardiac = "Cardiac", AbdomenPelvis = "Abdomen-pelvis", ChestAbdomenPelvis = "Chest-abdomen-pelvis",
        Spine = "Spine", Extremity = "Extremity", WholeBody = "Whole body", OtherRegion = "Other";
    public const string Adult = "Adult", Paediatric = "Paediatric";
    public const string ContrastNo = "Without contrast", ContrastYes = "With contrast", ContrastUnknown = "Not named";

    private static readonly RegexOptions Opt = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private static readonly Regex NoContrast = new(@"\b(?:w/o|wo|without|non-?\s?contrast|non-?con|noncon|plain|unenhanced|pre-?contrast)\b|\bc-(?![\p{L}\p{N}])|\bnc\b|\bw\s*/?\s*o\s+(?:iv\s+)?contrast", Opt);
    private static readonly Regex WithContrast = new(@"\b(?:with\s+contrast|w/\s?contrast|w\s+contrast|w/c|post-?contrast|enhanced|angio\w*|cta|ctv|arterial|portal|venous|biphasic|triphasic|multiphase)\b|\bc\+(?![\p{L}\p{N}])|\bcontrast\b|\bw/", Opt);
    private static readonly Regex Paed = new(@"\b(?:ped|peds|paed|paeds|pediatric|paediatric|child|children|infant|neonate|newborn|kid|kids)\b", Opt);
    private static readonly Regex AdultWord = new(@"\badult\b", Opt);
    private static readonly string[] Noise =
    [
        "ct", "protocol", "routine", "standard", "std", "scan", "adult", "with", "without", "w", "wo", "contrast", "iv", "plain", "and", "the", "of", "for", "non", "noncon",
        "ped", "peds", "paed", "paeds", "pediatric", "paediatric", "child", "children", "infant", "neonate", "newborn", "kid", "kids", "enhanced", "post", "pre", "c"
    ];

    private static (string Region, string[] Words)[] RegionWords { get; } =
    [
        (Head, ["head", "brain", "skull", "cranial", "sinus", "sinuses", "face", "facial", "orbit", "orbits", "neuro", "stroke", "temporal", "iac"]),
        (Neck, ["neck", "soft-tissue-neck", "carotid"]),
        (Chest, ["chest", "thorax", "thoracic", "lung", "lungs", "pe", "hrct", "aorta"]),
        (Cardiac, ["cardiac", "heart", "coronary", "calcium", "cac"]),
        (AbdomenPelvis, ["abdomen", "abd", "abdominal", "pelvis", "pelvic", "liver", "renal", "kidney", "kidneys", "enterography", "colon", "appendix", "kub", "urogram", "stone"]),
        (Spine, ["spine", "cervical", "thoracic-spine", "lumbar", "tspine", "lspine", "cspine", "c-spine", "t-spine", "l-spine"]),
        (Extremity, ["extremity", "knee", "ankle", "foot", "hand", "wrist", "elbow", "shoulder", "femur", "tibia", "leg", "arm", "hip"]),
        (ChestAbdomenPelvis, ["cap", "chest-abdomen-pelvis"]),
        (WholeBody, ["trauma", "pan-scan", "panscan", "whole-body", "polytrauma"])
    ];

    /// <summary>The words of a protocol name: lower case letters and digits, slashes and plus signs kept apart.</summary>
    public static IReadOnlyList<string> Words(string? name) =>
        Regex.Matches((name ?? string.Empty).ToLowerInvariant(), @"[\p{L}\p{N}]+(?:-[\p{L}\p{N}]+)*").Select(m => m.Value).ToList();

    /// <summary>The body part: the study's target region when it names one, else the words of the protocol name. <see cref="OtherRegion"/> when neither does.</summary>
    public static string RegionOf(string? targetRegion, string? protocol)
    {
        var fromRegion = RegionIn(Words(targetRegion));
        return fromRegion != OtherRegion ? fromRegion : RegionIn(Words(protocol));
    }

    private static string RegionIn(IReadOnlyList<string> words)
    {
        var found = RegionWords.Where(r => r.Words.Any(w => words.Contains(w))).Select(r => r.Region).ToHashSet();
        if (found.Contains(WholeBody)) return WholeBody;
        if (found.Contains(ChestAbdomenPelvis) || (found.Contains(Chest) && found.Contains(AbdomenPelvis))) return ChestAbdomenPelvis;
        foreach (var (region, _) in RegionWords)
            if (found.Contains(region)) return region;
        return OtherRegion;
    }

    /// <summary>Adult or paediatric: by a word of the name, else by the studies' median patient age (under 16 years is paediatric), else adult.</summary>
    public static string AgeGroupOf(string? protocol, IReadOnlyCollection<double> agesYears)
    {
        if (Paed.IsMatch(protocol ?? string.Empty)) return Paediatric;
        if (AdultWord.IsMatch(protocol ?? string.Empty)) return Adult;
        return agesYears.Count >= 3 && DoseMonitoringStats.Percentile(agesYears, 50) is < 16 ? Paediatric : Adult;
    }

    /// <summary>With, without or not named, from the words of the protocol name.</summary>
    public static string ContrastOf(string? protocol)
    {
        var name = protocol ?? string.Empty;
        if (NoContrast.IsMatch(name)) return ContrastNo;
        return WithContrast.IsMatch(name) ? ContrastYes : ContrastUnknown;
    }

    /// <summary>The words that tell two protocols of one bucket apart (the name without body part, age, contrast and filler words).</summary>
    public static IReadOnlySet<string> Residue(string? protocol)
    {
        var skip = new HashSet<string>(Noise, StringComparer.Ordinal);
        foreach (var (_, words) in RegionWords)
            foreach (var w in words) skip.Add(w);
        return Words(protocol).Where(w => !skip.Contains(w) && w.Length > 1 && !w.All(char.IsAsciiDigit)).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>The share of words two residues have in common; two empty residues are the same name.</summary>
    public static double Similarity(IReadOnlySet<string> a, IReadOnlySet<string> b)
    {
        if (a.Count == 0 && b.Count == 0) return 1;
        var union = a.Union(b).Count();
        return union == 0 ? 1 : a.Intersect(b).Count() / (double)union;
    }

    /// <summary>
    /// The CTDIvol of the protocol's studies at <paramref name="referenceCm"/> and how it was read. Needs <see cref="HarmonisationSettings.MinSizedStudies"/>
    /// studies with a size spanning <see cref="HarmonisationSettings.MinSpanCm"/>, with the reference size inside the span (plus 2 cm); else the median CTDIvol.
    /// Null without a CTDIvol.
    /// </summary>
    public static (double? Value, string Basis, int Sized) OutputAt(IReadOnlyList<DoseMonitoringStudy> studies, double referenceCm, HarmonisationSettings s)
    {
        var ctdi = studies.Where(x => x.CtdivolMgy is > 0).ToList();
        if (ctdi.Count == 0) return (null, "No CTDIvol in the reports", 0);
        var sized = ctdi.Where(x => x.PatientSizeMm is > 0).Select(x => (Cm: x.PatientSizeMm!.Value / 10, Ln: Math.Log(x.CtdivolMgy!.Value))).ToList();
        var median = DoseMonitoringStats.Percentile(ctdi.Select(x => x.CtdivolMgy!.Value).ToList(), 50)!.Value;
        if (sized.Count < s.MinSizedStudies)
            return (median, $"Median of {ctdi.Count} studies (fewer than {s.MinSizedStudies} have a size)", sized.Count);
        double lo = sized.Min(p => p.Cm), hi = sized.Max(p => p.Cm);
        if (hi - lo < s.MinSpanCm)
            return (median, $"Median of {ctdi.Count} studies (sizes span only {(hi - lo).ToString("0.#", CultureInfo.CurrentCulture)} cm)", sized.Count);
        if (referenceCm < lo - 2 || referenceCm > hi + 2)
            return (median, $"Median of {ctdi.Count} studies (sizes {lo.ToString("0", CultureInfo.CurrentCulture)}-{hi.ToString("0", CultureInfo.CurrentCulture)} cm do not reach {referenceCm.ToString("0", CultureInfo.CurrentCulture)} cm)", sized.Count);
        var (a, b) = Fit(sized);
        return (Math.Exp(a + b * referenceCm), $"Size curve of {sized.Count} studies read at {referenceCm.ToString("0", CultureInfo.CurrentCulture)} cm", sized.Count);
    }

    /// <summary>Least squares y = a + b·x.</summary>
    public static (double A, double B) Fit(IReadOnlyList<(double Cm, double Ln)> points)
    {
        double n = points.Count, sx = points.Sum(p => p.Cm), sy = points.Sum(p => p.Ln);
        double sxx = points.Sum(p => p.Cm * p.Cm), sxy = points.Sum(p => p.Cm * p.Ln);
        var denominator = n * sxx - sx * sx;
        var b = Math.Abs(denominator) < 1e-12 ? 0 : (n * sxy - sx * sy) / denominator;
        return ((sy - b * sx) / n, b);
    }

    /// <summary>
    /// The clusters of <paramref name="studies"/> (CT only). <paramref name="unit"/> names a unit's scanner and site (null: the unit is left out).
    /// <paramref name="noise"/> gives a protocol's noise (SD, HU) where one is known. Comparable clusters come first, then the single-scanner ones.
    /// </summary>
    public static IReadOnlyList<ProtocolCluster> Cluster(IEnumerable<DoseMonitoringStudy> studies, Func<int, (string Scanner, string Site)?> unit,
        HarmonisationSettings? settings = null, Func<int, string, double?>? noise = null)
    {
        var s = settings ?? new HarmonisationSettings();
        var perProtocol = studies.Where(x => x.Kind == DoseMonitoringStats.KindCt && !string.IsNullOrWhiteSpace(x.Protocol) && unit(x.UnitId) is not null)
            .GroupBy(x => (x.UnitId, Name: x.Protocol!.Trim().ToLowerInvariant(), x.PhantomCm)).ToList();
        var items = new List<(ProtocolOutput Output, string Region, string Age, string Contrast, IReadOnlySet<string> Residue)>();
        foreach (var g in perProtocol)
        {
            var list = g.ToList();
            var name = list[0].Protocol!.Trim();
            var region = RegionOf(list.Select(x => x.TargetRegion).FirstOrDefault(r => !string.IsNullOrWhiteSpace(r)), name);
            var age = AgeGroupOf(name, list.Where(x => x.PatientAgeYears is > 0).Select(x => x.PatientAgeYears!.Value).ToList());
            var (value, basis, sized) = OutputAt(list, s.ReferenceCm(region, age == Paediatric), s);
            var (scanner, site) = unit(g.Key.UnitId)!.Value;
            items.Add((new ProtocolOutput(g.Key.UnitId, scanner, site, name, list.Count, sized, value, basis, noise?.Invoke(g.Key.UnitId, name), g.Key.PhantomCm),
                region, age, ContrastOf(name), Residue(name)));
        }

        var clusters = new List<ProtocolCluster>();
        foreach (var bucket in items.GroupBy(i => (i.Region, i.Age, i.Contrast, i.Output.PhantomCm)))
        {
            var groups = new List<List<(ProtocolOutput Output, string Region, string Age, string Contrast, IReadOnlySet<string> Residue)>>();
            foreach (var item in bucket.OrderBy(i => i.Output.Protocol, StringComparer.CurrentCultureIgnoreCase).ThenBy(i => i.Output.UnitId))
            {
                // Single link: an item joins every group it is alike to, and those groups become one.
                var joined = groups.Where(gr => gr.Any(m => Similarity(m.Residue, item.Residue) >= s.NameSimilarity)).ToList();
                if (joined.Count == 0) groups.Add([item]);
                else
                {
                    joined[0].Add(item);
                    foreach (var other in joined.Skip(1)) { joined[0].AddRange(other); groups.Remove(other); }
                }
            }

            foreach (var group in groups)
            {
                var (region, age, contrast, phantom) = bucket.Key;
                var members = group.Select(m => m.Output).OrderBy(m => m.Site, StringComparer.CurrentCultureIgnoreCase).ThenBy(m => m.Scanner, StringComparer.CurrentCultureIgnoreCase).ToList();
                var target = Target(members);
                var key = $"{region}|{age}|{contrast}|{phantom?.ToString(CultureInfo.InvariantCulture) ?? "-"}|{string.Join(' ', group.SelectMany(m => m.Residue).Distinct().OrderBy(w => w, StringComparer.Ordinal))}";
                clusters.Add(new ProtocolCluster(key, region, age, contrast, s.ReferenceCm(region, age == Paediatric), members, target, phantom).WithTarget(target, s.OutlierPercent));
            }
        }

        return clusters.OrderByDescending(c => c.IsComparable).ThenByDescending(c => c.Outliers).ThenBy(c => c.Region, StringComparer.Ordinal)
            .ThenBy(c => c.Key, StringComparer.Ordinal).ToList();
    }

    /// <summary>The median output of a cluster's members, one value per scanner (a scanner with several protocols in the cluster counts its median); null when under two scanners have one.</summary>
    public static double? Target(IReadOnlyList<ProtocolOutput> members)
    {
        var perScanner = members.Where(m => m.CtdivolAtReference is not null).GroupBy(m => m.UnitId)
            .Select(g => DoseMonitoringStats.Percentile(g.Select(m => m.CtdivolAtReference!.Value).ToList(), 50)!.Value).ToList();
        return perScanner.Count < 2 ? null : DoseMonitoringStats.Percentile(perScanner, 50);
    }
}
