using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Olympus_2.Models;
using Olympus_2.Models.Documents;
using Olympus_2.Services.Assistant;

namespace Olympus_2.Services;

/// <summary>
/// The Claude API path of Fill from Document (RES.06): when an administrator has set an API key on this computer
/// (<see cref="ClaudeClient"/>), the spec sheet's page text (and nothing else: no patient data, no unit or site names) goes to the
/// Messages API and the answer is read as proposals for Accept or Skip, marked AI-made. Nothing is saved until Save. Without a key,
/// or when the call fails, the rules alone read.
/// </summary>
public static class ClaudeSpecReader
{
    private const int MaxTextChars = 60_000;

    private const string Instructions =
        "You read equipment spec sheets for a medical physics practice. Fill only the fields the sheet states. Answer with JSON only.";

    /// <summary>The user text sent: the fields to fill and the spec sheet's page text.</summary>
    public static string Prompt(IReadOnlyList<string> pageTexts, IReadOnlyList<ReferenceField> fields)
    {
        var text = new StringBuilder();
        for (var i = 0; i < pageTexts.Count && text.Length < MaxTextChars; i++)
            text.Append("=== Page ").Append((i + 1).ToString(CultureInfo.InvariantCulture)).Append(" ===\n").Append(pageTexts[i]).Append('\n');
        var fieldList = string.Join("\n", fields.Select(f => $"- {f.Key}: {f.Label}{(string.IsNullOrWhiteSpace(f.Unit) ? "" : $" ({f.Unit})")}" +
                                                             (f.Choices is { Count: > 0 } c ? $" [one of: {string.Join(", ", c)}]" : "")));
        return "Read this equipment spec sheet and fill the fields you can find. Answer with JSON only: an array of objects " +
               "{\"key\": field key, \"value\": value without unit, \"page\": page number, \"evidence\": the words you read it from}. " +
               "Leave out fields the sheet does not state.\n\nFields:\n" + fieldList + "\n\nSpec sheet:\n" +
               (text.Length > MaxTextChars ? text.ToString(0, MaxTextChars) : text.ToString());
    }

    /// <summary>The request body (for tests): the fields and the sheet's text, scrubbed, nothing else.</summary>
    public static string RequestBody(string model, IReadOnlyList<string> pageTexts, IReadOnlyList<ReferenceField> fields) =>
        ClaudeClient.RequestBody(model, Instructions, AssistantPrivacy.Scrub(Prompt(pageTexts, fields)).Text, 16_000);

    /// <summary>Reads the proposals from the answer's text; only fields of <paramref name="fields"/>, one each.</summary>
    public static List<SpecProposal> ParseText(string text, IReadOnlyList<ReferenceField> fields)
    {
        var proposals = new List<SpecProposal>();
        if (ClaudeClient.FirstJson(text, '[') is not JsonArray items) return proposals;
        foreach (var item in items.OfType<JsonObject>())
        {
            var key = item["key"]?.ToString();
            var value = item["value"]?.ToString()?.Trim();
            if (fields.FirstOrDefault(f => string.Equals(f.Key, key, StringComparison.OrdinalIgnoreCase)) is not { } field ||
                string.IsNullOrWhiteSpace(value) || proposals.Any(p => p.Key == field.Key)) continue;
            int? page = int.TryParse(item["page"]?.ToString(), NumberStyles.None, CultureInfo.InvariantCulture, out var p) && p > 0 ? p : null;
            proposals.Add(new SpecProposal(field.Key, field.Label, value, page, item["evidence"]?.ToString(), SpecProposal.ClaudeReader));
        }
        return proposals;
    }

    /// <summary>Reads the proposals from a whole Messages API answer.</summary>
    public static List<SpecProposal> ParseAnswer(string responseJson, IReadOnlyList<ReferenceField> fields) =>
        ParseText(ClaudeClient.AnswerText(responseJson), fields);

    /// <summary>Asks the Claude API; throws <see cref="ClaudeApiException"/> on a network or API error.</summary>
    public static async Task<List<SpecProposal>> ReadAsync(IReadOnlyList<string> pageTexts, IReadOnlyList<ReferenceField> fields,
        CancellationToken cancel = default)
    {
        var text = await ClaudeClient.AskAsync(Instructions, Prompt(pageTexts, fields), 16_000, TimeSpan.FromSeconds(180), "medium", cancel)
            .ConfigureAwait(false);
        return ParseText(text, fields);
    }
}
