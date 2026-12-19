using System.Collections.Generic;
using System.Linq;
using Olympus_2.Data;

namespace Olympus_2.Models.Testing;

/// <summary>Reads what <see cref="ModelLore"/> counts: the units of a make and model and their completed results.</summary>
public static class ModelLoreStore
{
    /// <summary>
    /// The lore of the units that <see cref="PerformanceAverages.FindUnits(string,int?,string?,string?)"/> finds (linked to the reference
    /// model, or unlinked with the same make and model, at the sites the signed-in account may see). Imported past results count like
    /// any completed result.
    /// </summary>
    public static IReadOnlyList<LoreLine> For(string modalityGroup, int? referenceModelId, string? make, string? model) =>
        Lore(PerformanceAverages.FindUnits(modalityGroup, referenceModelId, make, model).Select(r => r.UnitId).ToList());

    /// <summary>The lore of the given units.</summary>
    public static IReadOnlyList<LoreLine> Lore(IReadOnlyList<int> unitIds)
    {
        if (unitIds.Count < ModelLore.MinTested) return [];
        return ModelLore.Build(Units(unitIds), TestManager.GetResults(unitIds));
    }

    private static List<LoreUnit> Units(IReadOnlyList<int> ids) =>
        Db.Query($"SELECT ID, InstallDate, ManufactureDate FROM Units WHERE ID IN ({string.Join(",", ids.Distinct())})",
            r => new LoreUnit(r.Int(0) ?? 0, r.Date(1) ?? r.Date(2)));
}
