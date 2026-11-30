using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Olympus_2.Data;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites.Formulas;

namespace Olympus_2.Models.Testing.Suites;

/// <summary>A problem found while reading a suite file; <paramref name="Path"/> is the JSON path.</summary>
public sealed record SuiteJsonIssue(string Path, string Message);

/// <summary>The outcome of reading a suite file: the definition (when readable) and the envelope details.</summary>
public sealed class SuiteJsonReadResult
{
    /// <summary>The definition, or null when <see cref="Errors"/> is not empty.</summary>
    public SuiteDefinition? Definition { get; init; }

    public IReadOnlyList<SuiteJsonIssue> Errors { get; init; } = Array.Empty<SuiteJsonIssue>();
    public IReadOnlyList<string> Warnings { get; init; } = Array.Empty<string>();
    public bool Ok => Errors.Count == 0 && Definition is not null;

    public string? Format { get; init; }
    public int? SchemaVersion { get; init; }
    public string? Modality { get; init; }
    public string? SuiteName { get; init; }
    public string? SuiteDescription { get; init; }
    public int? VersionNumber { get; init; }
    public string? State { get; init; }
    public string? ChangeNote { get; init; }
    public string? ContentHash { get; init; }

    /// <summary>True when the file is an old test protocol file, not a suite file.</summary>
    public bool IsLegacyProtocol { get; init; }

    /// <summary>Whether the file's content hash matches its definition; null when the file has no hash.</summary>
    public bool? HashMatches { get; init; }
}

/// <summary>Canonical form, hashing, strict reading and export of suite files (spec §8).</summary>
public static partial class SuiteJson
{
    /// <summary>The definition format written by this build.</summary>
    public const int SchemaVersion = SuiteDefinition.CurrentSchemaVersion;

    /// <summary>The refusal text for a file with a newer schema version.</summary>
    public const string NewerSchemaMessage = "This file was made by a newer Olympus and cannot be read by this version.";

    /// <summary>The <c>format</c> value of a suite file.</summary>
    public const string FileFormat = "olympus-test-suite";

    private static readonly JsonSerializerOptions Compact = new()
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private static readonly JsonSerializerOptions Indented = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private static readonly JsonSerializerOptions LegacyOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    /// <summary>
    /// Schema property order, no whitespace, invariant numbers; absent and empty optionals are left out.
    /// A walkthrough step that has only text is written as a plain string (as in schema 1 and 2), so the content
    /// hash of a definition made before step images is unchanged; a step with an image or caption is an object.
    /// </summary>
    public static string Canonical(SuiteDefinition definition) => CanonicalNode(definition, false).ToJsonString(Compact);

    /// <summary>
    /// Canonicalises stored definition text at its own schema version, without upgrading it, so a hash made today
    /// still verifies after a later schema change (spec §5). String steps of a schema 1 or 2 row stay strings.
    /// </summary>
    public static string CanonicalOfStored(string storedJson) => Canonical(SuiteDefinition.FromJson(storedJson));

    /// <summary>SHA-256 of the canonical text, lower-case hex.</summary>
    public static string ComputeHash(string canonical) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical))).ToLowerInvariant();

    /// <summary>The file text for one suite version; a version with a content hash includes it.</summary>
    public static string Export(TestSuite suite, SuiteVersion version, string exportedBy)
    {
        var versionNode = new JsonObject();
        if (version.VersionNumber is { } number) versionNode["number"] = number;
        Put(versionNode, "state", version.State);
        if (version.PublishedDate is { } published) versionNode["publishedDate"] = Iso(published);
        Put(versionNode, "changeNote", version.ChangeNote);
        Put(versionNode, "contentHash", version.ContentHash);

        var suiteNode = new JsonObject { ["modality"] = suite.Modality, ["name"] = suite.Name };
        Put(suiteNode, "description", suite.Description);

        var root = new JsonObject
        {
            ["format"] = FileFormat,
            ["schemaVersion"] = version.SchemaVersion,
            ["exportedAt"] = Iso(DateTime.UtcNow),
            ["exportedBy"] = exportedBy,
            ["app"] = "Olympus " + (typeof(SuiteJson).Assembly.GetName().Version?.ToString(3) ?? "2"),
            ["suite"] = suiteNode,
            ["version"] = versionNode,
            // The file writes every step as an object; the content hash (of Canonical) still covers the text-only string form.
            ["definition"] = CanonicalNode(SuiteDefinition.FromJson(version.Definition), true)
        };
        return root.ToJsonString(Indented);
    }

    private static string Iso(DateTime value) =>
        (value.Kind == DateTimeKind.Local ? value.ToUniversalTime() : value).ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);

    // ---------------------------------------------------------------- canonical writer

    private static void Put(JsonObject o, string key, string? value)
    {
        if (!string.IsNullOrEmpty(value)) o[key] = value;
    }

    private static void PutList(JsonObject o, string key, IEnumerable<string>? values)
    {
        var list = values?.ToList();
        if (list is { Count: > 0 }) o[key] = new JsonArray(list.Select(v => (JsonNode?)JsonValue.Create(v)).ToArray());
    }

    /// <param name="d">The definition to write.</param>
    /// <param name="stepObjects">True for a file: every walkthrough step is an object. False for the canonical (hash) form.</param>
    private static JsonObject CanonicalNode(SuiteDefinition d, bool stepObjects)
    {
        var o = new JsonObject();
        PutList(o, "equipment", d.Equipment);
        PutList(o, "generalNotes", d.GeneralNotes);
        if (d.Constants.Count > 0)
            o["constants"] = new JsonArray(d.Constants.Select(c =>
            {
                var n = new JsonObject { ["id"] = c.Id, ["value"] = c.Value };
                Put(n, "unit", c.Unit);
                Put(n, "label", c.Label);
                Put(n, "symbol", c.Symbol);
                return (JsonNode?)n;
            }).ToArray());
        if (d.Pages.Count > 0) o["pages"] = new JsonArray(d.Pages.Select(p => (JsonNode?)PageNode(p)).ToArray());
        o["tests"] = new JsonArray(d.Tests.Select(t => (JsonNode?)TestNode(t, stepObjects)).ToArray());
        if (d.Overrides.Count > 0)
            o["overrides"] = new JsonArray(d.Overrides.Select(l => (JsonNode?)LayerNode(l, stepObjects)).ToArray());
        return o;
    }

    /// <summary>One walkthrough step: a plain string when it has only text and the canonical form is wanted, else an object without null members.</summary>
    private static JsonNode StepNode(WalkthroughStep step, bool stepObjects)
    {
        if (!stepObjects && step.Image is null && step.Caption is null) return JsonValue.Create(step.Text ?? string.Empty)!;
        var n = new JsonObject();
        // Empty strings are left out, as the reader treats them as absent: a hash must survive export and import.
        if (!string.IsNullOrEmpty(step.Text)) n["text"] = step.Text;
        if (!string.IsNullOrEmpty(step.Image)) n["image"] = step.Image;
        if (!string.IsNullOrEmpty(step.Caption)) n["caption"] = step.Caption;
        return n;
    }

    private static JsonObject TestNode(SuiteTest t, bool stepObjects)
    {
        var o = new JsonObject { ["id"] = t.Id, ["name"] = t.Name };
        Put(o, "section", t.Section);
        Put(o, "kind", t.Kind);
        Put(o, "when", t.When);
        Put(o, "applies", t.Applies);
        Put(o, "forEach", t.ForEach);
        PutList(o, "previousIds", t.PreviousIds);
        Put(o, "reference", t.Reference);
        Put(o, "criteria", t.Criteria);
        o["inputs"] = new JsonArray(t.Inputs.Select(i =>
        {
            var n = new JsonObject { ["id"] = i.Id, ["label"] = i.Label };
            Put(n, "unit", i.Unit);
            if (i.Nominal is { } nominal) n["nominal"] = nominal;
            if (!string.IsNullOrWhiteSpace(i.Readings) && i.Readings.Trim() != "1") n["readings"] = i.Readings.Trim();
            Put(n, "symbol", i.Symbol);
            if (i.Dicom is { } dicom) n["dicom"] = dicom.DeepClone();
            return (JsonNode?)n;
        }).ToArray());
        Put(o, "formula", t.Formula);
        Put(o, "resultUnit", t.ResultUnit);
        o["decimals"] = t.Decimals;
        if (t.Limits is { } l && (l.Min is not null || l.Max is not null || l.Pass is not null))
        {
            var n = new JsonObject();
            Put(n, "min", l.Min);
            Put(n, "max", l.Max);
            Put(n, "pass", l.Pass);
            if (l.MinExclusive && l.Min is not null) n["minExclusive"] = true;
            if (l.MaxExclusive && l.Max is not null) n["maxExclusive"] = true;
            if (n.Count > 0) o["limits"] = n;
        }

        var w = new JsonObject();
        Put(w, "purpose", t.Walkthrough.Purpose);
        PutList(w, "equipment", t.Walkthrough.Equipment);
        if (t.Walkthrough.Steps.Count > 0)
            w["steps"] = new JsonArray(t.Walkthrough.Steps.Select(s => (JsonNode?)StepNode(s, stepObjects)).ToArray());
        PutList(w, "notes", t.Walkthrough.Notes);
        if (t.Walkthrough.ManufacturerNotes.Count > 0)
            w["manufacturerNotes"] = new JsonArray(t.Walkthrough.ManufacturerNotes.Select(m =>
            {
                var n = new JsonObject { ["make"] = m.Make };
                Put(n, "model", m.Model);
                n["note"] = m.Note;
                return (JsonNode?)n;
            }).ToArray());
        if (w.Count > 0) o["walkthrough"] = w;

        if (t.Sample is { } s)
        {
            var n = new JsonObject { ["spread"] = s.Spread, ["bias"] = s.Bias, ["absolute"] = s.Absolute, ["scale"] = s.Scale };
            Put(n, "style", s.Style);
            o["sample"] = n;
        }

        return o;
    }

    private static JsonObject LayerNode(OverrideLayer l, bool stepObjects)
    {
        var o = new JsonObject { ["make"] = l.Make };
        Put(o, "model", l.Model);
        Put(o, "note", l.Note);
        o["ops"] = new JsonArray(l.Ops.Select(op =>
        {
            var n = new JsonObject { ["op"] = op.Op };
            Put(n, "id", op.Id);
            Put(n, "after", op.After);
            if (op.Test is { } test) n["test"] = TestNode(test, stepObjects);
            if (op.Page is { } page) n["page"] = PageNode(page);
            if (op.Set is { } set) n["set"] = SortedClone(set);
            return (JsonNode?)n;
        }).ToArray());
        return o;
    }

    /// <summary>A copy of a merge patch with keys in ordinal order and numbers in invariant form, so equal patches hash equally.</summary>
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
            case JsonValue v when v.GetValueKind() == JsonValueKind.Number:
                return JsonValue.Create(v.GetValue<JsonElement>().GetDouble());
            default:
                return node?.DeepClone();
        }
    }

    // ---------------------------------------------------------------- reader

    /// <summary>Strictly reads a suite file or legacy protocol file; every problem is a value, nothing throws.</summary>
    public static SuiteJsonReadResult Read(string json)
    {
        JsonNode? root;
        try { root = JsonNode.Parse(json); }
        catch (Exception ex) when (ex is JsonException or ArgumentException)
        {
            return Failed("$", "The file is not valid JSON: " + ex.Message);
        }

        if (root is not JsonObject top) return Failed("$", "The file must contain a JSON object.");
        if (!top.ContainsKey("format") && IsLegacy(top)) return ReadLegacy(json);

        var r = new Reader();
        var format = r.Str(top, "", "format", true);
        if (format is not null && format != FileFormat)
            r.Error("format", $"Expected \"{FileFormat}\".");
        var schema = r.Int(top, "", "schemaVersion", true);
        if (schema is > SchemaVersion)
            return new SuiteJsonReadResult
            {
                Format = format, SchemaVersion = schema,
                Errors = new[] { new SuiteJsonIssue("schemaVersion", NewerSchemaMessage) }
            };
        if (schema is < 1) r.Error("schemaVersion", "Must be 1 or more.");

        r.Known(top, "", "format", "schemaVersion", "exportedAt", "exportedBy", "app", "suite", "version", "definition");
        foreach (var info in new[] { "exportedAt", "exportedBy", "app" }) r.Str(top, "", info, false);

        string? modality = null, name = null, description = null;
        if (r.Obj(top, "", "suite", true) is { } suite)
        {
            r.Known(suite, "suite", "modality", "name", "description");
            var m = r.Str(suite, "suite", "modality", true);
            if (m is not null)
            {
                modality = Modalities.Normalize(m);
                if (!Modalities.All.Contains(modality)) r.Error("suite.modality", $"'{m}' is not a known modality.");
            }

            name = r.Str(suite, "suite", "name", true, 200);
            description = r.Str(suite, "suite", "description", false);
        }

        int? number = null;
        string? state = null, changeNote = null, hash = null;
        if (r.Obj(top, "", "version", false) is { } version)
        {
            r.Known(version, "version", "number", "state", "publishedDate", "changeNote", "contentHash");
            number = r.Int(version, "version", "number", false);
            state = r.Str(version, "version", "state", false);
            var published = r.Str(version, "version", "publishedDate", false);
            if (published is not null && !DateTime.TryParse(published, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out _))
                r.Error("version.publishedDate", "Must be an ISO-8601 date.");
            changeNote = r.Str(version, "version", "changeNote", false);
            hash = r.Str(version, "version", "contentHash", false);
        }

        SuiteDefinition? definition = null;
        if (r.Obj(top, "", "definition", true) is { } def) definition = r.Definition(def, "definition");

        var ok = r.Errors.Count == 0 && definition is not null;
        bool? matches = null;
        var warnings = new List<string>();
        if (ok && !string.IsNullOrEmpty(hash))
        {
            matches = string.Equals(ComputeHash(Canonical(definition!)), hash, StringComparison.OrdinalIgnoreCase);
            if (matches == false)
                warnings.Add("The definition does not match its content hash; it may have been edited after it was exported.");
        }

        return new SuiteJsonReadResult
        {
            Definition = ok ? definition : null, Errors = r.Errors, Warnings = warnings,
            Format = format, SchemaVersion = schema, Modality = modality, SuiteName = name, SuiteDescription = description,
            VersionNumber = number, State = state, ChangeNote = changeNote, ContentHash = hash, HashMatches = matches
        };
    }

    private static SuiteJsonReadResult Failed(string path, string message) =>
        new() { Errors = new[] { new SuiteJsonIssue(path, message) } };

    private static bool IsLegacy(JsonObject top) =>
        top.ContainsKey("unitType") && top["tests"] is JsonArray tests &&
        tests.Any(t => t is JsonObject o && o.ContainsKey("method"));

    private static SuiteJsonReadResult ReadLegacy(string json)
    {
        TestProtocol? protocol;
        try { protocol = JsonSerializer.Deserialize<TestProtocol>(json, LegacyOptions); }
        catch (JsonException ex) { return Failed("$", "The protocol file could not be read: " + ex.Message); }
        if (protocol is null) return Failed("$", "The protocol file is empty.");

        var errors = new List<SuiteJsonIssue>();
        var modality = Modalities.Normalize(protocol.UnitType);
        if (string.IsNullOrWhiteSpace(modality) || !Modalities.All.Contains(modality))
            errors.Add(new SuiteJsonIssue("unitType", $"'{protocol.UnitType}' is not a known modality."));
        if (string.IsNullOrWhiteSpace(protocol.Name))
            errors.Add(new SuiteJsonIssue("name", "A name is required."));
        if (protocol.Tests.Count == 0)
            errors.Add(new SuiteJsonIssue("tests", "At least one test is required."));

        var mapped = errors.Count == 0 ? LegacyProtocolMapper.Map(protocol) : null;
        if (mapped is { FailureReason: { } reason }) errors.Add(new SuiteJsonIssue("tests", reason));

        var ok = errors.Count == 0 && mapped?.Definition is not null;
        return new SuiteJsonReadResult
        {
            IsLegacyProtocol = true,
            Definition = ok ? mapped!.Definition : null,
            Errors = errors,
            Warnings = mapped?.Warnings ?? Array.Empty<string>(),
            Modality = modality,
            SuiteName = protocol.Name?.Trim(),
            SuiteDescription = protocol.Description.NullIfBlank()
        };
    }

    /// <summary>Reads one JSON tree into entities, collecting every problem with its JSON path.</summary>
    private sealed partial class Reader
    {
        private static readonly Regex IdPattern = new("^[a-z][A-Za-z0-9]*$", RegexOptions.Compiled);
        private static readonly string[] Reserved = { "const", "result", "test", "unit", "session", "suite", "i", "n" };
        private const int MaxId = 40;

        private bool _hasPages;
        public List<SuiteJsonIssue> Errors { get; } = new();

        public void Error(string path, string message) => Errors.Add(new SuiteJsonIssue(path, message));

        private static string Join(string path, string key) => path.Length == 0 ? key : path + "." + key;

        public void Known(JsonObject o, string path, params string[] allowed)
        {
            foreach (var key in o.Select(p => p.Key))
                if (!allowed.Contains(key, StringComparer.Ordinal))
                    Error(Join(path, key), "Unknown property.");
        }

        private JsonNode? Get(JsonObject o, string path, string key, bool required)
        {
            var node = o[key];
            if (node is null && required) Error(Join(path, key), "This property is required.");
            return node;
        }

        public JsonObject? Obj(JsonObject o, string path, string key, bool required)
        {
            var node = Get(o, path, key, required);
            if (node is null) return null;
            if (node is JsonObject obj) return obj;
            Error(Join(path, key), "Must be an object.");
            return null;
        }

        public JsonArray? Arr(JsonObject o, string path, string key, bool required)
        {
            var node = Get(o, path, key, required);
            if (node is null) return null;
            if (node is JsonArray arr) return arr;
            Error(Join(path, key), "Must be an array.");
            return null;
        }

        /// <summary>A trimmed string; empty counts as absent (an error when required).</summary>
        public string? Str(JsonObject o, string path, string key, bool required, int maxLength = 0)
        {
            var node = Get(o, path, key, required);
            if (node is null) return null;
            if (node is not JsonValue v || v.GetValueKind() != JsonValueKind.String)
            {
                Error(Join(path, key), "Must be a string.");
                return null;
            }

            var text = v.GetValue<string>().Trim();
            if (text.Length == 0)
            {
                if (required) Error(Join(path, key), "Must not be empty.");
                return null;
            }

            if (maxLength > 0 && text.Length > maxLength)
                Error(Join(path, key), $"Must be at most {maxLength.ToString(CultureInfo.InvariantCulture)} characters.");
            return text;
        }

        public List<string> StrList(JsonObject o, string path, string key)
        {
            var result = new List<string>();
            if (Arr(o, path, key, false) is not { } arr) return result;
            for (var i = 0; i < arr.Count; i++)
            {
                if (arr[i] is JsonValue v && v.GetValueKind() == JsonValueKind.String)
                {
                    var text = v.GetValue<string>().Trim();
                    if (text.Length > 0) result.Add(text);
                }
                else Error($"{Join(path, key)}[{i}]", "Must be a string.");
            }

            return result;
        }

        public double? Num(JsonObject o, string path, string key, bool required)
        {
            var node = Get(o, path, key, required);
            if (node is null) return null;
            if (node is JsonValue v && v.GetValueKind() == JsonValueKind.Number &&
                v.GetValue<JsonElement>().TryGetDouble(out var d) && double.IsFinite(d)) return d;
            Error(Join(path, key), "Must be a finite number.");
            return null;
        }

        public int? Int(JsonObject o, string path, string key, bool required)
        {
            var node = Get(o, path, key, required);
            if (node is null) return null;
            if (node is JsonValue v && v.GetValueKind() == JsonValueKind.Number && v.GetValue<JsonElement>().TryGetInt32(out var i)) return i;
            Error(Join(path, key), "Must be an integer.");
            return null;
        }

        public bool? Bool(JsonObject o, string path, string key)
        {
            var node = Get(o, path, key, false);
            if (node is null) return null;
            if (node is JsonValue v && v.GetValueKind() is JsonValueKind.True or JsonValueKind.False) return v.GetValue<bool>();
            Error(Join(path, key), "Must be true or false.");
            return null;
        }

        private void CheckName(string path, string? id, string what, HashSet<string> seen)
        {
            if (id is null) return;
            if (id.Length > MaxId || !IdPattern.IsMatch(id))
                Error(path, $"The {what} '{id}' must match ^[a-z][A-Za-z0-9]*$ and be at most {MaxId.ToString(CultureInfo.InvariantCulture)} characters.");
            else if (Reserved.Contains(id, StringComparer.Ordinal))
                Error(path, $"The {what} '{id}' is a reserved word.");
            if (!seen.Add(id)) Error(path, $"The {what} '{id}' is used more than once.");
        }

        public SuiteDefinition Definition(JsonObject d, string path)
        {
            Known(d, path, "equipment", "generalNotes", "constants", "pages", "tests", "overrides");
            var def = new SuiteDefinition
            {
                Equipment = StrList(d, path, "equipment"),
                GeneralNotes = StrList(d, path, "generalNotes"),
                Pages = Pages(d, path)
            };

            _hasPages = def.Pages.Count > 0;
            var constantIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (Arr(d, path, "constants", false) is { } constants)
                for (var i = 0; i < constants.Count; i++)
                {
                    var p = $"{path}.constants[{i}]";
                    if (constants[i] is not JsonObject c) { Error(p, "Must be an object."); continue; }
                    Known(c, p, "id", "value", "unit", "label", "symbol");
                    var id = Str(c, p, "id", true);
                    CheckName(p + ".id", id, "constant id", constantIds);
                    var value = Num(c, p, "value", true);
                    def.Constants.Add(new SuiteConstant
                    {
                        Id = id ?? string.Empty, Value = value ?? 0,
                        Unit = Str(c, p, "unit", false), Label = Str(c, p, "label", false), Symbol = Str(c, p, "symbol", false)
                    });
                }

            var testIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (Arr(d, path, "tests", true) is { } tests)
            {
                if (tests.Count == 0) Error(path + ".tests", "At least one test is required.");
                for (var i = 0; i < tests.Count; i++)
                {
                    var p = $"{path}.tests[{i}]";
                    if (tests[i] is not JsonObject t) { Error(p, "Must be an object."); continue; }
                    def.Tests.Add(Test(t, p, testIds, def.Pages.Count > 0));
                }
            }

            if (Arr(d, path, "overrides", false) is { } overrides)
                for (var i = 0; i < overrides.Count; i++)
                {
                    var p = $"{path}.overrides[{i}]";
                    if (overrides[i] is not JsonObject l) { Error(p, "Must be an object."); continue; }
                    def.Overrides.Add(Layer(l, p));
                }

            return def;
        }

        private SuiteTest Test(JsonObject t, string path, HashSet<string>? testIds, bool hasPages = false)
        {
            Known(t, path, "id", "name", "section", "kind", "reference", "criteria", "inputs", "formula", "resultUnit",
                "decimals", "limits", "walkthrough", "sample", "when", "applies", "previousIds", "forEach");
            var test = new SuiteTest();
            var id = Str(t, path, "id", true);
            if (id is not null)
            {
                if (id.Length > MaxId || !IdPattern.IsMatch(id))
                    Error(path + ".id", $"The test id '{id}' must match ^[a-z][A-Za-z0-9]*$ and be at most {MaxId.ToString(CultureInfo.InvariantCulture)} characters.");
                if (testIds is not null && !testIds.Add(id)) Error(path + ".id", $"The test id '{id}' is used more than once.");
            }

            test.Id = id ?? string.Empty;
            test.Name = Str(t, path, "name", true, 200) ?? string.Empty;
            test.Section = Str(t, path, "section", false) ?? "General";
            var kind = Str(t, path, "kind", false) ?? SuiteTest.Numeric;
            if (kind != SuiteTest.Numeric && kind != SuiteTest.Checklist && kind != SuiteTest.Informational)
                Error(path + ".kind", "Must be \"numeric\", \"informational\" or \"checklist\".");
            test.Kind = kind;
            test.Reference = Str(t, path, "reference", false);
            test.Criteria = Str(t, path, "criteria", false);
            test.When = Str(t, path, "when", false);
            test.Applies = Str(t, path, "applies", false);
            test.PreviousIds = PreviousIdList(t, path);
            test.ForEach = Str(t, path, "forEach", false);
            if (test.ForEach is not null && !ForEachKinds.IsKnown(test.ForEach))
                Error(path + ".forEach", "Must be \"detector\", \"transducer\" or \"collimator\".");

            var inputIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (Arr(t, path, "inputs", true) is { } inputs)
            {
                if (inputs.Count == 0 && !hasPages) Error(path + ".inputs", "At least one input is required.");
                for (var i = 0; i < inputs.Count; i++)
                {
                    var p = $"{path}.inputs[{i}]";
                    if (inputs[i] is not JsonObject n) { Error(p, "Must be an object."); continue; }
                    Known(n, p, "id", "label", "unit", "nominal", "readings", "symbol", "dicom");
                    var inputId = Str(n, p, "id", true);
                    CheckName(p + ".id", inputId, "input id", inputIds);
                    test.Inputs.Add(new SuiteInput
                    {
                        Id = inputId ?? string.Empty, Label = Str(n, p, "label", true) ?? string.Empty,
                        Unit = Str(n, p, "unit", false), Nominal = Num(n, p, "nominal", false),
                        Readings = ReadingsRule(n, p), Symbol = Str(n, p, "symbol", false),
                        Dicom = Obj(n, p, "dicom", false)?.DeepClone() as JsonObject
                    });
                }
            }

            var checklist = kind == SuiteTest.Checklist;
            test.Formula = Str(t, path, "formula", !checklist);
            if (checklist && t.ContainsKey("formula")) Error(path + ".formula", "A checklist test has no formula.");
            test.ResultUnit = Str(t, path, "resultUnit", false);

            var decimals = Int(t, path, "decimals", false);
            if (decimals is < 0 or > 6) Error(path + ".decimals", "Must be from 0 to 6.");
            test.Decimals = decimals ?? 2;

            if (Obj(t, path, "limits", false) is { } l)
            {
                var p = path + ".limits";
                Known(l, p, "min", "max", "pass", "minExclusive", "maxExclusive");
                var limits = new SuiteLimits { Min = Str(l, p, "min", false), Max = Str(l, p, "max", false), Pass = Str(l, p, "pass", false),
                    MinExclusive = Bool(l, p, "minExclusive") ?? false, MaxExclusive = Bool(l, p, "maxExclusive") ?? false };
                if (limits.MinExclusive && limits.Min is null) Error(p + ".minExclusive", "Needs a min.");
                if (limits.MaxExclusive && limits.Max is null) Error(p + ".maxExclusive", "Needs a max.");
                if (checklist) Error(p, "A checklist test has no limits.");
                if (limits.Pass is not null && (limits.Min is not null || limits.Max is not null))
                    Error(p + ".pass", "Cannot be combined with min or max.");
                if (limits.Min is not null || limits.Max is not null || limits.Pass is not null) test.Limits = limits;
            }

            if (Obj(t, path, "walkthrough", false) is { } w) test.Walkthrough = Walkthrough(w, path + ".walkthrough");
            if (Obj(t, path, "sample", false) is { } s) test.Sample = Sample(s, path + ".sample");
            return test;
        }

        private static readonly Regex ReadingsPattern = new("^([1-9]|1[0-9]|20|n)$", RegexOptions.Compiled);

        /// <summary>The <c>readings</c> rule of an input: "1" to "20" or "n"; "1" is the default and is kept as absent.</summary>
        private string? ReadingsRule(JsonObject n, string path)
        {
            var rule = Str(n, path, "readings", false);
            if (rule is null) return null;
            if (!ReadingsPattern.IsMatch(rule))
            {
                Error(path + ".readings", "Must be \"1\" to \"20\" or \"n\".");
                return null;
            }

            return rule == "1" ? null : rule;
        }

        /// <summary>The <c>previousIds</c> of a test; each must follow the id rule. Null when there are none.</summary>
        private List<string>? PreviousIdList(JsonObject t, string path)
        {
            if (Arr(t, path, "previousIds", false) is not { } arr) return null;
            var result = new List<string>();
            for (var i = 0; i < arr.Count; i++)
            {
                var p = $"{path}.previousIds[{i.ToString(CultureInfo.InvariantCulture)}]";
                if (arr[i] is not JsonValue v || v.GetValueKind() != JsonValueKind.String) { Error(p, "Must be a string."); continue; }
                var id = v.GetValue<string>().Trim();
                if (id.Length > MaxId || !IdPattern.IsMatch(id))
                    Error(p, $"The previous id '{id}' must match ^[a-z][A-Za-z0-9]*$ and be at most {MaxId.ToString(CultureInfo.InvariantCulture)} characters.");
                else if (!result.Contains(id, StringComparer.Ordinal)) result.Add(id);
            }

            return result.Count == 0 ? null : result;
        }

        private TestWalkthrough Walkthrough(JsonObject w, string path)
        {
            Known(w, path, "purpose", "equipment", "steps", "notes", "manufacturerNotes");
            var result = new TestWalkthrough
            {
                Purpose = Str(w, path, "purpose", false),
                Equipment = StrList(w, path, "equipment"),
                Steps = Steps(w, path),
                Notes = StrList(w, path, "notes")
            };
            if (Arr(w, path, "manufacturerNotes", false) is { } notes)
                for (var i = 0; i < notes.Count; i++)
                {
                    var p = $"{path}.manufacturerNotes[{i}]";
                    if (notes[i] is not JsonObject n) { Error(p, "Must be an object."); continue; }
                    Known(n, p, "make", "model", "note");
                    result.ManufacturerNotes.Add(new ManufacturerNote
                    {
                        Make = Str(n, p, "make", true) ?? string.Empty,
                        Model = Str(n, p, "model", false),
                        Note = Str(n, p, "note", true) ?? string.Empty
                    });
                }

            return result;
        }

        /// <summary>
        /// The <c>steps</c> of a walkthrough: each is a string (text only; schema 1 and 2) or an object
        /// <c>{text, image, caption}</c> (schema 3). Blank text is dropped; a step with no text, image or caption is dropped.
        /// A caption without an image is kept as data.
        /// </summary>
        private List<WalkthroughStep> Steps(JsonObject w, string path)
        {
            var result = new List<WalkthroughStep>();
            if (Arr(w, path, "steps", false) is not { } arr) return result;
            for (var i = 0; i < arr.Count; i++)
            {
                var p = $"{Join(path, "steps")}[{i.ToString(CultureInfo.InvariantCulture)}]";
                if (arr[i] is JsonValue v && v.GetValueKind() == JsonValueKind.String)
                {
                    var text = v.GetValue<string>().Trim();
                    if (text.Length > 0) result.Add(WalkthroughStep.From(text));
                }
                else if (arr[i] is JsonObject o)
                {
                    Known(o, p, "text", "image", "caption");
                    var step = new WalkthroughStep
                    {
                        Text = Str(o, p, "text", false),
                        Image = Str(o, p, "image", false),
                        Caption = Str(o, p, "caption", false)
                    };
                    if (step.Text is not null || step.Image is not null || step.Caption is not null) result.Add(step);
                }
                else Error(p, "Must be a string or an object.");
            }

            return result;
        }

        private SuiteSample Sample(JsonObject s, string path)
        {
            Known(s, path, "spread", "bias", "absolute", "scale", "style");
            var sample = new SuiteSample();
            var spread = Num(s, path, "spread", false);
            if (spread is < 0) Error(path + ".spread", "Must be 0 or more.");
            sample.Spread = spread ?? 0.05;
            sample.Bias = Num(s, path, "bias", false) ?? 0;
            sample.Absolute = Bool(s, path, "absolute") ?? false;
            var scale = Num(s, path, "scale", false);
            if (scale is <= 0) Error(path + ".scale", "Must be more than 0.");
            sample.Scale = scale ?? 1;
            var style = Str(s, path, "style", false);
            if (style is not null && style != SuiteSample.LinearityStyle && style != SuiteSample.RepeatStyle)
                Error(path + ".style", "Must be null, \"linearity\" or \"repeat\".");
            sample.Style = style;
            return sample;
        }

        private OverrideLayer Layer(JsonObject l, string path)
        {
            Known(l, path, "make", "model", "note", "ops");
            var layer = new OverrideLayer
            {
                Make = Str(l, path, "make", true) ?? string.Empty,
                Model = Str(l, path, "model", false),
                Note = Str(l, path, "note", false)
            };
            if (Arr(l, path, "ops", true) is { } ops)
            {
                if (ops.Count == 0) Error(path + ".ops", "At least one op is required.");
                for (var i = 0; i < ops.Count; i++)
                {
                    var p = $"{path}.ops[{i}]";
                    if (ops[i] is not JsonObject o) { Error(p, "Must be an object."); continue; }
                    layer.Ops.Add(Op(o, p));
                }
            }

            return layer;
        }

        private OverrideOp Op(JsonObject o, string path)
        {
            Known(o, path, "op", "id", "test", "page", "after", "set");
            var op = new OverrideOp { Op = Str(o, path, "op", true) ?? string.Empty, Id = Str(o, path, "id", false), After = Str(o, path, "after", false) };
            if (op.Op.Length > 0 && op.Op is not (OverrideOp.Add or OverrideOp.Replace or OverrideOp.Remove or OverrideOp.Patch or OverrideOp.AddPage or OverrideOp.PatchPage or OverrideOp.RemovePage))
                Error(path + ".op", "Must be \"add\", \"replace\", \"remove\", \"patch\", \"addPage\", \"patchPage\" or \"removePage\".");
            if (Obj(o, path, "test", false) is { } test) op.Test = Test(test, path + ".test", null, _hasPages);
            if (Obj(o, path, "page", false) is { } page) op.Page = Page(page, path + ".page");
            if (Obj(o, path, "set", false) is { } set) op.Set = (JsonObject)set.DeepClone();

            var needsId = op.Op is OverrideOp.Replace or OverrideOp.Remove or OverrideOp.Patch or OverrideOp.PatchPage or OverrideOp.RemovePage;
            if (needsId && op.Id is null) Error(path + ".id", "This property is required.");
            if (op.Op is OverrideOp.Add or OverrideOp.Replace && o["test"] is null)
                Error(path + ".test", "This property is required.");
            if (op.Op is OverrideOp.Patch or OverrideOp.PatchPage && o["set"] is null)
                Error(path + ".set", "This property is required.");
            if (op.Op == OverrideOp.AddPage && o["page"] is null) Error(path + ".page", "This property is required.");
            return op;
        }
    }
}
