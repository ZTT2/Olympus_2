using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models;

/// <summary>What the physicist found for a unit of the register at the start of a visit.</summary>
public enum UnitFound { NotChecked, Here, Moved, Gone }

/// <summary>One answer of a unit check: the room the unit is in now (moved) or why it left (gone).</summary>
public sealed class UnitInventoryAnswer
{
    public int UnitId { get; set; }
    public UnitFound Found { get; set; }
    public string? Room { get; set; }
    public string? Reason { get; set; }
}

/// <summary>A unit on site that the register does not have at this site.</summary>
public sealed class FoundUnit
{
    public string Modality { get; set; } = string.Empty;
    public string? Make { get; set; }
    public string? Model { get; set; }
    public string? SerialNumber { get; set; }
    public string? Room { get; set; }

    /// <summary>The unit of another site (or a retired one) with that serial number, which moves here with its tests; null: a new unit.</summary>
    public int? ExistingUnitId { get; set; }

    public string Label => string.Join(" ", new[] { Make, Model }.Where(x => !string.IsNullOrWhiteSpace(x))) is { Length: > 0 } name ? name : Modality;
}

/// <summary>What a finished unit check did: the counts, and one line per answer the register had overtaken.</summary>
public sealed record UnitInventoryResult(int Here, int Moved, int Gone, int Added, IReadOnlyList<string> Skipped)
{
    public string Text => string.Join(", ", new[] { (Here, "here"), (Moved, "moved"), (Gone, "gone"), (Added, "new") }
        .Where(x => x.Item1 > 0).Select(x => $"{x.Item1} {x.Item2}"));
}

/// <summary>
/// The unit inventory of a visit (Q27, glossary: unit inventory): each unit of the site is here, moved to another room or gone, and a unit
/// the register does not have is added. The register changes only when the check is finished, in one transaction: a moved unit
/// gets its room, a unit that is gone is retired (its tests stay), and a new unit is added. Administrators and physicists only.
/// </summary>
public static class UnitInventory
{
    /// <summary>The units to look for: the site's units that are not retired, by room.</summary>
    public static List<Units> UnitsOf(int siteId) => EquipmentManager.GetUnits().Where(u => u.SiteID == siteId && !u.IsRetired && u.id is not null)
        .OrderBy(u => u.Room, StringComparer.CurrentCultureIgnoreCase).ThenBy(u => Units.MakeModelLabel(u), StringComparer.CurrentCultureIgnoreCase).ToList();

    /// <summary>The unit that already has this serial number, at any site and retired or not; null when there is none.</summary>
    public static Units? WithSerial(string? serial) => string.IsNullOrWhiteSpace(serial)
        ? null
        : EquipmentManager.GetAllUnits().FirstOrDefault(u => string.Equals(u.SerialNumber?.Trim(), serial.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>Why a found unit can't be added to the site, or null.</summary>
    public static string? Problem(int siteId, FoundUnit found, IEnumerable<FoundUnit> others)
    {
        if (string.IsNullOrWhiteSpace(found.SerialNumber)) return "Enter the serial number of the new unit.";
        if (others.Any(o => string.Equals(o.SerialNumber?.Trim(), found.SerialNumber.Trim(), StringComparison.OrdinalIgnoreCase)))
            return $"Serial number {found.SerialNumber} is on the list already.";
        var known = WithSerial(found.SerialNumber);
        if (known is { IsRetired: false } && known.SiteID == siteId) return $"{Units.LabelWithSerial(known)} is in the list above. Mark it Here or Moved.";
        return known is null && string.IsNullOrWhiteSpace(found.Modality) ? "Choose the modality of the new unit." : null;
    }

    /// <summary>Finishes the check: every answer goes to the register in one transaction. Units not checked stay as they are.</summary>
    public static UnitInventoryResult Finish(int siteId, DateTime day, IReadOnlyCollection<UnitInventoryAnswer> answers, IReadOnlyCollection<FoundUnit> found)
    {
        ClientAccess.EnsureCanEdit();
        var units = UnitsOf(siteId).ToDictionary(u => u.id!.Value);
        int here = 0, moved = 0, gone = 0;
        var skipped = new List<string>();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        foreach (var answer in answers.Where(a => a.Found != UnitFound.NotChecked))
        {
            // Somebody retired, moved or deleted it since: the register is newer than this answer.
            if (!units.TryGetValue(answer.UnitId, out var unit))
            {
                skipped.Add("A unit you checked is no longer at this site, so its answer was left out.");
                continue;
            }

            switch (answer.Found)
            {
                case UnitFound.Here:
                    here++;
                    break;
                case UnitFound.Moved:
                    var changed = unit.Clone();
                    changed.Room = answer.Room.NullIfBlank()?.Trim() ?? throw new InvalidOperationException($"Enter the room of {Units.LabelWithSerial(unit)}.");
                    if (!EquipmentManager.EditUnit(transaction, changed)) throw new InvalidOperationException($"Could not move {Units.LabelWithSerial(unit)}.");
                    moved++;
                    break;
                default:
                    EquipmentManager.RetireUnit(transaction, unit, day, answer.Reason.NullIfBlank() ?? "Not on site at the visit", null);
                    gone++;
                    break;
            }
        }

        foreach (var item in found) Add(transaction, siteId, item);
        var result = new UnitInventoryResult(here, moved, gone, found.Count, skipped);
        if (result.Text.Length > 0)
            AuditTrail.Record(transaction, "Site", siteId.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed, "UnitInventory", null, $"{day.ToIsoDay()}: {result.Text}");
        transaction.Commit();
        return result;
    }

    private static void Add(SqliteTransaction transaction, int siteId, FoundUnit item)
    {
        if (item.ExistingUnitId is { } id)
        {
            var existing = EquipmentManager.GetAllUnits().Find(u => u.id == id) ?? throw new InvalidOperationException($"The unit with serial number {item.SerialNumber} no longer exists.");
            if (existing.IsRetired)
            {
                EquipmentManager.ReturnToService(transaction, existing);
                existing.ServiceStatus = null;
            }

            existing.SiteID = siteId;
            existing.Room = item.Room.NullIfBlank()?.Trim();
            if (!EquipmentManager.EditUnit(transaction, existing)) throw new InvalidOperationException($"Could not move {Units.LabelWithSerial(existing)} here.");
            return;
        }

        var unit = new Units
        {
            SiteID = siteId, Modality = item.Modality, Make = item.Make.NullIfBlank()?.Trim(), Model = item.Model.NullIfBlank()?.Trim(),
            SerialNumber = item.SerialNumber?.Trim(), Room = item.Room.NullIfBlank()?.Trim()
        };
        if (!EquipmentManager.AddUnit(transaction, unit)) throw new InvalidOperationException($"A unit with serial number {unit.SerialNumber} already exists.");
    }
}
