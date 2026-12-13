using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Olympus_2.Data;
using Olympus_2.Models.Dashboard;

namespace Olympus_2.Services;

/// <summary>One Billing Export saved on this computer: the months it covered, Signed only, and when.</summary>
public sealed class BillingExportEntry
{
    public DateTime FirstMonth { get; set; }
    public DateTime LastMonth { get; set; }
    public bool SignedOnly { get; set; }
    public DateTime ExportedAt { get; set; }
}

/// <summary>
/// The Billing Exports saved on this computer (<c>billing-exports.json</c> in the data folder; local, never synced): the Dashboard's
/// Unbilled visits tile (DSH.13) counts the completed visits in months no export has covered yet. Nothing else reads it.
/// </summary>
/// <param name="path">The file; read each time, so the log follows the data folder in use.</param>
public sealed class BillingExportLog(Func<string> path)
{
    public const string FileName = "billing-exports.json";

    /// <summary>The newest entries kept.</summary>
    public const int MaxEntries = 120;

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static BillingExportLog Default { get; } = new(() => Path.Combine(GlobalConfig.appFolder, FileName));

    /// <summary>The exports saved here, oldest first; empty when none or the file can't be read (logged).</summary>
    public List<BillingExportEntry> Entries()
    {
        var file = path();
        try
        {
            return File.Exists(file) ? JsonSerializer.Deserialize<List<BillingExportEntry>>(File.ReadAllText(file)) ?? new() : new();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            LogService.Warn($"Could not read {FileName}: {e.Message}");
            return new List<BillingExportEntry>();
        }
    }

    /// <summary>The months the exports covered, for <see cref="UnbilledVisits"/>.</summary>
    public IReadOnlyList<BilledRange> Ranges() => Entries().Select(e => new BilledRange(e.FirstMonth, e.LastMonth)).ToList();

    /// <summary>Adds an export; false (logged) when the file can't be written.</summary>
    public bool Record(DateTime firstMonth, DateTime lastMonth, bool signedOnly, DateTime exportedAt)
    {
        var entries = Entries();
        entries.Add(new BillingExportEntry { FirstMonth = firstMonth.Date, LastMonth = lastMonth.Date, SignedOnly = signedOnly, ExportedAt = exportedAt });
        var file = path();
        try
        {
            if (Path.GetDirectoryName(file) is { Length: > 0 } folder) Directory.CreateDirectory(folder);
            File.WriteAllText(file, JsonSerializer.Serialize(entries.TakeLast(MaxEntries).ToList(), Options));
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            LogService.Warn($"Could not write {FileName}: {e.Message}");
            return false;
        }
    }
}
