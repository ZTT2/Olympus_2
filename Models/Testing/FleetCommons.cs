using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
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
/// address and key (the one the commons operator gave this practice) are local to this computer (AppSettings keys outside the synced list).
/// </summary>
public static class FleetCommons
{
    public const string EnabledKey = "CommonsEnabled", AddressKey = "CommonsAddress", KeyKey = "CommonsKey", LastSentKey = "CommonsLastSent";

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
        var beforeAddress = AppSettings.Get(transaction, AddressKey).NullIfBlank();
        var keyChanged = AppSettings.Get(transaction, KeyKey).NullIfBlank() != settings.Key.NullIfBlank();
        AppSettings.Set(transaction, EnabledKey, settings.Enabled ? "1" : "0");
        AppSettings.Set(transaction, AddressKey, settings.Address.NullIfBlank());
        AppSettings.Set(transaction, KeyKey, settings.Key.NullIfBlank());
        if (before != settings.Enabled)
            AuditTrail.Record(transaction, "AppSetting", EnabledKey, AuditTrail.Changed, "Benchmark commons", before ? "On" : "Off", settings.Enabled ? "On" : "Off");
        if (beforeAddress != settings.Address.NullIfBlank())
            AuditTrail.Record(transaction, "AppSetting", AddressKey, AuditTrail.Changed, "Commons address", beforeAddress, settings.Address.NullIfBlank());
        if (keyChanged) AuditTrail.Record(transaction, "AppSetting", KeyKey, AuditTrail.Changed, "Commons key", null, "Changed");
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
    /// The groups sent (pure): for <paramref name="year"/> (the latest full year), per modality, reference make and model, test (lower case) and
    /// result unit, one value per unit (its mean that year, 3 significant figures), sorted. Only units linked to a reference model count, under
    /// the reference model's own make and model (<paramref name="referenceNames"/> by unit id); the unit id only groups the values and is dropped.
    /// </summary>
    public static List<CommonsGroup> Groups(IEnumerable<FleetResult> results, IReadOnlyDictionary<int, (string Make, string Model)> referenceNames, int year) =>
        results.Where(r => r.Month.Year == year && r.Value is { } v && double.IsFinite(v) && r.TestId.Length > 0 && referenceNames.ContainsKey(r.UnitId))
            .GroupBy(r => (Modality: BenchmarkCommons.Norm(r.Modality), Make: BenchmarkCommons.Norm(referenceNames[r.UnitId].Make),
                Model: BenchmarkCommons.Norm(referenceNames[r.UnitId].Model), Test: BenchmarkCommons.Norm(r.TestId), Unit: BenchmarkCommons.Norm(r.UnitOfMeasure)))
            .Where(g => g.Key.Make.Length > 0 && g.Key.Model.Length > 0 && g.Key.Modality.Length <= BenchmarkCommons.MaxTextLength
                        && g.Key.Make.Length <= BenchmarkCommons.MaxTextLength && g.Key.Model.Length <= BenchmarkCommons.MaxTextLength
                        && g.Key.Test.Length <= BenchmarkCommons.MaxTextLength && g.Key.Unit.Length <= BenchmarkCommons.MaxResultUnitLength)
            .Select(g => new CommonsGroup(g.Key.Modality, g.Key.Make, g.Key.Model, g.Key.Test, g.Key.Unit, year,
                g.GroupBy(r => r.UnitId).Select(u => BenchmarkCommons.Round3(u.Average(r => r.Value!.Value))).OrderBy(v => v)
                    .Take(BenchmarkCommons.MaxValuesPerGroup).ToArray()))
            .OrderBy(g => g.Modality, StringComparer.Ordinal).ThenBy(g => g.Manufacturer, StringComparer.Ordinal).ThenBy(g => g.Model, StringComparer.Ordinal)
            .ThenBy(g => g.TestId, StringComparer.Ordinal).ThenBy(g => g.ResultUnit, StringComparer.Ordinal)
            .Take(BenchmarkCommons.MaxGroups)
            .ToList();

    /// <summary>The latest full year: the one before <paramref name="today"/>'s.</summary>
    public static int LastFullYear(DateTime today) => today.Year - 1;

    /// <summary>The signed results of the latest full year, as the Fleet export reads them.</summary>
    public static List<FleetResult> ReadResults(DateTime today) =>
        FleetExport.Read(null, new DateTime(LastFullYear(today), 1, 1), new DateTime(LastFullYear(today), 12, 1));

    /// <summary>Each unit linked to a reference model, with that model's make and model.</summary>
    public static Dictionary<int, (string Make, string Model)> ReferenceNames()
    {
        using var connection = Db.Open();
        return Db.Query(connection, """
                                    SELECT u.ID, m.Make, m.Model FROM Units u JOIN ReferenceUnitModels m ON m.ID = u.ReferenceModelID
                                    WHERE m.Make IS NOT NULL AND m.Model IS NOT NULL
                                    """, r => (Id: r.Int(0) ?? 0, Make: r.Str(1) ?? string.Empty, Model: r.Str(2) ?? string.Empty))
            .ToDictionary(x => x.Id, x => (x.Make, x.Model));
    }

    /// <summary>The reference model's make and model of one unit, or null when it is not linked.</summary>
    public static (string Make, string Model)? ReferenceNameOf(int unitId)
    {
        using var connection = Db.Open();
        var rows = Db.Query(connection, """
                                        SELECT m.Make, m.Model FROM Units u JOIN ReferenceUnitModels m ON m.ID = u.ReferenceModelID
                                        WHERE u.ID = $id AND m.Make IS NOT NULL AND m.Model IS NOT NULL
                                        """, r => (Make: r.Str(0) ?? string.Empty, Model: r.Str(1) ?? string.Empty), ("$id", unitId));
        return rows.Count == 0 ? null : rows[0];
    }

    /// <summary>Audits a Send Now (what was sent, not the values).</summary>
    public static void AuditSent(int groups)
    {
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        AuditTrail.Record(transaction, "AppSetting", EnabledKey, AuditTrail.Changed, "Benchmark commons sent", null,
            groups.ToString(CultureInfo.InvariantCulture) + " model and test groups");
        transaction.Commit();
    }
}
