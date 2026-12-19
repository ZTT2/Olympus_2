using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace Olympus_2.Models.Dosimetry;

/// <summary>One row of the fluoroscopy by operator table (B5.22): an operator's cases of one procedure and how they compare.</summary>
public sealed record DoseOperatorRow(string Procedure, string Operator, int Cases, double? KapMedian, double? KapP75, double? KarMedian,
    double? KarMax, bool EnoughCases, double? KarRatio)
{
    public string CasesText => Cases.ToString(CultureInfo.CurrentCulture);
    public string KapText => KapMedian is null ? "—" : $"{DoseMonitoringStats.Format(KapMedian)} / {DoseMonitoringStats.Format(KapP75)}";
    public string KarText => KarMedian is null ? "—" : $"{DoseMonitoringStats.Format(KarMedian)} / {DoseMonitoringStats.Format(KarMax)}";

    /// <summary>"1.4 × the procedure median", or why there is no comparison.</summary>
    public string CompareText => !EnoughCases ? $"Fewer than the minimum cases" : KarRatio is { } r ? $"{r.ToString("0.0#", CultureInfo.CurrentCulture)} × the procedure median" : "No comparison";

    /// <summary>Fail when the operator's Ka,r median is at least <see cref="DoseOperators.HighRatio"/> × the procedure's, Pass when compared and lower, else Neutral.</summary>
    public string CompareClass => EnoughCases && KarRatio is { } r ? (r >= DoseOperators.HighRatio ? "Fail" : "Pass") : "Neutral";
}

/// <summary>
/// Fluoroscopy dose by procedure and operator (B5.22, pure). The operator is the one the dose report names (Operators' Name, else
/// Performing Physician's Name); many reports name nobody. Names are sensitive, so the table shows "Operator A", "Operator B"…
/// (<see cref="Pseudonyms"/>) unless the user turns names on, and an operator is compared only once they have at least
/// <see cref="DefaultMinimumCases"/> cases of the procedure (an editable setting) and the procedure has a second operator with enough.
/// </summary>
public static class DoseOperators
{
    /// <summary>The minimum cases of a procedure before an operator is compared (editable on screen).</summary>
    public const int DefaultMinimumCases = 10;

    /// <summary>An operator whose median Ka,r is at least this many times the procedure's is marked.</summary>
    public const double HighRatio = 1.5;

    public const string NotRecorded = "Not recorded";

    /// <summary>The key operators are grouped by: the name without case, spacing or "^" marks.</summary>
    public static string Key(string? name) => (name ?? string.Empty).Replace('^', ' ').Norm();

    /// <summary>
    /// "Operator A", "Operator B"… for each distinct name (ignoring case and spacing). The letters follow a SHA-256 of the key, not the
    /// alphabet, so the order says nothing about the name; the same names always get the same letters.
    /// </summary>
    public static IReadOnlyDictionary<string, string> Pseudonyms(IEnumerable<string?> names)
    {
        var keys = names.Select(Key).Where(k => k.Length > 0).Distinct(StringComparer.Ordinal)
            .OrderBy(k => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(k))), StringComparer.Ordinal).ToList();
        return keys.Select((k, i) => (k, i)).ToDictionary(x => x.k, x => "Operator " + Letters(x.i), StringComparer.Ordinal);
    }

    /// <summary>0 → A, 25 → Z, 26 → AA.</summary>
    public static string Letters(int index)
    {
        var text = string.Empty;
        for (var n = index; n >= 0; n = n / 26 - 1) text = (char)('A' + n % 26) + text;
        return text;
    }

    /// <summary>
    /// The projection studies by procedure (the protocol, ignoring case and spacing) and operator, procedures with the most cases first.
    /// <paramref name="showNames"/> false shows the pseudonyms; studies without an operator are one "Not recorded" row per procedure and
    /// are never compared.
    /// </summary>
    public static IReadOnlyList<DoseOperatorRow> ByProcedureAndOperator(IEnumerable<DoseMonitoringStudy> studies, int minimumCases, bool showNames)
    {
        var projection = studies.Where(s => s.Kind != DoseMonitoringStats.KindCt).ToList();
        var pseudonyms = Pseudonyms(projection.Select(s => s.OperatorName));
        var display = projection.Where(s => Key(s.OperatorName).Length > 0).GroupBy(s => Key(s.OperatorName))
            .ToDictionary(g => g.Key, g => g.Select(s => s.OperatorName!.Trim()).GroupBy(n => n).OrderByDescending(n => n.Count()).First().Key);
        var rows = new List<DoseOperatorRow>();
        foreach (var procedure in projection.GroupBy(s => DoseMonitoringTrends.ProtocolKey(s.Protocol)).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal))
        {
            var name = procedure.Select(s => s.Protocol.NullIfBlank()).FirstOrDefault(p => p is not null) ?? "(no protocol)";
            var allKar = procedure.Select(s => s.AirKermaMgy).OfType<double>().ToList();
            var procedureMedian = DoseMonitoringStats.Percentile(allKar, 50);
            var byOperator = procedure.GroupBy(s => Key(s.OperatorName)).ToList();
            var eligible = byOperator.Count(g => g.Key.Length > 0 && g.Count() >= minimumCases);
            foreach (var g in byOperator.OrderBy(g => g.Key.Length == 0 ? 1 : 0).ThenByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal))
            {
                var kar = g.Select(s => s.AirKermaMgy).OfType<double>().ToList();
                var kap = g.Select(s => s.KapGyCm2).OfType<double>().ToList();
                var named = g.Key.Length > 0;
                var enough = named && g.Count() >= minimumCases && eligible >= 2;
                var median = DoseMonitoringStats.Percentile(kar, 50);
                var label = !named ? NotRecorded : showNames ? display[g.Key] : pseudonyms[g.Key];
                rows.Add(new DoseOperatorRow(name, label, g.Count(), DoseMonitoringStats.Percentile(kap, 50), DoseMonitoringStats.Percentile(kap, 75),
                    median, kar.Count > 0 ? kar.Max() : null, enough, enough && median is { } m && procedureMedian is > 0 ? m / procedureMedian.Value : null));
            }
        }

        return rows;
    }

    public static readonly IReadOnlyList<string> CsvHeaders = new[]
    {
        "Procedure", "Operator", "Cases", "KAP median (Gy·cm²)", "KAP 75th percentile (Gy·cm²)", "Ka,r median (mGy)", "Ka,r highest (mGy)", "Compared with the procedure median"
    };

    public static IEnumerable<IEnumerable<string?>> CsvRows(IEnumerable<DoseOperatorRow> rows)
    {
        static string? N(double? v) => v?.ToString("0.###", CultureInfo.InvariantCulture);
        foreach (var r in rows)
            yield return new[] { r.Procedure, r.Operator, r.Cases.ToString(CultureInfo.InvariantCulture), N(r.KapMedian), N(r.KapP75), N(r.KarMedian), N(r.KarMax), r.CompareText };
    }
}
