using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Olympus_2.Models.Qc;

namespace Olympus_2.Controls;

/// <summary>
/// The day cells of one check's row on the QC page, drawn in one control (a grid of a dozen units has hundreds of
/// cells): a mark per day, or one cell per week with its date and value for a weekly check. Days that are not one of
/// a daily check's working days are shaded, today's column is outlined and the selected record's mark is ringed. A click or the Left and Right arrow
/// keys (Home, End) pick a cell and run <see cref="SelectCommand"/> with it; the tooltip and the accessible name say
/// what the cell holds ("2026-11-12 · 8.4 HU · Fail").
/// </summary>
public sealed class QcDayStrip : QcCanvas
{
    public static readonly StyledProperty<IReadOnlyList<QcDayCell>?> CellsProperty =
        AvaloniaProperty.Register<QcDayStrip, IReadOnlyList<QcDayCell>?>(nameof(Cells));

    public static readonly StyledProperty<DateTime?> TodayProperty =
        AvaloniaProperty.Register<QcDayStrip, DateTime?>(nameof(Today));

    public static readonly StyledProperty<DateTime?> SelectedDayProperty =
        AvaloniaProperty.Register<QcDayStrip, DateTime?>(nameof(SelectedDay));

    public static readonly StyledProperty<ICommand?> SelectCommandProperty =
        AvaloniaProperty.Register<QcDayStrip, ICommand?>(nameof(SelectCommand));

    private int _focus = -1;

    static QcDayStrip()
    {
        FocusableProperty.OverrideDefaultValue<QcDayStrip>(true);
        AffectsRender<QcDayStrip>(CellsProperty, TodayProperty, SelectedDayProperty);
        AffectsMeasure<QcDayStrip>(CellsProperty);
    }

    /// <summary>The row's cells, from <see cref="QcDayGrid.Cells"/>.</summary>
    public IReadOnlyList<QcDayCell>? Cells
    {
        get => GetValue(CellsProperty);
        set => SetValue(CellsProperty, value);
    }

    /// <summary>Today: its column is outlined.</summary>
    public DateTime? Today
    {
        get => GetValue(TodayProperty);
        set => SetValue(TodayProperty, value);
    }

    /// <summary>The day of the selected record on this row (null when the row's check is not the selected one).</summary>
    public DateTime? SelectedDay
    {
        get => GetValue(SelectedDayProperty);
        set => SetValue(SelectedDayProperty, value);
    }

    /// <summary>Run with the <see cref="QcDayCell"/> picked.</summary>
    public ICommand? SelectCommand
    {
        get => GetValue(SelectCommandProperty);
        set => SetValue(SelectCommandProperty, value);
    }

    private int DayCount => Cells is { Count: > 0 } cells ? cells.Max(c => c.Column + c.Span) : 0;

    /// <summary>The cell under <paramref name="x"/> (pixels from the strip's left), or -1.</summary>
    public int CellAt(double x)
    {
        if (Cells is not { } cells) return -1;
        var column = (int)Math.Floor(x / Palette.CellWidth);
        for (var i = 0; i < cells.Count; i++)
            if (column >= cells[i].Column && column < cells[i].Column + cells[i].Span)
                return i;
        return -1;
    }

    /// <summary>Picks the cell at <paramref name="index"/>: it gets the keyboard ring, the tooltip, and the select command runs.</summary>
    public void Pick(int index)
    {
        if (Cells is not { } cells || index < 0 || index >= cells.Count || cells[index].Mark == QcMark.Future) return;
        _focus = index;
        var cell = cells[index];
        ToolTip.SetTip(this, cell.ToolTip);
        AutomationProperties.SetName(this, cell.ToolTip);
        if (SelectCommand is { } command && command.CanExecute(cell)) command.Execute(cell);
        InvalidateVisual();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == CellsProperty) _focus = -1;
    }

    /// <summary>As wide as its days; one cell width high at least (the row's height decides the rest).</summary>
    protected override Size MeasureOverride(Size availableSize) => new(DayCount * Palette.CellWidth, Palette.CellWidth);

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var i = CellAt(e.GetPosition(this).X);
        var tip = Cells is { } cells && i >= 0 && cells[i].Mark != QcMark.Future ? cells[i].ToolTip : null;
        if (!Equals(ToolTip.GetTip(this), tip)) ToolTip.SetTip(this, tip);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        var i = CellAt(e.GetPosition(this).X);
        if (i < 0) return;
        Focus(NavigationMethod.Pointer);
        Pick(i);
        e.Handled = true;
    }

    public QcDayStrip()
    {
        GotFocus += (_, _) => OnFocusIn();
        LostFocus += (_, _) => InvalidateVisual();
    }

    private static int FindIndex(IReadOnlyList<QcDayCell> cells, Func<QcDayCell, bool> match)
    {
        for (var i = 0; i < cells.Count; i++)
            if (match(cells[i])) return i;
        return -1;
    }

    private static int FindLastIndex(IReadOnlyList<QcDayCell> cells, Func<QcDayCell, bool> match)
    {
        for (var i = cells.Count - 1; i >= 0; i--)
            if (match(cells[i])) return i;
        return -1;
    }

    /// <summary>The dashed keyboard-focus outline.</summary>
    private static readonly DashStyle FocusDash = new(new double[] { 2, 2 }, 0);

    private void OnFocusIn()
    {
        if (_focus < 0 && Cells is { } cells)
        {
            // Start on the selected record, else on today (the last cell that is not in the future).
            var start = FindIndex(cells, c => SelectedDay is { } d && c.Record?.Performed.Date == d.Date);
            _focus = start >= 0 ? start : FindLastIndex(cells, c => c.Mark != QcMark.Future);
            if (_focus >= 0) AutomationProperties.SetName(this, cells[_focus].ToolTip);
        }

        InvalidateVisual();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.KeyModifiers != KeyModifiers.None || Cells is not { Count: > 0 } cells) return;
        var last = FindLastIndex(cells, c => c.Mark != QcMark.Future);
        var target = e.Key switch
        {
            Key.Left => Math.Max(0, _focus - 1),
            Key.Right => Math.Min(last, _focus + 1),
            Key.Home => 0,
            Key.End => last,
            _ => -2
        };
        if (target == -2) return;
        Pick(target);
        e.Handled = true;
    }

    public override void Render(DrawingContext context)
    {
        if (Cells is not { Count: > 0 } cells) return;
        var p = Palette;
        var w = p.CellWidth;
        var h = Bounds.Height;
        var line = DrawingCache.GetPen(p.Line, 1);

        foreach (var cell in cells)
        {
            var x = cell.Column * w;
            if (cell.Span == 1 && cell.IsOffDay)
                context.DrawRectangle(p.Weekend, null, new Rect(x, 0, w, h));
            if (cell.Column > 0 && cell.Column % 7 == 0) context.DrawLine(line, new Point(x + 0.5, 0), new Point(x + 0.5, h));
        }

        if (Today is { } today && cells.FirstOrDefault(c => c.Span == 1 && c.Day.Date == today.Date) is { } todayCell)
            context.DrawRectangle(null, DrawingCache.GetPen(p.Accent, 1), new Rect(todayCell.Column * w + 0.5, 0.5, w - 1, Math.Max(0, h - 1)));

        var s = p.MarkSize;
        for (var i = 0; i < cells.Count; i++)
        {
            var cell = cells[i];
            var x = cell.Column * w;
            // The mark sits in the cell's first day column (a weekly cell's date and value follow it).
            var box = new Rect(x + (w - s) / 2, (h - s) / 2, s, s);
            QcMarks.Draw(context, box, cell.Mark, p);
            // DQC-06: a record waiting for the physicist's review carries a small dot at the top-right corner.
            if (cell.Record?.IsAwaitingReview == true)
            {
                var r = Math.Max(2, s * 0.18);
                context.DrawEllipse(p.Accent, DrawingCache.GetPen(p.Card, 1), new Point(box.Right, box.Top), r, r);
            }
            if (cell.Caption is { } caption && cell.Mark != QcMark.Future)
            {
                var text = Text(caption, p.Small, cell.HasRecord ? p.Lead : p.Muted);
                text.MaxTextWidth = Math.Max(1, cell.Span * w - (w + s) / 2 - w / 2);
                text.MaxLineCount = 1;
                text.Trimming = TextTrimming.CharacterEllipsis;
                context.DrawText(text, new Point(box.Right + (w - s) / 2, (h - text.Height) / 2));
            }

            if (cell.HasRecord && SelectedDay is { } day && cell.Record!.Performed.Date == day.Date)
                context.DrawRectangle(null, DrawingCache.GetPen(p.Focus, 2), box.Inflate(3), s * 0.3, s * 0.3);
            if (i == _focus && IsFocused)
                context.DrawRectangle(null, DrawingCache.GetPen(p.Accent, 1, FocusDash),
                    new Rect(x + 1.5, 1.5, Math.Max(0, cell.Span * w - 3), Math.Max(0, h - 3)), 4, 4);
        }
    }
}
