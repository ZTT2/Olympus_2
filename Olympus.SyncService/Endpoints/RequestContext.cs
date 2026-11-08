using Olympus.SyncService.Accounts;

namespace Olympus.SyncService.Endpoints;

public static class RequestContext
{
    private const string Key = "olympus.auth";

    public static AuthContext? Auth(this HttpContext context) =>
        context.Items.TryGetValue(Key, out var value) ? value as AuthContext : null;

    public static void SetAuth(this HttpContext context, AuthContext auth) => context.Items[Key] = auth;
}
