using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Testing;

/// <summary>The benchmark commons settings of this computer (B3.34). Off, nothing is ever sent or asked.</summary>
public sealed record CommonsSettings(bool Enabled, string? Address, string? Key)
{
    public static readonly CommonsSettings Off = new(false, null, null);

    /// <summary>The commons can be reached: switched on, with an https (or this computer's http) address and a key.</summary>
    public bool CanSend => Enabled && FleetCommons.AddressUri(Address) is not null && !string.IsNullOrWhiteSpace(Key);
}

/// <summary>
/// The benchmark commons (glossary: Benchmark commons, B3.34): an opt-in, off-by-default switch for administrators that sends the
/// Fleet export's anonymised shape (by make and model, the yearly mean of each unit, no unit code, site, serial, person or date finer than the
/// year) to a commons on a sync service, and reads back per test where a unit stands among the same model at other practices. The switch,
/// address and key are local to this computer (AppSettings keys outside the synced list).
/// </summary>
public static class FleetCommons
{
    public const string EnabledKey = "CommonsEnabled", AddressKey = "CommonsAddress", KeyKey = "CommonsKey", SeedKey = "CommonsPracticeSeed",
        LastSentKey = "CommonsLastSent";

    /// <summary>How many years of signed results are sent: this one and the two before.</summary>
    public const int Years = 3;

    public static CommonsSettings Read()
    {
        try
        {
            return new CommonsSettings(AppSettings.Get(EnabledKey) == "1", AppSettings.Get(AddressKey).NullIfBlank(), AppSettings.Get(KeyKey).NullIfBlank());
        }
        catch (Microsoft.Data.Sqlite.SqliteException)
        {
            return CommonsSettings.Off;
        }
    }

    public static DateTime? LastSent() =>
        DateTime.TryParse(AppSettings.Get(LastSentKey), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var d) ? d : null;

    /// <summary>Administration › Practice › Benchmark Commons: administrators only, audited.</summary>
    public static void Save(CommonsSettings settings)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can change the benchmark commons.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var before = AppSettings.Get(transaction, EnabledKey) == "1";
        AppSettings.Set(transaction, EnabledKey, settings.Enabled ? "1" : "0");
        AppSettings.Set(transaction, AddressKey, settings.Address.NullIfBlank());
        AppSettings.Set(transaction, KeyKey, settings.Key.NullIfBlank());
        if (before != settings.Enabled)
            AuditTrail.Record(transaction, "AppSetting", EnabledKey, AuditTrail.Changed, "Benchmark commons", before ? "On" : "Off", settings.Enabled ? "On" : "Off");
        transaction.Commit();
    }

    public static void MarkSent(DateTime when)
    {
        using var connection = Db.Open();
        AppSettings.Set(connection, LastSentKey, when.ToString("o", CultureInfo.InvariantCulture));
    }

    /// <summary>An https address, or http to this computer (for a test service); null otherwise.</summary>
    public static Uri? AddressUri(string? address) =>
        Uri.TryCreate(address?.Trim(), UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback))
            ? uri
            : null;

    /// <summary>
    /// The practice's commons key: SHA-256 of the sync service id (the same on every computer of the practice), or of a random seed kept on this
    /// computer when it does not sync. One way: the commons cannot tell which practice it is.
    /// </summary>
    public static string PracticeKey()
    {
        using var connection = Db.Open();
        string? seed = null;
        try
        {
            seed = SyncStore.GetState(connection, Services.Sync.SyncEngine.ServiceIdKey).NullIfBlank();
        }
        catch (Exception e) when (DatabaseSchema.IsMissingTable(e))
        {
        }

        if (seed is null)
        {
            seed = AppSettings.Get(connection, SeedKey);
            if (seed is null)
            {
                seed = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
                AppSettings.Set(connection, SeedKey, seed);
            }
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("olympus-commons:" + seed))).ToLowerInvariant();
    }

    /// <summary>
    /// The groups sent (pure): per modality, make, model, test and year, the mean of each unit's numeric results that year, sorted. The unit
    /// id only groups the values and is dropped; results with no make, model or value are left out.
    /// </summary>
    public static List<CommonsGroup> Groups(IEnumerable<FleetResult> results) =>
        results.Where(r => r.Value is { } v && double.IsFinite(v) && r.Manufacturer.Length > 0 && r.Model.Length > 0 && r.TestId.Length > 0)
            .GroupBy(r => (Modality: BenchmarkCommons.Norm(r.Modality), Make: BenchmarkCommons.Norm(r.Manufacturer), Model: BenchmarkCommons.Norm(r.Model),
                Test: r.TestId.Trim(), r.Month.Year))
            .Select(g => new CommonsGroup(g.Key.Modality, g.Key.Make, g.Key.Model, g.Key.Test, g.Key.Year,
                g.GroupBy(r => r.UnitId).Select(u => Math.Round(u.Average(r => r.Value!.Value), Math.Clamp(u.First().Decimals + 1, 0, 8)))
                    .OrderBy(v => v).ToArray()))
            .Where(g => g.Modality.Length <= BenchmarkCommons.MaxTextLength && g.Manufacturer.Length <= BenchmarkCommons.MaxTextLength
                        && g.Model.Length <= BenchmarkCommons.MaxTextLength && g.TestId.Length <= BenchmarkCommons.MaxTextLength)
            .Select(g => g.Values.Length > BenchmarkCommons.MaxValuesPerGroup ? g with { Values = g.Values[..BenchmarkCommons.MaxValuesPerGroup] } : g)
            .OrderBy(g => g.Modality, StringComparer.Ordinal).ThenBy(g => g.Manufacturer, StringComparer.Ordinal).ThenBy(g => g.Model, StringComparer.Ordinal)
            .ThenBy(g => g.TestId, StringComparer.Ordinal).ThenBy(g => g.Year)
            .Take(BenchmarkCommons.MaxGroups)
            .ToList();

    /// <summary>The signed results of the last <see cref="Years"/> years, as the Fleet export reads them.</summary>
    public static List<FleetResult> ReadResults(DateTime today) =>
        FleetExport.Read(null, new DateTime(today.Year - Years + 1, 1, 1), new DateTime(today.Year, today.Month, 1));
}
