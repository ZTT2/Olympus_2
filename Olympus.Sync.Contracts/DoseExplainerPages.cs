using System.Text.Json;

namespace Olympus.Sync.Contracts;

/// <summary>One exam on a patient dose page: its typical effective dose and a plain comparison.</summary>
public sealed record DoseExplainerRow(string Exam, string Dose, string Comparison, string Source);

/// <summary>What a patient dose page shows (B3.09): written by the app, kept as JSON in <c>DoseExplainers.Content</c>, rendered by the sync service.</summary>
public sealed record DoseExplainerContent(string Practice, string Unit, string? CheckedDate, IReadOnlyList<DoseExplainerRow> Rows);

/// <summary>
/// Patient dose pages (B3.09): per unit, a read-only public page of typical doses with comparisons, at <c>/dose/{code}</c> on the sync service,
/// linked from a QR poster. The code is random; the page works only while the row is published (not revoked, not deleted) and the practice has
/// expiring links turned on (<see cref="ExpiringLinks.SettingKey"/>). It holds no patient and no test values.
/// </summary>
public static class DoseExplainerPages
{
    public const string Table = "DoseExplainers";
    public const string Path = "/dose";

    /// <summary>The longest content (characters of JSON), the most rows and the longest text of a cell.</summary>
    public const int MaxContentLength = 20_000, MaxRows = 30, MaxTextLength = 200;

    public const int CodeLength = 22;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>A code as made (<see cref="NewCode"/>): 22 URL-safe characters.</summary>
    public static bool IsCode(string? code) =>
        code is { Length: CodeLength } && code.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    public static string NewCode()
    {
        Span<byte> bytes = stackalloc byte[16];
        System.Security.Cryptography.RandomNumberGenerator.Fill(bytes);
        return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    public static string Address(Uri root, string code) => new Uri(root, $"{Path}/{code}").ToString();

    public static string Write(DoseExplainerContent content) => JsonSerializer.Serialize(content, Json);

    /// <summary>The content, or null when it is not one (too long, not JSON, missing parts).</summary>
    public static DoseExplainerContent? Read(string? json)
    {
        if (string.IsNullOrWhiteSpace(json) || json.Length > MaxContentLength) return null;
        try
        {
            var content = JsonSerializer.Deserialize<DoseExplainerContent>(json, Json);
            return content is { Practice: not null, Unit: not null, Rows: not null } && content.Rows.All(r => r is { Exam: not null, Dose: not null }) ? content : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
