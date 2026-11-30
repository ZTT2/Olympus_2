using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Olympus_2.Data;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Reporting;

namespace Olympus_2.Models.Testing.Suites;

/// <summary>One modality of a release bundle: the suite version and (unless it is Standard) the template version, each by file and content hash.</summary>
/// <param name="Modality">The canonical modality.</param>
/// <param name="SuiteFile">The bundle entry holding the suite file, for example <c>suites/CT.olympus-suite.json</c>.</param>
/// <param name="SuiteHash">The content hash of the suite version.</param>
/// <param name="TemplateFile">The bundle entry holding the template file; null when the release item uses Standard version 1.</param>
/// <param name="TemplateName">The test report template's name; null when the item uses Standard version 1.</param>
/// <param name="TemplateHash">The content hash of the template version; null when the item uses Standard version 1.</param>
/// <param name="MakeTemplates">The item's make templates (none in a schema 1 bundle).</param>
public sealed record BundleItem(string Modality, string SuiteFile, string SuiteHash, string? TemplateFile, string? TemplateName, string? TemplateHash,
    IReadOnlyList<BundleMakeTemplate>? MakeTemplates = null)
{
    /// <summary>The item's make templates; empty when it has none.</summary>
    public IReadOnlyList<BundleMakeTemplate> MakeTemplateList => MakeTemplates ?? Array.Empty<BundleMakeTemplate>();
}

/// <summary>One make template of a bundle item: the make and the template version for its units, by file and content hash.</summary>
/// <param name="Make">The make as the release names it (matched by brand).</param>
/// <param name="File">The bundle entry holding the template file.</param>
/// <param name="Name">The test report template's name, or null.</param>
/// <param name="Hash">The content hash of the template version.</param>
public sealed record BundleMakeTemplate(string Make, string File, string? Name, string Hash);

/// <summary>Where one make template of a bundle item stands in this database.</summary>
/// <param name="Make">The make.</param>
/// <param name="State">The template version's state.</param>
/// <param name="TemplateVersionId">The published template version with the bundle's hash; null when not published.</param>
public sealed record BundleMakeTemplateStatus(string Make, BundleSideState State, int? TemplateVersionId);

/// <summary>A release bundle opened and checked: the release's name and notes, its items and the files it carries, or the problems that refused it.</summary>
public sealed class ReleaseBundleRead
{
    /// <summary>True when the bundle was read in full.</summary>
    public bool Ok => Errors.Count == 0;

    /// <summary>Why the bundle was refused, one line each with the JSON path; empty when it was read.</summary>
    public IReadOnlyList<string> Errors { get; init; } = Array.Empty<string>();

    /// <summary>The release's name.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>The release notes, or null.</summary>
    public string? Notes { get; init; }

    /// <summary>One entry per modality, in modality order.</summary>
    public IReadOnlyList<BundleItem> Items { get; init; } = Array.Empty<BundleItem>();

    /// <summary>The suite and template files, by entry name.</summary>
    public IReadOnlyDictionary<string, byte[]> Files { get; init; } = new Dictionary<string, byte[]>();
}

/// <summary>Where one side (suite version or template version) of a bundle item stands in this database.</summary>
public enum BundleSideState
{
    /// <summary>A published version with the bundle's content hash exists.</summary>
    Published,

    /// <summary>The file was imported as a draft that has the bundle's content; it still has to be published.</summary>
    DraftImported,

    /// <summary>Nothing with the bundle's content is here yet.</summary>
    Missing
}

/// <summary>Where one modality of a bundle stands: the state of its suite version and its template version, with a line for each.</summary>
/// <param name="Modality">The modality.</param>
/// <param name="Suite">The suite version's state.</param>
/// <param name="SuiteText">The line shown, for example "Version 3 is published" or "Imported as a draft: publish it".</param>
/// <param name="SuiteVersionId">The published suite version with the bundle's hash; null unless <paramref name="Suite"/> is Published.</param>
/// <param name="Template">The template version's state; Published when the item uses Standard.</param>
/// <param name="TemplateText">The line shown, "Standard (default)" when the item uses Standard version 1.</param>
/// <param name="TemplateVersionId">The published template version with the bundle's hash; null for Standard or when not published.</param>
/// <param name="MakeTemplates">Where each make template stands (its line is in <paramref name="TemplateText"/>).</param>
public sealed record BundleItemStatus(string Modality, BundleSideState Suite, string SuiteText, int? SuiteVersionId,
    BundleSideState Template, string TemplateText, int? TemplateVersionId, IReadOnlyList<BundleMakeTemplateStatus>? MakeTemplates = null)
{
    /// <summary>True when the suite, the default template and every make template have a published version with the bundle's content hash.</summary>
    public bool Ready => Suite == BundleSideState.Published && Template == BundleSideState.Published
                         && (MakeTemplates ?? Array.Empty<BundleMakeTemplateStatus>()).All(m => m.State == BundleSideState.Published);
}

/// <summary>What importing a release bundle did: one line for each suite and template file, and how many became drafts.</summary>
/// <param name="Lines">One line each, naming what was imported, found or refused.</param>
/// <param name="ImportedDrafts">How many suite and template versions were imported as drafts.</param>
public sealed record BundleImportResult(IReadOnlyList<string> Lines, int ImportedDrafts);

/// <summary>
/// Release bundles: <c>*.olympus-release.zip</c> holding <c>release.json</c> (the release's name and notes and, per modality, the content hashes
/// of its suite version, its template version and its make templates) and the suite and template files themselves. Import adds each as a <b>draft</b> and says what
/// still has to be published; Create Release From Bundle then makes a draft release once every item has a published version with the
/// bundle's content hash, so a release made on one computer is rebuilt on another from identical content, never from a copy that drifted.
/// A published release is never made or changed by an import.
/// </summary>
public static class ReleaseBundle
{
    /// <summary>The <c>format</c> value of <c>release.json</c>.</summary>
    public const string FormatName = "olympus-release-bundle";

    /// <summary>The kind in a bundle's file name: <c>Spring-2027.olympus-release.zip</c>.</summary>
    public const string ExtensionKind = "olympus-release";

    /// <summary>The bundle entry that describes the release.</summary>
    public const string JsonEntryName = "release.json";

    /// <summary>The newest schema version this build reads: 2 adds the items' <c>makeTemplates</c>. A bundle with no make template is written as 1, so an older Olympus still reads it.</summary>
    public const int SchemaVersion = 2;

    /// <summary>The line shown for a bundle item that uses Standard version 1 (no template file).</summary>
    public const string StandardTemplateText = "Standard (default)";

    /// <summary>The most a single bundle entry may hold once unpacked (64 MB); a larger one refuses the bundle.</summary>
    public const long MaxEntryBytes = 64L * 1024 * 1024;

    private static readonly JsonSerializerOptions Indented = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    /// <summary>The file name for a release bundle: the release's name (unsafe characters replaced) plus <c>.olympus-release.zip</c>.</summary>
    public static string SuggestedFileName(string releaseName) => Safe(releaseName) + "." + ExtensionKind + ".zip";

    private static string Safe(string name)
    {
        var text = string.Concat(name.Trim().Select(c => Array.IndexOf(Path.GetInvalidFileNameChars(), c) >= 0 || c == '/' || c == '\\' ? '-' : c)).Replace(' ', '-');
        return text.Length == 0 ? "release" : text;
    }

    // ---------------------------------------------------------------- export

    /// <summary>
    /// Builds the bundle of a release: <c>release.json</c> plus, per modality, the suite version's file and, unless the item uses Standard
    /// version 1, the template version's file. Every version must have a content hash (be published or retired). A picture missing from
    /// the Assets folder stops the export (<see cref="SuiteLifecycleException"/>): a bundle is matched by content hash, so a file that
    /// lost a picture could never be rebuilt into the same version.
    /// </summary>
    /// <param name="releaseId">The release to export, in any state.</param>
    public static byte[] Export(int releaseId)
    {
        var release = ReleaseManager.GetRelease(releaseId) ?? throw new SuiteLifecycleException("There is no such release.");
        var items = ReleaseManager.GetItems(releaseId);
        if (items.Count == 0) throw new SuiteLifecycleException("A release with no suite versions has nothing to export.");
        var files = new List<(string Name, byte[] Bytes)>();
        var templateFiles = new Dictionary<int, string>();
        var makeTemplatesWritten = false;
        var standardId = ReportTemplateManager.GetStandardVersion1()?.Id;
        var entries = new JsonArray();
        foreach (var item in items.OrderBy(i => i.Modality, StringComparer.Ordinal))
        {
            var version = SuiteManager.GetVersion(item.SuiteVersionId)
                          ?? throw new SuiteLifecycleException($"The {item.Modality} suite version of this release no longer exists.");
            if (string.IsNullOrEmpty(version.ContentHash))
                throw new SuiteLifecycleException($"The {item.Modality} suite version is a draft; only published suite versions can be exported in a bundle.");
            var suiteBytes = SuiteManager.ExportVersionFile(version.Id, out var suiteZip, out var suiteMissing);
            var suiteName = "suites/" + ExportEnvelope.SuggestedFileName(item.Modality, "olympus-suite", suiteZip);
            files.Add((suiteName, suiteBytes));
            // A bundle is matched by content hash, so a file that lost a picture could never be rebuilt into the same version.
            if (suiteMissing.Count > 0)
                throw new SuiteLifecycleException($"{suiteMissing.Count} {item.Modality} step picture(s) are missing from the Assets folder, so this release cannot be exported as a bundle.");

            var entry = new JsonObject
            {
                ["modality"] = item.Modality,
                ["suite"] = new JsonObject { ["file"] = suiteName, ["contentHash"] = version.ContentHash }
            };
            if (item.TemplateVersionID is { } templateVersionId && templateVersionId != standardId)
                entry["template"] = TemplateEntry(item.Modality, templateVersionId, files, templateFiles);
            if (item.MakeTemplates.Count > 0)
            {
                var makes = new JsonArray();
                foreach (var makeTemplate in item.MakeTemplates.OrderBy(m => m.Make, StringComparer.OrdinalIgnoreCase))
                {
                    var makeEntry = new JsonObject { ["make"] = makeTemplate.Make };
                    foreach (var (key, value) in TemplateEntry($"{item.Modality} {makeTemplate.Make}", makeTemplate.TemplateVersionID, files, templateFiles))
                        makeEntry[key] = value?.DeepClone();
                    makes.Add(makeEntry);
                }

                entry["makeTemplates"] = makes;
                makeTemplatesWritten = true;
            }

            entries.Add(entry);
        }

        var releaseNode = new JsonObject { ["name"] = release.Name };
        if (!string.IsNullOrEmpty(release.Notes)) releaseNode["notes"] = release.Notes;
        var root = new JsonObject
        {
            ["format"] = FormatName,
            ["schemaVersion"] = makeTemplatesWritten ? SchemaVersion : 1,
            ["exportedAt"] = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
            ["exportedBy"] = AuditTrail.CurrentUserName,
            ["app"] = "Olympus " + (typeof(ReleaseBundle).Assembly.GetName().Version?.ToString(3) ?? "2"),
            ["release"] = releaseNode,
            ["items"] = entries
        };

        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            Add(zip, JsonEntryName, Encoding.UTF8.GetBytes(root.ToJsonString(Indented)));
            foreach (var (name, bytes) in files) Add(zip, name, bytes);
        }

        return stream.ToArray();
    }

    /// <summary>
    /// The <c>{file, name, contentHash}</c> object of one template version of the release, adding its file to <paramref name="files"/> once
    /// (a template version used twice is written once).
    /// </summary>
    private static JsonObject TemplateEntry(string what, int templateVersionId, List<(string Name, byte[] Bytes)> files, Dictionary<int, string> templateFiles)
    {
        var templateVersion = ReportTemplateManager.GetVersion(templateVersionId)
                              ?? throw new SuiteLifecycleException($"The {what} template version of this release no longer exists.");
        var template = ReportTemplateManager.GetTemplate(templateVersion.TemplateId)
                       ?? throw new SuiteLifecycleException($"The {what} test report template of this release no longer exists.");
        if (string.IsNullOrEmpty(templateVersion.ContentHash))
            throw new SuiteLifecycleException($"The {what} template version is a draft; only published template versions can be exported in a bundle.");
        if (!templateFiles.TryGetValue(templateVersionId, out var templateName))
        {
            var bytes = ReportTemplateManager.ExportVersionFile(templateVersionId, out var templateZip, out var templateMissing);
            var baseName = Safe(template.Name + "-v" + (templateVersion.VersionNumber?.ToString(CultureInfo.InvariantCulture) ?? "0"));
            templateName = "templates/" + TemplateExchange.SuggestedFileName(baseName, templateZip);
            templateFiles[templateVersionId] = templateName;
            files.Add((templateName, bytes));
            if (templateMissing.Count > 0)
                throw new SuiteLifecycleException($"{templateMissing.Count} picture(s) of the template {template.Name} are missing from the Assets folder, so this release cannot be exported as a bundle.");
        }

        return new JsonObject { ["file"] = templateName, ["name"] = template.Name, ["contentHash"] = templateVersion.ContentHash };
    }

    private static void Add(ZipArchive zip, string name, byte[] bytes)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Fastest);
        using var s = entry.Open();
        s.Write(bytes, 0, bytes.Length);
    }

    // ---------------------------------------------------------------- reading

    private static readonly string[] TopKeys = { "format", "schemaVersion", "exportedAt", "exportedBy", "app", "release", "items" };

    /// <summary>
    /// Opens a bundle and reads <c>release.json</c> strictly: an unknown property, a wrong format or newer schema, a missing file, a
    /// malformed content hash or the same modality twice refuses the bundle with the JSON path. Never throws.
    /// </summary>
    /// <param name="bundleBytes">The <c>.olympus-release.zip</c> file.</param>
    public static ReleaseBundleRead Read(byte[] bundleBytes)
    {
        try
        {
            return ReadCore(bundleBytes);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            return Refuse("file: The bundle could not be read: " + e.Message);
        }
    }

    private static ReleaseBundleRead ReadCore(byte[] bundleBytes)
    {
        if (bundleBytes.Length < 2 || bundleBytes[0] != (byte)'P' || bundleBytes[1] != (byte)'K')
            return Refuse("file: This is not a release bundle (a .olympus-release.zip file).");
        var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var stream = new MemoryStream(bundleBytes, writable: false);
            using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
            long total = 0;
            foreach (var entry in zip.Entries)
            {
                if (entry.Length == 0 && entry.FullName.EndsWith('/')) continue;
                var bytes = ReadBounded(entry);
                if (bytes is null) return Refuse($"file: The entry '{entry.FullName}' is larger than {MaxEntryBytes / (1024 * 1024)} MB once unpacked; the bundle was refused.");
                total += bytes.Length;
                if (total > ExportEnvelope.MaxTotalBytes)
                    return Refuse($"file: The bundle is larger than {ExportEnvelope.MaxTotalBytes / (1024 * 1024)} MB once unpacked; it was refused.");
                files[entry.FullName.Replace('\\', '/')] = bytes;
            }
        }
        catch (Exception e) when (e is InvalidDataException or IOException or NotSupportedException or ArgumentException)
        {
            return Refuse("file: The bundle could not be opened: " + e.Message);
        }

        if (!files.TryGetValue(JsonEntryName, out var jsonBytes)) return Refuse($"file: The bundle does not contain {JsonEntryName}.");
        JsonNode? parsed;
        try { parsed = JsonNode.Parse(Encoding.UTF8.GetString(jsonBytes)); }
        catch (JsonException e) { return Refuse($"{(string.IsNullOrEmpty(e.Path) ? "$" : e.Path)}: {JsonEntryName} is not valid JSON: {e.Message}"); }
        if (parsed is not JsonObject top) return Refuse($"$: {JsonEntryName} must hold one JSON object.");

        var errors = new List<string>();
        foreach (var key in top.Select(p => p.Key).Where(k => !TopKeys.Contains(k, StringComparer.Ordinal)))
            errors.Add($"{key}: Unknown property '{key}'.");
        if (Text(top, "format", errors) is { } format && format != FormatName)
            errors.Add($"format: Expected \"{FormatName}\"; this is not a release bundle.");
        if (top["schemaVersion"] is not JsonValue sv || sv.GetValueKind() != JsonValueKind.Number)
            errors.Add("schemaVersion: A whole schema version number is required.");
        else if (sv.GetValue<double>() > SchemaVersion)
            errors.Add("schemaVersion: This release bundle was made by a newer Olympus and cannot be read by this version.");

        var name = string.Empty;
        string? notes = null;
        if (top["release"] is JsonObject r)
        {
            foreach (var key in r.Select(p => p.Key).Where(k => k != "name" && k != "notes")) errors.Add($"release.{key}: Unknown property '{key}'.");
            name = (Text(r, "release.name", errors, r["name"]) ?? string.Empty).Trim();
            if (name.Length == 0 && !errors.Any(e => e.StartsWith("release.name:", StringComparison.Ordinal))) errors.Add("release.name: The release needs a name.");
            notes = r["notes"] is null ? null : Text(r, "release.notes", errors, r["notes"]);
        }
        else
        {
            errors.Add("release: The release's name is required.");
        }

        var items = new List<BundleItem>();
        if (top["items"] is JsonArray array && array.Count > 0)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < array.Count; i++)
            {
                var path = $"items[{i}]";
                if (array[i] is not JsonObject o) { errors.Add($"{path}: Each item must be an object."); continue; }
                foreach (var key in o.Select(p => p.Key).Where(k => k is not ("modality" or "suite" or "template" or "makeTemplates"))) errors.Add($"{path}.{key}: Unknown property '{key}'.");
                var modality = Modalities.Normalize(Text(o, path + ".modality", errors, o["modality"]));
                if (modality is null || Array.IndexOf(Modalities.All, modality) < 0) { errors.Add($"{path}.modality: Not a known modality."); continue; }
                if (!seen.Add(modality)) errors.Add($"{path}.modality: {modality} appears twice; a release has one suite version per modality.");

                var (suiteFile, suiteHash) = FileAndHash(o["suite"], path + ".suite", files, errors, false, out _);
                var (templateFile, templateHash) = FileAndHash(o["template"], path + ".template", files, errors, true, out var templateName);
                var makeTemplates = MakeTemplates(o["makeTemplates"], path + ".makeTemplates", files, errors);
                if (suiteFile is not null && suiteHash is not null)
                    items.Add(new BundleItem(modality, suiteFile, suiteHash, templateFile, templateName, templateHash, makeTemplates));
            }
        }
        else
        {
            errors.Add("items: A bundle needs at least one item.");
        }

        if (errors.Count > 0) return new ReleaseBundleRead { Errors = errors };
        return new ReleaseBundleRead
        {
            Name = name, Notes = string.IsNullOrWhiteSpace(notes) ? null : notes,
            Items = items.OrderBy(i => i.Modality, StringComparer.Ordinal).ToList(), Files = files
        };
    }

    private static ReleaseBundleRead Refuse(string error) => new() { Errors = new[] { error } };

    /// <summary>Reads an item's <c>makeTemplates</c> array (absent: none): each a make (once per brand) and a template's file and content hash.</summary>
    private static List<BundleMakeTemplate> MakeTemplates(JsonNode? node, string path, Dictionary<string, byte[]> files, List<string> errors)
    {
        var list = new List<BundleMakeTemplate>();
        if (node is null) return list;
        if (node is not JsonArray array) { errors.Add($"{path}: Must be a list."); return list; }
        var brands = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < array.Count; i++)
        {
            var at = $"{path}[{i}]";
            if (array[i] is not JsonObject o) { errors.Add($"{at}: Each make template must be an object."); continue; }
            var make = Text(o, at + ".make", errors, o["make"])?.Trim();
            if (make is { Length: 0 }) { errors.Add($"{at}.make: The make is required."); make = null; }
            if (make is not null && !brands.Add(MakeNames.Brand(make))) errors.Add($"{at}.make: {make} appears twice; an item has one template per make.");
            var template = new JsonObject();
            foreach (var (key, value) in o.Where(p => p.Key != "make")) template[key] = value?.DeepClone();
            var (file, hash) = FileAndHash(template, at, files, errors, true, out var name);
            if (make is not null && file is not null && hash is not null) list.Add(new BundleMakeTemplate(make, file, name, hash));
        }

        return list;
    }

    private static byte[]? ReadBounded(ZipArchiveEntry entry)
    {
        if (entry.Length > MaxEntryBytes) return null;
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

    private static string? Text(JsonObject o, string path, List<string> errors, JsonNode? node = null)
    {
        var key = path.Contains('.') ? path[(path.LastIndexOf('.') + 1)..] : path;
        node ??= o[key];
        if (node is null) { errors.Add($"{path}: '{key}' is required."); return null; }
        if (node is JsonValue v && v.GetValueKind() == JsonValueKind.String) return v.GetValue<string>();
        errors.Add($"{path}: '{key}' must be text.");
        return null;
    }

    /// <summary>Reads a {file, contentHash[, name]} object; null is fine for an optional one (Standard). Checks the file is in the bundle and the hash is 64 hex digits.</summary>
    private static (string? File, string? Hash) FileAndHash(JsonNode? node, string path, Dictionary<string, byte[]> files, List<string> errors,
        bool optional, out string? name)
    {
        name = null;
        if (node is null)
        {
            if (!optional) errors.Add($"{path}: The suite version's file and content hash are required.");
            return (null, null);
        }

        if (node is not JsonObject o) { errors.Add($"{path}: Must be an object."); return (null, null); }
        foreach (var key in o.Select(p => p.Key).Where(k => !(k is "file" or "contentHash" || (optional && k == "name"))))
            errors.Add($"{path}.{key}: Unknown property '{key}'.");
        var file = Text(o, path + ".file", errors, o["file"])?.Replace('\\', '/');
        var hash = Text(o, path + ".contentHash", errors, o["contentHash"])?.Trim().ToLowerInvariant();
        if (optional && o["name"] is not null) name = Text(o, path + ".name", errors, o["name"]);
        if (file is not null && !files.ContainsKey(file)) { errors.Add($"{path}.file: The bundle does not contain '{file}'."); file = null; }
        if (hash is not null && (hash.Length != 64 || !hash.All(Uri.IsHexDigit))) { errors.Add($"{path}.contentHash: Must be 64 hexadecimal digits."); hash = null; }
        return (file, hash);
    }

    // ---------------------------------------------------------------- import

    /// <summary>
    /// Imports each suite and template file of the bundle as a draft (administrators only; each import is audited by its manager). A version
    /// that is already here as a published version with the bundle's hash, or as a draft with that content, is left alone; a suite or
    /// template that already has a draft with other content is not replaced: its line says to publish or delete that draft and import again.
    /// A file whose content hash is not the one <c>release.json</c> states, or that cannot be read, is refused with its problems. Nothing
    /// is published and no release is made.
    /// </summary>
    /// <param name="bundle">A bundle that was read successfully.</param>
    public static BundleImportResult Import(ReleaseBundleRead bundle)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can import a release bundle.");
        if (!bundle.Ok) throw new SuiteLifecycleException("The bundle could not be read, so it cannot be imported.");
        var lines = new List<string>();
        var imported = 0;
        var source = "Imported from release bundle " + bundle.Name;
        var doneTemplates = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in bundle.Items)
        {
            // One item that cannot be imported (a template of the same name but another scope, a busy database) is reported on its own
            // line and the others still go ahead, so the list shown afterwards is always complete.
            imported += Guarded(item.Modality + " suite", lines, () => ImportSuite(bundle, item, source, lines));
            if (item.TemplateFile is { } file && item.TemplateHash is { } hash && doneTemplates.Add(hash))
                imported += Guarded("Template " + (item.TemplateName ?? "(unnamed)"), lines, () => ImportTemplate(bundle, item.Modality, item.TemplateName, file, hash, source, lines));
            foreach (var makeTemplate in item.MakeTemplateList.Where(m => doneTemplates.Add(m.Hash)))
                imported += Guarded("Template " + (makeTemplate.Name ?? "(unnamed)"), lines,
                    () => ImportTemplate(bundle, item.Modality, makeTemplate.Name, makeTemplate.File, makeTemplate.Hash, source, lines));
        }

        return new BundleImportResult(lines, imported);
    }

    private static int Guarded(string label, List<string> lines, Func<int> import)
    {
        try
        {
            return import();
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException or Microsoft.Data.Sqlite.SqliteException or IOException)
        {
            lines.Add($"{label}: refused. {e.Message}");
            return 0;
        }
    }

    private static int ImportSuite(ReleaseBundleRead bundle, BundleItem item, string source, List<string> lines)
    {
        var label = item.Modality + " suite";
        var suite = SuiteManager.GetSuiteByModality(item.Modality);
        var versions = suite is null ? new List<SuiteVersion>() : SuiteManager.GetVersions(suite.Id);
        if (versions.FirstOrDefault(v => v.State == SuiteStates.Published && string.Equals(v.ContentHash, item.SuiteHash, StringComparison.OrdinalIgnoreCase)) is { } have)
        {
            lines.Add($"{label}: already here as version {have.VersionNumber}.");
            return 0;
        }

        if (versions.FirstOrDefault(v => v.State == SuiteStates.Draft) is { } draft)
        {
            lines.Add(SuiteDraftHash(draft) == item.SuiteHash
                ? $"{label}: already imported as a draft; publish it."
                : $"{label}: not imported, because the {item.Modality} suite already has a draft. Publish or delete that draft, then import the bundle again.");
            return 0;
        }

        var file = SuiteJson.ReadFile(bundle.Files[item.SuiteFile]);
        var read = file.Result;
        if (!read.Ok)
        {
            lines.Add($"{label}: refused. " + string.Join(" ", read.Errors.Take(3).Select(e => $"{e.Path}: {e.Message}")));
            return 0;
        }

        // The hash is computed from the definition itself, not taken from the file, so deleting the file's own hash line proves nothing.
        if (read.HashMatches == false || !string.Equals(SuiteJson.ComputeHash(SuiteJson.Canonical(read.Definition!)), item.SuiteHash, StringComparison.OrdinalIgnoreCase))
        {
            lines.Add($"{label}: refused. The file does not have the content hash that release.json states.");
            return 0;
        }

        if (!string.Equals(Modalities.Normalize(read.Modality), item.Modality, StringComparison.Ordinal))
        {
            lines.Add($"{label}: refused. The file is for {read.Modality}.");
            return 0;
        }

        if (SuiteJson.ImagesOf(read.Definition!).Count > 0)
        {
            var stored = SuiteManager.StoreImportedImages(read.Definition!, file.Images);
            if (!stored.Ok || stored.Warnings.Count > 0)
            {
                // A picture the file lacks would change the content, so the draft could never match the bundle's hash.
                lines.Add($"{label}: refused. " + string.Join(" ", stored.Errors.Concat(stored.Warnings).Take(3)));
                return 0;
            }
        }

        SuiteManager.ImportDraft(read, source, false);
        lines.Add($"{label}: imported as a draft; publish it on the Suites tab.");
        return 1;
    }

    private static int ImportTemplate(ReleaseBundleRead bundle, string modality, string? templateName, string fileName, string hash, string source, List<string> lines)
    {
        var label = "Template " + (templateName ?? "(unnamed)");
        var read = TemplateExchange.Read(bundle.Files[fileName]);
        if (!read.Ok)
        {
            lines.Add($"{label}: refused. " + string.Join(" ", read.Errors.Take(3).Select(e => $"{e.Path}: {e.Message}")));
            return 0;
        }

        var actual = LayoutJson.ComputeHash(LayoutJson.Canonical(read.Layout!));
        if (!string.Equals(actual, hash, StringComparison.OrdinalIgnoreCase))
        {
            lines.Add($"{label}: refused. The file does not have the content hash that release.json states.");
            return 0;
        }

        if (FindPublishedTemplate(read.Name, hash, modality) is { } have)
        {
            lines.Add($"{label}: already here as version {have.VersionNumber}.");
            return 0;
        }

        if (ReportTemplateManager.GetTemplateByName(read.Name) is { } existing
            && ReportTemplateManager.GetVersions(existing.Id).FirstOrDefault(v => v.State == SuiteStates.Draft) is { } draft)
        {
            lines.Add(TemplateDraftHash(draft) == hash
                ? $"{label}: already imported as a draft; publish it."
                : $"{label}: not imported, because that template already has a draft. Publish or delete that draft, then import the bundle again.");
            return 0;
        }

        if (TemplateExchange.ImagesOf(read.Layout!).Count > 0)
        {
            var stored = ReportTemplateManager.StoreImportedImages(read.Layout!, read.Images);
            if (!stored.Ok || stored.Warnings.Count > 0)
            {
                lines.Add($"{label}: refused. " + string.Join(" ", stored.Errors.Concat(stored.Warnings).Take(3)));
                return 0;
            }
        }

        ReportTemplateManager.ImportDraft(read, source, false);
        lines.Add($"{label}: imported as a draft; publish it on the Report Templates page.");
        return 1;
    }

    private static string? SuiteDraftHash(SuiteVersion draft)
    {
        try { return SuiteJson.ComputeHash(SuiteJson.CanonicalOfStored(draft.Definition)); }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { return null; }
    }

    private static string? TemplateDraftHash(ReportTemplateVersion draft) =>
        LayoutJson.Read(draft.Layout).Layout is { } layout ? LayoutJson.ComputeHash(LayoutJson.Canonical(layout)) : null;

    /// <summary>A published template version with the content hash whose template fits the modality, the one named <paramref name="name"/> first.</summary>
    private static ReportTemplateVersion? FindPublishedTemplate(string? name, string hash, string modality)
    {
        var fitting = ReportTemplateManager.GetTemplates()
            .Where(t => t.Scope == "Any" || string.Equals(Modalities.Normalize(t.Scope), modality, StringComparison.Ordinal))
            .OrderByDescending(t => name is not null && string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase))
            .ToList();
        foreach (var template in fitting)
            if (ReportTemplateManager.GetVersions(template.Id).FirstOrDefault(v => v.State == SuiteStates.Published
                    && string.Equals(v.ContentHash, hash, StringComparison.OrdinalIgnoreCase)) is { } version)
                return version;
        return null;
    }

    // ---------------------------------------------------------------- status and release

    /// <summary>
    /// Where each modality of the bundle stands in this database: a published version with the bundle's content hash, a draft that has
    /// that content (publish it), or nothing yet. Read-only.
    /// </summary>
    /// <param name="bundle">A bundle that was read successfully.</param>
    public static IReadOnlyList<BundleItemStatus> Status(ReleaseBundleRead bundle)
    {
        var list = new List<BundleItemStatus>();
        foreach (var item in bundle.Items)
        {
            var suite = SuiteManager.GetSuiteByModality(item.Modality);
            var versions = suite is null ? new List<SuiteVersion>() : SuiteManager.GetVersions(suite.Id);
            var published = versions.FirstOrDefault(v => v.State == SuiteStates.Published && string.Equals(v.ContentHash, item.SuiteHash, StringComparison.OrdinalIgnoreCase));
            var suiteState = published is not null ? BundleSideState.Published
                : versions.Any(v => v.State == SuiteStates.Draft && SuiteDraftHash(v) == item.SuiteHash) ? BundleSideState.DraftImported
                : BundleSideState.Missing;
            var suiteText = suiteState switch
            {
                BundleSideState.Published => $"Version {published!.VersionNumber} is published",
                BundleSideState.DraftImported => "Imported as a draft: publish it",
                _ => "Not here yet: import the bundle"
            };

            var (templateState, templateText, templateVersionId) = item.TemplateHash is { } hash
                ? TemplateStatus(item.TemplateName, hash, item.Modality)
                : (BundleSideState.Published, StandardTemplateText, (int?)null);
            var makeStatus = new List<BundleMakeTemplateStatus>();
            foreach (var makeTemplate in item.MakeTemplateList)
            {
                var (state, text, id) = TemplateStatus(makeTemplate.Name, makeTemplate.Hash, item.Modality);
                makeStatus.Add(new BundleMakeTemplateStatus(makeTemplate.Make, state, id));
                templateText += $"\n{makeTemplate.Make}: {text}";
            }

            list.Add(new BundleItemStatus(item.Modality, suiteState, suiteText, published?.Id, templateState, templateText, templateVersionId, makeStatus));
        }

        return list;
    }

    /// <summary>Where one template of a bundle stands: a published version with the hash, a draft with that content, or nothing yet; with its line.</summary>
    private static (BundleSideState State, string Text, int? VersionId) TemplateStatus(string? name, string hash, string modality)
    {
        var found = FindPublishedTemplate(name, hash, modality);
        var draftExists = found is null && ReportTemplateManager.GetTemplates().Any(t => ReportTemplateManager.GetVersions(t.Id)
            .Any(v => v.State == SuiteStates.Draft && TemplateDraftHash(v) == hash));
        var state = found is not null ? BundleSideState.Published : draftExists ? BundleSideState.DraftImported : BundleSideState.Missing;
        var label = name ?? "Template";
        var text = state switch
        {
            BundleSideState.Published => $"{label} v{found!.VersionNumber} is published",
            BundleSideState.DraftImported => $"{label}: imported as a draft: publish it",
            _ => $"{label}: not here yet: import the bundle"
        };
        return (state, text, found?.Id);
    }

    /// <summary>
    /// Creates a draft release from the bundle (administrators only): its name (made unique when taken here), its notes and one item per
    /// modality with the published suite version and template version whose content hashes the bundle states. Refused, naming what is
    /// missing, unless every item has both. The draft is then published like any release.
    /// </summary>
    /// <param name="bundle">A bundle that was read successfully.</param>
    public static Release CreateRelease(ReleaseBundleRead bundle)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can create a release from a bundle.");
        if (!bundle.Ok) throw new SuiteLifecycleException("The bundle could not be read, so no release can be made from it.");
        var status = Status(bundle);
        var notReady = status.Where(s => !s.Ready).Select(s => s.Modality).ToList();
        if (notReady.Count > 0)
            throw new SuiteLifecycleException("Not every item has a published version with the bundle's content hash yet: " + string.Join(", ", notReady) + ".");
        var existing = ReleaseManager.GetReleases().Select(r => r.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var name = bundle.Name;
        for (var n = 2; existing.Contains(name); n++) name = $"{bundle.Name} ({n})";
        var release = ReleaseManager.CreateDraftRelease(name, bundle.Notes, null);
        var items = status.Select(s => new ReleaseItem
        {
            ReleaseId = release.Id, Modality = s.Modality, SuiteVersionId = s.SuiteVersionId!.Value, TemplateVersionID = s.TemplateVersionId,
            MakeTemplates = (s.MakeTemplates ?? Array.Empty<BundleMakeTemplateStatus>()).Select(m => new ReleaseMakeTemplate(m.Make, m.TemplateVersionId!.Value)).ToList()
        }).ToList();
        try
        {
            ReleaseManager.SaveDraftRelease(release.Id, name, bundle.Notes, Release.StandardTemplate, items);
        }
        catch
        {
            // Never leave an empty draft release behind.
            ReleaseManager.DeleteDraftRelease(release.Id);
            throw;
        }

        return release;
    }
}
