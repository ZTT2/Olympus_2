using System;
using System.Collections.Generic;
using Olympus_2.Models.Testing.Suites.Formulas;

namespace Olympus_2.Models.Testing.Suites;

/// <summary>
/// Reads the unit attributes a suite formula, limit or condition may use as <c>{unit.&lt;key&gt;}</c> (Stage B spec §5):
/// <c>make</c>, <c>model</c>, <c>serial</c> from the unit record and every reference-model field of the unit's modality
/// group, and turns them into the snapshot stored in <c>TestSessions.UnitAttributes</c>.
/// </summary>
public static class UnitAttributeReader
{
    /// <summary>
    /// The attribute values of a unit, given its linked reference model (null when it has none: the reference-model keys
    /// then have no value). Number fields parse invariantly; Yes/No is boolean; Choice and Text are text.
    /// </summary>
    public static IReadOnlyDictionary<string, UnitAttributeValue> ValuesFor(Units unit, ReferenceModel? referenceModel) =>
        throw new NotImplementedException();

    /// <summary>The attribute values of a unit, looking up its linked reference model (<c>Units.ReferenceModelID</c>).</summary>
    public static IReadOnlyDictionary<string, UnitAttributeValue> ValuesFor(Units unit) =>
        throw new NotImplementedException();

    /// <summary>The attribute keys a suite of this modality may read, with their labels and kinds.</summary>
    public static IReadOnlyDictionary<string, UnitAttributeInfo> KeysFor(string? modality) =>
        throw new NotImplementedException();

    /// <summary>The snapshot JSON: an object of only the <paramref name="usedKeys"/> (number, boolean, string, or null when missing); null when no key is used.</summary>
    public static string? ToSnapshot(IReadOnlyDictionary<string, UnitAttributeValue> values, IEnumerable<string> usedKeys) =>
        throw new NotImplementedException();

    /// <summary>Reads a stored snapshot back into attribute values, with labels from the modality's keys; an empty set for null or unreadable JSON.</summary>
    public static IReadOnlyDictionary<string, UnitAttributeValue> FromSnapshot(string? json, string? modality) =>
        throw new NotImplementedException();

    /// <summary>The unit-attribute keys the formulas, limits and conditions of a suite definition read (including its override layers).</summary>
    public static IReadOnlyCollection<string> UsedKeys(SuiteDefinition definition) =>
        throw new NotImplementedException();
}
