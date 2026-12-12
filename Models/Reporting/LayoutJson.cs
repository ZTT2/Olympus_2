using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Olympus_2.Models.Reporting;

/// <summary>One problem found while reading a layout's JSON: where, a short code and a readable message.</summary>
public sealed record LayoutJsonIssue(string Path, string Code, string Message);

/// <summary>The outcome of reading a layout's JSON: the layout (null when refused) and the errors.</summary>
public sealed class LayoutJsonReadResult
{
    /// <summary>The layout, or null when the text was refused.</summary>
    public ReportLayout? Layout { get; init; }

    /// <summary>Why the text was refused; empty when it was read.</summary>
    public IReadOnlyList<LayoutJsonIssue> Errors { get; init; } = Array.Empty<LayoutJsonIssue>();
}

/// <summary>Reads and writes the stored JSON of a test report template version.</summary>
public static class LayoutJson
{
    /// <summary>The layout format written by this build (spec section 3, schema version 1).</summary>
    public const int SchemaVersion = 1;

    /// <summary>The refusal text for a layout with a newer schema version.</summary>
    public const string NewerSchemaMessage = "This template was made by a newer Olympus and cannot be read by this version.";

    private static readonly JsonSerializerOptions Compact = new()
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private static readonly JsonSerializerOptions Indented = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    /// <summary>Reads a layout from JSON; bad text gives errors, not an exception.</summary>
    public static LayoutJsonReadResult Read(string json)
    {
        try
        {
            JsonNode? root;
            try
            {
                root = JsonNode.Parse(json ?? string.Empty);
            }
            catch (Exception ex) when (ex is JsonException or ArgumentException or InvalidOperationException)
            {
                var path = ex is JsonException je && !string.IsNullOrEmpty(je.Path) ? je.Path! : "$";
                return Refused(new LayoutJsonIssue(path, "J001", "The text is not valid JSON: " + ex.Message));
            }

            if (root is not JsonObject top)
                return Refused(new LayoutJsonIssue("$", "J001", "The template must be a JSON object."));

            var reader = new Reader();
            var layout = reader.ReadLayout(top);
            return reader.Errors.Count > 0
                ? new LayoutJsonReadResult { Errors = reader.Errors }
                : new LayoutJsonReadResult { Layout = layout };
        }
        catch (Exception ex)
        {
            return Refused(new LayoutJsonIssue("$", "J001", "The template could not be read: " + ex.Message));
        }
    }

    /// <summary>The layout as readable JSON.</summary>
    public static string Write(ReportLayout layout) => Node(layout, false).ToJsonString(Indented);

    /// <summary>The layout as canonical JSON (fixed order, no spaces), the text the content hash is computed over.</summary>
    public static string Canonical(ReportLayout layout) => Node(layout, true).ToJsonString(Compact);

    /// <summary>The lower-case hex SHA-256 of the canonical text, as for a suite version.</summary>
    public static string ComputeHash(string canonical) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical))).ToLowerInvariant();

    private static LayoutJsonReadResult Refused(LayoutJsonIssue issue) =>
        new() { Errors = new[] { issue } };

    // ---- writing ----

    private static JsonNode Node(ReportLayout layout, bool sorted)
    {
        var o = new JsonObject
        {
            ["page"] = new JsonObject
            {
                ["size"] = layout.Page.Size,
                ["orientation"] = layout.Page.Orientation,
                ["margins"] = layout.Page.Margins,
                ["font"] = layout.Page.Font,
                ["baseSize"] = layout.Page.BaseSize
            },
            ["styles"] = new JsonObject
            {
                ["accent"] = layout.Styles.Accent,
                ["tableStripe"] = layout.Styles.TableStripe
            },
            ["header"] = BlocksNode(layout.Header),
            ["body"] = BlocksNode(layout.Body),
            ["footer"] = BlocksNode(layout.Footer)
        };
        // On/off page settings are written only when on, so a layout without them keeps its JSON and content hash.
        foreach (var flag in PageSettings.FlagNames)
            if (layout.Page.Flag(flag)) o["page"]!.AsObject()[flag] = true;
        if (layout.Styles.NearLimitPercent > 0) o["styles"]!.AsObject()["nearLimitPercent"] = layout.Styles.NearLimitPercent;
        return sorted ? SortedClone(o)! : SortedProps(o);
    }

    private static JsonArray BlocksNode(IEnumerable<ReportBlock> blocks)
    {
        var a = new JsonArray();
        foreach (var b in blocks) a.Add(BlockNode(b));
        return a;
    }

    private static JsonObject BlockNode(ReportBlock b)
    {
        var tags = new JsonArray();
        foreach (var t in b.Tags) tags.Add(t);
        JsonNode? children = null;
        if (b.Children is not null)
        {
            var cols = new JsonArray();
            foreach (var col in b.Children) cols.Add(BlocksNode(col));
            children = cols;
        }

        return new JsonObject
        {
            ["type"] = b.Type,
            ["id"] = b.Id,
            ["props"] = b.Props.DeepClone(),
            ["when"] = b.When,
            ["tags"] = tags,
            ["children"] = children
        };
    }

    /// <summary>The readable form keeps the spec's key order but sorts each block's props.</summary>
    private static JsonNode SortedProps(JsonObject root)
    {
        foreach (var region in new[] { "header", "body", "footer" })
            SortBlockProps(root[region] as JsonArray);
        return root;
    }

    private static void SortBlockProps(JsonArray? blocks)
    {
        if (blocks is null) return;
        foreach (var item in blocks)
        {
            if (item is not JsonObject block) continue;
            if (block["props"] is JsonObject props) block["props"] = SortedClone(props);
            if (block["children"] is JsonArray cols)
                foreach (var col in cols) SortBlockProps(col as JsonArray);
        }
    }

    private static JsonNode? SortedClone(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject o:
                var sorted = new JsonObject();
                foreach (var key in o.Select(p => p.Key).OrderBy(k => k, StringComparer.Ordinal))
                    sorted[key] = SortedClone(o[key]);
                return sorted;
            case JsonArray a:
                return new JsonArray(a.Select(SortedClone).ToArray());
            default:
                return node?.DeepClone();
        }
    }

    // ---- reading ----

    private sealed class Reader
    {
        public List<LayoutJsonIssue> Errors { get; } = new();

        private void Add(string path, string code, string message) => Errors.Add(new LayoutJsonIssue(path, code, message));

        private static bool IsNumber(JsonNode? n) => n is JsonValue && n.GetValueKind() == JsonValueKind.Number;
        private static bool IsString(JsonNode? n) => n is JsonValue && n.GetValueKind() == JsonValueKind.String;
        private static bool IsBool(JsonNode? n) => n is JsonValue && n.GetValueKind() is JsonValueKind.True or JsonValueKind.False;

        private void Unknown(JsonObject o, string path, params string[] allowed)
        {
            foreach (var key in o.Select(p => p.Key))
                if (!allowed.Contains(key, StringComparer.Ordinal))
                    Add(Join(path, key), "R607", $"Unknown property '{key}'");
        }

        private static string Join(string path, string key) => path.Length == 0 ? key : path + "." + key;

        public ReportLayout ReadLayout(JsonObject top)
        {
            Unknown(top, "", "schemaVersion", "page", "styles", "header", "body", "footer");
            if (top.TryGetPropertyValue("schemaVersion", out var sv) && sv is not null)
            {
                if (!IsNumber(sv)) Add("schemaVersion", "R607", "schemaVersion must be a number");
                else if (sv.GetValue<double>() > SchemaVersion) Add("schemaVersion", "J002", NewerSchemaMessage);
            }

            var layout = new ReportLayout();
            if (top.TryGetPropertyValue("page", out var page) && page is not null)
            {
                if (page is JsonObject po) ReadPage(po, layout.Page);
                else Add("page", "R607", "page must be an object");
            }

            if (top.TryGetPropertyValue("styles", out var styles) && styles is not null)
            {
                if (styles is JsonObject so) ReadStyles(so, layout.Styles);
                else Add("styles", "R607", "styles must be an object");
            }

            layout.Header = ReadBlocks(top, "header");
            layout.Body = ReadBlocks(top, "body");
            layout.Footer = ReadBlocks(top, "footer");
            return layout;
        }

        private void ReadPage(JsonObject o, PageSettings page)
        {
            Unknown(o, "page", new[] { "size", "orientation", "margins", "font", "baseSize" }.Concat(PageSettings.FlagNames).ToArray());
            foreach (var flag in PageSettings.FlagNames)
                if (o.TryGetPropertyValue(flag, out var on) && on is not null)
                {
                    if (IsBool(on)) page.SetFlag(flag, on.GetValue<bool>());
                    else Add(Join("page", flag), "R607", $"'{flag}' must be true or false");
                }
            if (Str(o, "page", "size") is { } size) page.Size = size;
            if (Str(o, "page", "orientation") is { } orientation) page.Orientation = orientation;
            if (Num(o, "page", "margins") is { } margins) page.Margins = margins;
            if (Str(o, "page", "font") is { } font) page.Font = font;
            if (Num(o, "page", "baseSize") is { } baseSize) page.BaseSize = baseSize;
        }

        private void ReadStyles(JsonObject o, StyleSettings styles)
        {
            Unknown(o, "styles", "accent", "tableStripe", "nearLimitPercent");
            if (Num(o, "styles", "nearLimitPercent") is { } nearLimit) styles.NearLimitPercent = nearLimit;
            if (Str(o, "styles", "accent") is { } accent) styles.Accent = accent;
            if (o.TryGetPropertyValue("tableStripe", out var stripe) && stripe is not null)
            {
                if (IsBool(stripe)) styles.TableStripe = stripe.GetValue<bool>();
                else Add("styles.tableStripe", "R607", "tableStripe must be true or false");
            }
        }

        private string? Str(JsonObject o, string path, string key)
        {
            if (!o.TryGetPropertyValue(key, out var n) || n is null) return null;
            if (IsString(n)) return n.GetValue<string>();
            Add(Join(path, key), "R607", $"'{key}' must be text");
            return null;
        }

        private double? Num(JsonObject o, string path, string key)
        {
            if (!o.TryGetPropertyValue(key, out var n) || n is null) return null;
            if (IsNumber(n)) return n.GetValue<double>();
            Add(Join(path, key), "R607", $"'{key}' must be a number");
            return null;
        }

        private List<ReportBlock> ReadBlocks(JsonObject parent, string key) =>
            parent.TryGetPropertyValue(key, out var n) && n is not null ? ReadBlockList(n, key) : new List<ReportBlock>();

        private List<ReportBlock> ReadBlockList(JsonNode node, string path)
        {
            var list = new List<ReportBlock>();
            if (node is not JsonArray array)
            {
                Add(path, "R607", "Expected a list of blocks");
                return list;
            }

            for (var i = 0; i < array.Count; i++)
            {
                var block = ReadBlock(array[i], $"{path}[{i}]");
                if (block is not null) list.Add(block);
            }

            return list;
        }

        private ReportBlock? ReadBlock(JsonNode? node, string path)
        {
            if (node is not JsonObject o)
            {
                Add(path, "R607", "A block must be an object");
                return null;
            }

            Unknown(o, path, "type", "id", "props", "when", "tags", "children");
            var block = new ReportBlock();
            if (!o.TryGetPropertyValue("type", out var typeNode) || typeNode is null)
            {
                Add(Join(path, "type"), "R607", "A block needs a 'type'");
                return null;
            }

            if (!IsString(typeNode))
            {
                Add(Join(path, "type"), "R607", "'type' must be text");
                return null;
            }

            block.Type = typeNode.GetValue<string>();
            var description = BlockCatalogue.Find(block.Type);
            if (description is null)
                Add(Join(path, "type"), "R601", $"Unknown block type '{block.Type}'");

            if (Str(o, path, "id") is { } id) block.Id = id;

            if (o.TryGetPropertyValue("when", out var when) && when is not null)
            {
                if (IsString(when)) block.When = when.GetValue<string>();
                else Add(Join(path, "when"), "R607", "'when' must be text or null");
            }

            if (o.TryGetPropertyValue("tags", out var tags) && tags is not null)
            {
                if (tags is JsonArray ta)
                {
                    for (var i = 0; i < ta.Count; i++)
                    {
                        if (IsString(ta[i])) block.Tags.Add(ta[i]!.GetValue<string>());
                        else Add($"{path}.tags[{i}]", "R607", "A tag must be text");
                    }
                }
                else Add(Join(path, "tags"), "R607", "'tags' must be a list of text");
            }

            if (o.TryGetPropertyValue("props", out var props) && props is not null)
            {
                if (props is JsonObject po) block.Props = ReadProps(po, description, Join(path, "props"));
                else Add(Join(path, "props"), "R607", "'props' must be an object");
            }

            if (o.TryGetPropertyValue("children", out var children) && children is not null)
            {
                if (children is JsonArray ca)
                {
                    var columns = new List<List<ReportBlock>>();
                    for (var i = 0; i < ca.Count; i++)
                        columns.Add(ca[i] is null
                            ? new List<ReportBlock>()
                            : ReadBlockList(ca[i]!, $"{path}.children[{i}]"));
                    block.Children = columns;
                }
                else Add(Join(path, "children"), "R607", "'children' must be a list of columns");
            }

            return block;
        }

        private JsonObject ReadProps(JsonObject props, BlockDescription? description, string path)
        {
            var result = new JsonObject();
            foreach (var (key, value) in props)
            {
                if (description is not null)
                {
                    var property = description.Properties.FirstOrDefault(p => p.Name == key);
                    if (property is null)
                        Add(Join(path, key), "R607", $"'{key}' is not a property of {description.Type}");
                    else CheckKind(value, property, Join(path, key));
                }

                result[key] = value?.DeepClone();
            }

            return result;
        }

        private void CheckKind(JsonNode? v, PropertyDescription p, string path)
        {
            if (v is null) return;
            switch (p.Kind)
            {
                case PropertyKind.Text:
                case PropertyKind.TokenText:
                case PropertyKind.Choice:
                case PropertyKind.ImagePath:
                    if (!IsString(v)) Add(path, "R607", $"'{p.Name}' must be text");
                    break;
                case PropertyKind.Snippet:
                    if (!IsString(v)) Add(path, "R607", $"'{p.Name}' must be text");
                    break;
                case PropertyKind.TestId:
                case PropertyKind.Section:
                    if (!IsString(v) && !AllStrings(v)) Add(path, "R607", $"'{p.Name}' must be text or a list of text");
                    break;
                case PropertyKind.Integer:
                    if (!IsNumber(v) || v.GetValue<double>() != Math.Floor(v.GetValue<double>()))
                        Add(path, "R607", $"'{p.Name}' must be a whole number");
                    break;
                case PropertyKind.Number:
                    if (!IsNumber(v)) Add(path, "R607", $"'{p.Name}' must be a number");
                    break;
                case PropertyKind.Boolean:
                    if (!IsBool(v)) Add(path, "R607", $"'{p.Name}' must be true or false");
                    break;
                case PropertyKind.OrderedChoices:
                case PropertyKind.TextList:
                case PropertyKind.TokenTextList:
                    if (!AllStrings(v)) Add(path, "R607", $"'{p.Name}' must be a list of text");
                    break;
                case PropertyKind.Widths:
                    if (v is not JsonArray w || w.Any(n => !IsNumber(n))) Add(path, "R607", $"'{p.Name}' must be a list of numbers");
                    break;
                case PropertyKind.InfoRows:
                    CheckRows(v, p, path);
                    break;
            }
        }

        private static bool AllStrings(JsonNode v) => v is JsonArray a && a.All(IsString);

        private void CheckRows(JsonNode v, PropertyDescription p, string path)
        {
            if (v is not JsonArray rows)
            {
                Add(path, "R607", $"'{p.Name}' must be a list of rows");
                return;
            }

            for (var i = 0; i < rows.Count; i++)
            {
                var rowPath = $"{path}[{i}]";
                if (rows[i] is not JsonObject row)
                {
                    Add(rowPath, "R607", "A row must be an object with a label and a value");
                    continue;
                }

                Unknown(row, rowPath, "label", "value");
                foreach (var key in new[] { "label", "value" })
                    if (row.TryGetPropertyValue(key, out var cell) && cell is not null && !IsString(cell))
                        Add(Join(rowPath, key), "R607", $"'{key}' must be text");
            }
        }
    }
}
