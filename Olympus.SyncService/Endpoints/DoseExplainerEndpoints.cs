using Olympus.Sync.Contracts;
using Olympus.SyncService.Data;
using Olympus.SyncService.Links;

namespace Olympus.SyncService.Endpoints;

/// <summary>
/// <c>GET /dose/{code}</c> (B3.09): anyone with the poster's QR code reads the unit's patient dose page. Read only, no sign-in, rate limited per
/// address like the expiring links; an unknown, revoked or turned-off page gets the links' one "not valid" page.
/// </summary>
public static class DoseExplainerEndpoints
{
    public static void MapDoseExplainerEndpoints(this WebApplication app) =>
        app.MapGet(DoseExplainerPages.Path + "/{code}", (string code, HttpContext context, IRowStore store, LinkThrottle throttle) =>
        {
            var address = LinkEndpoints.Address(context);
            if (!throttle.AdmitAddress(address)) return LinkEndpoints.Page(context, LinkPages.NotValid, 404);
            // A malformed code counts against the address; a revoked page does not: a waiting room behind one address keeps its expiring links.
            if (!DoseExplainerPages.IsCode(code)) throttle.Wrong(address);
            if (DoseExplainerPage.Find(store, code) is not { } content) return LinkEndpoints.Page(context, LinkPages.NotValid, 404);
            return LinkEndpoints.Page(context, DoseExplainerPage.Render(content));
        });
}
