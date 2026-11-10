using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Olympus_2.Models.Testing.Suites;

/// <summary>What an export or import file holds once opened: the JSON text, the images it carries and any problem found.</summary>
/// <param name="Json">The JSON document (a test suite or a test report template file) without its <c>images</c> property; empty when <paramref name="Error"/> is set.</param>
/// <param name="Images">Image bytes keyed by stored path, for example <c>TestSuites/images/&lt;name&gt;.png</c>; empty for a plain JSON file without pictures.</param>
/// <param name="Error">A readable message when the file could not be opened (corrupt ZIP, no JSON entry, a picture that is not base64, a too large entry); null when it opened.</param>
public sealed record ExportEnvelopeContent(string Json, IReadOnlyDictionary<string, byte[]> Images, string? Error = null);

/// <summary>
/// The file wrapper for exported test suites and test report templates: a plain JSON file with its pictures embedded as a
/// top-level <c>images</c> object, or, when that JSON would pass <see cref="MaxJsonBytes"/>, a ZIP holding the JSON
/// (<c>suite.json</c>) and <c>images/&lt;name&gt;.png</c>. Pure data handling: no Avalonia, no database, no file access.
/// </summary>
public static class ExportEnvelope
{
    /// <summary>The largest JSON text written as a plain file (20 MB); a bigger one becomes a ZIP.</summary>
    public const int MaxJsonBytes = 20 * 1024 * 1024;

    /// <summary>The format name written into an export file.</summary>
    public const string FormatName = "olympus-test-suite";

    /// <summary>The file schema version written by this build (the same number as <see cref="SuiteDefinition.CurrentSchemaVersion"/>).</summary>
    public const int SchemaVersion = SuiteDefinition.CurrentSchemaVersion;

    /// <summary>The name of the JSON entry inside a ZIP export.</summary>
    public const string DefaultJsonEntryName = "suite.json";

    /// <summary>The stored folder of test suite step images, as the key prefix of the images map.</summary>
    public const string DefaultStoredFolder = "TestSuites/images";

    /// <summary>The most a single entry of a ZIP may hold once unpacked (20 MB); a larger one is refused.</summary>
    public const long MaxEntryBytes = 20L * 1024 * 1024;

    /// <summary>The most a ZIP may hold once unpacked in total (256 MB); a larger one is refused.</summary>
    public const long MaxTotalBytes = 256L * 1024 * 1024;

    private static readonly JsonSerializerOptions Compact = new()
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    /// <summary>
    /// Builds the file bytes. With no images the JSON text is returned as UTF-8. Otherwise the images are embedded as a top-level
    /// <c>images</c> object (stored path to base64); when that text would be larger than <see cref="MaxJsonBytes"/> the result is a
    /// ZIP with the original JSON (no <c>images</c> property) and one <c>images/&lt;name&gt;.png</c> per picture.
    /// </summary>
    /// <param name="json">The JSON document.</param>
    /// <param name="images">Image bytes keyed by stored path.</param>
    /// <param name="baseName">The file name without extension, for the caller's file name; not stored inside the file.</param>
    /// <param name="isZip">True when the result is a ZIP and the file name should end in <c>.zip</c>.</param>
    /// <param name="jsonEntryName">The JSON entry's name inside a ZIP (a template export passes its own).</param>
    public static byte[] Write(string json, IReadOnlyDictionary<string, byte[]> images, string baseName, out bool isZip,
        string jsonEntryName = DefaultJsonEntryName)
    {
        _ = baseName;
        isZip = false;
        if (images.Count == 0) return Encoding.UTF8.GetBytes(json);

        var root = JsonNode.Parse(json) as JsonObject
                   ?? throw new ArgumentException("The export JSON must be an object.", nameof(json));
        var embedded = new JsonObject();
        foreach (var pair in images) embedded[pair.Key] = Convert.ToBase64String(pair.Value);
        root["images"] = embedded;
        var withImages = root.ToJsonString(Compact);
        if (Encoding.UTF8.GetByteCount(withImages) <= MaxJsonBytes) return Encoding.UTF8.GetBytes(withImages);

        isZip = true;
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            var entry = zip.CreateEntry(jsonEntryName, CompressionLevel.Fastest);
            using (var s = entry.Open())
            {
                var bytes = Encoding.UTF8.GetBytes(json);
                s.Write(bytes, 0, bytes.Length);
            }

            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var pair in images)
            {
                var name = FileNamePart(pair.Key);
                if (name.Length == 0 || !used.Add(name)) continue;
                var imageEntry = zip.CreateEntry("images/" + name, CompressionLevel.Fastest);
                using var s = imageEntry.Open();
                s.Write(pair.Value, 0, pair.Value.Length);
            }
        }

        return stream.ToArray();
    }

    /// <summary>The file name for an export: the base name plus <c>.&lt;kind&gt;.json</c>, or <c>.&lt;kind&gt;.zip</c> for a ZIP.</summary>
    /// <param name="baseName">The file name without extension.</param>
    /// <param name="extensionKind">For example <c>olympus-suite</c>.</param>
    /// <param name="isZip">Whether <see cref="Write"/> produced a ZIP.</param>
    public static string SuggestedFileName(string baseName, string extensionKind, bool isZip) =>
        baseName + "." + extensionKind + (isZip ? ".zip" : ".json");

    /// <summary>
    /// Opens a file written by <see cref="Write"/> (plain JSON or ZIP, told apart by the ZIP header) and returns its JSON without
    /// the <c>images</c> property plus the pictures keyed by stored path. A problem is reported in <see cref="ExportEnvelopeContent.Error"/>;
    /// nothing throws. Text that is not valid JSON is returned as is so the suite reader can report it.
    /// </summary>
    /// <param name="fileBytes">The file.</param>
    /// <param name="storedFolder">The stored folder a ZIP's <c>images/&lt;name&gt;.png</c> entries map to (without a trailing slash).</param>
    /// <param name="jsonEntryName">The JSON entry's name inside a ZIP.</param>
    public static ExportEnvelopeContent Read(byte[] fileBytes, string storedFolder = DefaultStoredFolder,
        string jsonEntryName = DefaultJsonEntryName)
    {
        try
        {
            if (fileBytes.Length >= 2 && fileBytes[0] == (byte)'P' && fileBytes[1] == (byte)'K')
                return ReadZip(fileBytes, storedFolder, jsonEntryName);
            return ReadJson(Decode(fileBytes));
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or JsonException or ArgumentException or NotSupportedException or InvalidOperationException)
        {
            return Fail("The file could not be read: " + ex.Message);
        }
    }

    private static ExportEnvelopeContent Fail(string message) =>
        new(string.Empty, new Dictionary<string, byte[]>(), message);

    private static string Decode(byte[] bytes)
    {
        var start = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
        return Encoding.UTF8.GetString(bytes, start, bytes.Length - start);
    }

    private static string FileNamePart(string path)
    {
        var i = path.LastIndexOfAny(new[] { '/', '\\' });
        return i < 0 ? path : path[(i + 1)..];
    }

    /// <summary>Takes the <c>images</c> property out of a JSON object text; returns the remaining text and the decoded pictures.</summary>
    private static ExportEnvelopeContent ReadJson(string text)
    {
        var none = new Dictionary<string, byte[]>();
        JsonNode? root;
        try { root = JsonNode.Parse(text); }
        catch (JsonException) { return new ExportEnvelopeContent(text, none); }

        if (root is not JsonObject top || !top.ContainsKey("images")) return new ExportEnvelopeContent(text, none);
        var images = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        if (top["images"] is not JsonObject embedded)
            return Fail("images: must be an object of stored path to base64 text.");
        foreach (var pair in embedded)
        {
            if (pair.Value is not JsonValue v || !v.TryGetValue<string>(out var base64))
                return Fail($"images: the picture '{pair.Key}' must be base64 text.");
            try { images[pair.Key] = Convert.FromBase64String(base64); }
            catch (FormatException) { return Fail($"images: the picture '{pair.Key}' is not valid base64."); }
        }

        top.Remove("images");
        return new ExportEnvelopeContent(top.ToJsonString(Compact), images);
    }

    private static ExportEnvelopeContent ReadZip(byte[] fileBytes, string storedFolder, string jsonEntryName)
    {
        using var stream = new MemoryStream(fileBytes, writable: false);
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
        string? json = null;
        var images = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        long total = 0;
        var folder = storedFolder.TrimEnd('/');
        foreach (var entry in zip.Entries)
        {
            var name = entry.FullName.Replace('\\', '/');
            var isJson = string.Equals(name, jsonEntryName, StringComparison.OrdinalIgnoreCase);
            var isImage = name.StartsWith("images/", StringComparison.OrdinalIgnoreCase)
                          && name.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
                          && FileNamePart(name).Length > 0;
            if (!isJson && !isImage) continue;
            var tooBig = $"The entry '{entry.FullName}' is larger than {MaxEntryBytes / (1024 * 1024)} MB once unpacked; the file was refused.";
            if (entry.Length > MaxEntryBytes) return Fail(tooBig);
            total += entry.Length;
            if (total > MaxTotalBytes)
                return Fail($"The file is larger than {MaxTotalBytes / (1024 * 1024)} MB once unpacked; it was refused.");

            var bytes = ReadBounded(entry);
            if (bytes is null) return Fail(tooBig);
            // The header's size can understate the real one, so the total is rechecked on the bytes actually read.
            total += bytes.Length - entry.Length;
            if (total > MaxTotalBytes)
                return Fail($"The file is larger than {MaxTotalBytes / (1024 * 1024)} MB once unpacked; it was refused.");
            if (isJson) json = Decode(bytes);
            else images[folder + "/" + FileNamePart(name)] = bytes;
        }

        if (json is null) return Fail($"The ZIP does not contain {jsonEntryName}.");

        var content = ReadJson(json);
        if (content.Error is not null) return content;
        foreach (var pair in content.Images) images.TryAdd(pair.Key, pair.Value);
        return new ExportEnvelopeContent(content.Json, images);
    }

    /// <summary>Unpacks one entry; null when it turns out larger than <see cref="MaxEntryBytes"/> whatever its header says.</summary>
    private static byte[]? ReadBounded(ZipArchiveEntry entry)
    {
        using var s = entry.Open();
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int n;
        while ((n = s.Read(chunk, 0, chunk.Length)) > 0)
        {
            buffer.Write(chunk, 0, n);
            if (buffer.Length > MaxEntryBytes) return null;
        }

        return buffer.ToArray();
    }
}
