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

    private static readonly (string Word, double Bearing)[] Directions =
    [
        ("north-east", 45), ("northeast", 45), ("north-west", 315), ("northwest", 315), ("south-east", 135), ("southeast", 135),
        ("south-west", 225), ("southwest", 225), ("north", 0), ("east", 90), ("south", 180), ("west", 270),
        ("ne", 45), ("nw", 315), ("se", 135), ("sw", 225), ("n", 0), ("e", 90), ("s", 180), ("w", 270)
    ];

    /// <summary>
    /// The compass bearing a barrier's name gives ("North wall" 0°, "SE wall" 135°), or null. Short forms count only as whole words, so
    /// "Store" or "Wall A" give none. Shielding designs name walls this way; there is no surveyed orientation to read.
    /// </summary>
    public static double? BearingOf(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        var words = name.ToLowerInvariant().Split([' ', '/', ',', '(', ')', '.', ':', '_'], StringSplitOptions.RemoveEmptyEntries);
        foreach (var (word, bearing) in Directions)
            if (words.Contains(word)) return bearing;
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
