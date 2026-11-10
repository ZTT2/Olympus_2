using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Olympus_2.Data;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.Models.Reporting;

/// <summary>One problem found in a template file: where it is (a JSON path such as <c>layout.body[2].type</c>) and what is wrong.</summary>
/// <param name="Path">The JSON path of the problem, or <c>file</c> when the file as a whole could not be opened.</param>
/// <param name="Message">A readable message.</param>
public sealed record TemplateFileIssue(string Path, string Message);

/// <summary>What a template file holds once read strictly: the template and template version details, the layout and its pictures, or the problems that refused it.</summary>
public sealed class TemplateFileRead
{
    /// <summary>True when the file was read in full and nothing in it is refused.</summary>
    public bool Ok => Errors.Count == 0 && Layout is not null;

    /// <summary>Why the file was refused; empty when it was read.</summary>
    public IReadOnlyList<TemplateFileIssue> Errors { get; init; } = Array.Empty<TemplateFileIssue>();

    /// <summary>The test report template's name.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>The scope, "Any" or a canonical modality.</summary>
    public string Scope { get; init; } = "Any";

    /// <summary>What the template is for, or null.</summary>
    public string? Description { get; init; }

    /// <summary>The file's layout schema version.</summary>
    public int SchemaVersion { get; init; }

    /// <summary>The template version number the file was exported from, or null for a draft.</summary>
    public int? VersionNumber { get; init; }

    /// <summary>The content hash the file states for its layout (already checked against the layout), or null.</summary>
    public string? ContentHash { get; init; }

    /// <summary>The change note of the exported template version, or null.</summary>
    public string? ChangeNote { get; init; }

    /// <summary>The layout; null when the file was refused. Its image paths still name the exporting computer's files until <see cref="TemplateExchange.PrepareImages"/> stores the pictures.</summary>
    public ReportLayout? Layout { get; init; }

    /// <summary>The pictures the file carries, by stored path; empty when it has none.</summary>
    public IReadOnlyDictionary<string, byte[]> Images { get; init; } = new Dictionary<string, byte[]>();

    internal static TemplateFileRead Refused(string path, string message) =>
        new() { Errors = new[] { new TemplateFileIssue(path, message) } };
}

/// <summary>
/// The file form of a test report template version (<c>*.olympus-template.json</c>, or <c>.zip</c> over 20 MB): the template's name and
/// scope, the version's details, the layout and its pictures, wrapped by <see cref="ExportEnvelope"/>. Reading is strict: an unknown
/// property, a block type this build does not know, a newer schema or a content hash that does not match the layout refuses the whole
/// file with the JSON path, so nothing half-imported is ever stored. Pure data handling: no Avalonia, no database, no file access.
/// </summary>
public static class TemplateExchange
{
    /// <summary>The <c>format</c> value of a template file.</summary>
    public const string FileFormat = "olympus-report-template";

    /// <summary>The kind in a template file name: <c>Clinic.olympus-template.json</c>.</summary>
    public const string ExtensionKind = "olympus-template";

    /// <summary>The name of the JSON entry inside a ZIP template file.</summary>
    public const string JsonEntryName = "template.json";

    /// <summary>The stored folder of template pictures, as the key prefix of the images map.</summary>
    public const string ImageFolder = "ReportTemplates/images";

    private static readonly JsonSerializerOptions Indented = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    // ---------------------------------------------------------------- pictures in a layout

    /// <summary>One place in a layout that names a template picture: the block that holds it, its property and its stored path.</summary>
    private sealed record ImageSlot(ReportBlock Block, string Property, string Path);

    private static IEnumerable<ImageSlot> Slots(ReportLayout layout) =>
        Enumerate(layout.Header).Concat(Enumerate(layout.Body)).Concat(Enumerate(layout.Footer))
            .SelectMany(block => (BlockCatalogue.Find(block.Type)?.Properties ?? Array.Empty<PropertyDescription>())
                .Where(p => p.Kind == PropertyKind.ImagePath)
                .Select(p => (Property: p.Name, Path: block.Props[p.Name] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null))
                .Where(x => !string.IsNullOrWhiteSpace(x.Path))
                .Select(x => new ImageSlot(block, x.Property, x.Path!)));

    private static IEnumerable<ReportBlock> Enumerate(IEnumerable<ReportBlock> blocks)
    {
        foreach (var block in blocks)
        {
            yield return block;
            foreach (var column in block.Children ?? new List<List<ReportBlock>>())
                foreach (var child in Enumerate(column)) yield return child;
        }
    }

    /// <summary>Every template picture stored path a layout names (header, body and footer, columns included), compared exactly.</summary>
    public static IReadOnlySet<string> ImagesOf(ReportLayout layout) =>
        new HashSet<string>(Slots(layout).Select(s => s.Path), StringComparer.Ordinal);

    /// <summary>
    /// Stores the pictures of an imported layout. Each distinct picture path a block names, in layout order, has the file's bytes handed to
    /// <paramref name="store"/> (which writes them through the content image store and returns the stored path computed from them, or null
    /// when they are not an image); every block that named the old path is pointed at the returned path. A picture the file does not carry is
    /// cleared from its blocks and listed as a warning. The layout is changed in place.
    /// </summary>
    /// <param name="layout">The imported layout.</param>
    /// <param name="imagesInFile">Picture bytes from the file, keyed by stored path.</param>
    /// <param name="store">Stores PNG bytes and returns the stored path, or null when they are not an image.</param>
    public static ImageImportResult PrepareImages(ReportLayout layout, IReadOnlyDictionary<string, byte[]> imagesInFile, Func<byte[], string?> store)
    {
        var slots = Slots(layout).ToList();
        var stored = new Dictionary<string, string?>(StringComparer.Ordinal);
        var errors = new List<string>();
        foreach (var path in slots.Select(s => s.Path).Distinct(StringComparer.Ordinal))
        {
            if (!imagesInFile.TryGetValue(path, out var bytes)) continue;
            var computed = store(bytes);
            stored[path] = computed;
            if (computed is null) errors.Add($"The picture '{path}' could not be read as an image.");
        }

        var warnings = new List<string>();
        foreach (var slot in slots)
        {
            if (!imagesInFile.ContainsKey(slot.Path))
            {
                slot.Block.Props.Remove(slot.Property);
                warnings.Add($"Block {slot.Block.Id}: the picture '{slot.Path}' is not in the file; the block was imported without it.");
            }
            else if (stored[slot.Path] is { } computed)
            {
                slot.Block.Props[slot.Property] = computed;
            }
        }

        return new ImageImportResult(warnings, errors);
    }

    // ---------------------------------------------------------------- writing

    /// <summary>The file name for an export: <c>Name.olympus-template.json</c>, or <c>.zip</c> when the file is a ZIP.</summary>
    public static string SuggestedFileName(string baseName, bool isZip) => ExportEnvelope.SuggestedFileName(baseName, ExtensionKind, isZip);

    /// <summary>
    /// The export file for one template version: format, schema version, template name and scope, the version's details, the layout and
    /// the pictures its blocks name (embedded, or a ZIP when over <see cref="ExportEnvelope.MaxJsonBytes"/>). A picture
    /// <paramref name="readImage"/> cannot supply (returns null) is left out and listed in <paramref name="missingImages"/>; the block
    /// keeps naming it. Throws <see cref="TemplateLifecycleException"/> when the stored layout cannot be read.
    /// </summary>
    /// <param name="template">The template.</param>
    /// <param name="version">The template version to export.</param>
    /// <param name="exportedBy">The user name written into the file.</param>
    /// <param name="readImage">Reads a stored picture's bytes; null when it is missing.</param>
    /// <param name="isZip">True when the result is a ZIP.</param>
    /// <param name="missingImages">The stored paths that could not be read.</param>
    public static byte[] Export(ReportTemplate template, ReportTemplateVersion version, string exportedBy, Func<string, byte[]?> readImage,
        out bool isZip, out IReadOnlyList<string> missingImages)
    {
        var layout = LayoutJson.Read(version.Layout).Layout
                     ?? throw new TemplateLifecycleException("The layout of this template version could not be read, so it cannot be exported.");

        var templateNode = new JsonObject { ["name"] = template.Name, ["scope"] = template.Scope };
        if (!string.IsNullOrEmpty(template.Description)) templateNode["description"] = template.Description;

        var versionNode = new JsonObject();
        if (version.VersionNumber is { } number) versionNode["number"] = number;
        versionNode["state"] = version.State;
        if (version.PublishedDate is { } published) versionNode["publishedDate"] = Iso(published);
        if (!string.IsNullOrEmpty(version.ChangeNote)) versionNode["changeNote"] = version.ChangeNote;
        // The hash is of the layout as exported, so a hand edit of the layout is caught on import.
        versionNode["contentHash"] = LayoutJson.ComputeHash(LayoutJson.Canonical(layout));

        var root = new JsonObject
        {
            ["format"] = FileFormat,
            ["schemaVersion"] = LayoutJson.SchemaVersion,
            ["exportedAt"] = Iso(DateTime.UtcNow),
            ["exportedBy"] = exportedBy,
            ["app"] = "Olympus " + (typeof(TemplateExchange).Assembly.GetName().Version?.ToString(3) ?? "2"),
            ["template"] = templateNode,
            ["version"] = versionNode,
            ["layout"] = JsonNode.Parse(LayoutJson.Write(layout))
        };

        var found = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        var missing = new List<string>();
        foreach (var path in ImagesOf(layout))
        {
            var bytes = readImage(path);
            if (bytes is null) missing.Add(path);
            else found[path] = bytes;
        }

        missingImages = missing;
        return ExportEnvelope.Write(root.ToJsonString(Indented), found, template.Name, out isZip, JsonEntryName);
    }

    private static string Iso(DateTime value) =>
        (value.Kind == DateTimeKind.Local ? value.ToUniversalTime() : value).ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);

    // ---------------------------------------------------------------- reading

    private static readonly string[] TopKeys = { "format", "schemaVersion", "exportedAt", "exportedBy", "app", "template", "version", "layout" };
    private static readonly string[] TemplateKeys = { "name", "scope", "description" };
    private static readonly string[] VersionKeys = { "number", "state", "publishedDate", "changeNote", "contentHash" };

    /// <summary>
    /// Opens a template file (plain JSON with embedded pictures, or a ZIP) and reads it strictly. Never throws: every problem comes back
    /// as an issue with the JSON path, and a refused file has no layout, so nothing of it can be imported.
    /// </summary>
    /// <param name="fileBytes">The file.</param>
    public static TemplateFileRead Read(byte[] fileBytes)
    {
        try
        {
            return ReadCore(fileBytes);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            return TemplateFileRead.Refused("file", "The file could not be read: " + e.Message);
        }
    }

    private static TemplateFileRead ReadCore(byte[] fileBytes)
    {
        var envelope = ExportEnvelope.Read(fileBytes, ImageFolder, JsonEntryName);
        if (envelope.Error is not null) return TemplateFileRead.Refused("file", envelope.Error);

        JsonNode? parsed;
        try { parsed = JsonNode.Parse(envelope.Json); }
        catch (JsonException e) { return TemplateFileRead.Refused(string.IsNullOrEmpty(e.Path) ? "$" : e.Path!, "The file is not valid JSON: " + e.Message); }
        if (parsed is not JsonObject top) return TemplateFileRead.Refused("$", "The file must hold one JSON object.");

        var errors = new List<TemplateFileIssue>();
        Unknown(top, "", TopKeys, errors);

        var format = Text(top, "", "format", errors, required: true);
        if (format is not null && format != FileFormat)
            errors.Add(new TemplateFileIssue("format", $"Expected \"{FileFormat}\"; this is not a test report template file."));

        var schema = 0;
        if (top["schemaVersion"] is not { } sv || !IsNumber(sv))
            errors.Add(new TemplateFileIssue("schemaVersion", "A whole schema version number is required."));
        else if ((schema = (int)Math.Floor(sv.GetValue<double>())) > LayoutJson.SchemaVersion)
            errors.Add(new TemplateFileIssue("schemaVersion", LayoutJson.NewerSchemaMessage));
        else if (schema < 1)
            errors.Add(new TemplateFileIssue("schemaVersion", "The schema version must be 1 or more."));

        string name = string.Empty, scope = "Any";
        string? description = null;
        if (top["template"] is JsonObject t)
        {
            Unknown(t, "template", TemplateKeys, errors);
            name = (Text(t, "template", "name", errors, required: true) ?? string.Empty).Trim();
            description = Text(t, "template", "description", errors, required: false);
            if (Text(t, "template", "scope", errors, required: true) is { } rawScope)
            {
                var canonical = string.Equals(rawScope.Trim(), "Any", StringComparison.OrdinalIgnoreCase) ? "Any" : Modalities.Normalize(rawScope);
                if (canonical is not null && (canonical == "Any" || Array.IndexOf(Modalities.All, canonical) >= 0)) scope = canonical;
                else errors.Add(new TemplateFileIssue("template.scope", $"'{rawScope}' is neither \"Any\" nor a known modality."));
            }
            if (name.Length == 0 && !errors.Any(e => e.Path == "template.name"))
                errors.Add(new TemplateFileIssue("template.name", "The template needs a name."));
        }
        else
        {
            errors.Add(new TemplateFileIssue("template", "The template's name and scope are required."));
        }

        int? number = null;
        string? changeNote = null, hash = null;
        if (top["version"] is JsonObject v)
        {
            Unknown(v, "version", VersionKeys, errors);
            if (v["number"] is { } n)
            {
                if (IsNumber(n) && n.GetValue<double>() == Math.Floor(n.GetValue<double>())) number = (int)n.GetValue<double>();
                else errors.Add(new TemplateFileIssue("version.number", "The version number must be a whole number."));
            }
            Text(v, "version", "state", errors, required: false);
            Text(v, "version", "publishedDate", errors, required: false);
            changeNote = Text(v, "version", "changeNote", errors, required: false);
            // Required: it is what shows that the layout was not edited after export (spec 6 and the review focus on hand-edited files).
            hash = Text(v, "version", "contentHash", errors, required: true);
        }
        else
        {
            errors.Add(new TemplateFileIssue("version", "The version details (with the content hash) are required and must be an object."));
        }

        ReportLayout? layout = null;
        if (top["layout"] is JsonObject layoutNode)
        {
            var read = LayoutJson.Read(layoutNode.ToJsonString());
            if (read.Layout is null)
            {
                foreach (var e in read.Errors)
                    errors.Add(new TemplateFileIssue(e.Path is "$" ? "layout" : "layout." + e.Path, e.Message + " (" + e.Code + ")"));
            }
            else
            {
                layout = read.Layout;
                if (hash is not null && !string.Equals(hash, LayoutJson.ComputeHash(LayoutJson.Canonical(layout)), StringComparison.OrdinalIgnoreCase))
                    errors.Add(new TemplateFileIssue("version.contentHash",
                        "The layout does not match the content hash in the file; it was changed after it was exported."));
            }
        }
        else
        {
            errors.Add(new TemplateFileIssue("layout", "The layout is required and must be an object."));
        }

        if (errors.Count > 0) return new TemplateFileRead { Errors = errors };
        return new TemplateFileRead
        {
            Name = name, Scope = scope, Description = string.IsNullOrWhiteSpace(description) ? null : description, SchemaVersion = schema,
            VersionNumber = number, ContentHash = hash, ChangeNote = changeNote, Layout = layout, Images = envelope.Images
        };
    }

    private static bool IsNumber(JsonNode? node) => node is JsonValue v && v.GetValueKind() == JsonValueKind.Number;

    private static void Unknown(JsonObject o, string path, string[] allowed, List<TemplateFileIssue> errors)
    {
        foreach (var key in o.Select(p => p.Key))
            if (!allowed.Contains(key, StringComparer.Ordinal))
                errors.Add(new TemplateFileIssue(path.Length == 0 ? key : path + "." + key, $"Unknown property '{key}'."));
    }

    private static string? Text(JsonObject o, string path, string key, List<TemplateFileIssue> errors, bool required)
    {
        var full = path.Length == 0 ? key : path + "." + key;
        if (!o.TryGetPropertyValue(key, out var node) || node is null)
        {
            if (required) errors.Add(new TemplateFileIssue(full, $"'{key}' is required."));
            return null;
        }

        if (node is JsonValue v && v.GetValueKind() == JsonValueKind.String) return v.GetValue<string>();
        errors.Add(new TemplateFileIssue(full, $"'{key}' must be text."));
        return null;
    }
}
