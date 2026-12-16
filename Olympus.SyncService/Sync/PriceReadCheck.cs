using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Sync;

/// <summary>
/// Who receives the tables of agreements and money (QoL D3). Administrators all of them. A physicist gets agreements, work outside them
/// and replacement plans, but price lists, quotes, invoices and their history only while an administrator's practice setting
/// (<see cref="MoneyTables.PhysicistsSeePricesKey"/>) allows it: otherwise it gets a delete that names nobody, so a computer that had them
/// loses them. A client or trainee account gets none (<see cref="ClientScopes.StaffOnlyTables"/>), and an app from before catalogue
/// <see cref="MoneyTables.FirstCatalogue"/> gets none either: it would keep them without the rules.
/// </summary>
public static class PriceReadCheck
{
    private static readonly string SettingUid = SyncUid.Deterministic("AppSettings", MoneyTables.PhysicistsSeePricesKey);

    /// <summary>The wire text of each entity name in an audit row, so most rows are passed by without reading their JSON.</summary>
    private static readonly string[] AuditMarks = [.. MoneyTables.AuditEntitiesWithPrices.Select(e => $"\"{e}\"")];

    private const string ExpenseMark = "\"" + MoneyTables.ExpenseAuditEntity + "\"";

    /// <summary>True when the account may have prices now, by the service's own copy of the setting.</summary>
    public static bool SeesPrices(Account account, Func<string, StoredRow?> find) =>
        account.AccessLevel == AccessLevel.Administrator
        || (account.AccessLevel == AccessLevel.Physicist && find(SettingUid) is { Deleted: false, Table: "AppSettings" } setting
            && SyncPayload.Row(JsonNode.Parse(setting.Payload)!.AsObject())["Value"] is JsonValue v && v.TryGetValue<string>(out var value) && value == "1");

    /// <summary>True for a row with prices, or about them.</summary>
    public static bool Concerns(StoredRow row)
    {
        if (MoneyTables.HasPrices(row.Table)) return true;
        if (!string.Equals(row.Table, "AuditLog", StringComparison.OrdinalIgnoreCase) || !AuditMarks.Any(m => row.Payload.Contains(m, StringComparison.Ordinal))) return false;
        return SyncPayload.Row(JsonNode.Parse(row.Payload)!.AsObject())["Entity"] is JsonValue v && v.TryGetValue<string>(out var entity)
               && MoneyTables.AuditEntitiesWithPrices.Contains(entity);
    }

    /// <summary>True when an app of <paramref name="catalogueVersion"/> does not know the row's table.</summary>
    public static bool IsTooNew(StoredRow row, int? catalogueVersion) => MoneyTables.Covers(row.Table) && !(catalogueVersion >= MoneyTables.FirstCatalogue);

    /// <summary>True for a row that this staff account does not get: prices and their history, or the history of another person's visit expense.</summary>
    public static bool IsHidden(StoredRow row, Account account, Func<string, StoredRow?> find, Func<string, RowHead?> head) =>
        (Concerns(row) && !SeesPrices(account, find)) || IsExpenseHistoryOfAnother(row, account, head);

    /// <summary>
    /// An audit entry of a visit expense names the person, the kind and the day (Q47): it goes to the account that wrote it, the account whose expense
    /// it is, and administrators.
    /// </summary>
    private static bool IsExpenseHistoryOfAnother(StoredRow row, Account account, Func<string, RowHead?> head)
    {
        if (account.AccessLevel == AccessLevel.Administrator || !string.Equals(row.Table, "AuditLog", StringComparison.OrdinalIgnoreCase)
            || !row.Payload.Contains(ExpenseMark, StringComparison.Ordinal)) return false;
        var entry = SyncPayload.Row(JsonNode.Parse(row.Payload)!.AsObject());
        if (MoneyDocuments.Text(entry, "Entity") != MoneyTables.ExpenseAuditEntity) return false;
        if (string.Equals(MoneyDocuments.Text(entry, "UserName"), account.Username, StringComparison.OrdinalIgnoreCase)) return false;
        return account.UserUid is null || MoneyDocuments.Text(entry, "EntityUid") is not { } expense
               || head(expense) is not { Table: MoneyTables.Expenses } about || about.OwnerUid != account.UserUid;
    }
}
