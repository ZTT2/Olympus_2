using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Olympus_2.Models;
using Olympus_2.Services;

namespace Olympus_2.Controls;

/// <summary>World-to-screen mapping used by the renderer.</summary>
public readonly record struct FloorplanView(double Scale, Vector Offset, Size Size)
{
    public Point ToScreen(Point w) => new(w.X * Scale + Offset.X, w.Y * Scale + Offset.Y);
    public Point ToWorld(Point s) => new((s.X - Offset.X) / Scale, (s.Y - Offset.Y) / Scale);
}

/// <summary>Colours for on-screen (from the theme, see <see cref="FromTheme" />) and exported (fixed, print-friendly) drawings.</summary>
public sealed class FloorplanPalette
{
    public required IBrush Background { get; init; }
    public required IBrush GridMinor { get; init; }
    public required IBrush GridMajor { get; init; }
    public required IBrush ZoneFill { get; init; }
    public required IBrush ZoneFillControlled { get; init; }
    public required IBrush ZoneBorder { get; init; }
    public required IBrush Wall { get; init; }
    public required IBrush WallPrimary { get; init; }
    public required IBrush Text { get; init; }
    public required IBrush TextMuted { get; init; }
    public required IBrush Accent { get; init; }
    public required IBrush Source { get; init; }
    public required IBrush Distance { get; init; }
    public required IBrush LabelBackground { get; init; }

    /// <summary>Default line colour and fill for symbols (doors, equipment, furniture, people).</summary>
    public required IBrush SymbolStroke { get; init; }
    public required IBrush SymbolFill { get; init; }

    /// <summary>Opacity of a zone's fill when it has its own colour (its border is drawn solid).</summary>
    public double ZoneTintOpacity { get; init; } = 0.2;

    private static IBrush B(string hex) => new SolidColorBrush(Color.Parse(hex));

    /// <summary>
    ///     The on-screen palette from the theme tokens (Styles/Theme.axaml) of <paramref name="host" />'s theme variant.
    ///     A token that cannot be found keeps its <see cref="Screen" /> colour.
    /// </summary>
    public static FloorplanPalette FromTheme(Control host)
    {
        IBrush Token(string key, IBrush fallback, double opacity = 1)
        {
            if (!host.TryFindResource(key, host.ActualThemeVariant, out var value) || value is not ISolidColorBrush brush)
                return fallback;
            return opacity >= 1 ? brush : new SolidColorBrush(brush.Color, brush.Opacity * opacity);
        }

        var s = Screen;
        return new FloorplanPalette
        {
            Background = Token("SurfaceInsetColor", s.Background),
            GridMinor = Token("BorderColor30", s.GridMinor),
            GridMajor = Token("BorderColor60", s.GridMajor),
            ZoneFill = Token("MutedColor", s.ZoneFill, 0.2),
            ZoneFillControlled = Token("PrimaryColor10", s.ZoneFillControlled),
            ZoneBorder = Token("OutlineColor", s.ZoneBorder),
            Wall = Token("ForegroundLeadColor", s.Wall),
            WallPrimary = Token("ForegroundColor", s.WallPrimary),
            Text = Token("ForegroundColor", s.Text),
            TextMuted = Token("MutedColor", s.TextMuted),
            Accent = Token("PrimaryColor", s.Accent),
            Source = Token("ForegroundColor", s.Source),
            Distance = Token("MutedColor", s.Distance),
            LabelBackground = Token("CardBackgroundColor", s.LabelBackground, 0.9),
            SymbolStroke = Token("ForegroundLeadColor", s.SymbolStroke),
            SymbolFill = Token("ForegroundColor", s.SymbolFill, 0.12)
        };
    }

    /// <summary>Fixed dark colours: the fallback when a theme token is missing.</summary>
    public static readonly FloorplanPalette Screen = new()
    {
        Background = B("#FF101011"),
        GridMinor = B("#FF19191B"),
        GridMajor = B("#FF26262A"),
        ZoneFill = B("#33A3A3A8"),
        ZoneFillControlled = B("#22E8E8E8"),
        ZoneBorder = B("#FF5A5A60"),
        Wall = B("#FFB4B4B9"),
        WallPrimary = B("#FFF2F2F2"),
        Text = B("#FFEDEDED"),
        TextMuted = B("#FF8A8A90"),
        Accent = B("#FFFFFFFF"),
        Source = B("#FFE8E8E8"),
        Distance = B("#FF7A7A80"),
        LabelBackground = B("#E6151516"),
        SymbolStroke = B("#FFC9C9CE"),
        SymbolFill = B("#1FFFFFFF")
    };

    public static readonly FloorplanPalette Print = new()
    {
        Background = B("#FFFFFFFF"),
        GridMinor = B("#FFF2F2F2"),
        GridMajor = B("#FFE2E2E4"),
        ZoneFill = B("#22000000"),
        ZoneFillControlled = B("#11000000"),
        ZoneBorder = B("#FF8A8A90"),
        Wall = B("#FF45454A"),
        WallPrimary = B("#FF000000"),
        Text = B("#FF111112"),
        TextMuted = B("#FF55555A"),
        Accent = B("#FF000000"),
        Source = B("#FF111112"),
        Distance = B("#FF8A8A90"),
        LabelBackground = B("#E6FFFFFF"),
        SymbolStroke = B("#FF2E2E33"),
        SymbolFill = B("#14000000"),
        ZoneTintOpacity = 0.16
    };
}
