using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
namespace Olympus_2.Models.Testing.Suites;

public static partial class SuiteJson
{
    private static readonly JsonSerializerOptions PageJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };
    internal static JsonObject PageNode(SuitePage page)
    {
        var node = (JsonObject)JsonSerializer.SerializeToNode(page, PageJson)!;
        foreach (var table in node["tables"]!.AsArray())
            if (table?["import"] is JsonObject import && import["columns"] is JsonObject columns)
                import["columns"] = SortedClone(columns);
        return node;
    }

    internal static SuitePage ReadPageNode(JsonObject node, out IReadOnlyList<SuiteJsonIssue> errors)
    {
        var reader = new Reader();
        var page = reader.Page(JsonNode.Parse(node.ToJsonString())!.AsObject(), "page");
        errors = reader.Errors;
        return page;
    }

    private sealed partial class Reader
    {
        private List<T> Objects<T>(JsonObject o, string path, string key, bool required, Func<JsonObject, string, T> read)
        {
            var result = new List<T>();
            if (Arr(o, path, key, required) is not { } a) return result;
            for (var i = 0; i < a.Count; i++)
            {
                var p = Join(path, key) + $"[{i}]";
                if (a[i] is JsonObject item) result.Add(read(item, p));
                else Error(p, "Must be an object.");
            }
            return result;
        }
        public List<SuitePage> Pages(JsonObject d, string path) => Objects(d, path, "pages", false, Page);
        public SuitePage Page(JsonObject o, string p)
        {
            Known(o, p, "id", "name", "test", "tables", "cells");
            return new SuitePage { Id = Str(o, p, "id", true) ?? "", Name = Str(o, p, "name", true) ?? "",
                Test = Str(o, p, "test", false), Tables = Objects(o, p, "tables", false, Table), Cells = Objects(o, p, "cells", false, Cell) };
        }
        private PageTable Table(JsonObject o, string p)
        {
            Known(o, p, "id", "label", "rows", "rowLabel", "statColumns", "import", "columns");
            return new PageTable { Id = Str(o, p, "id", true) ?? "", Label = Str(o, p, "label", false),
                Rows = Obj(o, p, "rows", true) is { } rows ? Rows(rows, p + ".rows") : new(),
                RowLabel = Str(o, p, "rowLabel", false), StatColumns = Strings(o, p, "statColumns"),
                Import = Obj(o, p, "import", false) is { } import ? Import(import, p + ".import") : null,
                Columns = Objects(o, p, "columns", true, Column) };
        }
        private List<string>? Strings(JsonObject o, string p, string key)
        {
            if (!o.ContainsKey(key)) return null;
            var list = new List<string>();
            if (Arr(o, p, key, false) is not { } a) return list;
            for (var i = 0; i < a.Count; i++)
                if (a[i] is JsonValue v && v.TryGetValue<string>(out var s)) list.Add(s);
                else Error(Join(p, key) + $"[{i}]", "Must be a string.");
            return list;
        }
        private string Enum(JsonObject o, string p, string key, bool required, string fallback, params string[] values)
        {
            var s = Str(o, p, key, required) ?? fallback;
            if (!values.Contains(s, StringComparer.Ordinal)) Error(Join(p, key), "Must be one of: " + string.Join(", ", values) + ".");
            return s;
        }
        private PageRows Rows(JsonObject o, string p)
        {
            Known(o, p, "mode", "labels", "start", "maxRows");
            return new PageRows { Mode = Enum(o, p, "mode", true, PageRows.Fixed, PageRows.Fixed, PageRows.Open),
                Labels = Strings(o, p, "labels"), Start = Int(o, p, "start", false), MaxRows = Int(o, p, "maxRows", false) };
        }
        private PageImport Import(JsonObject o, string p)
        {
            Known(o, p, "columns", "rowHeader", "skipRows", "decimal");
            var result = new PageImport { RowHeader = Str(o, p, "rowHeader", false), SkipRows = Int(o, p, "skipRows", false),
                Decimal = o.ContainsKey("decimal") ? Enum(o, p, "decimal", false, "auto", "auto", "comma", "point") : null };
            if (Obj(o, p, "columns", false) is { } columns)
            {
                result.Columns = new();
                foreach (var pair in columns) result.Columns[pair.Key] = Strings(columns, p + ".columns", pair.Key) ?? new();
            }
            return result;
        }
        private List<JsonNode?>? Values(JsonObject o, string p, string key, string kind)
        {
            if (!o.ContainsKey(key)) return null;
            if (Arr(o, p, key, false) is not { } a) return null;
            for (var i = 0; i < a.Count; i++)
                if (a[i] is { } value && value.GetValueKind() != (kind is PageColumn.Reading or PageColumn.Calculated ? JsonValueKind.Number : JsonValueKind.String))
                    Error(Join(p, key) + $"[{i}]", kind is PageColumn.Reading or PageColumn.Calculated ? "Must be a number or null." : "Must be a string or null.");
            return a.Select(n => n?.DeepClone()).ToList();
        }
        private PageColumn Column(JsonObject o, string p)
        {
            Known(o, p, "id", "label", "unit", "kind", "formula", "decimals", "symbol", "items", "defaults", "demo");
            var kind = Enum(o, p, "kind", false, PageColumn.Reading, PageColumn.Reading, PageColumn.Calculated, PageColumn.Choice, PageColumn.Text);
            return new PageColumn { Id = Str(o, p, "id", true) ?? "", Label = Str(o, p, "label", false), Unit = Str(o, p, "unit", false), Kind = kind,
                Formula = Str(o, p, "formula", false), Decimals = Int(o, p, "decimals", false), Symbol = Str(o, p, "symbol", false),
                Items = Strings(o, p, "items"), Defaults = Values(o, p, "defaults", kind), Demo = Values(o, p, "demo", kind) };
        }
        private PageCell Cell(JsonObject o, string p)
        {
            Known(o, p, "id", "label", "unit", "kind", "formula", "decimals", "symbol", "demo");
            return new PageCell { Id = Str(o, p, "id", true) ?? "", Label = Str(o, p, "label", false), Unit = Str(o, p, "unit", false),
                Kind = Enum(o, p, "kind", false, PageColumn.Reading, PageColumn.Reading, PageColumn.Calculated), Formula = Str(o, p, "formula", false),
                Decimals = Int(o, p, "decimals", false), Symbol = Str(o, p, "symbol", false), Demo = Num(o, p, "demo", false) };
        }
    }
}
