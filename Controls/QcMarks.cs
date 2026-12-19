using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Olympus_2.Models.Qc;
using Olympus_2.Services;

namespace Olympus_2.Controls;

/// <summary>
/// The brushes and sizes the QC page's drawn controls (day grid, its header, the legend marks and the trend chart) read
/// from the theme tokens (Styles/Theme.axaml). A token that cannot be found falls back to a plain grey or the
/// size noted beside it.
/// </summary>
public sealed class QcPalette
{
    public required IBrush PassFill { get; init; }
    public required IBrush PassInk { get; init; }
    public required IBrush FailFill { get; init; }
    public required IBrush FailInk { get; init; }
    public required IBrush RecordedFill { get; init; }
    public required IBrush RecordedInk { get; init; }
    public required IBrush Missed { get; init; }
    public required IBrush Due { get; init; }
    public required IBrush NoRecord { get; init; }
    public required IBrush Focus { get; init; }
    public required IBrush Accent { get; init; }
    public required IBrush AccentSoft { get; init; }
    public required IBrush Weekend { get; init; }
    public required IBrush Line { get; init; }
    public required IBrush Text { get; init; }
    public required IBrush Lead { get; init; }
    public required IBrush Muted { get; init; }
    public required IBrush Limit { get; init; }
    public required IBrush LimitBand { get; init; }
    public required IBrush Card { get; init; }

    /// <summary>Width of one day column (<c>QcDayCellWidth</c>).</summary>
    public double CellWidth { get; init; }

    /// <summary>Side of a mark (<c>QcMarkSize</c>).</summary>
    public double MarkSize { get; init; }

    /// <summary>Caption text size (<c>FontSizeCaption</c>).</summary>
    public double Caption { get; init; }

    /// <summary>Small text size (<c>FontSizeSmall</c>).</summary>
    public double Small { get; init; }

    /// <summary>The palette of <paramref name="host"/>'s theme variant.</summary>
    public static QcPalette FromTheme(Control host)
    {
        IBrush B(string key) =>
            host.TryFindResource(key, host.ActualThemeVariant, out var value) && value is IBrush brush ? brush : Brushes.Gray;
        double D(string key, double fallback) =>
            host.TryFindResource(key, host.ActualThemeVariant, out var value) && value is double d && d > 0 ? d : fallback;

        return new QcPalette
        {
            PassFill = B("SuccessBackgroundColor"), PassInk = B("SuccessForegroundColor"),
            FailFill = B("ErrorForegroundColor"), FailInk = B("CardBackgroundColor"),
            RecordedFill = B("SurfaceRaisedColor"), RecordedInk = B("ForegroundLeadColor"),
            Missed = B("ErrorForegroundColor"), Due = B("WarningForegroundColor"), NoRecord = B("OutlineColor"),
            Focus = B("FocusRingColor"), Accent = B("AccentColor"), AccentSoft = B("AccentColor10"),
            Weekend = B("SurfaceInsetColor"), Line = B("BorderColor"), Text = B("ForegroundColor"), Lead = B("ForegroundLeadColor"),
            Muted = B("MutedColor"), Limit = B("ChartLimitColor"), LimitBand = B("SuccessColor10"), Card = B("CardBackgroundColor"),
            CellWidth = D("QcDayCellWidth", 44), MarkSize = D("QcMarkSize", 26),
            Caption = D("FontSizeCaption", 16), Small = D("FontSizeSmall", 17)
        };
    }
}

/// <summary>
/// A control the QC page draws itself. It reads <see cref="QcPalette"/> from the theme and repaints when the theme
/// changes, also a change that keeps the variant (Dark to Nord Dark, see <see cref="ThemeService.Changed"/>).
/// </summary>
public abstract class QcCanvas : Control
{
    private QcPalette? _palette;

    protected QcCanvas()
    {
        ActualThemeVariantChanged += (_, _) => OnThemeChanged();
    }

    /// <summary>The current palette, read once per theme.</summary>
    protected QcPalette Palette => _palette ??= QcPalette.FromTheme(this);

    /// <summary>The app's default face, regular or semibold.</summary>
    protected static Typeface Face(bool semibold = false) => semibold ? SemiBoldFace : RegularFace;

    private static readonly Typeface RegularFace = new(FontFamily.Default, FontStyle.Normal, FontWeight.Normal);
    private static readonly Typeface SemiBoldFace = new(FontFamily.Default, FontStyle.Normal, FontWeight.SemiBold);

    /// <summary>Text laid out for drawing.</summary>
    protected static FormattedText Text(string text, double size, IBrush brush, bool semibold = false) =>
        new(text, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Face(semibold), size, brush);

    private void OnThemeChanged()
    {
        _palette = null;
        InvalidateMeasure();
        InvalidateVisual();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ThemeService.Changed += OnThemeChanged;
        OnThemeChanged();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        ThemeService.Changed -= OnThemeChanged;
    }
}

/// <summary>Draws the QC marks: each a small rounded square with its own icon, so no mark depends on colour alone.</summary>
public static class QcMarks
{
    /// <summary>The dashed outline of a due mark.</summary>
    private static readonly DashStyle DueDash = new(new double[] { 2, 1.5 }, 0);

    /// <summary>Draws <paramref name="mark"/> filling <paramref name="box"/> (a square). <see cref="QcMark.Future"/> draws nothing.</summary>
    public static void Draw(DrawingContext context, Rect box, QcMark mark, QcPalette palette)
    {
        if (mark == QcMark.Future) return;
        var s = Math.Min(box.Width, box.Height);
        var r = s * 0.25;
        var stroke = Math.Max(1.5, s * 0.09);
        Point P(double x, double y) => new(box.X + box.Width * x, box.Y + box.Height * y);
        Pen Ink(IBrush brush) => DrawingCache.GetPen(brush, stroke, cap: PenLineCap.Round, join: PenLineJoin.Round);
        var inner = box.Deflate(stroke / 2);

        switch (mark)
        {
            case QcMark.Pass:
                context.DrawRectangle(palette.PassFill, null, box, r, r);
                DrawPolyline(context, Ink(palette.PassInk), P(0.28, 0.52), P(0.44, 0.68), P(0.74, 0.36));
                break;
            case QcMark.Fail:
                context.DrawRectangle(palette.FailFill, null, box, r, r);
                context.DrawLine(Ink(palette.FailInk), P(0.5, 0.26), P(0.5, 0.56));
                context.DrawEllipse(palette.FailInk, null, P(0.5, 0.72), stroke * 0.7, stroke * 0.7);
                break;
            case QcMark.Recorded:
                context.DrawRectangle(palette.RecordedFill, null, box, r, r);
                context.DrawEllipse(palette.RecordedInk, null, P(0.5, 0.5), s * 0.13, s * 0.13);
                break;
            case QcMark.Missed:
                context.DrawRectangle(null, DrawingCache.GetPen(palette.Missed, stroke), inner, r, r);
                context.DrawLine(Ink(palette.Missed), P(0.35, 0.35), P(0.65, 0.65));
                context.DrawLine(Ink(palette.Missed), P(0.65, 0.35), P(0.35, 0.65));
                break;
            case QcMark.Due:
                context.DrawRectangle(null, DrawingCache.GetPen(palette.Due, stroke, DueDash), inner, r, r);
                context.DrawEllipse(null, Ink(palette.Due), P(0.5, 0.5), s * 0.22, s * 0.22);
                DrawPolyline(context, Ink(palette.Due), P(0.5, 0.36), P(0.5, 0.5), P(0.6, 0.56));
                break;
            case QcMark.NoRecord:
                context.DrawLine(Ink(palette.NoRecord), P(0.36, 0.5), P(0.64, 0.5));
                break;
        }
    }

    private static void DrawPolyline(DrawingContext context, Pen pen, params Point[] points)
    {
        for (var i = 1; i < points.Length; i++) context.DrawLine(pen, points[i - 1], points[i]);
    }
}

/// <summary>One QC mark on its own, as in the page's legend (sized by the <c>QcMarkSize</c> token).</summary>
public sealed class QcMarkIcon : QcCanvas
{
    public static readonly StyledProperty<QcMark> MarkProperty = AvaloniaProperty.Register<QcMarkIcon, QcMark>(nameof(Mark));

    static QcMarkIcon() => AffectsRender<QcMarkIcon>(MarkProperty);

    /// <summary>The mark drawn.</summary>
    public QcMark Mark
    {
        get => GetValue(MarkProperty);
        set => SetValue(MarkProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize) => new(Palette.MarkSize, Palette.MarkSize);

    public override void Render(DrawingContext context)
    {
        var s = Palette.MarkSize;
        QcMarks.Draw(context, new Rect((Bounds.Width - s) / 2, (Bounds.Height - s) / 2, s, s), Mark, Palette);
    }
}
