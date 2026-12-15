using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace Olympus.Sync.Contracts;

/// <summary>
/// The file a scheduled email carries (QoL Q80): one PDF or CSV, kept inside the owner's own <c>ScheduledSends</c> row
/// (<c>AttachmentName</c>, <c>AttachmentSize</c>, <c>AttachmentSha256</c>, <c>AttachmentData</c>), the same in-row file as a message attachment
/// (D203, at most <see cref="SyncPayload.MaxBlobColumnBytes"/> = 10,485,760 bytes). The row is private to its owner, so another account's file
/// can never be named; the same checks run when the row is pushed and again when the service sends it.
/// </summary>
public static class ScheduledAttachments
{
    public const string NameColumn = "AttachmentName", SizeColumn = "AttachmentSize", HashColumn = "AttachmentSha256", DataColumn = "AttachmentData";

    /// <summary>How long a row waits for a file that has not arrived before it is marked Failed.</summary>
    public static readonly TimeSpan WaitForFile = TimeSpan.FromHours(24);

    /// <summary>How long an email waits for a mail server or room in the hour before it is marked Failed.</summary>
    public static readonly TimeSpan WaitForMail = TimeSpan.FromDays(7);

    /// <summary>The most file bytes one account keeps queued in all its emails together (the live service holds a row in memory while it sends).</summary>
    public const long MaxQueuedBytesPerAccount = 20L * 1024 * 1024;

    /// <summary>
    /// A stored copy of a <c>ScheduledSends</c> payload without the file bytes (history, conflicts and deleted rows keep the name, size and checksum only).
    /// Another table's payload, or one with no file, is returned as it is.
    /// </summary>
    public static string WithoutData(string payload)
    {
        if (!payload.Contains(DataColumn, StringComparison.Ordinal) || JsonNode.Parse(payload) is not JsonObject root || root["row"] is not JsonObject row
            || row[DataColumn] is null) return payload;
        row[DataColumn] = null;
        return SyncPayload.Canonical(root);
    }

    /// <summary>The content type of a plain file name's extension; null when it is not a PDF or a CSV.</summary>
    public static string? ContentType(string? fileName)
    {
        if (!ClientWrites.IsAllowedAttachment(fileName)) return null;
        var ext = Path.GetExtension(fileName!.Trim());
        return string.Equals(ext, ".pdf", StringComparison.OrdinalIgnoreCase) ? "application/pdf"
            : string.Equals(ext, ".csv", StringComparison.OrdinalIgnoreCase) ? "text/csv" : null;
    }

    public static string Sha256(byte[] data) => Convert.ToHexStringLower(SHA256.HashData(data));

    /// <summary>Why the name alone is refused (no file needed), or null.</summary>
    public static string? CheckName(string? fileName) =>
        ContentType(fileName) is null ? "The file must have a plain name ending in .pdf or .csv." : null;

    /// <summary>Why the file is refused, or null when it is a sound PDF or CSV of the declared size and hash.</summary>
    public static string? Check(string? fileName, long? declaredSize, string? declaredHash, byte[] data)
    {
        if (CheckName(fileName) is { } name) return name;
        if (data.Length == 0) return "The file is empty.";
        if (data.Length > SyncPayload.MaxBlobColumnBytes) return "The file is larger than 10 MB.";
        if (declaredSize != data.Length) return "The file size does not match.";
        if (!string.Equals(declaredHash, Sha256(data), StringComparison.OrdinalIgnoreCase)) return "The file does not match its checksum.";
        if (ContentType(fileName) == "application/pdf")
            return data.Length >= 5 && data[0] == '%' && data[1] == 'P' && data[2] == 'D' && data[3] == 'F' && data[4] == '-' ? null : "The file is not a PDF.";
        if (Array.IndexOf(data, (byte)0) >= 0) return "The file is not a CSV text file.";
        try
        {
            new UTF8Encoding(false, true).GetString(data);
        }
        catch (ArgumentException)
        {
            return "The file is not a CSV text file.";
        }

        return null;
    }

    /// <summary>The bytes of <c>AttachmentData</c> in a row ({"blob": base64}); null when there is none or it is not a valid file value.</summary>
    public static byte[]? DataOf(JsonObject row)
    {
        if (row[DataColumn] is not JsonObject { Count: 1 } o || o["blob"] is not JsonValue v || !v.TryGetValue<string>(out var text)) return null;
        try
        {
            return Convert.FromBase64String(text);
        }
        catch (FormatException)
        {
            return null;
        }
    }

    public static string? NameOf(JsonObject row) => row[NameColumn] is JsonValue v && v.TryGetValue<string>(out var s) && s.Length > 0 ? s : null;

    public static long? SizeOf(JsonObject row) => row[SizeColumn] is JsonValue v && v.TryGetValue<long>(out var n) ? n : null;

    public static string? HashOf(JsonObject row) => row[HashColumn] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
}
