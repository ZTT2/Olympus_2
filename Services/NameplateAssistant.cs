using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Olympus_2.Models;
using Olympus_2.Services.Assistant;

namespace Olympus_2.Services;

/// <summary>
/// The Claude reading of a unit's nameplate (B3.32, shared block #34): asked only when the person chose a nameplate photo (or presses Read
/// with Claude on a PDF) on a computer with a key (<see cref="ClaudeClient.HasKey"/>). A photo goes as a new JPEG without its camera
/// data; text is scrubbed first. The answer becomes <see cref="NameplateFinding"/> rows marked "Claude", reviewed before anything is used.
/// </summary>
public static class NameplateAssistant
{
    public const string ClaudeSource = "Claude";

    private const string Instructions =
        "You read the nameplates (rating plates, serial labels) of medical imaging equipment for a medical physics practice. " +
        "Report only what the label states. Answer with JSON only.";

    private static readonly (string Key, NameplateField Field, string What)[] Keys =
    [
        ("make", NameplateField.Make, "the manufacturer's name"),
        ("model", NameplateField.Model, "the model name"),
        ("modelNumber", NameplateField.ModelNumber, "the model, type, REF or catalogue number"),
        ("serialNumber", NameplateField.SerialNumber, "the serial number (SN)"),
        ("manufactureDate", NameplateField.ManufactureDate, "the date of manufacture, yyyy-mm-dd or yyyy-mm (the factory symbol's date)"),
    ];

    /// <summary>The question sent: the fields wanted and, for a PDF, only its lines with a nameplate label and one line around each.</summary>
    public static string Prompt(string? labelText = null) =>
        "Read this equipment nameplate. Answer with a JSON object with these keys, leaving out any the label does not state:\n" +
        string.Join("\n", Keys.Select(k => $"- {k.Key}: {k.What}")) +
        (NameplateReader.RelevantLines(labelText) is { Length: > 0 } lines ? "\n\nLabel text:\n" + lines : string.Empty);

    /// <summary>The findings in an answer's text: known keys only; a date that does not read is left out.</summary>
    public static List<NameplateFinding> ParseText(string text)
    {
        var findings = new List<NameplateFinding>();
        if (ClaudeClient.FirstJson(text, '{') is not JsonObject root) return findings;
        foreach (var (key, field, _) in Keys)
        {
            var value = root[key]?.ToString()?.Trim();
            if (string.IsNullOrWhiteSpace(value)) continue;
            if (field == NameplateField.ManufactureDate)
            {
                if (NameplateReader.Date(value) is not { } day) continue;
                value = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            }

            findings.Add(new NameplateFinding(field, value.Length > 80 ? value[..80] : value, "Read by Claude", ClaudeSource));
        }

        return findings;
    }

    /// <summary>Reads a nameplate photo; throws <see cref="ClaudeApiException"/> on a network or API error.</summary>
    public static async Task<List<NameplateFinding>> ReadPhotoAsync(byte[] photo, string fileName, CancellationToken cancel = default)
    {
        var text = await ClaudeClient.AskAboutPictureAsync(Instructions, Prompt(), photo, fileName, 600, TimeSpan.FromSeconds(90), "low", cancel)
            .ConfigureAwait(false);
        return ParseText(text);
    }

    /// <summary>Reads a nameplate's text (a PDF); throws <see cref="ClaudeApiException"/> on a network or API error.</summary>
    public static async Task<List<NameplateFinding>> ReadTextAsync(string labelText, CancellationToken cancel = default)
    {
        var text = await ClaudeClient.AskAsync(Instructions, Prompt(labelText), 600, TimeSpan.FromSeconds(90), "low", cancel).ConfigureAwait(false);
        return ParseText(text);
    }
}
