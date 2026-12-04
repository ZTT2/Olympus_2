using Olympus.SyncService.Accounts;

namespace Olympus.SyncService.Endpoints;

public static class RequestContext
{
    private const string Key = "olympus.auth";

    public static AuthContext? Auth(this HttpContext context) =>
        context.Items.TryGetValue(Key, out var value) ? value as AuthContext : null;

    public static void SetAuth(this HttpContext context, AuthContext auth) => context.Items[Key] = auth;

    private const string DetailKey = "olympus.log-detail";

    /// <summary>The tables and row count the access log records for a push or pull (§10.2). Table names only, never values.</summary>
    public static void SetLogDetail(this HttpContext context, IEnumerable<string>? tables, int rows) =>
        context.Items[DetailKey] = (string.Join(",", (tables ?? []).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)), rows);

    public static (string? Tables, int? Rows) LogDetail(this HttpContext context) =>
        context.Items.TryGetValue(DetailKey, out var value) && value is (string tables, int rows) ? (tables.Length == 0 ? null : tables, rows) : (null, null);

    private const string RefusedKey = "olympus.log-refused";

    /// <summary>How many changes of a push were refused because the account may not make them (D206).</summary>
    public static void SetLogRefused(this HttpContext context, int refused) => context.Items[RefusedKey] = refused;

    public static int? LogRefused(this HttpContext context) =>
        context.Items.TryGetValue(RefusedKey, out var value) && value is int refused ? refused : null;
}
