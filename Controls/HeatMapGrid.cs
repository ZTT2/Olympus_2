using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Olympus_2.Models;

namespace Olympus_2.Controls;

/// <summary>
/// A heat map (shared block #7): rows × columns of cells coloured by a <see cref="HeatMapScale"/>, row labels on the left and
/// column labels on top, each cell's short text in it. The content is a <see cref="HeatMapData"/> the page builds; this control
/// only draws and reports the cell under the pointer (tooltip) and the cell clicked (<see cref="CellClicked"/>). Colours are the
/// theme's status tokens (Success, Info, Warning, Destructive) at a strength that grows with the band; sizes are theme tokens.
/// </summary>
public sealed class HeatMapGrid : Control
{
    public static readonly StyledProperty<HeatMapData?> DataProperty = AvaloniaProperty.Register<HeatMapGrid, HeatMapData?>(nameof(Data));

    public static readonly StyledProperty<HeatMapScale?> ScaleProperty = AvaloniaProperty.Register<HeatMapGrid, HeatMapScale?>(nameof(Scale));

    static HeatMapGrid()
    {
        AffectsMeasure<HeatMapGrid>(DataProperty);
        AffectsRender<HeatMapGrid>(DataProperty, ScaleProperty);
        FocusableProperty.OverrideDefaultValue<HeatMapGrid>(true);
    }

    public HeatMapGrid() => ActualThemeVariantChanged += (_, _) => InvalidateMeasure();

    public HeatMapData? Data
    {
        get => GetValue(DataProperty);
        set => SetValue(DataProperty, value);
    }

    public HeatMapScale? Scale
    {
        get => GetValue(ScaleProperty);
        set => SetValue(ScaleProperty, value);
    }

    /// <summary>A cell was clicked: its row and column index.</summary>
    public event EventHandler<(int Row, int Column)>? CellClicked;

    private double Resource(string key, double fallback) =>
        this.TryFindResource(key, ActualThemeVariant, out var v) && v is double d && d > 0 ? d : fallback;

    /// <summary>Theme brushes already looked up during the current render; cleared at the start of each render so a theme switch is always picked up.</summary>
    private readonly Dictionary<string, IBrush> _renderBrushes = new();

    private IBrush Brush(string key)
    {
        if (_renderBrushes.TryGetValue(key, out var cached)) return cached;
        var brush = this.TryFindResource(key, ActualThemeVariant, out var v) && v is IBrush b ? b : Brushes.Gray;
        _renderBrushes[key] = brush;
        return brush;
    }

    private double CellSize => Resource("QcDayCellWidth", 44);
    private double FontSize => Resource("FontSizeCaption", 14);
    private double Gap => Math.Max(2, CellSize / 12);

    private static readonly Typeface LabelFace = new(FontFamily.Default);

    private static FormattedText Text(string text, double size, IBrush brush) =>
        new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, LabelFace, size, brush);

    private (double RowLabelWidth, double ColumnLabelHeight) Labels()
    {
        var data = Data ?? HeatMapData.Empty;
        var size = FontSize;
        var rowWidth = data.Rows.Select(r => Text(r, size, Brushes.Black).Width).DefaultIfEmpty(0).Max() + 2 * Gap;
        // Column labels are drawn turned a quarter, so their height is the longest label's width.
        var colHeight = data.Columns.Select(c => Text(c, size, Brushes.Black).Width).DefaultIfEmpty(0).Max() + 2 * Gap;
        return (Math.Min(rowWidth, 22 * size), Math.Min(colHeight, 14 * size));
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var data = Data ?? HeatMapData.Empty;
        if (data.IsEmpty) return default;
        var (rw, ch) = Labels();
        return new Size(rw + data.Columns.Count * CellSize, ch + data.Rows.Count * CellSize);
    }

    /// <summary>The cell at a point in the control, or null.</summary>
    public (int Row, int Column)? CellAt(Point at)
    {
        var data = Data ?? HeatMapData.Empty;
        if (data.IsEmpty) return null;
        var (rw, ch) = Labels();
        var c = (int)Math.Floor((at.X - rw) / CellSize);
        var r = (int)Math.Floor((at.Y - ch) / CellSize);
        return r >= 0 && r < data.Rows.Count && c >= 0 && c < data.Columns.Count && at.X >= rw && at.Y >= ch ? (r, c) : null;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var data = Data ?? HeatMapData.Empty;
        var tip = CellAt(e.GetPosition(this)) is { } cell && data.At(cell.Row, cell.Column) is { } c
            ? c.Tip ?? $"{data.Rows[cell.Row]} · {data.Columns[cell.Column]} · {c.Text}"
            : null;
        if (!Equals(ToolTip.GetTip(this), tip)) ToolTip.SetTip(this, tip);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (CellAt(e.GetPosition(this)) is { } cell && (Data?.At(cell.Row, cell.Column)) is not null) CellClicked?.Invoke(this, cell);
    }

    private IBrush ToneBrush(HeatTone tone) => tone switch
    {
        HeatTone.Ok => Brush("SuccessColor"),
        HeatTone.Info => Brush("InfoColor"),
        HeatTone.Warn => Brush("WarningColor"),
        HeatTone.Bad => Brush("DestructiveColor"),
        _ => Brush("SurfaceInsetColor")
    };

    public override void Render(DrawingContext context)
    {
        _renderBrushes.Clear();
        var data = Data ?? HeatMapData.Empty;
        if (data.IsEmpty) return;
        var scale = Scale ?? HeatMapScale.ZScore;
        var (rw, ch) = Labels();
        var size = CellSize;
        var gap = Gap;
        var font = FontSize;
        var ink = Brush("ForegroundColor");
        var muted = Brush("MutedColor");
        var empty = Brush("SurfaceInsetColor");

        for (var c = 0; c < data.Columns.Count; c++)
        {
            var label = Text(data.Columns[c], font, muted);
            label.MaxTextWidth = ch - gap;
            label.Trimming = TextTrimming.CharacterEllipsis;
            var x = rw + c * size + (size - label.Height) / 2;
            using (context.PushTransform(Matrix.CreateRotation(-Math.PI / 2) * Matrix.CreateTranslation(x, ch - gap)))
                context.DrawText(label, new Point(0, 0));
        }

        for (var r = 0; r < data.Rows.Count; r++)
        {
            var y = ch + r * size;
            var label = Text(data.Rows[r], font, ink);
            label.MaxTextWidth = rw - 2 * gap;
            label.Trimming = TextTrimming.CharacterEllipsis;
            label.MaxLineCount = 1;
            context.DrawText(label, new Point(gap, y + (size - label.Height) / 2));
            for (var c = 0; c < data.Columns.Count; c++)
            {
                var rect = new Rect(rw + c * size + gap / 2, y + gap / 2, size - gap, size - gap);
                var cell = data.At(r, c);
                if (cell is null)
                {
                    context.DrawRectangle(null, DrawingCache.GetPen(empty, 1), rect.Deflate(gap));
                    continue;
                }

                var tone = scale.ToneOf(cell.Value);
                var strength = tone == HeatTone.None ? 1 : 0.35 + 0.65 * scale.Strength(cell.Value);
                using (context.PushOpacity(strength))
                    context.DrawRectangle(ToneBrush(tone), null, rect, gap, gap);
                if (cell.Text.Length > 0)
                {
                    var text = Text(cell.Text, font * 0.85, tone == HeatTone.None ? muted : ink);
                    text.MaxTextWidth = rect.Width;
                    context.DrawText(text, new Point(rect.X + (rect.Width - text.Width) / 2, rect.Y + (rect.Height - text.Height) / 2));
                }
            }
        }
    }
}
