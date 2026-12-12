using Olympus.SyncService.Accounts;
using Olympus.SyncService.Calendar;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Endpoints;

public static partial class SyncEndpoints
{
    /// <summary>The path a calendar subscribes to: <c>/calendar/feed/{secret}.ics</c>. The access log keeps only this prefix.</summary>
    public const string CalendarFeedPrefix = "/calendar/feed/";

    /// <summary>
    /// The calendar feed (BRD.19, D-NEW-W6CAL). A staff account makes, resets or ends its own feed address (signed in); a calendar
    /// app reads the feed with the secret in the address and no token. An unknown secret, an ended feed and an account that may no
    /// longer sign in (disabled, past its last day, no longer staff) all answer 404, alike.
    /// </summary>
    private static void MapCalendar(WebApplication app)
    {
        app.MapGet("/calendar/feed", (HttpContext context, CalendarFeedStore feeds) =>
            Results.Ok(new { active = feeds.Has(context.Auth()!.Account.AccountUid) }))
            .AddEndpointFilter(SignedIn).AddEndpointFilter(Staff);

        app.MapPost("/calendar/feed", (HttpContext context, CalendarFeedStore feeds) =>
            Results.Ok(new { token = feeds.Reset(context.Auth()!.Account.AccountUid) }))
            .AddEndpointFilter(SignedIn).AddEndpointFilter(Staff);

        app.MapDelete("/calendar/feed", (HttpContext context, CalendarFeedStore feeds) =>
        {
            feeds.Remove(context.Auth()!.Account.AccountUid);
            return Results.NoContent();
        }).AddEndpointFilter(SignedIn).AddEndpointFilter(Staff);

        app.MapGet(CalendarFeedPrefix + "{file}", (string file, HttpContext context, CalendarFeedStore feeds, AccountStore accounts, IRowStore store,
            TimeProvider time) =>
        {
            var now = time.GetUtcNow();
            if (!file.EndsWith(".ics", StringComparison.OrdinalIgnoreCase)
                || feeds.AccountFor(file[..^4]) is not { } accountUid
                || accounts.FindByUid(accountUid) is not { } account
                || !account.CanSignIn(now) || !AccessLevel.IsStaff(account.AccessLevel))
                return Error(404, "not_found");
            context.Response.Headers.CacheControl = "private, no-store";
            return Results.Text(CalendarFeed.Build(store, account, now), "text/calendar; charset=utf-8");
        });
    }
}
