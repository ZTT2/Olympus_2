using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models;

namespace Olympus_2.Services.Maps;

/// <summary>
/// What the Site Map draws for a site, or for several that would overlap (glossary: Count mark): its sites, the middle of them in
/// world pixels at zoom 0, and the worst tone among them.
/// </summary>
public sealed class SiteMark
{
    internal SiteMark(IReadOnlyList<SiteMapPin> pins, MapPoint world)
    {
        Pins = pins;
        World = world;
        Tone = pins.Max(p => p.Tone);
    }

    public IReadOnlyList<SiteMapPin> Pins { get; }
    public MapPoint World { get; }
    public PinTone Tone { get; }
    public int Count => Pins.Count;
    public bool IsCount => Pins.Count > 1;

    internal bool Holds(int siteId) => Pins.Any(p => p.SiteId == siteId);
}

/// <summary>
/// The marks of a set of pins at every zoom. Pins closer than <see cref="Reach"/> pixels on the screen share one mark. Worked out
/// from the largest zoom outwards in steps of <see cref="LevelStep"/>, each step joining the marks of the one before, so a mark
/// only ever grows on the way out and splits on the way in: no site jumps from one mark to another, and between two steps nothing
/// changes. The order of the pins does not matter. Pure.
/// </summary>
public sealed class SiteMarkIndex
{
    /// <summary>Marks nearer than this (pixels, middle to middle) are joined: two round marks side by side just touch.</summary>
    public const double Reach = 34;

    /// <summary>The marks change only at multiples of this zoom.</summary>
    public const double LevelStep = 0.5;

    /// <summary>Sites that come apart only above this zoom are treated as one place (about 50 m): a click spreads them out.</summary>
    public const double SamePlaceZoom = 16;

    private readonly IReadOnlyList<SiteMark>[] _levels;

    public SiteMarkIndex(IEnumerable<SiteMapPin> pins)
    {
        _levels = new IReadOnlyList<SiteMark>[(int)((WebMercator.MaxZoom - WebMercator.MinZoom) / LevelStep) + 1];
        IReadOnlyList<SiteMark> marks = pins.OrderBy(p => p.SiteId)
            .Select(p => new SiteMark([p], WebMercator.ToPixel(p.Latitude, p.Longitude, 0))).ToList();
        for (var i = _levels.Length - 1; i >= 0; i--)
            _levels[i] = marks = Join(marks, Reach / Math.Pow(2, ZoomOf(i)));
    }

    /// <summary>The marks at a zoom.</summary>
    public IReadOnlyList<SiteMark> At(double zoom) => _levels[LevelOf(zoom)];

    /// <summary>The lowest zoom at which the mark's sites are in more than one mark; null when they never come apart.</summary>
    public double? SplitZoom(SiteMark mark)
    {
        var first = mark.Pins[0].SiteId;
        for (var i = 0; i < _levels.Length; i++)
            if (_levels[i].First(m => m.Holds(first)).Count < mark.Count) return ZoomOf(i);
        return null;
    }

    /// <summary>True when a click on the mark spreads its sites out, because zooming in would not part them.</summary>
    public bool IsSamePlace(SiteMark mark) => mark.IsCount && (SplitZoom(mark) ?? double.MaxValue) > SamePlaceZoom;

    /// <summary>
    /// Where each of <paramref name="count"/> sites at one place is drawn around it (pixels from the place): evenly on a ring, and
    /// on more rings outside it when one is full.
    /// </summary>
    public static IReadOnlyList<(double X, double Y)> SpreadOffsets(int count)
    {
        const double firstRing = 38, gap = 28;
        var offsets = new List<(double, double)>(count);
        for (var radius = firstRing; offsets.Count < count; radius += gap)
        {
            var onRing = Math.Min(count - offsets.Count, (int)(2 * Math.PI * radius / gap));
            for (var i = 0; i < onRing; i++)
            {
                var angle = 2 * Math.PI * i / onRing - Math.PI / 2;
                offsets.Add((radius * Math.Cos(angle), radius * Math.Sin(angle)));
            }
        }
        return offsets;
    }

    private static double ZoomOf(int level) => WebMercator.MinZoom + level * LevelStep;

    private int LevelOf(double zoom) =>
        Math.Clamp((int)Math.Floor((zoom - WebMercator.MinZoom) / LevelStep + 1e-9), 0, _levels.Length - 1);

    /// <summary>Joins marks nearer than <paramref name="reach"/> until none are.</summary>
    private static IReadOnlyList<SiteMark> Join(IReadOnlyList<SiteMark> marks, double reach)
    {
        while (true)
        {
            var joined = JoinOnce(marks, reach);
            if (joined.Count == marks.Count) return marks;
            marks = joined;
        }
    }

    private static List<SiteMark> JoinOnce(IReadOnlyList<SiteMark> marks, double reach)
    {
        // A grid of cells one reach wide: the marks near one are in its cell or the eight around it.
        var cells = new Dictionary<(long, long), List<int>>();
        (long X, long Y) CellOf(MapPoint p) => ((long)Math.Floor(p.X / reach), (long)Math.Floor(p.Y / reach));
        for (var i = 0; i < marks.Count; i++)
        {
            var cell = CellOf(marks[i].World);
            if (!cells.TryGetValue(cell, out var here)) cells[cell] = here = [];
            here.Add(i);
        }

        var taken = new bool[marks.Count];
        var result = new List<SiteMark>(marks.Count);
        for (var i = 0; i < marks.Count; i++)
        {
            if (taken[i]) continue;
            taken[i] = true;
            var from = marks[i].World;
            var (cx, cy) = CellOf(from);
            List<SiteMark>? near = null;
            for (var x = cx - 1; x <= cx + 1; x++)
            for (var y = cy - 1; y <= cy + 1; y++)
            {
                if (!cells.TryGetValue((x, y), out var there)) continue;
                foreach (var j in there)
                {
                    if (taken[j]) continue;
                    var (dx, dy) = (marks[j].World.X - from.X, marks[j].World.Y - from.Y);
                    if (dx * dx + dy * dy >= reach * reach) continue;
                    taken[j] = true;
                    (near ??= [marks[i]]).Add(marks[j]);
                }
            }
            result.Add(near is null ? marks[i] : Together(near));
        }
        return result;
    }

    private static SiteMark Together(List<SiteMark> marks)
    {
        double count = marks.Sum(m => m.Count);
        var middle = new MapPoint(marks.Sum(m => m.World.X * m.Count) / count, marks.Sum(m => m.World.Y * m.Count) / count);
        return new SiteMark(marks.SelectMany(m => m.Pins).OrderBy(p => p.SiteId).ToList(), middle);
    }
}
