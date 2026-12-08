using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Dosimetry;

namespace Olympus_2.Models;

/// <summary>How a protocol stands against the review it is compared with (glossary: annual protocol review).</summary>
public enum ProtocolReviewChange
{
    Unchanged,
    Changed,

    /// <summary>In use now, not in the earlier review (or retired then).</summary>
    Added,

    /// <summary>In the earlier review, gone now.</summary>
    Removed,

    /// <summary>In use in the earlier review, retired now.</summary>
    Retired,

    /// <summary>No earlier review to compare with.</summary>
    NoBaseline
}

/// <summary>
/// One compared value of a protocol: now, at the earlier review, and the reference (the unit's reference model's default for
/// the ACR protocol the protocol is mapped to), with the change since the review and the difference from the reference.
/// </summary>
public sealed record ProtocolReviewValue(string Key, string Label, string Unit, string? Current, string? Last, string? Reference, bool HasBaseline)
{
    public double? CurrentNumber => Number(Current);
    public double? LastNumber => Number(Last);
    public double? ReferenceNumber => Number(Reference);

    /// <summary>Now minus at the review, when both are numbers.</summary>
    public double? Delta => CurrentNumber is { } c && LastNumber is { } l ? c - l : null;

    /// <summary>The change since the review as a percentage of the review's value.</summary>
    public double? Percent => Delta is { } d && LastNumber is { } l && l != 0 ? d / l * 100 : null;

    /// <summary>The difference from the reference as a percentage of the reference.</summary>
    public double? ReferencePercent => CurrentNumber is { } c && ReferenceNumber is { } r && r != 0 ? (c - r) / r * 100 : null;

    /// <summary>The value is not what the review recorded (a protocol that is new or gone is not "changed" value by value).</summary>
    public bool IsChanged => HasBaseline && Current is not null && Last is not null
                             && (Delta is { } d ? Math.Abs(d) > 1e-9 : !string.Equals(Current, Last, StringComparison.OrdinalIgnoreCase));

    public string CurrentText => Current ?? "—";
    public string LastText => Last ?? "—";
    public string ReferenceText => Reference ?? "—";
    public string DeltaText => Delta is { } d ? Signed(d, "0.##") : IsChanged ? "changed" : "";
    public string PercentText => Percent is { } p ? Signed(p, "0.#") + "%" : "";
    public string ReferencePercentText => ReferencePercent is { } p ? Signed(p, "0.#") + "%" : "";
    public string LabelText => Unit.Length > 0 ? $"{Label} ({Unit})" : Label;

    private static string Signed(double value, string format) =>
        Math.Abs(value) < 0.005 ? "0" : (value > 0 ? "+" : "-") + Math.Abs(value).ToString(format, CultureInfo.CurrentCulture);

    private static double? Number(string? text) => ReferenceModelSchema.TryParseNumber(text, out var v) ? v : null;
}

/// <summary>A value outside its range: CTDIvol over the ACR values or the practice level, or DLP at a notification level.</summary>
public sealed record ProtocolReviewFlag(string Text, string Kind);

/// <summary>One protocol of the comparison: what changed since the earlier review, its values and its flags.</summary>
public sealed record ProtocolReviewRow(
    string Name,
    string BodyRegion,
    string? PatientGroup,
    string? AcrName,
    ProtocolReviewChange Change,
    IReadOnlyList<ProtocolReviewValue> Values,
    IReadOnlyList<ProtocolReviewFlag> Flags)
{
    public bool HasFlags => Flags.Count > 0;
    public bool IsChangedOrFlagged => Change is not (ProtocolReviewChange.Unchanged or ProtocolReviewChange.NoBaseline) || HasFlags;

    /// <summary>"Head · Adult · ACR Adult Head".</summary>
    public string Subtitle => string.Join(" · ", new[] { BodyRegion.NullIfBlank(), PatientGroup, AcrName }.OfType<string>());

    public string ChangeText => Change switch
    {
        ProtocolReviewChange.Changed => $"Changed ({Values.Count(v => v.IsChanged).Plural("value")})",
        ProtocolReviewChange.Added => "Added",
        ProtocolReviewChange.Removed => "Removed",
        ProtocolReviewChange.Retired => "Retired",
        ProtocolReviewChange.Unchanged => "Unchanged",
        _ => "No earlier review"
    };

    public string ChangeClass => Change switch
    {
        ProtocolReviewChange.Changed => "Warning",
        ProtocolReviewChange.Added => "Info",
        ProtocolReviewChange.Removed or ProtocolReviewChange.Retired => "Neutral",
        ProtocolReviewChange.Unchanged => "Pass",
        _ => "Neutral"
    };

    public string FlagText => string.Join("; ", Flags.Select(f => f.Text));
}

/// <summary>
/// The annual protocol review's comparison (pure): a unit's protocols now against the protocols an earlier annual review
/// recorded and against the reference set: the unit's reference model's defaults for the ACR protocols (CT), the ACR CTDIvol
/// values or the protocol's practice level, and the practice's CT dose notification levels (DLP).
/// </summary>
public static class ProtocolReviewComparison
{
    /// <summary>One compared value: its key, label, unit and the reference model parameter it is compared with.</summary>
    private sealed record Metric(string Key, string Label, string Unit, string? ReferenceKey);

    private static readonly Metric[] CtMetrics =
    {
        new("kvp", "Tube potential", "kV", "kvp"),
        new("ma", "Tube current", "mA", "ma"),
        new("refMas", "Quality ref. mAs", "mAs", null),
        new("effectiveMas", "Effective mAs", "mAs", "effectiveMas"),
        new("rotation", "Rotation time", "s", "rotation"),
        new("pitch", "Pitch", "", "pitch"),
        new("collimation", "Detector configuration", "", "collimation"),
        new("slice", "Slice thickness", "mm", "sliceThickness"),
        new("ctdivol", "CTDIvol (highest scan)", "mGy", "ctdivol"),
        new("dlp", "DLP (all scans)", "mGy·cm", "dlp")
    };

    private static readonly Metric[] MrMetrics =
    {
        new("scans", "Scans", "", null),
        new("time", "Scan time", "min", null),
        new(ConsoleValues.FieldStrength, "Field strength", "T", null)
    };

    /// <summary>
    /// Compares <paramref name="current"/> (the unit's protocols now) with <paramref name="baseline"/> (an earlier review's, or
    /// null when there is none), by name and patient group. <paramref name="model"/> is the unit's reference model (CT
    /// defaults), <paramref name="dlpLevels"/> the CT notification levels (mGy·cm, any order). Retired protocols show only
    /// when they were in use at the review. Ordered by name.
    /// </summary>
    public static IReadOnlyList<ProtocolReviewRow> Build(ClinicalProtocolKind kind, IEnumerable<ProtocolSnapshot> current,
        IEnumerable<ProtocolSnapshot>? baseline, ReferenceModel? model, IReadOnlyList<double> dlpLevels)
    {
        var now = Index(current);
        var then = baseline is null ? null : Index(baseline.Where(p => !p.IsRetired));
        var rows = new List<ProtocolReviewRow>();
        foreach (var (key, p) in now)
        {
            ProtocolSnapshot? last = null;
            then?.TryGetValue(key, out last);
            if (p.IsRetired && last is null) continue;
            var change = then is null ? ProtocolReviewChange.NoBaseline
                : last is null ? ProtocolReviewChange.Added
                : p.IsRetired ? ProtocolReviewChange.Retired
                : Same(p, last) ? ProtocolReviewChange.Unchanged
                : ProtocolReviewChange.Changed;
            rows.Add(Row(kind, p, last, then is not null, change, model, p.IsRetired ? Array.Empty<double>() : dlpLevels));
        }

        if (then is not null)
            foreach (var last in then.Where(t => !now.ContainsKey(t.Key)).Select(t => t.Value))
                rows.Add(Row(kind, null, last, true, ProtocolReviewChange.Removed, model, Array.Empty<double>()));

        return rows.OrderBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(r => r.PatientGroup, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>The protocols by name and patient group (the first of a duplicate wins).</summary>
    private static Dictionary<string, ProtocolSnapshot> Index(IEnumerable<ProtocolSnapshot> protocols)
    {
        var index = new Dictionary<string, ProtocolSnapshot>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in protocols) index.TryAdd($"{p.Name.Trim()}|{p.PatientGroup?.Trim()}", p);
        return index;
    }

    /// <summary>Same values, scans and status (the name and group already match).</summary>
    private static bool Same(ProtocolSnapshot a, ProtocolSnapshot b) =>
        ProtocolReviews.ToJson(new[] { a with { Name = "" } }) == ProtocolReviews.ToJson(new[] { b with { Name = "" } });

    private static ProtocolReviewRow Row(ClinicalProtocolKind kind, ProtocolSnapshot? now, ProtocolSnapshot? last, bool hasBaseline,
        ProtocolReviewChange change, ReferenceModel? model, IReadOnlyList<double> dlpLevels)
    {
        var shown = now ?? last!;
        var protocol = now?.ToProtocol(kind);
        var lastProtocol = last?.ToProtocol(kind);
        var acr = (protocol ?? lastProtocol)!.AcrCt;
        var values = new List<ProtocolReviewValue>();
        foreach (var m in kind == ClinicalProtocolKind.Ct ? CtMetrics : MrMetrics)
        {
            var reference = acr is not null && m.ReferenceKey is not null && model is not null ? model[CtProtocols.Key(acr.Key, m.ReferenceKey)].NullIfBlank() : null;
            var value = new ProtocolReviewValue(m.Key, m.Label, m.Unit, protocol is null ? null : ValueOf(protocol, m.Key),
                lastProtocol is null ? null : ValueOf(lastProtocol, m.Key), reference, hasBaseline);
            if (value.Current is not null || value.Last is not null || value.Reference is not null) values.Add(value);
        }

        return new ProtocolReviewRow(shown.Name, shown.BodyRegion, shown.PatientGroup, (protocol ?? lastProtocol)!.AcrName, change, values,
            protocol is null ? Array.Empty<ProtocolReviewFlag>() : Flags(protocol, dlpLevels));
    }

    /// <summary>A protocol's value of <paramref name="key"/> as text: CT technique from its main scan, dose from all its scans.</summary>
    public static string? ValueOf(ClinicalProtocol p, string key)
    {
        if (p.Kind == ClinicalProtocolKind.Mr)
            return key switch
            {
                "scans" => MrScans.Read(p).Count is > 0 and var n ? n.ToString(CultureInfo.CurrentCulture) : null,
                "time" => p.TotalScanMinutes() is { } t ? Format(t) : null,
                _ => p[key].NullIfBlank()
            };

        switch (key)
        {
            case "ctdivol":
                return CtScans.MaxCtdi(p) is { } c ? Format(c) : null;
            case "dlp":
                return CtScans.TotalDlp(p) is { } d ? Format(d) : null;
        }

        var main = MainScan(p);
        if (key == "slice")
            return main?.Recons.Select(r => r.TryGetValue("thickness", out var t) ? t.NullIfBlank() : null).FirstOrDefault(t => t is not null);
        return main?[key];
    }

    /// <summary>The scan whose technique stands for the protocol: its first helical, axial or dynamic scan, else its first scan that isn't a topogram.</summary>
    public static CtScan? MainScan(ClinicalProtocol p)
    {
        var scans = CtScans.Read(p).Where(s => s.IsScan).ToList();
        return scans.FirstOrDefault(s => s["scanMode"] is "Helical" or "Axial" or "Dynamic")
               ?? scans.FirstOrDefault(s => s["scanMode"] != "Topogram")
               ?? scans.FirstOrDefault();
    }

    /// <summary>The protocol's values outside their range: its CTDIvol check, and its total DLP against the notification levels.</summary>
    public static IReadOnlyList<ProtocolReviewFlag> Flags(ClinicalProtocol p, IReadOnlyList<double> dlpLevels)
    {
        if (p.Kind != ClinicalProtocolKind.Ct) return Array.Empty<ProtocolReviewFlag>();
        var flags = new List<ProtocolReviewFlag>();
        var dose = p.DoseCheck();
        if (dose is { Ctdi: { } ctdi, Reference: { } reference })
        {
            if (dose.Status == CtdiStatus.ExceedsPassFail)
                flags.Add(new($"CTDIvol {CtProtocols.FormatMgy(ctdi)} over the ACR pass/fail limit {CtProtocols.FormatMgy(dose.PassFail!.Value)}", "Fail"));
            else if (dose.Status == CtdiStatus.AboveReference)
                flags.Add(new(dose.IsAcr
                    ? $"CTDIvol {CtProtocols.FormatMgy(ctdi)} above the ACR reference {CtProtocols.FormatMgy(reference)}"
                    : $"CTDIvol {CtProtocols.FormatMgy(ctdi)} above the practice level {CtProtocols.FormatMgy(reference)}", "Warning"));
        }

        if (CtScans.TotalDlp(p) is { } dlp && dlpLevels.Where(l => dlp >= l).DefaultIfEmpty(double.NaN).Max() is var level && !double.IsNaN(level))
        {
            var quantity = DoseNotificationLevels.QuantityFor(DoseReport.Ct);
            flags.Add(new($"DLP {quantity.Format(dlp)} at or above the {quantity.FormatLevel(level)} notification level", "Warning"));
        }

        return flags;
    }

    private static string Format(double value) => value.ToString("0.##", CultureInfo.CurrentCulture);

    // ------------------------------------------------------------------ summary and CSV

    /// <summary>"12 protocols · 3 changed · 1 added · 1 removed · 2 flagged".</summary>
    public static string Summary(IReadOnlyList<ProtocolReviewRow> rows)
    {
        var parts = new List<string> { rows.Count(r => r.Change != ProtocolReviewChange.Removed).Plural("protocol") };
        void Add(int n, string text)
        {
            if (n > 0) parts.Add($"{n} {text}");
        }

        Add(rows.Count(r => r.Change == ProtocolReviewChange.Changed), "changed");
        Add(rows.Count(r => r.Change == ProtocolReviewChange.Added), "added");
        Add(rows.Count(r => r.Change == ProtocolReviewChange.Removed), "removed");
        Add(rows.Count(r => r.Change == ProtocolReviewChange.Retired), "retired");
        Add(rows.Count(r => r.HasFlags), "flagged");
        return string.Join(" · ", parts);
    }

    public static readonly IReadOnlyList<string> CsvHeaders = new[]
    {
        "Protocol", "Body region", "Patient group", "ACR protocol", "Change", "Value", "Unit", "Current", "Last review", "Change since review",
        "Change since review (%)", "Reference", "Difference from reference (%)", "Flags"
    };

    /// <summary>One line per value of each protocol (a protocol with no values gets one line).</summary>
    public static string ToCsv(IReadOnlyList<ProtocolReviewRow> rows) => Services.CsvWriter.Build(CsvHeaders, rows.SelectMany(r =>
        (r.Values.Count == 0 ? new ProtocolReviewValue?[] { null } : r.Values.Cast<ProtocolReviewValue?>()).Select(v => (IEnumerable<string?>)new[]
        {
            r.Name, r.BodyRegion, r.PatientGroup, r.AcrName, r.ChangeText, v?.Label, v?.Unit, v?.Current, v?.Last,
            v?.Delta is { } d ? Services.CsvWriter.Number(d, 2) : null, v?.Percent is { } p ? Services.CsvWriter.Number(p, 1) : null,
            v?.Reference, v?.ReferencePercent is { } rp ? Services.CsvWriter.Number(rp, 1) : null, r.FlagText
        })));
}
