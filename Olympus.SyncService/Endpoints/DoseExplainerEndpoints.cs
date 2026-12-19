using Olympus.Sync.Contracts;
using Olympus.SyncService.Data;
using Olympus.SyncService.Links;

namespace Olympus.SyncService.Endpoints;

/// <summary>
/// <c>GET /dose/{code}</c> (B3.09): anyone with the poster's QR code reads the unit's patient dose page. Read only, no sign-in, rate limited per
/// address in buckets of its own, so it never holds up the expiring links (<see cref="LinkThrottle.AdmitDosePage"/>); an unknown, revoked or turned-off page gets the links' one "not valid" page.
/// </summary>
public static class DoseExplainerEndpoints
{
    public static void MapDoseExplainerEndpoints(this WebApplication app) =>
        app.MapGet(DoseExplainerPages.Path + "/{code}", (string code, HttpContext context, IRowStore store, LinkThrottle throttle) =>
        {
            var address = LinkEndpoints.Address(context);
            if (!throttle.AdmitDosePage(address)) return LinkEndpoints.Page(context, LinkPages.NotValid, 404);
            // A malformed code counts against the address's dose pages; a revoked page does not.
            if (!DoseExplainerPages.IsCode(code)) throttle.WrongDoseCode(address);
            if (DoseExplainerPage.Find(store, code) is not { } content) return LinkEndpoints.Page(context, LinkPages.NotValid, 404);
            return LinkEndpoints.Page(context, DoseExplainerPage.Render(content));
        });
}
