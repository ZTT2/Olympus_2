using System;

namespace Olympus.Browser.Services;

/// <summary>
/// Which sync service the page talks to: the one that served it (same origin, so no CORS and no address box). For development,
/// <c>?api=</c> on the page's address names another service, but only while the page and that service are both on this computer: a
/// link with <c>?api=</c> could otherwise send a person's password to someone else's server.
/// </summary>
public static class ServiceAddress
{
    private static readonly Uri Local = new("http://127.0.0.1:5090");

    public static Uri From(string? pageAddress)
    {
        if (!Uri.TryCreate(pageAddress, UriKind.Absolute, out var page) || page.Scheme is not ("http" or "https")) return Local;
        if (page.IsLoopback)
            foreach (var part in page.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
                if (part.StartsWith("api=", StringComparison.Ordinal)
                    && Uri.TryCreate(Uri.UnescapeDataString(part[4..]), UriKind.Absolute, out var api) && api.IsLoopback && api.Scheme is ("http" or "https"))
                    return new Uri(api.GetLeftPart(UriPartial.Authority));
        return new Uri(page.GetLeftPart(UriPartial.Authority));
    }
}
