using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Olympus_2.Models;

namespace Olympus_2.Controls;

/// <summary>A unit's dot on a level of the stack: where it is (fractions of the level as shown), its tone, and whether it is the one found.</summary>
public sealed record FloorMapStackDot(double X, double Y, PinTone Tone, bool Found);

/// <summary>One floor of the stack: its drawing as shown and its unit dots.</summary>
public sealed record FloorMapStackLevel(int Id, string Title, Bitmap Picture, double Width, double Height, IReadOnlyList<FloorMapStackDot> Dots,
    bool Highlighted);

/// <summary>
/// The multi-floor stack (glossary: Building stack, experimental): a building's floors drawn as tilted sheets, the lowest at the
/// bottom, with every unit's dot in its due-state colour. A click on a sheet raises <see cref="LevelClicked"/>. Drawn with a 2D
/// skew, not 3D: an honest picture of which floor holds what.
/// </summary>
public sealed class FloorMapStack : Control
{
    public static readonly StyledProperty<IReadOnlyList<FloorMapStackLevel>?> LevelsProperty =
        AvaloniaProperty.Register<FloorMapStack, IReadOnlyList<FloorMapStackLevel>?>(nameof(Levels));

    public static readonly StyledProperty<System.Windows.Input.ICommand?> LevelCommandProperty =
        AvaloniaProperty.Register<FloorMapStack, System.Windows.Input.ICommand?>(nameof(LevelCommand));

    static FloorMapStack() => AffectsRender<FloorMapStack>(LevelsProperty);

    /// <summary>Lowest floor first.</summary>
    public IReadOnlyList<FloorMapStackLevel>? Levels
    {
        get => GetValue(LevelsProperty);
        set => SetValue(LevelsProperty, value);
    }

    /// <summary>Run with a level's id when it is clicked.</summary>
    public System.Windows.Input.ICommand? LevelCommand
    {
        get => GetValue(LevelCommandProperty);
        set => SetValue(LevelCommandProperty, value);
    }

    public FloorMapStack()
    {
        ClipToBounds = true;
        Cursor = new Cursor(StandardCursorType.Hand);
    }

    // The skew of one sheet, per unit of its scale: x' = x + 0.55 y, y' = 0.25 x + 0.45 y.
    private const double Xy = 0.55, Yx = 0.25, Yy = 0.45, Gap = 0.5;

    private List<(FloorMapStackLevel Level, Matrix Matrix)> Layout()
    {
        var result = new List<(FloorMapStackLevel, Matrix)>();
        if (Levels is not { Count: > 0 } levels) return result;
        var w = levels.Max(l => l.Width);
        var h = levels.Max(l => l.Height);
        var labelSpace = 150.0;
        var width = Math.Max(1, Bounds.Width - labelSpace - 24);
        var height = Math.Max(1, Bounds.Height - 24);
        var sheetHeight = Yx * w + Yy * h;
        var k = Math.Min(width / (w + Xy * h), height / (sheetHeight * (1 + Gap * (levels.Count - 1))));
        var step = sheetHeight * Gap * k;
        var totalHeight = sheetHeight * k + step * (levels.Count - 1);
        var top = (Bounds.Height - totalHeight) / 2;
        var left = labelSpace + (width - (w + Xy * h) * k) / 2;
        for (var i = 0; i < levels.Count; i++)
        {
            var level = levels[i];
            var s = k * w / Math.Max(1, level.Width);   // every sheet as wide as the widest
            var oy = top + step * (levels.Count - 1 - i);
            result.Add((level, new Matrix(s, Yx * s, Xy * s, Yy * s, left, oy)));
        }

        return result;
    }

    private IBrush Brush(string key) =>
        this.TryFindResource(key, ActualThemeVariant, out var value) && value is IBrush brush ? brush : Brushes.Gray;

    private IBrush ToneBrush(PinTone tone) => Brush(tone switch
    {
        PinTone.Error => "ErrorColor",
        PinTone.Warning => "WarningColor",
        PinTone.Success => "SuccessColor",
        _ => "MutedForegroundColor"
    });

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        context.DrawRectangle(Brush("SurfaceInsetColor"), null, new Rect(Bounds.Size));
        var layout = Layout();
        var border = Brush("BorderColor");
        var primary = Brush("PrimaryColor");
        var text = Brush("ForegroundColor");
        foreach (var (level, matrix) in layout)
        {
            var sheet = new Rect(0, 0, level.Width, level.Height);
            using (context.PushTransform(matrix))
            {
                using (context.PushOpacity(0.92))
                    context.DrawImage(level.Picture, sheet);
                context.DrawRectangle(null, new Pen(level.Highlighted ? primary : border, (level.Highlighted ? 3 : 1.5) / matrix.M11), sheet);
            }

            foreach (var dot in level.Dots)
            {
                var at = new Point(dot.X * level.Width, dot.Y * level.Height).Transform(matrix);
                if (dot.Found) context.DrawEllipse(null, new Pen(primary, 3), at, 11, 11);
                context.DrawEllipse(ToneBrush(dot.Tone), new Pen(Brush("CardBackgroundColor"), 1.5), at, 6, 6);
            }

            var corner = new Point(0, level.Height / 2).Transform(matrix);
            var label = new FormattedText(level.Title + "  " + level.Dots.Count.Plural("unit"), CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                new Typeface(FontFamily.Default, FontStyle.Normal, level.Highlighted ? FontWeight.SemiBold : FontWeight.Normal), 13, text)
            {
                MaxTextWidth = 140, Trimming = TextTrimming.CharacterEllipsis
            };
            context.DrawText(label, new Point(Math.Max(4, corner.X - label.Width - 12), corner.Y - label.Height / 2));
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        var point = e.GetPosition(this);
        foreach (var (level, matrix) in Enumerable.Reverse(Layout()))
        {
            if (!matrix.TryInvert(out var inverse)) continue;
            var local = point.Transform(inverse);
            if (local.X < 0 || local.Y < 0 || local.X > level.Width || local.Y > level.Height) continue;
            if (LevelCommand?.CanExecute(level.Id) == true) LevelCommand.Execute(level.Id);
            e.Handled = true;
            return;
        }
    }
}
