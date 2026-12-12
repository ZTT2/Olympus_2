using System;
using System.Collections.Generic;
using System.Globalization;

namespace Olympus_2.Services;

/// <summary>Settings › Region (SET.01), kept per computer in <c>display-settings.json</c>; "System" follows the operating system.</summary>
public sealed class RegionOptions
{
    public string DateFormat { get; set; } = RegionService.System;
    public string Clock { get; set; } = RegionService.System;
    public string WeekStart { get; set; } = RegionService.System;
    public string Decimal { get; set; } = RegionService.System;

    public RegionOptions Copy() => (RegionOptions)MemberwiseClone();
}

/// <summary>
/// Applies Settings › Region (SET.01): the operating system's culture with the date format, 12 or 24 hour clock, first day of the
/// week and decimal separator chosen here, as the app's current culture. Stored data is unaffected (it is written invariant); text
/// shown after the change uses it, and a restart applies it everywhere.
/// </summary>
public static class RegionService
{
    public const string System = "System";
    public const string Clock24 = "24-hour";
    public const string Clock12 = "12-hour";

    public static IReadOnlyList<string> DateFormats { get; } = [System, "yyyy-MM-dd", "dd/MM/yyyy", "MM/dd/yyyy", "d MMM yyyy"];
    public static IReadOnlyList<string> Clocks { get; } = [System, Clock24, Clock12];
    public static IReadOnlyList<string> WeekStarts { get; } = [System, nameof(DayOfWeek.Monday), nameof(DayOfWeek.Sunday), nameof(DayOfWeek.Saturday)];
    public static IReadOnlyList<string> Decimals { get; } = [System, ".", ","];

    /// <summary>The operating system's culture, as it was before the first change.</summary>
    private static CultureInfo? _system;

    /// <summary>The operating system's culture (before Olympus changed it).</summary>
    public static CultureInfo SystemCulture => _system ?? CultureInfo.CurrentCulture;

    /// <summary>A value of <paramref name="choices"/>, or System.</summary>
    public static string Normalize(string? value, IReadOnlyList<string> choices)
    {
        foreach (var choice in choices)
            if (string.Equals(choice, value?.Trim(), StringComparison.Ordinal)) return choice;
        return System;
    }

    /// <summary>True when every choice is System (the culture is the operating system's own).</summary>
    public static bool IsSystem(RegionOptions o) =>
        o.DateFormat == System && o.Clock == System && o.WeekStart == System && o.Decimal == System;

    /// <summary><paramref name="system"/> with the choices of <paramref name="options"/> on it (a read-write copy).</summary>
    public static CultureInfo Build(CultureInfo system, RegionOptions options)
    {
        var c = (CultureInfo)system.Clone();
        var dates = c.DateTimeFormat;
        var date = Normalize(options.DateFormat, DateFormats);
        if (date != System) dates.ShortDatePattern = date;
        switch (Normalize(options.Clock, Clocks))
        {
            case Clock24:
                dates.ShortTimePattern = "HH:mm";
                dates.LongTimePattern = "HH:mm:ss";
                break;
            case Clock12:
                dates.ShortTimePattern = "h:mm tt";
                dates.LongTimePattern = "h:mm:ss tt";
                if (string.IsNullOrEmpty(dates.AMDesignator)) dates.AMDesignator = "AM";
                if (string.IsNullOrEmpty(dates.PMDesignator)) dates.PMDesignator = "PM";
                break;
        }
        var week = Normalize(options.WeekStart, WeekStarts);
        if (week != System) dates.FirstDayOfWeek = Enum.Parse<DayOfWeek>(week);
        var separator = Normalize(options.Decimal, Decimals);
        if (separator != System)
        {
            var n = c.NumberFormat;
            var group = separator == "," ? "." : ",";
            n.NumberDecimalSeparator = n.CurrencyDecimalSeparator = n.PercentDecimalSeparator = separator;
            if (n.NumberGroupSeparator == separator) n.NumberGroupSeparator = group;
            if (n.CurrencyGroupSeparator == separator) n.CurrencyGroupSeparator = group;
            if (n.PercentGroupSeparator == separator) n.PercentGroupSeparator = group;
        }
        return c;
    }

    /// <summary>Makes the culture built from <paramref name="options"/> the app's culture (this thread and new ones).</summary>
    public static void Apply(RegionOptions? options)
    {
        var o = options ?? new RegionOptions();
        if (IsSystem(o))
        {
            // Nothing chosen: the culture is left alone, unless Olympus changed it earlier.
            if (_system is null) return;
            CultureInfo.CurrentCulture = _system;
            CultureInfo.DefaultThreadCurrentCulture = null;
            _system = null;
            return;
        }
        _system ??= CultureInfo.CurrentCulture;
        var culture = Build(_system, o);
        CultureInfo.CurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentCulture = culture;
    }

    /// <summary>"Fri 2026-12-11 · 14:05 · 1,234.5 · week starts Monday" in <paramref name="culture"/>.</summary>
    public static string Sample(CultureInfo culture, DateTime now) =>
        $"{now.ToString("ddd", culture)} {now.ToString("d", culture)} · {now.ToString("t", culture)} · " +
        $"{1234.5.ToString("N1", culture)} · week starts {culture.DateTimeFormat.FirstDayOfWeek}";
}
