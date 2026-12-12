using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;

namespace Olympus_2.Models.Documents;

/// <summary>One reference model in a field pack: the chosen units that use it and its documents.</summary>
public sealed record FieldPackModel(ReferenceModel Model, IReadOnlyList<string> Units, IReadOnlyList<ResourceItem> Documents);

/// <summary>
/// What a field pack holds (RES.17): the chosen units' reference models with their documents, the extra documents (a collection), the
/// units without a reference model, and every document once.
/// </summary>
public sealed record FieldPackPlan(IReadOnlyList<FieldPackModel> Models, IReadOnlyList<ResourceItem> Extra, IReadOnlyList<string> UnlinkedUnits)
{
    /// <summary>Every document of the pack, each once, models' first.</summary>
    public IReadOnlyList<ResourceItem> Documents { get; } =
        Models.SelectMany(m => m.Documents).Concat(Extra).DistinctBy(d => (object?)d.Id ?? d).ToList();

    /// <summary>The documents with a file (a web link has nothing to copy).</summary>
    public IReadOnlyList<ResourceItem> Files => Documents.Where(d => d.HasFile).ToList();

    /// <summary>"3 reference models · 7 documents".</summary>
    public string Summary => $"{Models.Count.Plural("reference model")} · {Documents.Count.Plural("document")}";
}

/// <summary>What Copy to Folder wrote: the pack's folder, what it holds and what could not be copied.</summary>
public sealed record FieldPackExport(string Folder, int Models, int Documents, IReadOnlyList<string> Problems);

/// <summary>
/// The field pack for a site visit (RES.17; glossary: field pack): choose units, and their reference models and documents are made
/// ready to read without a network. The offline pack provider (<see cref="Services.OfflinePack.FieldPackOfflinePackProvider"/>) downloads
/// the documents' files to this computer; Copy to Folder writes a folder a tablet can open: <c>index.html</c> listing the units,
/// one page per reference model with its filled fields, and the documents' files under <c>Documents</c>.
/// </summary>
public static class FieldPack
{
    /// <summary>The shortest model name matched in a document's words (shorter ones would match by chance).</summary>
    public const int MinModelNameLength = 3;

    /// <summary>
    /// A reference model's documents (pure): documents on the model's tab whose title, file name or description names the model, and
    /// any document a value of the model cites (a document page reference, block #23).
    /// </summary>
    public static List<ResourceItem> DocumentsFor(ReferenceModel model, IReadOnlyList<ResourceItem> documents)
    {
        var name = model.Model?.Trim() ?? string.Empty;
        var cited = string.Join("\n", model.Values.Values.Where(v => !string.IsNullOrWhiteSpace(v)));
        return documents.Where(d =>
                (name.Length >= MinModelNameLength && string.Equals(d.Modality, model.Modality, StringComparison.Ordinal) &&
                 new[] { d.Title, d.FileName, d.Description }.Any(t => t?.Contains(name, StringComparison.CurrentCultureIgnoreCase) == true)) ||
                (!string.IsNullOrWhiteSpace(d.Uid) && cited.Contains(DocumentReference.Prefix + d.Uid, StringComparison.Ordinal)))
            .OrderBy(d => d.Title, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    /// <summary>The pack for <paramref name="units"/> (pure): their models (by link), each model's documents, plus <paramref name="extra"/>.</summary>
    public static FieldPackPlan Plan(IEnumerable<Units> units, IReadOnlyList<ReferenceModel> models, IReadOnlyList<ResourceItem> documents,
        IEnumerable<ResourceItem>? extra = null)
    {
        var byId = models.Where(m => m.Id is not null).ToDictionary(m => m.Id!.Value);
        var chosen = units.ToList();
        var packModels = chosen.Where(u => u.ReferenceModelID is { } id && byId.ContainsKey(id))
            .GroupBy(u => u.ReferenceModelID!.Value)
            .Select(g => new FieldPackModel(byId[g.Key], g.Select(UnitLabel).ToList(), DocumentsFor(byId[g.Key], documents)))
            .OrderBy(m => m.Model.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        var unlinked = chosen.Where(u => u.ReferenceModelID is not { } id || !byId.ContainsKey(id)).Select(UnitLabel).ToList();
        return new FieldPackPlan(packModels, (extra ?? Array.Empty<ResourceItem>()).ToList(), unlinked);
    }

    /// <summary>"CT 1 · GE Revolution (S/N 123)".</summary>
    public static string UnitLabel(Units unit)
    {
        var place = new[] { unit.LocalID, unit.Room }.FirstOrDefault(s => !string.IsNullOrWhiteSpace(s))?.Trim();
        var label = Units.LabelWithSerial(unit);
        return place is null ? label : $"{place} · {label}";
    }

    /// <summary>
    /// Writes the pack into a new folder under <paramref name="parent"/> ("North Clinic field pack 2026-12-12"). A document whose file
    /// is not on this computer is listed as a problem; nothing else stops the copy. <paramref name="resolve"/> finds a document's file.
    /// </summary>
    public static FieldPackExport Export(FieldPackPlan plan, string parent, string title, DateTime day, Func<ResourceItem, string?> resolve)
    {
        var folder = UniqueFolder(Path.Combine(parent, SafeName($"{title} field pack {day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}")));
        Directory.CreateDirectory(Path.Combine(folder, "Documents"));
        var problems = new List<string>();
        var copied = new Dictionary<ResourceItem, string>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var document in plan.Files)
        {
            var source = resolve(document);
            if (source is null || !File.Exists(source))
            {
                problems.Add($"Not on this computer: {TitleOf(document)}");
                continue;
            }
            var name = UniqueName(names, SafeName(Path.GetFileName(source)));
            File.Copy(source, Path.Combine(folder, "Documents", name));
            copied[document] = "Documents/" + name;
        }

        var pages = new Dictionary<FieldPackModel, string>();
        foreach (var model in plan.Models)
        {
            var page = UniqueName(names, SafeName(model.Model.DisplayName) + ".html");
            File.WriteAllText(Path.Combine(folder, page), ModelPage(model, copied), Encoding.UTF8);
            pages[model] = page;
        }
        File.WriteAllText(Path.Combine(folder, "index.html"), IndexPage(plan, title, day, pages, copied), Encoding.UTF8);
        return new FieldPackExport(folder, plan.Models.Count, copied.Count, problems);
    }

    internal static string IndexPage(FieldPackPlan plan, string title, DateTime day, IReadOnlyDictionary<FieldPackModel, string> pages,
        IReadOnlyDictionary<ResourceItem, string> files)
    {
        var html = new StringBuilder();
        Open(html, $"{title} field pack");
        html.Append("<p>").Append(E(day.ToString("D", CultureInfo.CurrentCulture))).Append(" · ").Append(E(plan.Summary)).Append("</p>");
        html.Append("<h2>Units</h2><ul>");
        foreach (var model in plan.Models)
            foreach (var unit in model.Units)
                html.Append("<li>").Append(E(unit)).Append(" — <a href=\"").Append(E(pages[model])).Append("\">")
                    .Append(E(model.Model.DisplayName)).Append("</a></li>");
        foreach (var unit in plan.UnlinkedUnits) html.Append("<li>").Append(E(unit)).Append(" — no reference model</li>");
        html.Append("</ul>");
        if (plan.Documents.Count > 0)
        {
            html.Append("<h2>Documents</h2><ul>");
            foreach (var document in plan.Documents) html.Append("<li>").Append(DocumentLink(document, files)).Append("</li>");
            html.Append("</ul>");
        }
        return Close(html);
    }

    internal static string ModelPage(FieldPackModel model, IReadOnlyDictionary<ResourceItem, string> files)
    {
        var html = new StringBuilder();
        var m = model.Model;
        Open(html, m.DisplayName);
        html.Append("<p><a href=\"index.html\">Field pack</a> · ").Append(E(m.UnitType ?? m.Modality)).Append("</p>");
        html.Append("<p>Units: ").Append(E(string.Join("; ", model.Units))).Append("</p>");
        foreach (var section in ReferenceModelSchema.FieldsFor(m.Modality, m.UnitType).GroupBy(f => f.Section))
        {
            var filled = section.Where(f => !string.IsNullOrWhiteSpace(m[f.Key])).ToList();
            if (filled.Count == 0) continue;
            html.Append("<h2>").Append(E(section.Key)).Append("</h2><table>");
            foreach (var field in filled)
                html.Append("<tr><th>").Append(E(field.Label)).Append("</th><td>").Append(E(m[field.Key]!))
                    .Append(string.IsNullOrWhiteSpace(field.Unit) ? "" : " " + E(field.Unit)).Append("</td></tr>");
            html.Append("</table>");
        }
        if (!string.IsNullOrWhiteSpace(m.Notes)) html.Append("<h2>Notes</h2><p>").Append(E(m.Notes)).Append("</p>");
        if (model.Documents.Count > 0)
        {
            html.Append("<h2>Documents</h2><ul>");
            foreach (var document in model.Documents) html.Append("<li>").Append(DocumentLink(document, files)).Append("</li>");
            html.Append("</ul>");
        }
        return Close(html);
    }

    private static string DocumentLink(ResourceItem document, IReadOnlyDictionary<ResourceItem, string> files) =>
        files.TryGetValue(document, out var path) ? $"<a href=\"{E(path)}\">{E(TitleOf(document))}</a>"
        : document.HasUrl && Uri.TryCreate(document.Url, UriKind.Absolute, out var url) && url.Scheme is "http" or "https"
            ? $"<a href=\"{E(url.AbsoluteUri)}\">{E(TitleOf(document))}</a> (web link)"
            : $"{E(TitleOf(document))} (not copied)";

    private static void Open(StringBuilder html, string heading) =>
        html.Append("<!DOCTYPE html><html><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width\"><title>")
            .Append(E(heading)).Append("</title><style>body{font-family:sans-serif;max-width:860px;margin:auto;padding:1em}")
            .Append("th{text-align:left;padding-right:1em;vertical-align:top}</style></head><body><h1>").Append(E(heading)).Append("</h1>");

    private static string Close(StringBuilder html) => html.Append("</body></html>").ToString();

    private static string E(string text) => WebUtility.HtmlEncode(text);

    private static string TitleOf(ResourceItem document) => string.IsNullOrWhiteSpace(document.Title) ? document.FileName : document.Title.Trim();

    /// <summary>A file or folder name without the characters Windows, macOS and tablets refuse.</summary>
    internal static string SafeName(string name)
    {
        var bad = Path.GetInvalidFileNameChars().Concat(new[] { '/', '\\', ':', '*', '?', '"', '<', '>', '|' }).ToHashSet();
        var clean = new string(name.Select(c => bad.Contains(c) || char.IsControl(c) ? '_' : c).ToArray()).Trim().TrimEnd('.');
        return clean.Length == 0 ? "Untitled" : clean.Length > 120 ? clean[..120] : clean;
    }

    private static string UniqueName(ISet<string> taken, string name)
    {
        var stem = Path.GetFileNameWithoutExtension(name);
        var ext = Path.GetExtension(name);
        var candidate = name;
        for (var n = 2; !taken.Add(candidate); n++) candidate = $"{stem} ({n.ToString(CultureInfo.InvariantCulture)}){ext}";
        return candidate;
    }

    private static string UniqueFolder(string path)
    {
        var candidate = path;
        for (var n = 2; Directory.Exists(candidate) || File.Exists(candidate); n++) candidate = $"{path} ({n.ToString(CultureInfo.InvariantCulture)})";
        return candidate;
    }
}
