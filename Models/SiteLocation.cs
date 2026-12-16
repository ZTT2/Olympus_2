using System.Globalization;
using System.Linq;

namespace Olympus_2.Models;

/// <summary>
/// A site's coordinates (glossary: Site location): the text a coordinate is stored and audited as, reading what the user
/// typed in the site editor, and the address that "Find from address" sends to the geocoder (the site's address and
/// nothing else). Pure.
/// </summary>
public static class SiteLocation
{
    /// <summary>Shown under the Latitude / Longitude fields when only one of them is filled in.</summary>
    public const string BothOrNeither = "Enter both latitude and longitude, or neither.";

    public const string LatitudeProblem = "Latitude is a number of degrees from -90 to 90.";
    public const string LongitudeProblem = "Longitude is a number of degrees from -180 to 180.";

    /// <summary>A coordinate as invariant text with up to six decimals (about 0.1 m), for the audit trail and the editor.</summary>
    public static string? Text(double? degrees) => degrees?.ToString("0.######", CultureInfo.InvariantCulture);

    /// <summary>A coordinate picked on the map, to the six decimals that <see cref="Text"/> shows.</summary>
    public static double Rounded(double degrees) => System.Math.Round(degrees, 6);

    /// <summary>A coordinate typed by the user: the current culture's number format, else the invariant one.</summary>
    public static double? Parse(string? text)
    {
        var trimmed = text?.Trim();
        if (string.IsNullOrEmpty(trimmed)) return null;
        const NumberStyles styles = NumberStyles.Float;
        if (double.TryParse(trimmed, styles, CultureInfo.CurrentCulture, out var value)
            || double.TryParse(trimmed, styles, CultureInfo.InvariantCulture, out value))
            return double.IsFinite(value) ? value : null;
        return null;
    }

    /// <summary>
    /// Reads the two fields: both blank is "no location" (nulls, no problem); one blank, an unreadable number or a value out
    /// of range gives the sentence to show and which field it is about.
    /// </summary>
    public static (double? Latitude, double? Longitude, string? Problem, bool ProblemIsLongitude) Read(string? latitude, string? longitude)
    {
        var latBlank = string.IsNullOrWhiteSpace(latitude);
        var lonBlank = string.IsNullOrWhiteSpace(longitude);
        if (latBlank && lonBlank) return (null, null, null, false);
        if (latBlank || lonBlank) return (null, null, BothOrNeither, lonBlank);
        var lat = Parse(latitude);
        if (lat is not { } la || la < -90 || la > 90) return (null, null, LatitudeProblem, false);
        var lon = Parse(longitude);
        if (lon is not { } lo || lo < -180 || lo > 180) return (null, null, LongitudeProblem, true);
        return (la, lo, null, false);
    }

    /// <summary>
    /// The address the geocoder is asked for: address lines, city, state and ZIP, joined with commas, then "USA" (sites
    /// are in US states). Empty when the site has no street or city.
    /// </summary>
    public static string Address(string? line1, string? line2, string? city, string? state, string? zip)
    {
        if (string.IsNullOrWhiteSpace(line1) && string.IsNullOrWhiteSpace(city)) return string.Empty;
        var stateZip = string.Join(" ", new[] { state, zip }.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p!.Trim()));
        var parts = new[] { line1, line2, city, stateZip }.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p!.Trim()).ToList();
        parts.Add("USA");
        return string.Join(", ", parts);
    }

    /// <summary>The address of a stored site (<see cref="Address(string?,string?,string?,string?,string?)"/>).</summary>
    public static string Address(Sites site) => Address(site.AddressLine1, site.AddressLine2, site.City, site.State, site.ZIP);
}
