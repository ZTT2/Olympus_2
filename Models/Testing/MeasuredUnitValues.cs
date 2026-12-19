using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Olympus_2.Data;

namespace Olympus_2.Models.Testing;

/// <summary>
/// One value a unit's signed test measured (DOS.12, DOS.17): the value in <paramref name="Unit"/>, the tube voltage it was measured
/// at when known, and the test it came from.
/// </summary>
public sealed record MeasuredUnitValue(double Value, string Unit, double? Kvp, DateTime TestDate, int SessionId, string TestName,
    double? RawValue = null, string? RawUnit = null)
{
    /// <summary>The test day as the chip shows it ("12/06/2026").</summary>
    public string DateText => TestDate.ToString("d", CultureInfo.CurrentCulture);

    /// <summary>"0.062 mGy/mAs at 80 kVp".</summary>
    public string ValueText =>
        $"{InstrumentCorrections.FormatFactor(Value)} {Unit}" + (Kvp is { } k ? $" at {k.ToString("0.#", CultureInfo.CurrentCulture)} kVp" : string.Empty);

    /// <summary>"Output at 80 kVp, signed test of 12/06/2026 (converted from 7.1 mR/mAs)".</summary>
    /// <summary>The chip beside an offered value: "From test 12/06/2026", or "Set 12/06/2026" for a value typed by a physicist (no test).</summary>
    public string ChipText => SessionId > 0 ? $"From test {DateText}" : $"Set {DateText}";

    public string SourceText =>
        (SessionId > 0 ? $"{TestName}, signed test of {DateText}" : TestName) +
        (RawValue is { } raw && RawUnit is not null ? $" (converted from {InstrumentCorrections.FormatFactor(raw)} {RawUnit})" : string.Empty);
}

/// <summary>
/// Values read from a unit's signed tests for other pages (DOS.12 tube output in the radiography dose worksheet, DOS.17 the CT
/// console's CTDIvol display error beside monitored studies). Derived on reading: nothing is stored or synced. The pure parts take a
/// session; <see cref="LastTubeOutput"/> and <see cref="LastCtdiDisplayError"/> read the database.
/// </summary>
public static class MeasuredUnitValues
{
    /// <summary>The unit the worksheet's tube output is entered in.</summary>
    public const string OutputUnit = "mGy/mAs";

    /// <summary>Air kerma per exposure: 1 mR is 0.00876 mGy in air.</summary>
    public const double MilliGrayPerMilliRoentgen = 0.00876;

    /// <summary>How many signed tests back the values are looked for.</summary>
    public const int SessionsSearched = 5;

    /// <summary>The usual voltage of a radiography output measurement: preferred when a test lists outputs at several voltages.</summary>
    public const double PreferredKvp = 80;

    /// <summary>An output per mAs in <see cref="OutputUnit"/>; null for any other unit ("mR/mAs per kV" is a slope, not an output).</summary>
    public static double? ToMilliGrayPerMas(double value, string? unit)
    {
        var u = (unit ?? string.Empty).Trim().Replace('µ', 'u').Replace('μ', 'u');
        double? factor = u switch
        {
            "mGy/mAs" => 1,
            "uGy/mAs" => 0.001,
            "Gy/mAs" => 1000,
            "mR/mAs" => MilliGrayPerMilliRoentgen,
            "R/mAs" => MilliGrayPerMilliRoentgen * 1000,
            _ => null
        };
        return factor is { } f ? value * f : null;
    }

    /// <summary>The tube voltage of a result: "at 80 kV" in its name, else a kVp input ("kvp", "kv", "kvNom").</summary>
    public static double? KvpOf(TestResult result)
    {
        var match = Regex.Match(result.TestName ?? string.Empty, @"(\d{2,3}(?:\.\d+)?)\s*kVp?\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
            TimeSpan.FromMilliseconds(200));
        if (match.Success && double.TryParse(match.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var named)) return named;
        foreach (var key in new[] { "kvp", "kv", "kvNom", "kvSet", "kvpSet" })
            if (result.Inputs.TryGetValue(key, out var text) && TestFormat.TryParse(text, out var v) && v is > 10 and < 200)
                return v;
        return null;
    }

    /// <summary>
    /// The tube output a signed session measured, in <see cref="OutputUnit"/>: a result in an output-per-mAs unit, the one at
    /// <see cref="PreferredKvp"/> when several voltages were measured. Null for an unsigned session or one without an output.
    /// </summary>
    public static MeasuredUnitValue? TubeOutput(TestSession session)
    {
        if (session.SignedDate is null || session.Id is not { } id) return null;
        var outputs = session.Results
            .Where(r => r.ResultValue is not null && r.Status != TestStatus.NotPerformed && ToMilliGrayPerMas(r.ResultValue.Value, r.ResultUnit) is > 0)
            .Select(r => (Result: r, Kvp: KvpOf(r)))
            .ToList();
        if (outputs.Count == 0) return null;
        var (result, kvp) = outputs.FirstOrDefault(o => o.Kvp is { } k && Math.Abs(k - PreferredKvp) < 0.5);
        if (result is null) (result, kvp) = outputs[0];
        var raw = result.ResultValue!.Value;
        var converted = ToMilliGrayPerMas(raw, result.ResultUnit)!.Value;
        var isConverted = !string.Equals(result.ResultUnit?.Trim(), OutputUnit, StringComparison.Ordinal);
        return new MeasuredUnitValue(converted, OutputUnit, kvp, session.TestDate, id, result.TestName,
            isConverted ? raw : null, isConverted ? result.ResultUnit?.Trim() : null);
    }

    /// <summary>
    /// The CT console's CTDIvol display error a signed session measured, in percent (measured against displayed): a percent result
    /// of a CTDI or Dosimetry test, not one against a dose limit. Null for an unsigned session or one without it.
    /// </summary>
    public static MeasuredUnitValue? CtdiDisplayError(TestSession session)
    {
        if (session.SignedDate is null || session.Id is not { } id) return null;
        foreach (var r in session.Results)
        {
            if (r.ResultValue is not { } value || r.Status == TestStatus.NotPerformed) continue;
            var unit = r.ResultUnit ?? string.Empty;
            if (!unit.Contains('%') || unit.Contains("limit", StringComparison.OrdinalIgnoreCase)) continue;
            var words = $"{r.TestId} {r.TestName}";
            var isCtdi = words.Contains("ctdi", StringComparison.OrdinalIgnoreCase) || string.Equals(r.TestId, "dosimetry", StringComparison.OrdinalIgnoreCase);
            if (!isCtdi || words.Contains("limit", StringComparison.OrdinalIgnoreCase) || words.Contains("DRL", StringComparison.Ordinal)) continue;
            return new MeasuredUnitValue(value, "%", null, session.TestDate, id, r.TestName);
        }

        return null;
    }

    /// <summary>
    /// The KAP or Ka,r display accuracy a signed session measured (B3.07): a percent result (measured − displayed, in % of displayed) of a
    /// test whose name or id is about the displayed KAP (KAP, DAP, kerma-area) or the displayed air kerma (air kerma, Ka,r), and about
    /// accuracy or the display; never a dose rate or a limit. Only a percent-error test whose readings are the measured values and whose targets
    /// are the displayed ones (<see cref="MeasuresAgainstDisplay"/>) counts: any other result can't be turned into a factor, and the box is left
    /// for typing. Null for an unsigned session or one without it.
    /// </summary>
    public static MeasuredUnitValue? DisplayAccuracy(TestSession session, string quantity)
    {
        if (session.SignedDate is null || session.Id is not { } id) return null;
        foreach (var r in session.Results)
        {
            if (r.ResultValue is not { } value || r.Status == TestStatus.NotPerformed || !MeasuresAgainstDisplay(r)) continue;
            var unit = r.ResultUnit ?? string.Empty;
            if (!unit.Contains('%') || unit.Contains("limit", StringComparison.OrdinalIgnoreCase)) continue;
            if (DisplayQuantityOf(r.TestId, r.TestName) != quantity) continue;
            return new MeasuredUnitValue(value, "%", null, session.TestDate, id, r.TestName);
        }

        return null;
    }

    /// <summary>
    /// True when a result is (measured − displayed) ÷ displayed: the percent-error method, a target entered for every reading (the console's
    /// displayed value of that exposure), and no reading named as the display (that would be the other way round).
    /// </summary>
    public static bool MeasuresAgainstDisplay(TestResult result)
    {
        if (!TestMethods.Is(result.Method, TestMethods.PercentError)) return false;
        var readings = result.Inputs.Where(i => !i.Key.StartsWith(':') && !i.Key.EndsWith(":target", StringComparison.OrdinalIgnoreCase)
                                                && !string.IsNullOrWhiteSpace(i.Value)).Select(i => i.Key).ToList();
        if (readings.Count == 0) return false;
        bool Shown(string key) => Regex.IsMatch(key, "display|console|indicat|shown", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200));
        return readings.All(k => !Shown(k) && result.Inputs.TryGetValue(TestEvaluator.TargetKey(k), out var t) && !string.IsNullOrWhiteSpace(t));
    }

    /// <summary>KAP or Ka,r for a test of a display's accuracy by its id and name; null for any other test (a rate, a limit, a CTDIvol).</summary>
    public static string? DisplayQuantityOf(string? testId, string? testName)
    {
        var name = testName ?? string.Empty;
        var words = $"{testId} {name}";
        bool Has(string text, string word) => text.Contains(word, StringComparison.OrdinalIgnoreCase);
        if (Has(words, "rate") || Has(words, "limit") || Has(words, "ctdi")) return null;
        if (!(Has(words, "display") || Has(words, "accura"))) return null;
        if (Regex.IsMatch(name, @"\b(KAP|DAP)\b|kerma[- ]area", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200))) return "KAP";
        if (Has(name, "air kerma") || Has(name, "Ka,r") || Has(name, "reference kerma")) return "Ka,r";
        if (Regex.IsMatch(testId ?? string.Empty, "kap|dap", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200))) return "KAP";
        return null;
    }

    /// <summary>The KAP or Ka,r display accuracy of the unit's newest signed test that measured it (B3.07); null when none did.</summary>
    public static MeasuredUnitValue? LastDisplayAccuracy(int unitId, string quantity) =>
        SignedSessions(unitId).Select(s => DisplayAccuracy(s, quantity)).FirstOrDefault(v => v is not null);

    /// <summary>The unit's newest signed sessions with their results, newest first (at most <paramref name="take"/>).</summary>
    public static List<TestSession> SignedSessions(int unitId, int take = SessionsSearched)
    {
        var ids = Db.Query("""
                           SELECT ID FROM TestSessions
                           WHERE UnitID = $u AND SignedDate IS NOT NULL AND SignedDate <> ''
                           ORDER BY TestDate DESC, ID DESC LIMIT $n
                           """, r => r.Int(0), ("$u", unitId), ("$n", take));
        return ids.OfType<int>().Select(TestManager.GetSession).OfType<TestSession>().ToList();
    }

    /// <summary>The tube output of the unit's newest signed test that measured one (DOS.12); null when none did.</summary>
    public static MeasuredUnitValue? LastTubeOutput(int unitId) => SignedSessions(unitId).Select(TubeOutput).FirstOrDefault(v => v is not null);

    /// <summary>The CTDIvol display error of the unit's newest signed test that measured one (DOS.17); null when none did.</summary>
    public static MeasuredUnitValue? LastCtdiDisplayError(int unitId) => SignedSessions(unitId).Select(CtdiDisplayError).FirstOrDefault(v => v is not null);
}
