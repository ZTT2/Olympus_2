namespace Olympus_2.ViewModels;

/// <summary>
/// One row of the series picker's flat list: a series row (an imported series), or, under an expanded series, one of
/// its slice rows. A flat list keeps the dropdown virtualised however many slices are shown.
/// </summary>
public abstract record SeriesPickerRow;

/// <summary>An imported series in the series picker.</summary>
public sealed record SeriesRow(ImportedSeriesItem Item) : SeriesPickerRow;

/// <summary>Slice <paramref name="Index"/> (0-based) of an expanded series; <paramref name="Label"/> is "n / N · position mm".</summary>
public sealed record SliceRow(ImportedSeriesItem Item, int Index, string Label) : SeriesPickerRow;
