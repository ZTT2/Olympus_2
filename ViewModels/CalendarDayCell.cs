using System;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Olympus_2.ViewModels;

/// <summary>One day of the Dashboard's calendar (a month grid of calendar tasks).</summary>
public partial class CalendarDayCell : ObservableObject
{
    public CalendarDayCell(DateTime date, bool isCurrentMonth)
    {
        Date = date.Date;
        IsCurrentMonth = isCurrentMonth;
    }

    public DateTime Date { get; }
    public bool IsCurrentMonth { get; }
    public bool IsToday => Date == DateTime.Today;
    public string DayNumber => Date.Day.ToString(CultureInfo.CurrentCulture);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTasks))]
    [NotifyPropertyChangedFor(nameof(HasManyTasks))]
    [NotifyPropertyChangedFor(nameof(ToolTipText))]
    [NotifyPropertyChangedFor(nameof(CountText))]
    private int _taskCount;

    /// <summary>The day's task count as a badge ("3"); empty with none.</summary>
    public string CountText => TaskCount > 0 ? TaskCount.ToString(CultureInfo.CurrentCulture) : string.Empty;

    [ObservableProperty] private bool _isSelected;

    public bool HasTasks => TaskCount > 0;

    /// <summary>Shows a second marker dot for busier days.</summary>
    public bool HasManyTasks => TaskCount > 1;

    public string ToolTipText => Date.ToString("dddd, MMMM d", CultureInfo.CurrentCulture) + TaskCount switch
    {
        0 => "",
        1 => " · 1 task",
        _ => $" · {TaskCount} tasks",
    };
}
