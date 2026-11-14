using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Olympus_2.Models.Qc;

namespace Olympus_2.Controls;

/// <summary>
/// The column headings over the QC page's day grid, drawn on the same columns as <see cref="QcDayStrip"/>: one
/// title per week ("Last week · from 2026-11-02", "This week · from 2026-11-09") and, under it, each day's
/// weekday and date. Today is in the accent colour and weekends are shaded, as in the rows.
/// </summary>
public sealed class QcDayHeader : QcCanvas
{
    public static readonly StyledProperty<IReadOnlyList<DateTime>?> DaysProperty =
        AvaloniaProperty.Register<QcDayHeader, IReadOnlyList<DateTime>?>(nameof(Days));

    public static readonly StyledProperty<DateTime?> TodayProperty =
        AvaloniaProperty.Register<QcDayHeader, DateTime?>(nameof(Today));

    static QcDayHeader()
    {
        AffectsRender<QcDayHeader>(DaysProperty, TodayProperty);
        AffectsMeasure<QcDayHeader>(DaysProperty);
    }

    /// <summary>The grid's days, Monday first (<see cref="QcDayGrid.Days"/>).</summary>
    public IReadOnlyList<DateTime>? Days
    {
        get => GetValue(DaysProperty);
        set => SetValue(DaysProperty, value);
    }

    /// <summary>Today, shown in the accent colour.</summary>
    public DateTime? Today
    {
        get => GetValue(TodayProperty);
        set => SetValue(TodayProperty, value);
    }

    private double LineHeight(double size) => Text("Mo", size, Palette.Text).Height;

    private double TitleHeight => LineHeight(Palette.Caption) + Palette.MarkSize / 3;

    protected override Size MeasureOverride(Size availableSize) =>
        new((Days?.Count ?? 0) * Palette.CellWidth, TitleHeight + LineHeight(Palette.Caption) + LineHeight(Palette.Small) + Palette.MarkSize / 3);

    public override void Render(DrawingContext context)
    {
        if (Days is not { Count: > 0 } days) return;
        var p = Palette;
        var w = p.CellWidth;
        var h = Bounds.Height;
        var line = new Pen(p.Line, 1);
        var today = Today?.Date ?? DateTime.Today;
        var dayTop = TitleHeight;

        for (var i = 0; i < days.Count; i++)
        {
            var x = i * w;
            var day = days[i].Date;
            if (day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
                context.DrawRectangle(p.Weekend, null, new Rect(x, dayTop, w, Math.Max(0, h - dayTop)));
            if (i % 7 == 0)
            {
                if (i > 0) context.DrawLine(line, new Point(x + 0.5, 0), new Point(x + 0.5, h));
                var title = Text(QcDayGrid.WeekTitle(day, today), p.Caption, p.Muted);
                title.MaxTextWidth = Math.Max(1, 7 * w - w / 2);
                title.MaxLineCount = 1;
                title.Trimming = TextTrimming.CharacterEllipsis;
                title.TextAlignment = TextAlignment.Center;
                context.DrawText(title, new Point(x + w / 4, 0));
            }

            var isToday = day == today;
            var weekday = day.ToString("ddd", CultureInfo.CurrentCulture);
            var name = Text(weekday[..Math.Min(2, weekday.Length)], p.Caption, isToday ? p.Accent : p.Muted);
            context.DrawText(name, new Point(x + (w - name.Width) / 2, dayTop));
            var number = Text(day.Day.ToString(CultureInfo.CurrentCulture), p.Small, isToday ? p.Accent : p.Lead, semibold: true);
            context.DrawText(number, new Point(x + (w - number.Width) / 2, dayTop + name.Height));
        }

        context.DrawLine(line, new Point(0, h - 0.5), new Point(days.Count * w, h - 0.5));
    }
}
