using System;
using System.Collections.Generic;
using System.Linq;
using Olympus.PhantomQa;
using Olympus.Simulation.Criteria;

namespace Olympus_2.Models.Imaging;

/// <summary>An open (Draft) test session of the unit a suggestion may pick: its id and test date.</summary>
public sealed record OpenSessionChoice(int Id, DateTime TestDate);

/// <summary>
/// What Save series suggests from a series' DICOM header (DCM.08, pure): the scan setting of a recognised phantom and protocol
/// (the ACR CT phantom's protocol family, a daily water scan, or a scan setting the unit already has under the same name), and the
/// unit's open test session closest to the acquisition date.
/// </summary>
public static class SaveSeriesSuggestion
{
    /// <summary>The scan setting of a daily water phantom scan.</summary>
    public const string WaterScanSetting = "Daily water";

    /// <summary>The CT default protocol each ACR CT protocol family is acquired with (no high-resolution chest protocol).</summary>
    private static readonly IReadOnlyDictionary<ProtocolFamily, string> CtProtocolOf = new Dictionary<ProtocolFamily, string>
    {
        [ProtocolFamily.AdultHead] = "adultHead",
        [ProtocolFamily.AdultAbdomen] = "adultAbdomen",
        [ProtocolFamily.PediatricHead] = "pedHead",
        [ProtocolFamily.PediatricAbdomen] = "pedAbdomen",
    };

    /// <summary>
    /// The scan setting for a series of <paramref name="modality"/> with <paramref name="description"/> (series) and <paramref name="study"/> (study description),
    /// spelled as in <paramref name="options"/> when it is one of them; null when the header names no phantom the app knows.
    /// </summary>
    public static string? ScanSetting(string? modality, string? description, string? study, IReadOnlyCollection<string> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var text = $"{description} {study}";
        if (string.IsNullOrWhiteSpace(text)) return null;
        string? guess = null;
        if (string.Equals(modality, "CT", StringComparison.OrdinalIgnoreCase))
        {
            if (PhantomAnalyzers.LooksLikeWater(text)) guess = WaterScanSetting;
            else if (NamesAcrPhantom(text)
                     && CtProtocolOf.TryGetValue(Olympus.PhantomQa.Ct.AcrCt464Analyzer.GuessFamily(text), out var id)
                     && CtProtocols.All.FirstOrDefault(p => p.Key == id) is { } protocol)
                guess = "ACR – " + protocol.Name;
        }
        guess ??= options.FirstOrDefault(o => string.Equals(o.Trim(), description?.Trim(), StringComparison.OrdinalIgnoreCase));
        if (guess is null) return null;
        return options.FirstOrDefault(o => string.Equals(o.Trim(), guess, StringComparison.OrdinalIgnoreCase)) ?? guess;
    }

    /// <summary>The open session whose test date is closest to <paramref name="acquired"/> (the latest when there is no date); null when none.</summary>
    public static OpenSessionChoice? Session(IEnumerable<OpenSessionChoice> open, DateTime? acquired)
    {
        ArgumentNullException.ThrowIfNull(open);
        var list = open.ToList();
        if (list.Count == 0) return null;
        return acquired is { } when
            ? list.OrderBy(s => Math.Abs((s.TestDate.Date - when.Date).TotalDays)).ThenByDescending(s => s.TestDate).First()
            : list.OrderByDescending(s => s.TestDate).First();
    }

    /// <summary>Text that names the ACR CT phantom ("ACR", "464", "phantom").</summary>
    private static bool NamesAcrPhantom(string text)
    {
        var words = System.Text.RegularExpressions.Regex.Split(text.ToUpperInvariant(), "[^A-Z0-9]+");
        return words.Any(w => w is "ACR" or "464" or "PHANTOM" or "ACR464");
    }
}
