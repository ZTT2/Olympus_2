using System;
using System.Globalization;
using System.Text.RegularExpressions;
using Avalonia.Media;

namespace Olympus_2.Services;

/// <summary>
/// Parses and formats colour entries for the floorplan colour picker:
///   hex      #RGB, #RRGGBB, #AARRGGBB (the # is optional)
///   rgb      rgb(255, 128, 0) · rgba(255, 128, 0, 0.5) · rgb(100%, 50%, 0%) · 255,128,0
///   hsl      hsl(210, 60%, 45%) · hsla(210, 60%, 45%, 0.8)
///   named    red, steelblue, …
/// </summary>
public static partial class ColorParser
{
    [GeneratedRegex(@"^\s*(?<fn>rgba?|hsla?)?\s*\(?\s*(?<a>[-+]?\d*\.?\d+%?)\s*[,\s]\s*(?<b>[-+]?\d*\.?\d+%?)\s*[,\s]\s*(?<c>[-+]?\d*\.?\d+%?)(?:\s*[,/\s]\s*(?<d>[-+]?\d*\.?\d+%?))?\s*\)?\s*$",
        RegexOptions.IgnoreCase)]
    private static partial Regex Functional();

    [GeneratedRegex(@"^#?(?<h>[0-9a-f]{3}|[0-9a-f]{6}|[0-9a-f]{8})$", RegexOptions.IgnoreCase)]
    private static partial Regex Hex();

    public static bool TryParse(string? text, out Color color)
    {
        color = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var s = text.Trim();

        var hex = Hex().Match(s);
        if (hex.Success)
            return Color.TryParse("#" + hex.Groups["h"].Value, out color);

        var m = Functional().Match(s);
        if (m.Success)
        {
            var fn = m.Groups["fn"].Value.ToLowerInvariant();
            var alpha = m.Groups["d"].Success ? Alpha(m.Groups["d"].Value) : 1.0;
            if (fn.StartsWith("hsl", StringComparison.Ordinal))
            {
                var h = Number(m.Groups["a"].Value);
                var sat = Fraction(m.Groups["b"].Value);
                var light = Fraction(m.Groups["c"].Value);
                color = FromHsl(h, sat, light, alpha);
                return true;
            }

            color = Color.FromArgb(
                ToByte(alpha * 255),
                Channel(m.Groups["a"].Value),
                Channel(m.Groups["b"].Value),
                Channel(m.Groups["c"].Value));
            return true;
        }

        // Named colours ("red", "SteelBlue").
        return Color.TryParse(s, out color);
    }

    /// <summary>#RRGGBB, or #AARRGGBB when not fully opaque.</summary>
    public static string ToHex(Color c) =>
        c.A == 255 ? $"#{c.R:X2}{c.G:X2}{c.B:X2}" : $"#{c.A:X2}{c.R:X2}{c.G:X2}{c.B:X2}";

    public static string ToRgb(Color c) => $"rgb({c.R}, {c.G}, {c.B})";

    public static string ToHsl(Color c)
    {
        var (h, s, l) = ToHslComponents(c);
        return string.Format(CultureInfo.InvariantCulture, "hsl({0:0}, {1:0}%, {2:0}%)", h, s * 100, l * 100);
    }

    public static Color FromHsl(double h, double s, double l, double alpha = 1)
    {
        h = ((h % 360) + 360) % 360 / 360.0;
        s = Math.Clamp(s, 0, 1);
        l = Math.Clamp(l, 0, 1);
        double r, g, b;
        if (s == 0)
        {
            r = g = b = l;
        }
        else
        {
            var q = l < 0.5 ? l * (1 + s) : l + s - l * s;
            var p = 2 * l - q;
            r = Hue(p, q, h + 1.0 / 3);
            g = Hue(p, q, h);
            b = Hue(p, q, h - 1.0 / 3);
        }

        return Color.FromArgb(ToByte(alpha * 255), ToByte(r * 255), ToByte(g * 255), ToByte(b * 255));
    }

    private static (double H, double S, double L) ToHslComponents(Color c)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        var l = (max + min) / 2;
        if (max - min < 1e-9) return (0, 0, l);
        var d = max - min;
        var s = l > 0.5 ? d / (2 - max - min) : d / (max + min);
        double h;
        if (max == r) h = (g - b) / d + (g < b ? 6 : 0);
        else if (max == g) h = (b - r) / d + 2;
        else h = (r - g) / d + 4;
        return (h * 60, s, l);
    }

    private static double Hue(double p, double q, double t)
    {
        if (t < 0) t += 1;
        if (t > 1) t -= 1;
        if (t < 1.0 / 6) return p + (q - p) * 6 * t;
        if (t < 0.5) return q;
        if (t < 2.0 / 3) return p + (q - p) * (2.0 / 3 - t) * 6;
        return p;
    }

    private static double Number(string s) =>
        double.Parse(s.TrimEnd('%'), NumberStyles.Float, CultureInfo.InvariantCulture);

    /// <summary>"45%" → 0.45; "0.45" → 0.45; "45" → 0.45.</summary>
    private static double Fraction(string s)
    {
        var v = Number(s);
        return s.EndsWith('%') || v > 1 ? v / 100 : v;
    }

    private static double Alpha(string s)
    {
        var v = Number(s);
        return Math.Clamp(s.EndsWith('%') || v > 1 ? v / 100 : v, 0, 1);
    }

    private static byte Channel(string s) =>
        ToByte(s.EndsWith('%') ? Number(s) / 100 * 255 : Number(s));

    private static byte ToByte(double v) => (byte)Math.Clamp(Math.Round(v), 0, 255);
}
