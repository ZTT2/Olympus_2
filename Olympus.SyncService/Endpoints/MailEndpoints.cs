using Olympus.Sync.Contracts;
using Olympus.SyncService.Mail;

namespace Olympus.SyncService.Endpoints;

/// <summary>
/// The email bridge's endpoints (MSG.20, SET.03, D-NEW-W6MAIL). Administrators set the mail server and read the mail log; staff
/// read whether email works, send their own notices and handle held email. Client and trainee accounts reach none of them.
/// </summary>
public static class MailEndpoints
{
    public static void MapMailEndpoints(this WebApplication app)
    {
        app.MapGet("/admin/mail", (MailBridgeService mail) => Results.Ok(mail.Settings()))
            .AddEndpointFilter(SyncEndpoints.SignedIn).AddEndpointFilter(SyncEndpoints.Administrator);

        app.MapPut("/admin/mail", (MailServerUpdate? update, HttpContext context, MailBridgeService mail) =>
        {
            if (update is null) return SyncEndpoints.Error(400, "invalid_request");
            return mail.SaveSettings(update, context.Auth()!.Account) is null ? Results.Ok(mail.Settings()) : SyncEndpoints.Error(400, "invalid_request");
        }).AddEndpointFilter(SyncEndpoints.SignedIn).AddEndpointFilter(SyncEndpoints.Administrator);

        app.MapDelete("/admin/mail", (HttpContext context, MailBridgeService mail) =>
        {
            mail.ClearSettings(context.Auth()!.Account);
            return Results.NoContent();
        }).AddEndpointFilter(SyncEndpoints.SignedIn).AddEndpointFilter(SyncEndpoints.Administrator);

        app.MapPost("/admin/mail/test", async (MailTestRequest? request, HttpContext context, MailBridgeService mail) =>
            Answer(await mail.SendTestAsync(context.Auth()!.Account, request?.To, context.RequestAborted)))
            .AddEndpointFilter(SyncEndpoints.SignedIn).AddEndpointFilter(SyncEndpoints.Administrator);

        app.MapGet("/admin/mail/log", (int? limit, MailBridgeService mail) => Results.Ok(mail.Log(limit ?? 50)))
            .AddEndpointFilter(SyncEndpoints.SignedIn).AddEndpointFilter(SyncEndpoints.Administrator);

        app.MapGet("/mail/status", (MailBridgeService mail) => Results.Ok(mail.Status()))
            .AddEndpointFilter(SyncEndpoints.SignedIn).AddEndpointFilter(SyncEndpoints.Staff);

        app.MapPost("/mail/notice", async (NoticeMailRequest? request, HttpContext context, MailBridgeService mail) =>
            request is null
                ? SyncEndpoints.Error(400, "invalid_request")
                : Answer(await mail.SendNoticeAsync(context.Auth()!.Account, request, context.RequestAborted)))
            .AddEndpointFilter(SyncEndpoints.SignedIn).AddEndpointFilter(SyncEndpoints.Staff);

        app.MapGet("/mail/notice/address", (HttpContext context, MailBridgeService mail) => Results.Ok(mail.NoticeAddressOf(context.Auth()!.Account)))
            .AddEndpointFilter(SyncEndpoints.SignedIn).AddEndpointFilter(SyncEndpoints.Staff);

        app.MapPost("/mail/notice/address/code", async (HttpContext context, MailBridgeService mail) =>
            Answer(await mail.SendAddressCodeAsync(context.Auth()!.Account, context.RequestAborted)))
            .AddEndpointFilter(SyncEndpoints.SignedIn).AddEndpointFilter(SyncEndpoints.Staff);

        app.MapPost("/mail/notice/address/confirm", (NoticeAddressConfirm? request, HttpContext context, MailBridgeService mail) =>
            Answer(mail.ConfirmAddress(context.Auth()!.Account, request?.Code)))
            .AddEndpointFilter(SyncEndpoints.SignedIn).AddEndpointFilter(SyncEndpoints.Staff);

        app.MapGet("/mail/held", (MailBridgeService mail) => Results.Ok(mail.Held()))
            .AddEndpointFilter(SyncEndpoints.SignedIn).AddEndpointFilter(SyncEndpoints.Staff);

        app.MapPost("/mail/held/{id:long}/post", (long id, HeldMailPost? request, HttpContext context, MailBridgeService mail) =>
            Answer(mail.PostHeld(id, request?.ConversationUid, request?.Confirm ?? false, context.Auth()!.Account)))
            .AddEndpointFilter(SyncEndpoints.SignedIn).AddEndpointFilter(SyncEndpoints.Staff);

        app.MapDelete("/mail/held/{id:long}", (long id, HttpContext context, MailBridgeService mail) =>
            Answer(mail.DiscardHeld(id, context.Auth()!.Account)))
            .AddEndpointFilter(SyncEndpoints.SignedIn).AddEndpointFilter(SyncEndpoints.Staff);
    }

    private static IResult Answer(MailOutcome outcome) =>
        outcome.Error is null ? Results.NoContent() : SyncEndpoints.Error(outcome.Status, outcome.Error);
}
