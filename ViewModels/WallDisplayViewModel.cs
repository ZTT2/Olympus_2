using System;
using System.Collections.Generic;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>
/// The wall display (Q84): due this week, overdue, today's visits and where the team is. Reads again every <see cref="RefreshSeconds"/>
/// seconds with nobody at the keyboard. Holds no patient or dose data and no client contact.
/// </summary>
public sealed partial class WallDisplayViewModel : ObservableObject
{
    public const int RefreshSeconds = 60;

    private readonly Func<DateTime, WallDisplayData> _read;
    private readonly Func<DateTime> _now;

    public WallDisplayViewModel(Func<DateTime, WallDisplayData>? read = null, Func<DateTime>? now = null)
    {
        _read = read ?? WallDisplayData.Read;
        _now = now ?? (() => DateTime.Now);
        Refresh();
    }

    [ObservableProperty] private WallDisplayData _data = new(DateTime.Now, [], [], [], [], 0, 0);

    public string Title => "Olympus";
    public string Hint => "Esc leaves the wall display and locks Olympus";

    /// <summary>"Tuesday 8 December" for the header.</summary>
    public string DayText => Data.At.ToString("dddd d MMMM", System.Globalization.CultureInfo.CurrentCulture);

    public IReadOnlyList<WallLine> OverdueLines => Data.Overdue;

    /// <summary>Reads the lists again (the window's timer calls it every minute; a failed read keeps the lines on screen).</summary>
    public void Refresh()
    {
        try
        {
            Data = _read(_now());
        }
        catch (Microsoft.Data.Sqlite.SqliteException)
        {
            // The last lists stay up until the next minute.
        }

        OnPropertyChanged(nameof(DayText));
    }
}
