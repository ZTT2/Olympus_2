using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Avalonia;

namespace Olympus_2.Models.Shielding;

/// <summary>One scan position of a scan lane: its number (1-based), distance along the barrier, reading and whether it is above the threshold.</summary>
public sealed record ScanPosition(int Number, double Along, double? Reading, bool IsAbove)
{
    public string Label => "S" + Number.ToString(CultureInfo.CurrentCulture);
    public string AlongText => Along.ToString("0.##", CultureInfo.CurrentCulture) + " m";
}

/// <summary>
/// A scan lane of a barrier's void test (glossary: Scan lane, SHD.12): a row of numbered positions at a fixed spacing along the barrier,
/// at one height, each with a reading. Positions read above the void threshold are coloured on the strip and offered as voids. Stored as
/// JSON in <c>ShieldingVerificationBarriers.ScanLane</c>. Pure.
/// </summary>
public sealed record ScanLane
{
    public const int MaxPositions = 200;

    /// <summary>Distance from the barrier's start to the first position, metres.</summary>
    public double Start { get; init; }

    /// <summary>Spacing between positions, metres.</summary>
    public double Spacing { get; init; } = 0.3;

    /// <summary>Height above the floor the lane is scanned at, metres; null when not recorded.</summary>
    public double? Height { get; init; }

    /// <summary>One reading per position (null: not read yet), in the verification's reading unit.</summary>
    public IReadOnlyList<double?> Readings { get; init; } = Array.Empty<double?>();

    [JsonIgnore] public int Count => Readings.Count;
    [JsonIgnore] public bool IsEmpty => Readings.Count == 0;

    private static readonly JsonSerializerOptions Json = new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    /// <summary>The JSON stored on the barrier; null for an empty lane (no column value).</summary>
    public string? ToJson() => IsEmpty ? null : JsonSerializer.Serialize(this, Json);

    public static ScanLane? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            var lane = JsonSerializer.Deserialize<ScanLane>(json, Json);
            // A pulled lane is not checked by the service: refuse one larger than a lane this app can make.
            return lane is null || lane.IsEmpty || lane.Readings.Count > MaxPositions ? null : lane;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// A lane of <paramref name="count"/> positions (1 to <see cref="MaxPositions"/>), keeping the readings of the positions it
    /// already had.
    /// </summary>
    public static ScanLane Generate(int count, double spacing, double start, double? height, ScanLane? previous = null)
    {
        count = Math.Clamp(count, 1, MaxPositions);
        var old = previous?.Readings ?? Array.Empty<double?>();
        return new ScanLane
        {
            Start = Math.Max(0, start), Spacing = spacing > 0 ? spacing : 0.3, Height = height,
            Readings = Enumerable.Range(0, count).Select(i => i < old.Count ? old[i] : null).ToList()
        };
    }

    /// <summary>How many positions fit along a barrier of <paramref name="length"/> metres at <paramref name="spacing"/> (both ends included).</summary>
    public static int CountFor(double length, double spacing, double start = 0) =>
        spacing <= 0 || length <= start ? 1 : Math.Clamp((int)Math.Floor((length - start) / spacing + 1e-9) + 1, 1, MaxPositions);

    public ScanLane WithReading(int index, double? reading)
    {
        if (index < 0 || index >= Count) return this;
        var list = Readings.ToList();
        list[index] = reading;
        return this with { Readings = list };
    }

    /// <summary>The positions, each marked above <paramref name="threshold"/> (never when there is no threshold or reading).</summary>
    public IReadOnlyList<ScanPosition> Positions(double? threshold) =>
        Readings.Select((r, i) => new ScanPosition(i + 1, Math.Round(Start + i * Spacing, 3), r, r is { } v && threshold is { } t && v > t)).ToList();

    /// <summary>Where position <paramref name="index"/> (0-based) lies on a wall from (x1, y1) to (x2, y2), metres; clamped to the wall.</summary>
    public Point PointOn(Point a, Point b, int index)
    {
        var length = Math.Sqrt(Math.Pow(b.X - a.X, 2) + Math.Pow(b.Y - a.Y, 2));
        if (length <= 0) return a;
        var t = Math.Clamp((Start + index * Spacing) / length, 0, 1);
        return new Point(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);
    }

    /// <summary>The strip's scale: a reading at or below the threshold is fine, above it is a suspected void (reading ÷ threshold).</summary>
    public static HeatMapScale StripScale { get; } = new(new[]
    {
        new HeatMapBand(1, HeatTone.Ok, "At or below the threshold"),
        new HeatMapBand(double.MaxValue, HeatTone.Bad, "Above the threshold"),
    });

    /// <summary>
    /// The strip drawn by the shared heat-map grid (block #7): one row, a cell per position valued reading ÷ threshold (a reading
    /// without a threshold shows grey); empty positions are blank.
    /// </summary>
    public HeatMapData Strip(double? threshold, string? unit)
    {
        var positions = Positions(threshold);
        var columns = positions.Select(p => p.Label).ToList();
        var cells = positions.Select(p => p.Reading is not { } r
                ? null
                : new HeatMapCell(threshold is { } t && t > 0 ? r / t : null, p.Number.ToString(CultureInfo.CurrentCulture),
                    $"{p.Label} at {p.AlongText}: {r.ToString("0.###", CultureInfo.CurrentCulture)} {unit}".TrimEnd() +
                    (p.IsAbove ? " (above the threshold)" : "")))
            .ToList();
        return new HeatMapData(new[] { "Scan" }, columns, new[] { (IReadOnlyList<HeatMapCell?>)cells });
    }
}
