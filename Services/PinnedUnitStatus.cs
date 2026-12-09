using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Olympus_2.Models;
using Olympus_2.Models.Testing;

namespace Olympus_2.Services;

/// <summary>
/// The status of the units pinned in the site switcher (SHL-01): the unit register's word and tone (<see cref="UnitStatusWord"/>),
/// read when the switcher opens.
/// </summary>
public static class PinnedUnitStatus
{
    /// <summary>Each unit's status word and tone, by unit id; a unit that no longer exists is left out.</summary>
    public static IReadOnlyDictionary<int, (string Word, string Tone)> Read(IReadOnlyCollection<int> unitIds, DateTime today)
    {
        ArgumentNullException.ThrowIfNull(unitIds);
        var units = unitIds.Distinct().Select(EquipmentManager.GetUnit).OfType<Units>().ToList();
        if (units.Count == 0) return new Dictionary<int, (string, string)>();
        return TestSchedule.GetSchedule(units, EquipmentManager.GetSites(), today)
            .Where(d => d.Unit.id is not null)
            .GroupBy(d => d.Unit.id!.Value)
            .ToDictionary(g => g.Key, g => UnitStatusWord.Of(g.First().Unit, g.First()));
    }

    /// <summary>Runs <paramref name="read"/> on <paramref name="run"/>; a read that fails gives null (logged).</summary>
    public static async Task<IReadOnlyDictionary<int, (string Word, string Tone)>?> TryReadAsync(
        Func<IReadOnlyDictionary<int, (string Word, string Tone)>> read,
        Func<Func<IReadOnlyDictionary<int, (string Word, string Tone)>>, Task<IReadOnlyDictionary<int, (string Word, string Tone)>>> run)
    {
        ArgumentNullException.ThrowIfNull(run);
        try
        {
            return await run(read);
        }
        catch (Exception e) when (e is SqliteException or InvalidOperationException)
        {
            LogService.Warn("Could not read the pinned units' status", e);
            return null;
        }
    }
}
