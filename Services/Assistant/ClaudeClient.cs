using System;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Olympus_2.Data;
using Olympus_2.Models;

namespace Olympus_2.Services.Assistant;

/// <summary>Why a Claude API call gave no answer (the caller then uses its rules).</summary>
public sealed class ClaudeApiException(string message, int? statusCode = null, Exception? inner = null) : HttpRequestException(message, inner)
{
    /// <summary>The HTTP status the API answered with; null for a network error or a refusal.</summary>
    public int? Status { get; } = statusCode;
}

/// <summary>
/// The Claude assistant (shared block, wave 6 AI): the one way Olympus calls the Claude API (the Messages API over HTTPS), used by
/// Fill from Document (RES.06) and Ask Olympus in the search box (SHL.20). An administrator sets the API key in Administration ›
/// Security › Claude API; it is kept per computer in the device secret store (<see cref="IDeviceSecrets"/>: DPAPI on Windows, the
/// login Keychain on macOS, a user-only file elsewhere), never in AppSettings, the database, a backup, the log or a URL, and never
/// synced. Every text sent passes <see cref="AssistantPrivacy.Scrub"/> first. Without a key, or when a call fails, each caller falls
/// back to its rules (no AI). Tests swap <see cref="Store"/> and <see cref="Handler"/>; no test reaches the real API.
/// </summary>
public static class ClaudeClient
{
    public const string DefaultModel = "claude-opus-5-5";
    public const string Endpoint = "https://api.anthropic.com/v1/messages";
    private const string ApiVersion = "2023-06-01";
    private const string FallbackBeta = "server-side-fallback-2026-07-01";

    /// <summary>Models that take the server-side refusal fallback ("fallbacks": "default").</summary>
    private static readonly string[] FallbackModels = ["claude-fable-5-2", "claude-fable-5-1", "claude-opus-5-5", "claude-opus-5", "claude-sonnet-5-5"];

    /// <summary>The secret store used (tests set an <see cref="InMemorySecrets"/>); null when this computer has none open.</summary>
    internal static Func<(string InstallationId, IDeviceSecrets Secrets)?> Store { get; set; } = () => DatabaseEncryption.Device;

    /// <summary>The HTTP handler (tests set a fake one); null uses the default network handler.</summary>
    internal static Func<HttpMessageHandler>? Handler { get; set; }

    // The secret names are unchanged from the first Fill from Document release, so a key saved then still works.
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

    private static string PicturesName(string installationId) => $"claude-api-pictures-{installationId}";

    /// <summary>
    /// B3.29: an administrator let Claude look at pictures before they are attached, for patient details (off until turned on, and only
    /// with a key). Kept per computer beside the key.
    /// </summary>
    public static bool ChecksAttachedPictures =>
        HasKey && Store() is { } s && s.Secrets.Read(PicturesName(s.InstallationId)) is { Length: > 0 };

    /// <summary>Turns <see cref="ChecksAttachedPictures"/> on or off (administrators only).</summary>
    public static void SetChecksAttachedPictures(bool on)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can change what the Claude assistant reads.");
        if (Store() is not { } s) throw new InvalidOperationException("This computer has no secret store open, so the setting can't be kept.");
        if (on) s.Secrets.Write(PicturesName(s.InstallationId), [1]);
        else s.Secrets.Delete(PicturesName(s.InstallationId));
    }

    /// <summary>Removes the key from this computer (administrators only).</summary>
    public static void RemoveKey()
    {
        ClientAccess.EnsureAdministrator("Only an administrator can remove the Claude API key.");
        if (Store() is { } s) s.Secrets.Delete(KeyName(s.InstallationId));
    }

    private static string? ReadKey() =>
        Store() is { } s && s.Secrets.Read(KeyName(s.InstallationId)) is { Length: > 0 } bytes ? Encoding.UTF8.GetString(bytes) : null;

    /// <summary>True when <paramref name="model"/> takes the server-side refusal fallback.</summary>
    internal static bool UsesFallback(string model) => FallbackModels.Contains(model, StringComparer.Ordinal);

    /// <summary>
    /// The request body: the model, the instructions (<paramref name="system"/>) and one user message (already checked by
    /// <see cref="AssistantPrivacy"/>), nothing else. <paramref name="effort"/> is low, medium or high.
    /// </summary>
    public static string RequestBody(string model, string? system, string userText, int maxTokens, string effort = "medium") =>
        RequestBody(model, system, userText, maxTokens, effort, null);

    /// <summary>
    /// The request body with one picture before the text (<paramref name="jpeg"/>, already made by <see cref="PictureFor"/>), or the text
    /// alone when it is null.
    /// </summary>
    public static string RequestBody(string model, string? system, string userText, int maxTokens, string effort, byte[]? jpeg)
    {
        JsonNode content = jpeg is null
            ? JsonValue.Create(userText)!
            : new JsonArray(
                new JsonObject
                {
                    ["type"] = "image",
                    ["source"] = new JsonObject { ["type"] = "base64", ["media_type"] = "image/jpeg", ["data"] = Convert.ToBase64String(jpeg) }
                },
                new JsonObject { ["type"] = "text", ["text"] = userText });
        var body = new JsonObject
        {
            ["model"] = model,
            ["max_tokens"] = maxTokens,
            ["output_config"] = new JsonObject { ["effort"] = effort },
            ["messages"] = new JsonArray(new JsonObject { ["role"] = "user", ["content"] = content })
        };
        if (!string.IsNullOrWhiteSpace(system)) body["system"] = system;
        if (UsesFallback(model)) body["fallbacks"] = "default";
        return body.ToJsonString();
    }

    /// <summary>
    /// The text of a Messages API answer (its text blocks joined; thinking blocks are left out). A refused or cut-off answer throws
    /// <see cref="ClaudeApiException"/>.
    /// </summary>
    public static string AnswerText(string responseJson)
    {
        var root = JsonNode.Parse(responseJson);
        var stop = root?["stop_reason"]?.GetValue<string>();
        if (stop == "refusal") throw new ClaudeApiException("The Claude API declined the request.");
        if (stop == "max_tokens") throw new ClaudeApiException("The Claude API answer was cut off.");
        return string.Concat((root?["content"] as JsonArray ?? new JsonArray())
            .Where(b => b?["type"]?.GetValue<string>() == "text").Select(b => b!["text"]?.GetValue<string>()));
    }

    /// <summary>
    /// Sends one question and returns the answer's text. The user text is scrubbed (<see cref="AssistantPrivacy.Scrub"/>) before it
    /// leaves. Throws <see cref="InvalidOperationException"/> without a key, <see cref="ClaudeApiException"/> on an API or network
    /// error (never with the key in its message) and <see cref="TaskCanceledException"/> after <paramref name="timeout"/>.
    /// </summary>
    public static Task<string> AskAsync(string? system, string userText, int maxTokens, TimeSpan timeout, string effort = "medium",
        CancellationToken cancel = default) => SendAsync(system, userText, null, maxTokens, timeout, effort, cancel);

    /// <summary>
    /// Sends one picture with a question (B3.32 nameplate, B3.29 attachment check), as <see cref="AskAsync"/> does: the text is scrubbed, the
    /// picture goes as a new JPEG without the camera data of the original (<see cref="PictureFor"/>). Callers send a picture only when the
    /// person asked for it or an administrator turned the use on.
    /// </summary>
    public static Task<string> AskAboutPictureAsync(string? system, string userText, byte[] picture, string fileName, int maxTokens, TimeSpan timeout,
        string effort = "low", CancellationToken cancel = default) =>
        SendAsync(system, userText, PictureFor(picture, fileName), maxTokens, timeout, effort, cancel);

    /// <summary>The longest side of a picture sent (the API scales larger ones down anyway).</summary>
    public const int PictureMaxSide = 1568;

    /// <summary>
    /// The picture as the API gets it: a new JPEG, upright, at most <see cref="PictureMaxSide"/> pixels on its long side and without the
    /// metadata of the original (place, time, camera). Throws <see cref="ArgumentException"/> for a file that is not a picture.
    /// </summary>
    public static byte[] PictureFor(byte[] picture, string fileName) =>
        Imaging.CleanPhoto.Make(picture, fileName, PictureMaxSide, 3_500_000, 85, 70, 55, 40).Jpeg;

    private static async Task<string> SendAsync(string? system, string userText, byte[]? jpeg, int maxTokens, TimeSpan timeout, string effort,
        CancellationToken cancel)
    {
        var key = ReadKey() ?? throw new InvalidOperationException("No Claude API key is set on this computer.");
        var model = Model;
        var text = AssistantPrivacy.Scrub(userText).Text;
        using var http = Handler is { } handler ? new HttpClient(handler(), disposeHandler: true) : new HttpClient();
        http.Timeout = timeout;
        using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint)
        {
            Content = new StringContent(RequestBody(model, system, text, maxTokens, effort, jpeg), Encoding.UTF8, "application/json")
        };
        request.Headers.Add("x-api-key", key);
        request.Headers.Add("anthropic-version", ApiVersion);
        if (UsesFallback(model)) request.Headers.Add("anthropic-beta", FallbackBeta);
        string json;
        int status;
        try
        {
            using var response = await http.SendAsync(request, cancel).ConfigureAwait(false);
            status = (int)response.StatusCode;
            json = await response.Content.ReadAsStringAsync(cancel).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) throw new ClaudeApiException($"The Claude API answered {status}.", status);
        }
        catch (HttpRequestException e) when (e is not ClaudeApiException)
        {
            throw new ClaudeApiException("The Claude API could not be reached.", null, e);
        }

        try
        {
            return AnswerText(json);
        }
        catch (System.Text.Json.JsonException e)
        {
            throw new ClaudeApiException("The Claude API answer could not be read.", status, e);
        }
    }

    /// <summary>The first JSON array or object in <paramref name="text"/> (an answer may wrap it in words or a code fence), or null.</summary>
    public static JsonNode? FirstJson(string text, char open)
    {
        var close = open == '[' ? ']' : '}';
        var start = text.IndexOf(open);
        var end = text.LastIndexOf(close);
        if (start < 0 || end <= start) return null;
        try
        {
            return JsonNode.Parse(text[start..(end + 1)]);
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }
}
