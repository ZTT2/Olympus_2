using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Records;

namespace Olympus_2.Models.Cbt;

/// <summary>
/// Free tags on CBT items (CBT.15; glossary: CBT tag), kept by the shared record tags (block #3, <see cref="RecordTags"/>) under the
/// entity <see cref="CbtLibrary.Entity"/>: "CT", "dosimetry", "safety" on items anywhere in either library, so the Tags chip of the
/// filter bar finds content that lives in several places. Administrators and physicists set them; every change is audited.
/// </summary>
public static class CbtTags
{
    /// <summary>The tags of every CBT item, by item ID; empty when there is no table.</summary>
    public static Dictionary<int, List<string>> All()
    {
        try
        {
            return RecordTags.AllOf(CbtLibrary.Entity);
        }
        catch (SqliteException)
        {
            return new Dictionary<int, List<string>>();
        }
    }

    /// <summary>The tag names in use, sorted (the Tags chip's choices).</summary>
    public static List<string> Names(IReadOnlyDictionary<int, List<string>> all) =>
        all.Values.SelectMany(t => t).Distinct(StringComparer.CurrentCultureIgnoreCase)
            .OrderBy(t => t, StringComparer.CurrentCultureIgnoreCase).ToList();

    /// <summary>Tags typed in one box, split at commas ("CT, dosimetry").</summary>
    public static List<string> ParseInput(string? text) => RecordTags.Clean((text ?? string.Empty).Split(','));

    public static string FormatInput(IEnumerable<string> tags) => string.Join(", ", tags);

    /// <summary>Replaces an item's tags. Returns true when they changed.</summary>
    public static bool Set(int nodeId, IEnumerable<string> tags)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var before = RecordTags.Get(transaction, CbtLibrary.Entity, nodeId);
        if (!RecordTags.Set(transaction, CbtLibrary.Entity, nodeId, tags)) return false;
        var after = RecordTags.Get(transaction, CbtLibrary.Entity, nodeId);
        AuditTrail.Record(transaction, CbtLibrary.Entity, nodeId.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed, "Tags",
            FormatInput(before), FormatInput(after));
        transaction.Commit();
        return true;
    }
}
