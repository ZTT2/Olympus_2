using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.Planning;

/// <summary>A link that opens directions in one map app ("Google Maps").</summary>
public sealed record DirectionLink(string App, string Url);

/// <summary>
/// Directions to a site (Q66): the links of Google Maps, Apple Maps and Waze, made from the site's coordinates, else from its address.
/// Making a link sends nothing; a map opens only when the user clicks it. Pure.
/// </summary>
public static class DirectionLinks
{
    public const string Google = "Google Maps", Apple = "Apple Maps", Waze = "Waze";

    /// <summary>The three links; none for a site with no coordinates and no address.</summary>
    public static IReadOnlyList<DirectionLink> For(Sites? site)
    {
        if (site is null) return Array.Empty<DirectionLink>();
        return For(site.Latitude, site.Longitude, SiteLocation.Address(site.AddressLine1, site.AddressLine2, site.City, site.State, site.ZIP));
    }

    public static IReadOnlyList<DirectionLink> For(double? latitude, double? longitude, string? address)
    {
        if (latitude is >= -90 and <= 90 && longitude is >= -180 and <= 180)
        {
            var point = $"{SiteLocation.Text(latitude)},{SiteLocation.Text(longitude)}";
            return new[]
            {
                new DirectionLink(Google, $"https://www.google.com/maps/dir/?api=1&destination={Uri.EscapeDataString(point)}"),
                new DirectionLink(Apple, $"https://maps.apple.com/?daddr={Uri.EscapeDataString(point)}&dirflg=d"),
                new DirectionLink(Waze, $"https://waze.com/ul?ll={Uri.EscapeDataString(point)}&navigate=yes")
            };
        }

        if (string.IsNullOrWhiteSpace(address)) return Array.Empty<DirectionLink>();
        var place = Uri.EscapeDataString(address.Trim());
        return new[]
        {
            new DirectionLink(Google, $"https://www.google.com/maps/dir/?api=1&destination={place}"),
            new DirectionLink(Apple, $"https://maps.apple.com/?daddr={place}&dirflg=d"),
            new DirectionLink(Waze, $"https://waze.com/ul?q={place}&navigate=yes")
        };
    }

    /// <summary>Where the links go, in words: the address, else the coordinates.</summary>
    public static string PlaceText(Sites site)
    {
        var address = string.Join(", ", new[] { site.AddressLine1, site.AddressLine2, site.City, $"{site.State} {site.ZIP}" }
            .Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p!.Trim()));
        return address.Length > 0 ? address : $"{SiteLocation.Text(site.Latitude)}, {SiteLocation.Text(site.Longitude)}";
    }
}
