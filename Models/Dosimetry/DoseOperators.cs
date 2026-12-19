using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Olympus_2.Data;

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
    /// "Operator A", "Operator B"… for each distinct name (ignoring case and spacing). With a <paramref name="book"/> (the installation's stored
    /// index, <see cref="OperatorPseudonymBook"/>) a name keeps the index it was first given, so "Operator B" is the same person in every view
    /// and export; new names are given the next free indices in the order of their salted hash, not the alphabet. Without a book the indices
    /// follow an unsalted SHA-256 of the key (stable for the same set of names only).
    /// </summary>
    public static IReadOnlyDictionary<string, string> Pseudonyms(IEnumerable<string?> names, OperatorPseudonymBook? book = null)
    {
        book ??= OperatorPseudonymBook.Ephemeral();
        var keys = names.Select(Key).Where(k => k.Length > 0).Distinct(StringComparer.Ordinal).OrderBy(book.HashOf, StringComparer.Ordinal).ToList();
        return keys.ToDictionary(k => k, k => "Operator " + Letters(book.IndexOf(k)), StringComparer.Ordinal);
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
    public static IReadOnlyList<DoseOperatorRow> ByProcedureAndOperator(IEnumerable<DoseMonitoringStudy> studies, int minimumCases, bool showNames,
        OperatorPseudonymBook? book = null)
    {
        var projection = studies.Where(s => s.Kind != DoseMonitoringStats.KindCt).ToList();
        var pseudonyms = Pseudonyms(projection.Select(s => s.OperatorName), book);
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

/// <summary>
/// The installation's operator pseudonyms (B5.22): a random salt and, for each operator seen, the hash of salt + name key and the index it was
/// given. Kept in <c>AppSettings</c> under <see cref="SettingKey"/>, which is not one of the synced keys, so it stays on this computer: the same
/// person is the same letter in every view and export here, and the name cannot be recovered from the stored hash without the name.
/// </summary>
public sealed class OperatorPseudonymBook
{
    /// <summary>The AppSettings key; local only (never in the synced keys of <c>SyncSchema</c>).</summary>
    public const string SettingKey = "DoseOperators.Pseudonyms";

    private readonly string _salt;
    private readonly Dictionary<string, int> _indices;

    private OperatorPseudonymBook(string salt, Dictionary<string, int> indices)
    {
        _salt = salt;
        _indices = indices;
    }

    /// <summary>True after an index was given that <see cref="Save"/> has not stored yet.</summary>
    public bool Changed { get; private set; }

    /// <summary>A book that is not stored: no salt, indices from the order of the hashes. For tests and for callers with nowhere to store one.</summary>
    public static OperatorPseudonymBook Ephemeral() => new(string.Empty, new Dictionary<string, int>(StringComparer.Ordinal));

    /// <summary>A new book with a random salt.</summary>
    public static OperatorPseudonymBook Create() => new(Convert.ToHexString(RandomNumberGenerator.GetBytes(16)), new Dictionary<string, int>(StringComparer.Ordinal));

    /// <summary>The stored book, or a new one (with <see cref="Changed"/> set) when none is stored or it cannot be read.</summary>
    public static OperatorPseudonymBook Load()
    {
        var book = Parse(AppSettings.Get(SettingKey));
        if (book is not null) return book;
        var fresh = Create();
        fresh.Changed = true;
        return fresh;
    }

    /// <summary>"salt" on the first line, then one "hash=index" per operator; null when the text is not a book.</summary>
    public static OperatorPseudonymBook? Parse(string? text)
    {
        var lines = (text ?? string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (lines.Length == 0) return null;
        var indices = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var line in lines.Skip(1))
        {
            var parts = line.Split('=');
            if (parts.Length != 2 || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var i)) return null;
            indices[parts[0]] = i;
        }

        return new OperatorPseudonymBook(lines[0], indices);
    }

    public string ToText() => _salt + "\n" + string.Join('\n', _indices.OrderBy(p => p.Value).Select(p => $"{p.Key}={p.Value.ToString(CultureInfo.InvariantCulture)}"));

    /// <summary>The hex SHA-256 of the salt and the name key.</summary>
    public string HashOf(string key) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(_salt + "|" + key)));

    /// <summary>The index of an operator's name key: the stored one, else the next free one (stored on <see cref="Save"/>). Ephemeral books use the key's rank by hash.</summary>
    public int IndexOf(string key)
    {
        var hash = HashOf(key);
        if (_indices.TryGetValue(hash, out var i)) return i;
        i = _indices.Count == 0 ? 0 : _indices.Values.Max() + 1;
        _indices[hash] = i;
        Changed = true;
        return i;
    }

    /// <summary>Stores the book when it changed; a read-only account or a failed write leaves it unsaved (the letters then hold for this session only).</summary>
    public bool Save()
    {
        if (!Changed) return true;
        try
        {
            ClientAccess.EnsureCanEdit();
            using var connection = Db.Open();
            AppSettings.Set(connection, SettingKey, ToText());
            Changed = false;
            return true;
        }
        catch (Exception e) when (e is InvalidOperationException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
        {
            return false;
        }
    }
}
