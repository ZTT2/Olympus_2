using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Olympus_2.Data;
using Olympus_2.Models.Testing.Suites.Formulas;

namespace Olympus_2.Models.Testing.Suites;

/// <summary>
/// Per-component testing (architecture.md D119). A suite test marked <see cref="SuiteTest.ForEach"/> repeats once per fitted
/// component of that kind inside one test session: <see cref="Expand"/> turns it into one instance per component (test id
/// <c>testId@componentKey</c>, name <c>Test — Component (serial)</c>), or into one Not performed row when none is fitted.
/// The components and the hybrid model's values are kept in the session's unit attribute snapshot
/// (<see cref="ComponentsProperty"/>, <see cref="HybridProperty"/>), so reopening, amending and retesting give the same rows
/// and values whatever happens to the unit later.
/// </summary>
public static class ForEachExpander
{
    /// <summary>The snapshot property of the fitted components. Unit attribute keys never start with '@', so it can't clash with one.</summary>
    public const string ComponentsProperty = "@components";

    /// <summary>The snapshot property of the hybrid model's used values (a unit attribute named <c>hybrid</c> exists, hence the '@').</summary>
    public const string HybridProperty = "@hybrid";

    private const string HybridModelKey = "hybridModel";

    // ------------------------------------------------------------- what a modality offers

    /// <summary>The for-each kinds a suite of this modality may use: X-ray detectors in X-ray, transducers in Ultrasound, collimators in the NM gamma camera.</summary>
    public static IReadOnlyList<string> KindsFor(string? modality)
    {
        var group = ModalityGroup.ForModality(modality)?.Name;
        if (group == ModalityGroup.XRay) return new[] { ForEachKinds.Detector };
        if (group == ModalityGroup.Ultrasound) return new[] { ForEachKinds.Transducer };
        return Modalities.Normalize(modality) == Modalities.NMGammaCamera ? new[] { ForEachKinds.Collimator } : Array.Empty<string>();
    }

    /// <summary>The component catalogue of a for-each kind.</summary>
    public static ReferenceComponentKind ComponentKindOf(string kind) => kind switch
    {
        ForEachKinds.Detector => ReferenceComponentKind.XrayDetector,
        ForEachKinds.Transducer => ReferenceComponentKind.Transducer,
        _ => ReferenceComponentKind.Collimator
    };

    /// <summary>The for-each kind of a component catalogue.</summary>
    public static string KindOf(ReferenceComponentKind kind) => kind switch
    {
        ReferenceComponentKind.XrayDetector => ForEachKinds.Detector,
        ReferenceComponentKind.Transducer => ForEachKinds.Transducer,
        _ => ForEachKinds.Collimator
    };

    /// <summary>True when the modality's reference model has a hybrid CT / MR link (<c>hybridModel</c>).</summary>
    public static bool HasHybrid(string? modality) =>
        ReferenceModelSchema.FieldsFor(ModalityGroup.ForModality(modality)?.Name, Modalities.Normalize(modality))
            .Any(f => f.Kind == ReferenceFieldKind.Link && f.LinkTarget == ReferenceLinkTarget.Hybrid);

    /// <summary>The fields a component variable may read: make, model, serial, label, then the catalogue fields.</summary>
    public static IReadOnlyDictionary<string, UnitAttributeInfo> ComponentKeys(string kind)
    {
        var keys = new Dictionary<string, UnitAttributeInfo>(StringComparer.Ordinal)
        {
            ["make"] = new("Make", UnitAttributeKind.Text),
            ["model"] = new("Model", UnitAttributeKind.Text),
            ["serial"] = new("Serial number", UnitAttributeKind.Text),
            ["label"] = new("Label", UnitAttributeKind.Text)
        };
        foreach (var field in ReferenceModelSchema.ComponentFieldsFor(ReferenceComponents.LinkTargetOf(ComponentKindOf(kind))))
            if (field.Kind != ReferenceFieldKind.Link)
                keys.TryAdd(field.Key, new UnitAttributeInfo(field.Label, UnitAttributeReader.KindOf(field.Kind, field.NumericItems)));
        return keys;
    }

    /// <summary>The fields <c>{hybrid.key}</c> may read for this modality (CT for a gamma camera; CT and MR for PET), or null when it has no hybrid link.</summary>
    public static IReadOnlyDictionary<string, UnitAttributeInfo>? HybridKeys(string? modality)
    {
        if (!HasHybrid(modality)) return null;
        var keys = new Dictionary<string, UnitAttributeInfo>(StringComparer.Ordinal)
        {
            ["make"] = new("Make", UnitAttributeKind.Text),
            ["model"] = new("Model", UnitAttributeKind.Text)
        };
        foreach (var target in HybridModalities(modality))
            foreach (var field in ReferenceModelSchema.FieldsFor(ModalityGroup.ForModality(target)?.Name, target))
                if (field.Kind != ReferenceFieldKind.Link)
                    keys.TryAdd(field.Key, new UnitAttributeInfo(field.Label, UnitAttributeReader.KindOf(field.Kind, field.NumericItems)));
        return keys;
    }

    /// <summary>Everything the validator needs for this modality's component and hybrid variables.</summary>
    public static ForEachKeys KeysFor(string? modality) => new()
    {
        Components = KindsFor(modality).ToDictionary(k => k, k => ComponentKeys(k), StringComparer.Ordinal),
        Hybrid = HybridKeys(modality)
    };

    private static IEnumerable<string> HybridModalities(string? modality) =>
        Modalities.Normalize(modality) == Modalities.NMPET ? new[] { Modalities.CT, Modalities.MRI } : new[] { Modalities.CT };

    // ------------------------------------------------------------- live values

    /// <summary>The reference model the unit's own reference model names in <c>hybridModel</c>, or null.</summary>
    public static ReferenceModel? HybridModelOf(Units unit)
    {
        var own = ReferenceDataManager.GetReferenceModel(unit.ReferenceModelID);
        var uid = ReferenceModelSchema.SplitList(own?[HybridModelKey]).FirstOrDefault();
        return ReferenceDataManager.GetReferenceModelByUid(uid);
    }

    /// <summary>The hybrid model's values as unit-dictionary entries (<c>hybrid.key</c>); empty when the unit has no hybrid model.</summary>
    public static IReadOnlyDictionary<string, UnitAttributeValue> HybridValues(Units unit)
    {
        var values = new Dictionary<string, UnitAttributeValue>(StringComparer.Ordinal);
        if (!HasHybrid(unit.Modality) || HybridModelOf(unit) is not { } model) return values;
        values[ForEachKinds.HybridValueKey("make")] = new("Make", UnitAttributeReader.TextValue(model.Make));
        values[ForEachKinds.HybridValueKey("model")] = new("Model", UnitAttributeReader.TextValue(model.Model));
        foreach (var field in ReferenceModelSchema.FieldsFor(model.Modality, model.UnitType))
            if (field.Kind != ReferenceFieldKind.Link)
                values.TryAdd(ForEachKinds.HybridValueKey(field.Key),
                    new UnitAttributeValue(field.Label, UnitAttributeReader.ValueOf(field.Kind, field.NumericItems, model[field.Key])));
        return values;
    }

    // ------------------------------------------------------------- the snapshot

    /// <summary>
    /// Adds the fitted components of every for-each kind the resolved suite uses (all their fields, in fitted order) and the
    /// hybrid values the definition reads to a unit attribute snapshot. Returns the snapshot unchanged when neither is used.
    /// </summary>
    public static string? WithComponents(string? snapshot, Units unit, ResolvedSuite resolved, SuiteDefinition definition,
        IReadOnlyDictionary<string, UnitAttributeValue>? liveValues = null)
    {
        var kinds = resolved.TestList.Select(t => t.ForEach).Where(ForEachKinds.IsKnown).Distinct(StringComparer.Ordinal).ToList();
        var hybridKeys = UsedHybridKeys(definition);
        if (kinds.Count == 0 && hybridKeys.Count == 0) return snapshot;
        var root = Parse(snapshot) ?? new JsonObject();
        if (kinds.Count > 0)
        {
            var components = new JsonObject();
            foreach (var fitted in unit.id is { } id ? ReferenceComponents.GetFitted(id) : new List<UnitComponent>())
            {
                if (fitted.Component is not { } component || !kinds.Contains(KindOf(component.Kind))) continue;
                var values = new JsonObject();
                foreach (var field in component.Fields.Where(f => f.Kind != ReferenceFieldKind.Link))
                    values[field.Key] = UnitAttributeReader.ToNode(UnitAttributeReader.ValueOf(field.Kind, field.NumericItems, component[field.Key]));
                components[fitted.Key] = new JsonObject
                {
                    ["kind"] = KindOf(component.Kind), ["make"] = component.Make, ["model"] = component.Model,
                    ["serial"] = Blank(fitted.SerialNumber), ["label"] = Blank(fitted.Label), ["values"] = values
                };
            }

            root[ComponentsProperty] = components;
        }

        if (hybridKeys.Count > 0)
        {
            var live = liveValues ?? HybridValues(unit);
            var hybrid = new JsonObject();
            foreach (var key in hybridKeys)
                hybrid[key] = UnitAttributeReader.ToNode(live.TryGetValue(ForEachKinds.HybridValueKey(key), out var value) ? value.Value : null);
            root[HybridProperty] = hybrid;
        }

        return root.ToJsonString();
    }

    /// <summary>One fitted component as the snapshot keeps it.</summary>
    public sealed record SnapshotComponent(string Key, string Kind, string? Make, string? Model, string? Serial, string? Label)
    {
        /// <summary>"Label (serial)" or "Make Model (serial)".</summary>
        public string DisplayName
        {
            get
            {
                var name = !string.IsNullOrWhiteSpace(Label) ? Label!.Trim() : $"{Make} {Model}".Trim();
                if (name.Length == 0) name = ForEachKinds.Plural(Kind);
                return string.IsNullOrWhiteSpace(Serial) ? name : $"{name} ({Serial!.Trim()})";
            }
        }
    }

    /// <summary>The components a snapshot holds, in fitted order; empty for none or unreadable JSON.</summary>
    public static IReadOnlyList<SnapshotComponent> ComponentsOf(string? snapshot)
    {
        var list = new List<SnapshotComponent>();
        if (Parse(snapshot)?[ComponentsProperty] is not JsonObject components) return list;
        foreach (var (key, node) in components)
        {
            if (node is not JsonObject c || Text(c["kind"]) is not { } kind || !ForEachKinds.IsKnown(kind)) continue;
            list.Add(new SnapshotComponent(key, kind, Text(c["make"]), Text(c["model"]), Text(c["serial"]), Text(c["label"])));
        }

        return list;
    }

    // ------------------------------------------------------------- expansion

    /// <summary>
    /// The resolved suite with each for-each test replaced by its instances, from the snapshot's components: one per component of
    /// its kind, or one Not performed row (its own id, <see cref="SuiteTest.ComponentKey"/> empty) when none is fitted. The suite
    /// itself when it has no for-each test.
    /// </summary>
    public static ResolvedSuite Expand(ResolvedSuite resolved, string? snapshot)
    {
        if (!resolved.Tests.Any(t => ForEachKinds.IsKnown(t.Test.ForEach))) return resolved;
        var components = ComponentsOf(snapshot);
        var tests = new List<ResolvedTest>();
        foreach (var entry in resolved.Tests)
        {
            var test = entry.Test;
            if (!ForEachKinds.IsKnown(test.ForEach) || test.IsInstance)
            {
                tests.Add(entry);
                continue;
            }

            var fitted = components.Where(c => c.Kind == test.ForEach).ToList();
            if (fitted.Count == 0)
            {
                tests.Add(entry with { Test = Instance(test, string.Empty, test.Name) });
                continue;
            }

            foreach (var component in fitted)
                tests.Add(entry with { Test = Instance(test, component.Key, $"{test.Name} — {component.DisplayName}") });
        }

        return new ResolvedSuite
        {
            Scope = resolved.Scope, Make = resolved.Make, Model = resolved.Model, Equipment = resolved.Equipment,
            GeneralNotes = resolved.GeneralNotes, Constants = resolved.Constants, Pages = resolved.Pages, Tests = tests,
            Problems = resolved.Problems, Notices = resolved.Notices, LeftOutIds = resolved.LeftOutIds
        };
    }

    /// <summary>The component key of the sample component the designer's live preview uses.</summary>
    public const string SampleKey = "sample";

    /// <summary>
    /// A snapshot for the designer's live preview: <paramref name="snapshot"/> plus one sample component of <paramref name="kind"/>
    /// (key <see cref="SampleKey"/>; make, model, serial and label are read from <paramref name="componentValues"/> like the other
    /// fields) and the sample hybrid values. Expanding a suite with it gives the test one instance, <c>testId@sample</c>.
    /// </summary>
    public static string? SampleSnapshot(string? snapshot, string? kind, IReadOnlyDictionary<string, FormulaValue?> componentValues,
        IReadOnlyDictionary<string, FormulaValue?> hybridValues)
    {
        if (!ForEachKinds.IsKnown(kind) && hybridValues.Count == 0) return snapshot;
        var root = Parse(snapshot) ?? new JsonObject();
        if (ForEachKinds.IsKnown(kind))
        {
            var sample = new JsonObject { ["kind"] = kind };
            var values = new JsonObject();
            foreach (var (key, value) in componentValues)
                if (key is "make" or "model" or "serial" or "label") sample[key] = UnitAttributeReader.ToNode(value);
                else values[key] = UnitAttributeReader.ToNode(value);
            sample["values"] = values;
            root[ComponentsProperty] = new JsonObject { [SampleKey] = sample };
        }

        if (hybridValues.Count > 0)
        {
            var hybrid = new JsonObject();
            foreach (var (key, value) in hybridValues) hybrid[key] = UnitAttributeReader.ToNode(value);
            root[HybridProperty] = hybrid;
        }

        return root.ToJsonString();
    }

    private static SuiteTest Instance(SuiteTest test, string componentKey, string name)
    {
        var copy = SuiteResolver.Clone(test);
        copy.ComponentKey = componentKey;
        copy.Name = name;
        if (componentKey.Length == 0) return copy;
        copy.Id = ForEachKinds.InstanceId(test.Id, componentKey);
        copy.PreviousIds = test.PreviousIds?.Select(p => ForEachKinds.InstanceId(p, componentKey)).ToList();
        return copy;
    }

    // ------------------------------------------------------------- helpers

    /// <summary>The hybrid keys the formulas, limits and conditions of a definition read (including its override layers).</summary>
    public static IReadOnlyCollection<string> UsedHybridKeys(SuiteDefinition definition) =>
        UnitAttributeReader.UsedKeys(definition, VariableKind.Hybrid);

    private static JsonObject? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { return JsonNode.Parse(json) as JsonObject; }
        catch (System.Text.Json.JsonException) { return null; }
    }

    private static string? Text(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<string>(out var text) && !string.IsNullOrWhiteSpace(text) ? text : null;

    private static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
