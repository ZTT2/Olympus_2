using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models;

/// <summary>What Duplicate Design copies besides the barriers (SHD.01).</summary>
/// <param name="Floorplan">The floor plan (walls, sources, symbols, the imported drawing); off = the barriers become hand-entered rows.</param>
/// <param name="Workload">The workload and the method inputs (patients, CT procedures and DLP, kVp, tube output).</param>
/// <param name="Areas">The plan's occupied areas (zones); off = the walls stay, their areas are drawn again.</param>
public sealed record DuplicateDesignOptions(bool Floorplan = true, bool Workload = true, bool Areas = true);

/// <summary>Duplicate Design (SHD.01): a design copied to another room, then edited (twin CT rooms take minutes, not hours).</summary>
public static partial class ShieldingManager
{
    /// <summary>
    /// Copies a design, its barriers and (by <paramref name="options"/>) its floorplan files, workload and areas to a new Draft
    /// Rev 1 on <paramref name="targetUnitId"/> (the same unit is allowed: a variant), named <paramref name="name"/> or the source's
    /// name. The source is not changed. One transaction, one audit row on the copy naming its source; the file copies are removed
    /// when the write fails. Returns the new design's ID.
    /// </summary>
    public static int DuplicateDesign(int designId, int targetUnitId, string? name, DuplicateDesignOptions options)
    {
        ClientAccess.EnsureCanEdit();
        var source = LoadDesign(designId) ?? throw new InvalidOperationException("This shielding design no longer exists.");
        EnsureNmNotBlocked(source);

        var copies = new List<string>();
        var copy = CopyForRevision(source, copies);
        try
        {
            copy.UnitID = targetUnitId;
            copy.Name = string.IsNullOrWhiteSpace(name) ? source.Name : name.Trim();
            copy.Revision = 1;
            copy.DesignType = source.DesignType;
            ApplyDuplicateOptions(copy, options, copies);

            using var connection = Olympus_2.Data.Db.Open();
            using var transaction = Olympus_2.Data.Db.BeginWrite(connection);
            var exists = Olympus_2.Data.Db.ScalarLong(transaction, "SELECT COUNT(*) FROM Units WHERE ID = $u", ("$u", targetUnitId));
            if (exists == 0) throw new InvalidOperationException("The room to copy to no longer exists.");
            InsertDesign(transaction, copy);
            AuditTrail.Record(transaction, DesignEntity, copy.DesignID!.Value.ToString(CultureInfo.InvariantCulture), AuditTrail.Created,
                "Duplicate", null,
                $"{DesignLabel(copy.Name, copy.Revision)} copied from {DesignLabel(source.Name, source.Revision)}, unit {UnitLabelOrBlank(transaction, source.UnitID)} " +
                $"to unit {UnitLabelOrBlank(transaction, targetUnitId)}");
            transaction.Commit();
        }
        catch
        {
            foreach (var file in copies) Services.ImageService.DeleteStored(file, GlobalConfig.assetPath_Shielding, directlyIn: true);
            throw;
        }

        return copy.DesignID!.Value;
    }

    /// <summary>
    /// Every revision of a design (SHD.02): the unit's designs with the same name (trimmed, any case), each with its barriers, lowest
    /// revision first. A client gets the Approved ones only.
    /// </summary>
    public static List<ShieldingDesign> GetRevisions(int designId)
    {
        if (GetDesign(designId) is not { } design) return new List<ShieldingDesign>();
        var key = design.Name?.Trim().ToLowerInvariant() ?? "";
        return GetDesignsForUnit(design.UnitID)
            .Where(d => (d.Name?.Trim().ToLowerInvariant() ?? "") == key)
            .Select(d => GetDesign(d.DesignID))
            .OfType<ShieldingDesign>()
            .OrderBy(d => d.Revision ?? 0).ThenBy(d => d.DesignID)
            .ToList();
    }

    /// <summary>Drops from the copy what the options leave out. Pure apart from the file list, which keeps the copies to clean up.</summary>
    internal static void ApplyDuplicateOptions(ShieldingDesign copy, DuplicateDesignOptions options, List<string>? copies = null)
    {
        if (!options.Workload)
        {
            copy.PatientsPerWeek = null;
            copy.WorkloadPerPatient = null;
            copy.TubeOutput = null;
            copy.HeadProceduresPerWeek = null;
            copy.BodyProceduresPerWeek = null;
        }

        if (!options.Floorplan)
        {
            // The barriers stay, as hand-entered rows with the distances they had.
            copy.FloorplanData = null;
            copy.FloorplanImagePath = null;
            if (copies is not null)
            {
                foreach (var file in copies) Services.ImageService.DeleteStored(file, GlobalConfig.assetPath_Shielding, directlyIn: true);
                copies.Clear();
            }

            foreach (var b in copy.Barriers) b.WallId = null;
            return;
        }

        if (!options.Areas && !string.IsNullOrWhiteSpace(copy.FloorplanData))
        {
            var plan = FloorplanModel.FromJson(copy.FloorplanData);
            plan.Zones.Clear();
            foreach (var w in plan.Walls) w.AdjacentZoneId = null;
            copy.FloorplanData = plan.ToJson();
        }

        if (!options.Workload && !string.IsNullOrWhiteSpace(copy.FloorplanData))
        {
            // Source locations keep their place; their own workloads go with the design's.
            var plan = FloorplanModel.FromJson(copy.FloorplanData);
            foreach (var s in plan.Sources)
            {
                s.PatientsPerWeek = 0;
                s.WorkloadPerPatient = 0;
            }
            copy.FloorplanData = plan.ToJson();
        }
    }
}
