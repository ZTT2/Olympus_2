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
        ("make", "Make", UnitAttributeKind.Text), ("brand", "Brand", UnitAttributeKind.Text), ("model", "Model", UnitAttributeKind.Text),
        ("serial", "Serial number", UnitAttributeKind.Text), ("manufactureDate", "Manufacture date", UnitAttributeKind.Number),
        (JurisdictionKey, "Jurisdiction", UnitAttributeKind.Text), (CountryKey, "Country", UnitAttributeKind.Text), (StateKey, "State or region", UnitAttributeKind.Text)
    };

    /// <summary>The unit's jurisdiction code (<c>US-TX</c>; <see cref="Compliance.UnitJurisdiction"/>).</summary>
    public const string JurisdictionKey = "jurisdiction";

    /// <summary>The code of the unit's country (<c>US</c>).</summary>
    public const string CountryKey = "country";

    /// <summary>The name of the unit's state or region ("Texas"); no value when the site has none.</summary>
    public const string StateKey = "state";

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
            ["brand"] = new("Brand", TextValue(string.IsNullOrWhiteSpace(unit.Make) ? null : MakeNames.Brand(unit.Make))),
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
        foreach (var (key, value) in ForEachExpander.HybridValues(unit)) values[key] = value;
        foreach (var (key, value) in JurisdictionValues(Compliance.UnitJurisdiction.CodeOf(unit))) values[key] = value;
        return UnitFeatures.Overlay(values, unit);   // what the unit itself has or lacks (Q11) wins over its model
    }

    /// <summary>
    /// The jurisdiction attributes of a unit whose jurisdiction code is <paramref name="code"/>: the code, its country's code and its region's name. A missing
    /// value (no site, or a site without a state) makes a formula that reads it say so (E310) rather than guess.
    /// </summary>
    public static IEnumerable<KeyValuePair<string, UnitAttributeValue>> JurisdictionValues(string? code)
    {
        var chain = Compliance.RegulationLibrary.Chain(code);
        var region = chain.FirstOrDefault(j => !j.IsCountry && !j.IsUnion);
        var country = chain.FirstOrDefault(j => j.IsCountry);
        yield return new(JurisdictionKey, new UnitAttributeValue("Jurisdiction", TextValue(chain.Count > 0 ? chain[0].Code : null)));
        yield return new(CountryKey, new UnitAttributeValue("Country", TextValue(country?.Code)));
        yield return new(StateKey, new UnitAttributeValue("State or region", TextValue(region?.Name)));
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
            snapshot[key] = ToNode(values.TryGetValue(key, out var attribute) ? attribute.Value : null);
        }

        UnitFeatures.WriteTo(snapshot, values);
        return snapshot.Count == 0 ? null : snapshot.ToJsonString();
    }

    /// <summary>A formula value as snapshot JSON: number, boolean, string, number array, or null.</summary>
    internal static JsonNode? ToNode(FormulaValue? value)
    {
        if (value is not { } v) return null;
        if (v.IsText) return JsonValue.Create(v.Text);
        if (v.IsList) return new JsonArray(v.List.Select(n => (JsonNode?)JsonValue.Create(n)).ToArray());
        if (v.IsBoolean) return JsonValue.Create(v.Boolean);
        return v.IsNumber ? JsonValue.Create(v.Number) : null;
    }

    private static FormulaValue? FromNode(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Number when element.TryGetDouble(out var number) && double.IsFinite(number) => FormulaValue.Of(number),
        JsonValueKind.True => FormulaValue.Of(true),
        JsonValueKind.False => FormulaValue.Of(false),
        JsonValueKind.String => FormulaValue.Of(element.GetString() ?? string.Empty),
        JsonValueKind.Array => FormulaValue.Of(element.EnumerateArray()
            .Where(e => e.ValueKind == JsonValueKind.Number && e.TryGetDouble(out var n) && double.IsFinite(n))
            .Select(e => e.GetDouble()).ToArray()),
        _ => null
    };

    /// <summary>
    /// The <c>@components</c> and <c>@hybrid</c> objects of a snapshot (architecture.md D119) as unit-dictionary entries:
    /// <c>@componentKey.field</c> and <c>hybrid.field</c> (<see cref="ForEachKinds"/>).
    /// </summary>
    private static void ReadForEach(JsonProperty property, string? modality, Dictionary<string, UnitAttributeValue> values)
    {
        if (property.Value.ValueKind != JsonValueKind.Object) return;
        if (property.Name == ForEachExpander.HybridProperty)
        {
            var keys = ForEachExpander.HybridKeys(modality);
            foreach (var field in property.Value.EnumerateObject())
                values[ForEachKinds.HybridValueKey(field.Name)] = new UnitAttributeValue(
                    keys?.TryGetValue(field.Name, out var info) == true ? info.Label : field.Name, FromNode(field.Value));
            return;
        }

        if (property.Name != ForEachExpander.ComponentsProperty) return;
        foreach (var component in property.Value.EnumerateObject())
        {
            if (component.Value.ValueKind != JsonValueKind.Object) continue;
            var kind = component.Value.TryGetProperty("kind", out var k) && k.ValueKind == JsonValueKind.String ? k.GetString() : null;
            if (!ForEachKinds.IsKnown(kind)) continue;
            var keys = ForEachExpander.ComponentKeys(kind!);
            string Label(string field) => keys.TryGetValue(field, out var info) ? info.Label : field;
            foreach (var field in new[] { "make", "model", "serial", "label" })
                values[ForEachKinds.ComponentValueKey(component.Name, field)] = new UnitAttributeValue(Label(field),
                    component.Value.TryGetProperty(field, out var text) ? FromNode(text) : null);
            if (component.Value.TryGetProperty("values", out var fields) && fields.ValueKind == JsonValueKind.Object)
                foreach (var field in fields.EnumerateObject())
                    values[ForEachKinds.ComponentValueKey(component.Name, field.Name)] = new UnitAttributeValue(Label(field.Name), FromNode(field.Value));
        }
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
                if (property.Name.StartsWith('@'))
                {
                    if (property.Name == UnitFeatures.SnapshotProperty) UnitFeatures.ReadFrom(property.Value, values);
                    ReadForEach(property, modality, values);
                    continue;
                }

                var label = keys.TryGetValue(property.Name, out var info) ? info.Label : LabelFor(property.Name) ?? property.Name;
                values[property.Name] = new UnitAttributeValue(label, FromNode(property.Value));
            }
        }
        catch (JsonException)
        {
            return new Dictionary<string, UnitAttributeValue>(StringComparer.Ordinal);
        }

        return values;
    }

    /// <summary>The unit-attribute keys the formulas, limits and conditions of a suite definition read (including its override layers).</summary>
    public static IReadOnlyCollection<string> UsedKeys(SuiteDefinition definition) => UsedKeys(definition, VariableKind.Unit);

    /// <summary>
    /// The keys of one variable family that a suite definition reads: <see cref="VariableKind.Unit"/> (with the fleet keys, which
    /// unit attributes carry), <see cref="VariableKind.Hybrid"/> or <see cref="VariableKind.Component"/>.
    /// </summary>
    internal static IReadOnlyCollection<string> UsedKeys(SuiteDefinition definition, VariableKind family)
    {
        var keys = new SortedSet<string>(StringComparer.Ordinal);
        void Add(string? formula) => Collect(formula, family, keys);
        foreach (var test in definition.Tests) Collect(test, Add);
        foreach (var page in definition.Pages) Collect(page, Add);
        foreach (var layer in definition.Overrides)
            foreach (var op in layer.Ops)
            {
                if (op.Test is { } test) Collect(test, Add);
                if (op.Page is { } page) Collect(page, Add);
                if (op.Set is { } set) CollectPatch(set, Add);
            }

        // Authority limits of a jurisdiction are chosen by the unit's: the session's snapshot keeps it, so a retest chooses the same.
        if (family == VariableKind.Unit && definition.Tests.Concat(definition.Overrides.SelectMany(l => l.Ops).Select(o => o.Test).OfType<SuiteTest>())
                .Any(t => t.AuthorityLimits?.Any(a => a.Jurisdiction is not null) == true)
            || definition.Overrides.SelectMany(l => l.Ops).Any(o => o.Set?["authorityLimits"] is System.Text.Json.Nodes.JsonArray patched
                && patched.OfType<System.Text.Json.Nodes.JsonObject>().Any(a => a["jurisdiction"] is not null)))
            keys.Add(JurisdictionKey);
        return keys.ToList();
    }

    private static void Collect(SuitePage page, Action<string?> add)
    {
        foreach (var table in page.Tables) foreach (var column in table.Columns) add(column.Formula);
        foreach (var cell in page.Cells) add(cell.Formula);
    }

    private static void Collect(SuiteTest test, Action<string?> add)
    {
        add(test.Formula);
        add(test.When);
        add(test.Applies);
        add(test.Limits?.Min);
        add(test.Limits?.Max);
        add(test.Limits?.Pass);
        foreach (var formula in test.AuthorityLimitFormulas) add(formula);
    }

    private static void CollectPatch(JsonNode? node, Action<string?> add)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (var (name, child) in obj)
                {
                    var isFormula = name.ToLowerInvariant() is "formula" or "when" or "applies" or "min" or "max" or "pass";
                    if (isFormula && child is JsonValue value && value.TryGetValue<string>(out var text))
                        add(text);
                    else
                        CollectPatch(child, add);
                }

                break;
            case JsonArray array:
                foreach (var child in array) CollectPatch(child, add);
                break;
        }
    }

    private static void Collect(string? formula, VariableKind family, ISet<string> keys)
    {
        if (string.IsNullOrWhiteSpace(formula)) return;
        var parsed = FormulaParser.Parse(formula);
        if (parsed.Root is null) return;
        FormulaWalker.Walk(parsed.Root, e =>
        {
            if (e is not VariableExpr v) return;
            if (v.Kind == family) keys.Add(v.Name);
            else if (family == VariableKind.Unit && v.Kind == VariableKind.Fleet) keys.Add(FleetAverages.Key(v.Name, v.Property ?? string.Empty));
        });
    }

    internal static UnitAttributeKind KindOf(ReferenceFieldKind kind, bool numericItems) => kind switch
    {
        ReferenceFieldKind.Number => UnitAttributeKind.Number,
        ReferenceFieldKind.YesNo => UnitAttributeKind.Boolean,
        ReferenceFieldKind.List when numericItems => UnitAttributeKind.List,
        _ => UnitAttributeKind.Text
    };

    /// <summary>A stored field value as a formula value: numbers parse invariantly, Yes/No is boolean, a number list is a list, the rest text.</summary>
    internal static FormulaValue? ValueOf(ReferenceFieldKind kind, bool numericItems, string? text) => kind switch
    {
        ReferenceFieldKind.Number => ReadingKeys.ParseNumber(text) is { } number ? FormulaValue.Of(number) : null,
        ReferenceFieldKind.YesNo => YesNo(text),
        ReferenceFieldKind.List when numericItems => ReferenceModelSchema.NumbersOf(text) is { Count: > 0 } list ? FormulaValue.Of(list) : null,
        _ => TextValue(text)
    };

    internal static FormulaValue? TextValue(string? text) =>
        string.IsNullOrWhiteSpace(text) ? null : FormulaValue.Of(text.Trim());

    private static FormulaValue? YesNo(string? text) => text?.Trim().ToLowerInvariant() switch
    {
        "yes" => FormulaValue.Of(true),
        "no" => FormulaValue.Of(false),
        _ => null
    };
}
