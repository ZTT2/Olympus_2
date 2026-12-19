using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Olympus_2.Models.Testing;
using Olympus_2.Services.Assistant;

namespace Olympus_2.Services;

/// <summary>
/// The optional Claude reading of a calibration certificate (B3.24, shared block #34): asked only when the person presses
/// Read with Claude on a computer with a key (<see cref="ClaudeClient.HasKey"/>); the text is scrubbed before it leaves. The answer
/// becomes <see cref="CertificateFinding"/> rows marked "Claude", reviewed with the rules' findings before anything is used.
/// </summary>
public static class CertificateAssistant
{
    private const int MaxTextChars = 40_000;

    private const string Instructions =
        "You read calibration certificates of radiation measuring instruments for a medical physics practice. Report only what the certificate states. Answer with JSON only.";

    private static readonly (string Key, CertificateField Field, string What)[] Keys =
    [
        ("calibrationDate", CertificateField.CalibrationDate, "date of calibration, yyyy-mm-dd"),
        ("dueDate", CertificateField.DueDate, "recalibration due date, yyyy-mm-dd"),
        ("certificateNumber", CertificateField.CertificateNumber, "certificate or report number"),
        ("laboratory", CertificateField.Laboratory, "the calibration laboratory's name"),
        ("serialNumber", CertificateField.SerialNumber, "serial number of the calibrated instrument"),
        ("calibrationFactor", CertificateField.CalibrationFactor, "the calibration coefficient with its unit"),
        ("qualityFactors", CertificateField.QualityFactors, "beam-quality correction factors as kV=factor pairs joined by ';' (e.g. 70=1.012;100=1.006)"),
        ("uncertainty", CertificateField.Uncertainty, "expanded uncertainty in percent, e.g. 2.1 %"),
        ("coverage", CertificateField.Coverage, "coverage factor k"),
    ];

    /// <summary>The user text sent: the fields wanted and the certificate's page text.</summary>
    public static string Prompt(IReadOnlyList<string> pageTexts)
    {
        var text = new StringBuilder();
        for (var i = 0; i < pageTexts.Count && text.Length < MaxTextChars; i++)
            text.Append("=== Page ").Append((i + 1).ToString(CultureInfo.InvariantCulture)).Append(" ===\n").Append(pageTexts[i]).Append('\n');
        return "Read this calibration certificate. Answer with JSON only: an array of objects {\"key\": field key, \"value\": value, " +
               "\"page\": page number, \"evidence\": the words you read it from}. Leave out fields the certificate does not state.\n\nFields:\n" +
               string.Join("\n", Keys.Select(k => $"- {k.Key}: {k.What}")) + "\n\nCertificate:\n" +
               (text.Length > MaxTextChars ? text.ToString(0, MaxTextChars) : text.ToString());
    }

    /// <summary>The findings in an answer's text: known keys only, one each.</summary>
    public static List<CertificateFinding> ParseText(string text)
    {
        var findings = new List<CertificateFinding>();
        if (ClaudeClient.FirstJson(text, '[') is not JsonArray items) return findings;
        foreach (var item in items.OfType<JsonObject>())
        {
            var key = item["key"]?.ToString();
            var value = item["value"]?.ToString()?.Trim();
            if (Keys.FirstOrDefault(k => string.Equals(k.Key, key, StringComparison.OrdinalIgnoreCase)) is not { Key: not null } match ||
                string.IsNullOrWhiteSpace(value) || findings.Any(f => f.Field == match.Field)) continue;
            if (match.Field is CertificateField.CalibrationDate or CertificateField.DueDate &&
                !DateTime.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _)) continue;
            if (match.Field == CertificateField.QualityFactors)
            {
                var factors = InstrumentCorrections.ParseQualityFactors(value);
                if (factors.Count == 0) continue;
                value = InstrumentCorrections.FormatQualityFactors(factors)!;
            }
            var page = int.TryParse(item["page"]?.ToString(), NumberStyles.None, CultureInfo.InvariantCulture, out var p) && p > 0 ? p : 0;
            var evidence = item["evidence"]?.ToString() ?? string.Empty;
            findings.Add(new CertificateFinding(match.Field, value, page, evidence.Length > 90 ? evidence[..89] + "…" : evidence, "Claude"));
        }
        return findings;
    }

    /// <summary>Asks the Claude API; throws <see cref="ClaudeApiException"/> on a network or API error.</summary>
    public static async Task<List<CertificateFinding>> ReadAsync(IReadOnlyList<string> pageTexts, CancellationToken cancel = default)
    {
        var text = await ClaudeClient.AskAsync(Instructions, Prompt(pageTexts), 4_000, TimeSpan.FromSeconds(120), "low", cancel).ConfigureAwait(false);
        return ParseText(text);
    }
}
