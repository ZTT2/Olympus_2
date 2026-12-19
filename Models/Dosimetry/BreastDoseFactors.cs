using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Olympus_2.Data;

namespace Olympus_2.Models.Dosimetry;

/// <summary>
/// The factor tables of the Dance model of average glandular dose (B5.17): g (HVL and breast thickness), c (glandularity), s (target
/// and filter) and T (tomosynthesis). Editable: the practice replaces a table row with the published or the vendor's value, kept in
/// <c>AppSettings</c> as the text <see cref="ToText"/> writes. The built-in values are marked "verify" because they are typed in from
/// the publications, not read from a file: check them against the sources in <see cref="Source"/> before relying on a flagged exam.
/// </summary>
public sealed record BreastDoseFactors
{
    public const string SettingKey = "BreastDose.Factors";

    public const string Source =
        "Dance DR et al., Phys Med Biol 2000;45:3225 (g, c and s factors for 50 % glandularity and the typical-breast glandularity) and " +
        "Dance DR et al., Phys Med Biol 2011;56:453 (T factors for tomosynthesis), as reproduced in the European protocol for the quality " +
        "control of the physical and technical aspects of mammography screening (EUREF, 4th ed.). Typed in by hand: verify against the source.";

    /// <summary>The HVL columns of the g table, mm Al.</summary>
    public IReadOnlyList<double> HvlColumns { get; init; } = Array.Empty<double>();

    /// <summary>g by breast thickness (cm) then HVL column.</summary>
    public IReadOnlyList<(double Thickness, IReadOnlyList<double> Values)> G { get; init; } = Array.Empty<(double, IReadOnlyList<double>)>();

    /// <summary>c by breast thickness (cm): the glandularity correction (1 for a 50 % glandular breast).</summary>
    public IReadOnlyList<(double Thickness, double Value)> C { get; init; } = Array.Empty<(double, double)>();

    /// <summary>T by breast thickness (cm): the tomosynthesis correction (1 when not given).</summary>
    public IReadOnlyList<(double Thickness, double Value)> T { get; init; } = Array.Empty<(double, double)>();

    /// <summary>s by target/filter ("W/Rh").</summary>
    public IReadOnlyDictionary<string, double> S { get; init; } = new Dictionary<string, double>();

    /// <summary>s for tomosynthesis by target/filter, then thickness (cm): Dance 2011 gives W/Al a value per thickness. Used instead of <see cref="S"/> for a DBT exam.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<(double Thickness, double Value)>> STomo { get; init; } =
        new Dictionary<string, IReadOnlyList<(double, double)>>();

    /// <summary>The built-in tables: g from Dance 2000 (2 to 11 cm), c = 1 (50 % glandular), s per target/filter, T = 1.</summary>
    public static BreastDoseFactors Default { get; } = Parse(DefaultText, out _)!;

    public const string DefaultText = """
        # Dance model factors (B5.17). Lines: "HVL:" the HVL columns in mm Al; "g <cm>:" one value per column; "c <cm>:" and "T <cm>:" one value;
        # "s <target/filter>:" one value. Thickness in cm. A value you type here replaces the built-in one. Built-in values: verify against the source.
        HVL: 0.30 0.35 0.40 0.45 0.50 0.55 0.60
        g 2.0: 0.390 0.433 0.473 0.509 0.543 0.573 0.587
        g 3.0: 0.274 0.309 0.342 0.374 0.406 0.437 0.466
        g 4.0: 0.207 0.235 0.261 0.289 0.318 0.346 0.374
        g 4.5: 0.183 0.208 0.232 0.258 0.285 0.311 0.339
        g 5.0: 0.164 0.187 0.209 0.232 0.258 0.287 0.310
        g 6.0: 0.135 0.154 0.172 0.192 0.214 0.236 0.261
        g 7.0: 0.114 0.130 0.145 0.163 0.177 0.202 0.224
        g 8.0: 0.098 0.112 0.126 0.140 0.154 0.175 0.195
        # 9 to 11 cm: the end columns are a reviewer's recall of Dance 2000 (verify); the columns between follow the 8 cm row's shape.
        g 9.0: 0.086 0.098 0.111 0.123 0.136 0.154 0.172
        g 10.0: 0.076 0.087 0.099 0.110 0.121 0.138 0.154
        g 11.0: 0.069 0.079 0.089 0.099 0.109 0.124 0.139
        # c = 1 assumes a 50 % glandular breast: every estimate says so while c is 1. Enter the c factors for your population's glandularity (Dance 2000) to change it.
        c 2.0: 1.000
        c 8.0: 1.000
        # T = 1 means no tomosynthesis correction. Enter Dance 2011's T for the unit's angular range to change it.
        T 2.0: 1.000
        T 8.0: 1.000
        s Mo/Mo: 1.000
        s Mo/Rh: 1.017
        s Rh/Rh: 1.061
        s Rh/Al: 1.044
        s W/Rh: 1.042
        s W/Ag: 1.042
        s W/Al: 1.05
        # "sT <target/filter> <cm>:" is s for tomosynthesis exams of that thickness (Dance 2011, W/Al about 1.08 to 1.21): used instead of "s" for a DBT exam
        # when the target/filter has such rows. The 2 and 8 cm ends are a reviewer's recall and the 5 cm row is between them: verify, then edit.
        sT W/Al 2.0: 1.08
        sT W/Al 5.0: 1.145
        sT W/Al 8.0: 1.21
        """;

    /// <summary>The tables from their text; null with <paramref name="problem"/> set when a line cannot be read or a table is missing.</summary>
    public static BreastDoseFactors? Parse(string? text, out string? problem)
    {
        problem = null;
        double[]? hvl = null;
        var g = new List<(double, IReadOnlyList<double>)>();
        var c = new List<(double, double)>();
        var t = new List<(double, double)>();
        var s = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        var sTomo = new Dictionary<string, List<(double, double)>>(StringComparer.OrdinalIgnoreCase);
        var number = NumberStyles.Float;
        var inv = CultureInfo.InvariantCulture;
        var number1 = 0;
        foreach (var raw in (text ?? string.Empty).Split('\n'))
        {
            number1++;
            var line = raw.Trim();
            if (line.Length == 0 || line[0] == '#') continue;
            var colon = line.IndexOf(':');
            if (colon < 0) { problem = $"Line {number1}: a colon is missing."; return null; }
            var head = line[..colon].Trim();
            var values = line[(colon + 1)..].Split(new[] { ' ', '\t', ';' }, StringSplitOptions.RemoveEmptyEntries);
            var nums = new List<double>();
            foreach (var v in values)
            {
                if (!double.TryParse(v.Replace(',', '.'), number, inv, out var d) || !double.IsFinite(d) || d <= 0)
                {
                    problem = $"Line {number1}: \"{v}\" is not a positive number.";
                    return null;
                }
                nums.Add(d);
            }
            if (head.Equals("HVL", StringComparison.OrdinalIgnoreCase)) { hvl = nums.ToArray(); continue; }
            var parts = head.Split(' ', 2, StringSplitOptions.TrimEntries);
            if (parts.Length != 2) { problem = $"Line {number1}: start with g, c, s or T and a thickness or target/filter."; return null; }
            switch (parts[0].ToUpperInvariant())
            {
                case "G" when double.TryParse(parts[1], number, inv, out var th):
                    if (hvl is null || nums.Count != hvl.Length) { problem = $"Line {number1}: g needs one value per HVL column ({hvl?.Length ?? 0})."; return null; }
                    g.Add((th, nums));
                    break;
                case "C" when double.TryParse(parts[1], number, inv, out var ct) && nums.Count == 1:
                    c.Add((ct, nums[0]));
                    break;
                case "T" when double.TryParse(parts[1], number, inv, out var tt) && nums.Count == 1:
                    t.Add((tt, nums[0]));
                    break;
                case "S" when nums.Count == 1:
                    s[parts[1]] = nums[0];
                    break;
                case "ST" when nums.Count == 1 && parts[1].LastIndexOf(' ') is > 0 and var sp && double.TryParse(parts[1][(sp + 1)..], number, inv, out var st):
                    var key = parts[1][..sp].Trim();
                    if (!sTomo.TryGetValue(key, out var list)) sTomo[key] = list = new List<(double, double)>();
                    list.Add((st, nums[0]));
                    break;
                default:
                    problem = $"Line {number1}: could not read \"{head}\".";
                    return null;
            }
        }

        if (hvl is not { Length: >= 2 } || g.Count < 2 || s.Count == 0) { problem = "The tables need an HVL line, at least two g rows and an s factor."; return null; }
        return new BreastDoseFactors
        {
            HvlColumns = hvl, G = g.OrderBy(r => r.Item1).ToList(),
            C = (c.Count > 0 ? c : new List<(double, double)> { (2, 1) }).OrderBy(r => r.Item1).ToList(),
            T = (t.Count > 0 ? t : new List<(double, double)> { (2, 1) }).OrderBy(r => r.Item1).ToList(), S = s,
            STomo = sTomo.ToDictionary(kv => kv.Key, kv => (IReadOnlyList<(double Thickness, double Value)>)kv.Value.OrderBy(r => r.Item1).ToList(), StringComparer.OrdinalIgnoreCase)
        };
    }

    /// <summary>The text of these tables (what <see cref="Parse"/> reads back).</summary>
    public string ToText()
    {
        var text = new StringBuilder();
        string N(double v) => v.ToString("0.0###", CultureInfo.InvariantCulture);
        text.AppendLine("HVL: " + string.Join(' ', HvlColumns.Select(N)));
        foreach (var (th, values) in G) text.AppendLine($"g {N(th)}: " + string.Join(' ', values.Select(N)));
        foreach (var (th, v) in C) text.AppendLine($"c {N(th)}: {N(v)}");
        foreach (var (th, v) in T) text.AppendLine($"T {N(th)}: {N(v)}");
        foreach (var (k, v) in S) text.AppendLine($"s {k}: {N(v)}");
        foreach (var (k, rows) in STomo)
            foreach (var (th, v) in rows) text.AppendLine($"sT {k} {N(th)}: {N(v)}");
        return text.ToString();
    }

    /// <summary>The practice's tables, else the built-in ones.</summary>
    public static BreastDoseFactors Read() => Parse(AppSettings.Get(SettingKey), out _) ?? Default;

    /// <summary>Saves the practice's tables (the text as typed, after it parsed); blank brings the built-in ones back.</summary>
    public static void Save(string? text)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        if (string.IsNullOrWhiteSpace(text)) AppSettings.Remove(connection, SettingKey);
        else AppSettings.Set(connection, SettingKey, text);
    }

    /// <summary>Linear interpolation in a sorted table; the end values outside it.</summary>
    internal static double Interpolate(IReadOnlyList<(double X, double Y)> points, double x)
    {
        if (x <= points[0].X) return points[0].Y;
        if (x >= points[^1].X) return points[^1].Y;
        for (var i = 1; i < points.Count; i++)
            if (x <= points[i].X)
                return points[i - 1].Y + (points[i].Y - points[i - 1].Y) * (x - points[i - 1].X) / (points[i].X - points[i - 1].X);
        return points[^1].Y;
    }

    /// <summary>g for a breast thickness (cm) and HVL (mm Al): linear in both, the nearest row or column outside the tables.</summary>
    public double GFactor(double thicknessCm, double hvlMm)
    {
        var perRow = G.Select(r => (r.Thickness, Interpolate(HvlColumns.Zip(r.Values, (h, v) => (h, v)).ToList(), hvlMm))).ToList();
        return Interpolate(perRow, thicknessCm);
    }

    public double CFactor(double thicknessCm) => Interpolate(C.Select(r => (r.Thickness, r.Value)).ToList(), thicknessCm);

    public double TFactor(double thicknessCm) => Interpolate(T.Select(r => (r.Thickness, r.Value)).ToList(), thicknessCm);

    /// <summary>s for "W/Rh" (also "W-Rh", "Tungsten/Rhodium", ignoring case); null when the combination is not in the table.</summary>
    public double? SFactor(string? target, string? filter)
    {
        var key = $"{Short(target)}/{Short(filter)}";
        return S.TryGetValue(key, out var v) ? v : null;
    }

    /// <summary>s for an exam: for tomosynthesis the per-thickness row of the target/filter when the table has one, else <see cref="SFactor(string?, string?)"/>.</summary>
    public double? SFactor(string? target, string? filter, double thicknessCm, bool tomo)
    {
        var key = $"{Short(target)}/{Short(filter)}";
        return tomo && STomo.TryGetValue(key, out var rows) && rows.Count > 0 ? Interpolate(rows.Select(r => (r.Thickness, r.Value)).ToList(), thicknessCm) : SFactor(target, filter);
    }

    /// <summary>"Molybdenum" or "MOLY" → "Mo", "Rhodium" or "RH" → "Rh", "Tungsten" → "W", "Silver" → "Ag", "Aluminum" → "Al".</summary>
    public static string Short(string? material)
    {
        var m = (material ?? string.Empty).Trim().ToLowerInvariant();
        return m switch
        {
            "mo" or "moly" or "molybdenum" or "molybdenium" => "Mo",
            "rh" or "rhodium" => "Rh",
            "w" or "tungsten" => "W",
            "ag" or "silver" => "Ag",
            "al" or "aluminum" or "aluminium" => "Al",
            _ => material?.Trim() ?? string.Empty
        };
    }
}
