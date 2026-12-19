using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Services;

namespace Olympus_2.Models.Shielding;

/// <summary>The Shielding page's cross-site reads of verifications (SHD-01 designs list, SHD-08 verifications view).</summary>
public static partial class ShieldingVerificationManager
{
    /// <summary>Every verification (without barriers and points), newest survey first.</summary>
    public static List<ShieldingVerification> GetAll() =>
        Db.Query($"SELECT {Columns} FROM ShieldingVerifications ORDER BY Date DESC, ID DESC", Read);

    /// <summary>
    /// The verifications of each design, for a list that shows them under their design. A design whose
    /// verifications cannot be read is left out (and logged): the list still shows every design, and opening
    /// the design reports the problem.
    /// </summary>
    public static Dictionary<int, IReadOnlyList<ShieldingVerification>> GetForDesigns(IEnumerable<int?> designIds)
    {
        var result = new Dictionary<int, IReadOnlyList<ShieldingVerification>>();
        var ids = designIds.OfType<int>().Distinct().ToList();
        if (ids.Count == 0) return result;
        try
        {
            // One read for the whole list (speed plan), in each design's own order, instead of one query per design.
            var list = string.Join(",", ids.Select(i => i.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            var byDesign = Db.Query($"SELECT {Columns} FROM ShieldingVerifications WHERE DesignID IN ({list}) ORDER BY Date DESC, ID DESC", Read)
                .ToLookup(v => v.DesignId);
            foreach (var id in ids) result[id] = byDesign[id].ToList();
            return result;
        }
        catch (Exception e) when (e is SqliteException or FormatException or InvalidCastException)
        {
            LogService.Warn("Could not list the verifications of the shielding designs in one read; reading them design by design.", e);
        }

        foreach (var id in ids)
        {
            try { result[id] = GetForDesign(id); }
            catch (Exception e) when (e is SqliteException or FormatException or InvalidCastException) { LogService.Warn($"Could not list the verifications of shielding design {id}.", e); }
        }
        return result;
    }
}
