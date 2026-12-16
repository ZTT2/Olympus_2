using System.Text.Json.Nodes;

namespace Olympus.Sync.Contracts;

/// <summary>
/// The limits of a problem report (table <c>ProblemReports</c>, Q23), the same on the desktop and the sync service: the person's own
/// text, the version line, the log lines and one picture of the window (a PNG), each of which the person saw before it went out.
/// </summary>
public static class ProblemReportRules
{
    public const string Table = "ProblemReports";
    public const string PictureColumn = "Picture", LogColumn = "LogLines";
    public const int MaxBodyLength = 4000, MaxDetailsLength = 1000, MaxLogLength = 20_000, MaxPictureBytes = 3 * 1024 * 1024;

    /// <summary>The most reports of one account that wait to be read.</summary>
    public const int MaxOpenPerAccount = 50;

    /// <summary>What is wrong with a report, or null.</summary>
    public static string? Problem(string? body, string? details, string? log, byte[]? picture) =>
        string.IsNullOrWhiteSpace(body) ? "Say what went wrong."
        : body.Length > MaxBodyLength ? $"Keep the text to {MaxBodyLength} characters."
        : details?.Length > MaxDetailsLength ? "The version line is too long."
        : log?.Length > MaxLogLength ? $"Keep the log lines to {MaxLogLength} characters."
        : picture is null ? null
        : picture.Length > MaxPictureBytes ? "The picture is larger than 3 MB."
        : !IsPng(picture) ? "The picture is not a PNG."
        : null;

    private static bool IsPng(byte[] data) => data.AsSpan().StartsWith((ReadOnlySpan<byte>)[0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A]);

    /// <summary>A stored copy of a report without its picture and log lines: a deleted report and its history keep neither.</summary>
    public static string WithoutContent(string payload)
    {
        if (JsonNode.Parse(payload) is not JsonObject root || root["row"] is not JsonObject row || (row[PictureColumn] is null && row[LogColumn] is null)) return payload;
        if (row.ContainsKey(PictureColumn)) row[PictureColumn] = null;
        if (row.ContainsKey(LogColumn)) row[LogColumn] = null;
        return SyncPayload.Canonical(root);
    }
}
