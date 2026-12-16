using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace Olympus_2.Services.UiStyles;

/// <summary>
///     One colour of a style recipe, worked out from the palette in use: a colour token (or a literal such as
///     "#FFFFFFFF") and the steps applied to it in order. A recipe never names a palette's own hex.
/// </summary>
public sealed class Mix
{
    private enum Kind { Toward, Away, Alpha }

    private readonly record struct Step(Kind Kind, Mix? Other, double Amount);

    private readonly string _source;
    private readonly ImmutableArray<Step> _steps;

    private Mix(string source, ImmutableArray<Step> steps)
    {
        _source = source;
        _steps = steps;
    }

    public static Mix Of(string source) => new(source, ImmutableArray<Step>.Empty);

    /// <summary>Fully transparent: no edge, no fill.</summary>
    public static readonly Mix None = Of("#00000000");

    /// <summary>Blends toward a token or literal: 0 keeps this colour, 1 gives the other.</summary>
    public Mix To(string other, double amount) => To(Of(other), amount);

    public Mix To(Mix other, double amount) => new(_source, _steps.Add(new Step(Kind.Toward, other, amount)));

    /// <summary>
    ///     Blends toward black or white, whichever is farther from <paramref name="text" />: the colour moves away
    ///     from what is written on it, so the contrast with that text can only grow, in dark and in light themes alike.
    /// </summary>
    public Mix Away(string text, double amount) => new(_source, _steps.Add(new Step(Kind.Away, Of(text), amount)));

    /// <summary>Multiplies the colour's alpha (1 keeps it).</summary>
    public Mix A(double opacity) => new(_source, _steps.Add(new Step(Kind.Alpha, null, opacity)));

    public Color Resolve(Func<string, Color> palette)
    {
        var colour = _source.StartsWith('#') ? Color.Parse(_source) : palette(_source);
        foreach (var step in _steps)
            colour = step.Kind switch
            {
                Kind.Toward => Legibility.Lerp(colour, step.Other!.Resolve(palette), step.Amount),
                Kind.Away => Legibility.Lerp(colour,
                    Legibility.Luminance(step.Other!.Resolve(palette)) >= Legibility.Luminance(colour)
                        ? Color.FromArgb(colour.A, 0, 0, 0)
                        : Color.FromArgb(colour.A, 255, 255, 255),
                    step.Amount),
                _ => Color.FromArgb((byte)Math.Round(colour.A * Math.Clamp(step.Amount, 0, 1)), colour.R, colour.G, colour.B)
            };
        return colour;
    }
}

/// <summary>
///     How a recipe fills a surface: one colour, a gradient (top to bottom unless <see cref="Angle" /> says otherwise),
///     or, with a <see cref="Glow" />, a radial gradient out from a point.
/// </summary>
public sealed record Paint(IReadOnlyList<(double Offset, Mix Colour)> Stops, double Angle = 90, Glow? Glow = null)
{
    public static Paint Solid(Mix colour) => new([(0, colour)]);
    public static Paint Solid(string token) => Solid(Mix.Of(token));
    public static Paint Vertical(params Mix[] colours) => new(Spread(colours));
    public static Paint Horizontal(params Mix[] colours) => new(Spread(colours), 0);
    public static Paint Diagonal(params Mix[] colours) => new(Spread(colours), 45);

    /// <summary>A gradient with its stops at the given offsets (0 to 1); the angle is 0, 45 or 90 as for the factories above.</summary>
    public static Paint At(double angle, params (double Offset, Mix Colour)[] stops) => new(stops, angle);

    /// <summary>A radial gradient from the glow's centre out to its radius, the colours spread evenly.</summary>
    public static Paint Radial(Glow glow, params Mix[] colours) => new(Spread(colours), 90, glow);

    private static (double, Mix)[] Spread(Mix[] colours)
    {
        var stops = new (double, Mix)[colours.Length];
        for (var i = 0; i < colours.Length; i++) stops[i] = (colours.Length == 1 ? 0 : (double)i / (colours.Length - 1), colours[i]);
        return stops;
    }

    public Fill Resolve(Func<string, Color> palette) =>
        new(Stops.Select(s => (s.Offset, s.Colour.Resolve(palette))).ToList(), Angle, Glow);
}

/// <summary>The centre of a radial <see cref="Paint" />, relative to the surface (0 to 1 each way), and its radius (1 = the surface's size).</summary>
public readonly record struct Glow(double X, double Y, double Radius);

/// <summary>A surface's fill with its colours worked out for one palette.</summary>
public sealed record Fill(IReadOnlyList<(double Offset, Color Colour)> Stops, double Angle = 90, Glow? Glow = null)
{
    public bool IsSolid => Stops.Count == 1;

    public Fill Select(Func<Color, Color> change) => this with { Stops = Stops.Select(s => (s.Offset, change(s.Colour))).ToList() };

    /// <summary>Each colour of the fill as it is seen over each of <paramref name="under" />: every case text on it can meet.</summary>
    public IEnumerable<Color> Over(IEnumerable<Color> under) =>
        under.SelectMany(u => Stops.Select(s => Legibility.Over(s.Colour, u))).Distinct();

    /// <summary>An immutable brush: safe to share between controls.</summary>
    public IImmutableBrush ToBrush()
    {
        if (IsSolid) return new ImmutableSolidColorBrush(Stops[0].Colour);
        var stops = Stops.Select(s => new ImmutableGradientStop(s.Offset, s.Colour)).ToList();
        if (Glow is { } glow)
        {
            var centre = new RelativePoint(glow.X, glow.Y, RelativeUnit.Relative);
            return new ImmutableRadialGradientBrush(stops, 1, null, null, GradientSpreadMethod.Pad, centre, centre, glow.Radius);
        }

        var (start, end) = Angle switch
        {
            0 => (new RelativePoint(0, 0.5, RelativeUnit.Relative), new RelativePoint(1, 0.5, RelativeUnit.Relative)),
            45 => (new RelativePoint(0, 0, RelativeUnit.Relative), new RelativePoint(1, 1, RelativeUnit.Relative)),
            _ => (new RelativePoint(0.5, 0, RelativeUnit.Relative), new RelativePoint(0.5, 1, RelativeUnit.Relative))
        };
        return new ImmutableLinearGradientBrush(stops, 1, null, null, GradientSpreadMethod.Pad, start, end);
    }
}

/// <summary>One shadow of a style recipe; inset shadows draw inside the control and take no layout space.</summary>
public readonly record struct Shade(double X, double Y, double Blur, double Spread, Mix Colour, bool Inset = false)
{
    public BoxShadow Resolve(Func<string, Color> palette) => new()
    {
        OffsetX = X, OffsetY = Y, Blur = Blur, Spread = Spread, Color = Colour.Resolve(palette), IsInset = Inset
    };

    public static BoxShadows Build(IReadOnlyList<BoxShadow> shadows) =>
        shadows.Count == 0 ? default : new BoxShadows(shadows[0], shadows.Skip(1).ToArray());
}
