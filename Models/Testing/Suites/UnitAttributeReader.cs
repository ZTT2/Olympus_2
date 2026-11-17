using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Olympus_2.Models.Testing.Suites.Formulas;

namespace Olympus_2.Models.Testing.Suites;

/// <summary>
/// Reads the unit attributes a suite formula, limit or condition may use as <c>{unit.&lt;key&gt;}</c> (Stage B spec §5):
/// <c>make</c>, <c>model</c>, <c>serial</c> from the unit record and every reference-model field of the unit's modality
/// group, and turns them into the snapshot stored in <c>TestSessions.UnitAttributes</c>.
/// </summary>
public static class UnitAttributeReader
{
    private static readonly (string Key, string Label, UnitAttributeKind Kind)[] UnitRecordKeys =
    {
        ("make", "Make", UnitAttributeKind.Text), ("model", "Model", UnitAttributeKind.Text),
        ("serial", "Serial number", UnitAttributeKind.Text), ("manufactureDate", "Manufacture date", UnitAttributeKind.Number)
    };

    /// <summary>A date as the number a formula compares: yyyymmdd (10 June 2006 is 20060610).</summary>
    public static double DateNumber(DateTime date) => date.Year * 10000 + date.Month * 100 + date.Day;

    /// <summary>
    /// The attribute values of a unit, given its linked reference model (null when it has none: the reference-model keys
    /// then have no value). Number fields parse invariantly; Yes/No is boolean; Choice and Text are text.
    /// </summary>
    public static IReadOnlyDictionary<string, UnitAttributeValue> ValuesFor(Units unit, ReferenceModel? referenceModel)
    {
        var values = new Dictionary<string, UnitAttributeValue>(StringComparer.Ordinal)
        {
            ["make"] = new("Make", TextValue(unit.Make)),
            ["model"] = new("Model", TextValue(unit.Model)),
            ["serial"] = new("Serial number", TextValue(unit.SerialNumber)),
            ["manufactureDate"] = new("Manufacture date",
                unit.ManufactureDate is { } made ? FormulaValue.Of(DateNumber(made)) : null)
        };
        var group = ModalityGroup.ForModality(unit.Modality)?.Name;
        var unitType = Olympus_2.Data.Modalities.Normalize(unit.Modality);
        foreach (var field in ReferenceModelSchema.FieldsFor(group, unitType))
        {
            if (values.ContainsKey(field.Key) || field.Kind == ReferenceFieldKind.Link) continue;
            values[field.Key] = new UnitAttributeValue(field.Label, ValueOf(field.Kind, field.NumericItems, referenceModel?[field.Key]));
        }

        // Keys of earlier field lists stay readable (D116): derived from the fields that replaced them, else the stored value.
        foreach (var retired in ReferenceModelSchema.RetiredKeysFor(group, unitType))
            if (!values.ContainsKey(retired.Key))
                values[retired.Key] = new UnitAttributeValue(retired.Label,
                    ValueOf(retired.Kind, false, referenceModel is null ? null : retired.Derive(referenceModel)));

        return values;
    }

    /// <summary>The attribute values of a unit, looking up its linked reference model (<c>Units.ReferenceModelID</c>).</summary>
    public static IReadOnlyDictionary<string, UnitAttributeValue> ValuesFor(Units unit)
    {
        var values = new Dictionary<string, UnitAttributeValue>(
            ValuesFor(unit, ReferenceDataManager.GetReferenceModel(unit.ReferenceModelID)), StringComparer.Ordinal);
        foreach (var (key, value) in FleetAverages.For(unit)) values[key] = value;
        return values;
    }

    /// <summary>The attribute keys a suite of this modality may read, with their labels and kinds.</summary>
    public static IReadOnlyDictionary<string, UnitAttributeInfo> KeysFor(string? modality)
    {
        var keys = new Dictionary<string, UnitAttributeInfo>(StringComparer.Ordinal);
        foreach (var (key, label, kind) in UnitRecordKeys) keys[key] = new UnitAttributeInfo(label, kind);
        var group = ModalityGroup.ForModality(modality)?.Name;
        var unitType = Olympus_2.Data.Modalities.Normalize(modality);
        foreach (var field in ReferenceModelSchema.FieldsFor(group, unitType))
            if (field.Kind != ReferenceFieldKind.Link)
                keys.TryAdd(field.Key, new UnitAttributeInfo(field.Label, KindOf(field.Kind, field.NumericItems)));
        foreach (var retired in ReferenceModelSchema.RetiredKeysFor(group, unitType))
            keys.TryAdd(retired.Key, new UnitAttributeInfo(retired.Label, KindOf(retired.Kind, false)));
        return keys;
    }

    /// <summary>The label of a key in any modality group (the first one found), or null when no group has it.</summary>
    internal static string? LabelFor(string key)
    {
        foreach (var (k, label, _) in UnitRecordKeys)
            if (k == key) return label;
        foreach (var group in ModalityGroup.All)
        {
            foreach (var field in ReferenceModelSchema.AllFieldsFor(group.Name))
                if (field.Key == key) return field.Label;
            foreach (var retired in ReferenceModelSchema.RetiredKeysFor(group.Name))
                if (retired.Key == key) return retired.Label;
        }

        return null;
    }

    /// <summary>The snapshot JSON: an object of only the <paramref name="usedKeys"/> (number, boolean, string, or null when missing); null when no key is used.</summary>
    public static string? ToSnapshot(IReadOnlyDictionary<string, UnitAttributeValue> values, IEnumerable<string> usedKeys)
    {
        var snapshot = new JsonObject();
        foreach (var key in usedKeys.Distinct(StringComparer.Ordinal).OrderBy(k => k, StringComparer.Ordinal))
        {
            JsonNode? node = null;
            if (values.TryGetValue(key, out var attribute) && attribute.Value is { } value)
            {
                if (value.IsText) node = JsonValue.Create(value.Text);
                else if (value.IsList) node = new JsonArray(value.List.Select(n => (JsonNode?)JsonValue.Create(n)).ToArray());
                else if (value.IsBoolean) node = JsonValue.Create(value.Boolean);
                else if (value.IsNumber) node = JsonValue.Create(value.Number);
            }

            snapshot[key] = node;
        }

        return snapshot.Count == 0 ? null : snapshot.ToJsonString();
    }

    /// <summary>Reads a stored snapshot back into attribute values, with labels from the modality's keys; an empty set for null or unreadable JSON.</summary>
    public static IReadOnlyDictionary<string, UnitAttributeValue> FromSnapshot(string? json, string? modality)
    {
        var values = new Dictionary<string, UnitAttributeValue>(StringComparer.Ordinal);
        if (string.IsNullOrWhiteSpace(json)) return values;
        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object) return values;
            var keys = KeysFor(modality);
            foreach (var property in document.RootElement.EnumerateObject())
            {
                var label = keys.TryGetValue(property.Name, out var info) ? info.Label : LabelFor(property.Name) ?? property.Name;
                FormulaValue? value = null;
                switch (property.Value.ValueKind)
                {
                    case JsonValueKind.Number when property.Value.TryGetDouble(out var number) && double.IsFinite(number):
                        value = FormulaValue.Of(number);
                        break;
                    case JsonValueKind.True:
                        value = FormulaValue.Of(true);
                        break;
                    case JsonValueKind.False:
                        value = FormulaValue.Of(false);
                        break;
                    case JsonValueKind.String:
                        value = FormulaValue.Of(property.Value.GetString() ?? string.Empty);
                        break;
                    case JsonValueKind.Array:
                        value = FormulaValue.Of(property.Value.EnumerateArray()
                            .Where(e => e.ValueKind == JsonValueKind.Number && e.TryGetDouble(out var n) && double.IsFinite(n))
                            .Select(e => e.GetDouble()).ToArray());
                        break;
                }

                values[property.Name] = new UnitAttributeValue(label, value);
            }
        }
        catch (JsonException)
        {
            return new Dictionary<string, UnitAttributeValue>(StringComparer.Ordinal);
        }

        return values;
    }

    /// <summary>The unit-attribute keys the formulas, limits and conditions of a suite definition read (including its override layers).</summary>
    public static IReadOnlyCollection<string> UsedKeys(SuiteDefinition definition)
    {
        var keys = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var test in definition.Tests) Collect(test, keys);
        foreach (var page in definition.Pages) Collect(page,keys);
        foreach (var layer in definition.Overrides)
            foreach (var op in layer.Ops)
            {
                if (op.Test is { } test) Collect(test, keys);
                if (op.Page is { } page) Collect(page,keys);
                if (op.Set is { } set) CollectPatch(set, keys);
            }

        return keys.ToList();
    }

    private static void Collect(SuitePage page,ISet<string> keys)
    {
        foreach (var table in page.Tables) foreach (var column in table.Columns) Collect(column.Formula,keys);
        foreach (var cell in page.Cells) Collect(cell.Formula,keys);
    }

    private static void Collect(SuiteTest test, ISet<string> keys)
    {
        Collect(test.Formula, keys);
        Collect(test.When, keys);
        Collect(test.Applies, keys);
        Collect(test.Limits?.Min, keys);
        Collect(test.Limits?.Max, keys);
        Collect(test.Limits?.Pass, keys);
    }

    private static void CollectPatch(JsonNode? node, ISet<string> keys)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (var (name, child) in obj)
                {
                    var isFormula = name.ToLowerInvariant() is "formula" or "when" or "applies" or "min" or "max" or "pass";
                    if (isFormula && child is JsonValue value && value.TryGetValue<string>(out var text))
                        Collect(text, keys);
                    else
                        CollectPatch(child, keys);
                }

                break;
            case JsonArray array:
                foreach (var child in array) CollectPatch(child, keys);
                break;
        }
    }

    private static void Collect(string? formula, ISet<string> keys)
    {
        if (string.IsNullOrWhiteSpace(formula)) return;
        var parsed = FormulaParser.Parse(formula);
        if (parsed.Root is null) return;
        FormulaWalker.Walk(parsed.Root, e =>
        {
            if (e is VariableExpr { Kind: VariableKind.Unit } v) keys.Add(v.Name);
            else if (e is VariableExpr { Kind: VariableKind.Fleet } f) keys.Add(FleetAverages.Key(f.Name, f.Property ?? string.Empty));
        });
    }

    private static UnitAttributeKind KindOf(ReferenceFieldKind kind, bool numericItems) => kind switch
    {
        ReferenceFieldKind.Number => UnitAttributeKind.Number,
        ReferenceFieldKind.YesNo => UnitAttributeKind.Boolean,
        ReferenceFieldKind.List when numericItems => UnitAttributeKind.List,
        _ => UnitAttributeKind.Text
    };

    /// <summary>A stored field value as a formula value: numbers parse invariantly, Yes/No is boolean, a number list is a list, the rest text.</summary>
    private static FormulaValue? ValueOf(ReferenceFieldKind kind, bool numericItems, string? text) => kind switch
    {
        ReferenceFieldKind.Number => ReadingKeys.ParseNumber(text) is { } number ? FormulaValue.Of(number) : null,
        ReferenceFieldKind.YesNo => YesNo(text),
        ReferenceFieldKind.List when numericItems => ReferenceModelSchema.NumbersOf(text) is { Count: > 0 } list ? FormulaValue.Of(list) : null,
        _ => TextValue(text)
    };

    private static FormulaValue? TextValue(string? text) =>
        string.IsNullOrWhiteSpace(text) ? null : FormulaValue.Of(text.Trim());

    private static FormulaValue? YesNo(string? text) => text?.Trim().ToLowerInvariant() switch
    {
        "yes" => FormulaValue.Of(true),
        "no" => FormulaValue.Of(false),
        _ => null
    };
}
