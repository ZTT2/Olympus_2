using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Documents;

namespace Olympus_2.Services;

/// <summary>
/// The optional Claude API path of Fill from Document (RES.06): when an administrator has set an API key on this computer, the
/// spec sheet's page text (and nothing else: no patient data, no unit or site names) goes to the Messages API over HTTPS and the
/// answer is read as proposals for Accept or Skip. The key and the model id are kept in this computer's secret store
/// (<see cref="IDeviceSecrets"/>: DPAPI on Windows), never in AppSettings and never synced. Without a key the rules alone read.
/// </summary>
public static class ClaudeSpecReader
{
    public const string DefaultModel = "claude-opus-5-5";
    public const string Endpoint = "https://api.anthropic.com/v1/messages";
    private const string ApiVersion = "2023-06-01";
    private const int MaxTextChars = 60_000;

    /// <summary>The secret store used (tests set an <see cref="InMemorySecrets"/>); null when this computer has none open.</summary>
    internal static Func<(string InstallationId, IDeviceSecrets Secrets)?> Store { get; set; } = () => DatabaseEncryption.Device;

    private static string KeyName(string installationId) => $"claude-api-key-{installationId}";
    private static string ModelName(string installationId) => $"claude-api-model-{installationId}";

    /// <summary>True when this computer can keep a key (the secret store is open).</summary>
    public static bool CanStoreKey => Store() is not null;

    /// <summary>True when an API key is set on this computer.</summary>
    public static bool HasKey => ReadKey() is not null;

    /// <summary>The model id to call: the stored one, else <see cref="DefaultModel"/>.</summary>
    public static string Model =>
        Store() is { } s && s.Secrets.Read(ModelName(s.InstallationId)) is { Length: > 0 } bytes ? Encoding.UTF8.GetString(bytes) : DefaultModel;

    /// <summary>Stores the key (a blank one keeps the stored key) and the model id (administrators only).</summary>
    public static void Save(string? apiKey, string? model)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can set the Claude API key.");
        if (Store() is not { } s) throw new InvalidOperationException("This computer has no secret store open, so the key can't be kept.");
        if (!string.IsNullOrWhiteSpace(apiKey)) s.Secrets.Write(KeyName(s.InstallationId), Encoding.UTF8.GetBytes(apiKey.Trim()));
        if (string.IsNullOrWhiteSpace(model) || model.Trim() == DefaultModel) s.Secrets.Delete(ModelName(s.InstallationId));
        else s.Secrets.Write(ModelName(s.InstallationId), Encoding.UTF8.GetBytes(model.Trim()));
    }

    /// <summary>Removes the key from this computer (administrators only).</summary>
    public static void RemoveKey()
    {
        ClientAccess.EnsureAdministrator("Only an administrator can remove the Claude API key.");
        if (Store() is { } s) s.Secrets.Delete(KeyName(s.InstallationId));
    }

    private static string? ReadKey() =>
        Store() is { } s && s.Secrets.Read(KeyName(s.InstallationId)) is { Length: > 0 } bytes ? Encoding.UTF8.GetString(bytes) : null;

    /// <summary>The request body: the fields to fill and the spec sheet's page text, nothing else.</summary>
    public static string RequestBody(string model, IReadOnlyList<string> pageTexts, IReadOnlyList<ReferenceField> fields)
    {
        var text = new StringBuilder();
        for (var i = 0; i < pageTexts.Count && text.Length < MaxTextChars; i++)
            text.Append("=== Page ").Append((i + 1).ToString(CultureInfo.InvariantCulture)).Append(" ===\n").Append(pageTexts[i]).Append('\n');
        var fieldList = string.Join("\n", fields.Select(f => $"- {f.Key}: {f.Label}{(string.IsNullOrWhiteSpace(f.Unit) ? "" : $" ({f.Unit})")}" +
                                                             (f.Choices is { Count: > 0 } c ? $" [one of: {string.Join(", ", c)}]" : "")));
        var prompt = "Read this equipment spec sheet and fill the fields you can find. Answer with JSON only: an array of objects " +
                     "{\"key\": field key, \"value\": value without unit, \"page\": page number, \"evidence\": the words you read it from}. " +
                     "Leave out fields the sheet does not state.\n\nFields:\n" + fieldList + "\n\nSpec sheet:\n" +
                     (text.Length > MaxTextChars ? text.ToString(0, MaxTextChars) : text.ToString());
        var body = new JsonObject
        {
            ["model"] = model,
            ["max_tokens"] = 4096,
            ["messages"] = new JsonArray(new JsonObject { ["role"] = "user", ["content"] = prompt })
        };
        return body.ToJsonString();
    }

    /// <summary>Reads the proposals from a Messages API answer; only fields of <paramref name="fields"/>, one each.</summary>
    public static List<SpecProposal> ParseAnswer(string responseJson, IReadOnlyList<ReferenceField> fields)
    {
        var proposals = new List<SpecProposal>();
        var root = JsonNode.Parse(responseJson);
        var text = string.Concat((root?["content"] as JsonArray ?? new JsonArray())
            .Where(b => b?["type"]?.GetValue<string>() == "text").Select(b => b!["text"]?.GetValue<string>()));
        var start = text.IndexOf('[');
        var end = text.LastIndexOf(']');
        if (start < 0 || end <= start) return proposals;
        if (JsonNode.Parse(text[start..(end + 1)]) is not JsonArray items) return proposals;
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

    /// <summary>Asks the Messages API; throws <see cref="HttpRequestException"/> on a network or API error.</summary>
    public static async Task<List<SpecProposal>> ReadAsync(IReadOnlyList<string> pageTexts, IReadOnlyList<ReferenceField> fields,
        CancellationToken cancel = default)
    {
        var key = ReadKey() ?? throw new InvalidOperationException("No Claude API key is set on this computer.");
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(120) };
        using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint)
        {
            Content = new StringContent(RequestBody(Model, pageTexts, fields), Encoding.UTF8, "application/json")
        };
        request.Headers.Add("x-api-key", key);
        request.Headers.Add("anthropic-version", ApiVersion);
        using var response = await http.SendAsync(request, cancel).ConfigureAwait(false);
        var json = await response.Content.ReadAsStringAsync(cancel).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"The Claude API answered {(int)response.StatusCode}.");
        return ParseAnswer(json, fields);
    }
}
