using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Data;

/// <summary>
/// The shielding (barrier) materials of the design editor's drop-down list, and the one way a physics lookup matches a
/// stored material name: ordinal, against this fixed list (decision D13x). Every writer stores the list's exact spelling,
/// so a name in another casing or with spaces around it is not one of these materials and matches no lookup.
/// </summary>
public static class ShieldingMaterials
{
    public const string Lead = "Lead";
    public const string Concrete = "Concrete";
    public const string GypsumWallboard = "Gypsum Wallboard";
    public const string Steel = "Steel";
    public const string PlateGlass = "Plate Glass";
    public const string Wood = "Wood";
    public const string Other = "Other";

    /// <summary>The list, in drop-down order (<see cref="ShieldingOptions.Materials"/>).</summary>
    public static readonly string[] All = { Lead, Concrete, GypsumWallboard, Steel, PlateGlass, Wood, Other };

    /// <summary>The comparison for material names: ordinal (exact spelling).</summary>
    public static readonly StringComparer Comparer = StringComparer.Ordinal;

    /// <summary>True when <paramref name="material"/> is exactly <paramref name="name"/>.</summary>
    public static bool Is(string? material, string name) => string.Equals(material, name, StringComparison.Ordinal);

    /// <summary>True when <paramref name="material"/> is exactly <see cref="Lead"/>.</summary>
    public static bool IsLead(string? material) => Is(material, Lead);

    /// <summary>True when <paramref name="material"/> is one of the list's materials, spelled exactly.</summary>
    public static bool IsListed(string? material) => material is not null && All.Contains(material, Comparer);

    /// <summary>
    /// Looks <paramref name="material"/> up in a table keyed by material, matching the list's exact spelling whatever the
    /// table's own comparer (a table read from a file may ignore case).
    /// </summary>
    public static bool TryGet<T>(IReadOnlyDictionary<string, T> table, string? material, out T value)
    {
        if (IsListed(material) && table.TryGetValue(material!, out value!)) return true;
        value = default!;
        return false;
    }
}
