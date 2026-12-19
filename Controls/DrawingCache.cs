using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Avalonia.Media;

namespace Olympus_2.Controls;

/// <summary>
/// Reuses the pens, dash styles and solid brushes that custom controls would otherwise allocate on
/// every frame. Pens are keyed by brush instance (not by colour), so a theme switch, which hands the
/// controls different brush instances, naturally produces new pens; nothing theme-dependent is kept
/// beyond what the key itself identifies. Each cache is cleared when it grows past
/// <see cref="MaxEntries"/>.
/// </summary>
internal static class DrawingCache
{
    private const int MaxEntries = 256;

    /// <summary>Dash style 4 on, 3 off (zone borders).</summary>
    public static readonly DashStyle Dash43 = new(new double[] { 4, 3 }, 0);

    /// <summary>Dash style 3 on, 3 off (distance lines).</summary>
    public static readonly DashStyle Dash33 = new(new double[] { 3, 3 }, 0);

    /// <summary>Dash style 2 on, 3 off (label leader lines).</summary>
    public static readonly DashStyle Dash23 = new(new double[] { 2, 3 }, 0);

    /// <summary>Dash style 3 on, 2 off (selected label outline).</summary>
    public static readonly DashStyle Dash32 = new(new double[] { 3, 2 }, 0);

    private readonly record struct PenKey(IBrush? Brush, double Thickness, IDashStyle? Dash, PenLineCap Cap, PenLineJoin Join);

    private sealed class PenKeyComparer : IEqualityComparer<PenKey>
    {
        public bool Equals(PenKey a, PenKey b) =>
            ReferenceEquals(a.Brush, b.Brush) && a.Thickness == b.Thickness && ReferenceEquals(a.Dash, b.Dash)
            && a.Cap == b.Cap && a.Join == b.Join;

        public int GetHashCode(PenKey k) =>
            System.HashCode.Combine(RuntimeHelpers.GetHashCode(k.Brush), k.Thickness,
                RuntimeHelpers.GetHashCode(k.Dash), k.Cap, k.Join);
    }

    private static readonly object Gate = new();
    private static readonly Dictionary<PenKey, Pen> Pens = new(new PenKeyComparer());
    private static readonly Dictionary<(Color Color, double Opacity), SolidColorBrush> Brushes = new();

    /// <summary>A pen for the given brush instance and stroke settings, created once and reused.</summary>
    public static Pen GetPen(IBrush? brush, double thickness, IDashStyle? dash = null,
        PenLineCap cap = PenLineCap.Flat, PenLineJoin join = PenLineJoin.Miter)
    {
        var key = new PenKey(brush, thickness, dash, cap, join);
        lock (Gate)
        {
            if (Pens.TryGetValue(key, out var pen)) return pen;
            if (Pens.Count >= MaxEntries) Pens.Clear();
            pen = new Pen(brush, thickness, dash, cap, join);
            Pens[key] = pen;
            return pen;
        }
    }

    /// <summary>A solid brush for a fixed colour (such as a user-chosen wall colour), created once and reused.</summary>
    public static SolidColorBrush Solid(Color color, double opacity = 1)
    {
        lock (Gate)
        {
            if (Brushes.TryGetValue((color, opacity), out var brush)) return brush;
            if (Brushes.Count >= MaxEntries) Brushes.Clear();
            brush = new SolidColorBrush(color, opacity);
            Brushes[(color, opacity)] = brush;
            return brush;
        }
    }
}
