using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus.Sync.Contracts;

/// <summary>
/// One shielded wall of a unit's room (B3.35, Room View): its barrier name and the area beyond it, the compass bearing its name gives (null
/// when the name says no direction), the lead the approved design requires (mm Pb) and the verification's result for it (null: not verified).
/// </summary>
public sealed record ClientRoomWall(string Name, string? AdjacentArea, double? Bearing, double? RequiredLeadMm, string? Specified, string? Verified);

/// <summary>An MR magnet's controlled-access line from its reference model: extents from isocentre, across and along the bore, in metres.</summary>
public sealed record ClientFringeLine(string Label, double RadialMetres, double AxialMetres);

/// <summary>
/// <c>GET /client/units/{uid}/room</c> answer (B3.35, experimental): the walls of the unit's newest approved shielding design and its 5 G line.
/// Read only, from the rows the account pulls, so it shows nothing the account could not already pull.
/// </summary>
public sealed record ClientRoomResponse(string UnitLabel, string? DesignName, IReadOnlyList<ClientRoomWall> Walls, ClientFringeLine? Fringe)
{
    public bool IsEmpty => Walls.Count == 0 && Fringe is null;
}

/// <summary>The pure rules of the Room View (B3.35), shared by the service and the browser client.</summary>
public static class ClientRoom
{
    public static string Path(string unitUid) => $"/client/units/{Uri.EscapeDataString(unitUid)}/room";

    private static readonly Dictionary<string, double> Words = new(StringComparer.Ordinal)
    {
        ["north"] = 0, ["northeast"] = 45, ["east"] = 90, ["southeast"] = 135, ["south"] = 180, ["southwest"] = 225, ["west"] = 270, ["northwest"] = 315
    };

    private static readonly Dictionary<string, double> Letters = new(StringComparer.Ordinal)
    {
        ["n"] = 0, ["ne"] = 45, ["e"] = 90, ["se"] = 135, ["s"] = 180, ["sw"] = 225, ["w"] = 270, ["nw"] = 315
    };

    private static readonly char[] Separators = [' ', '/', ',', '(', ')', '.', ':', '_', '-', ';'];

    private static string[] WordsOf(string? name) =>
        (name ?? string.Empty).ToLowerInvariant().Split(Separators, StringSplitOptions.RemoveEmptyEntries);

    /// <summary>
    /// True when a design names its walls by letters ("Wall A", "B wall", "C"): then N, E, S and W are letters of that scheme, not directions.
    /// </summary>
    public static bool UsesLetterScheme(IEnumerable<string?> names) =>
        names.Any(n => WordsOf(n).Any(w => w.Length == 1 && char.IsLetter(w[0]) && !Letters.ContainsKey(w)));

    /// <summary>
    /// The compass bearing a barrier's name gives, from its first direction word ("North wall" 0°, "north-east partition" 45°, "Wall to the
    /// south" 180°), or null. Short forms (N, SE…) count only right before or after the word "wall", and not in a design that names its walls by
    /// letters (<paramref name="letterScheme"/>). Shielding designs name walls this way; there is no surveyed orientation to read.
    /// </summary>
    public static double? BearingOf(string? name, bool letterScheme = false)
    {
        var words = WordsOf(name);
        for (var i = 0; i < words.Length; i++)
        {
            var word = words[i];
            // "north-east" and "north east" are one direction.
            if (word is "north" or "south" && i + 1 < words.Length && words[i + 1] is "east" or "west") return Words[word + words[i + 1]];
            if (Words.TryGetValue(word, out var bearing)) return bearing;
            if (!letterScheme && Letters.TryGetValue(word, out bearing)
                && ((i + 1 < words.Length && words[i + 1] == "wall") || (i > 0 && words[i - 1] == "wall")))
                return bearing;
        }

        return null;
    }

    /// <summary>
    /// The bearing at which a wall shows on the phone's screen, 0 = straight ahead: its compass bearing less the phone's heading, 0 to 360.
    /// Without a heading (no compass), the plan is shown north up.
    /// </summary>
    public static double ScreenAngle(double bearing, double? heading) => ((bearing - (heading ?? 0)) % 360 + 360) % 360;

    /// <summary>"0.5 mm Pb required · Pass" style summary of a wall's lead, the pieces that are known.</summary>
    public static string LeadText(ClientRoomWall wall, Func<double, string> required, string notVerified)
    {
        var parts = new List<string>();
        if (wall.RequiredLeadMm is { } mm) parts.Add(required(mm));
        if (!string.IsNullOrWhiteSpace(wall.Specified)) parts.Add(wall.Specified!);
        parts.Add(string.IsNullOrWhiteSpace(wall.Verified) ? notVerified : wall.Verified!);
        return string.Join(" · ", parts);
    }
}
