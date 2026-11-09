using Avalonia.Input;
using Olympus_2.ViewModels;

namespace Olympus_2.Controls;

/// <summary>
/// The in-process drag format for an imported series dragged from the series list onto a pane. It carries the
/// <see cref="ImportedSeriesItem"/> itself, so the drop target gets the same item the list holds.
/// </summary>
public static class SeriesDrag
{
    public static readonly DataFormat<ImportedSeriesItem> Format =
        DataFormat.CreateInProcessFormat<ImportedSeriesItem>("olympus.imported-series");

    public static DataTransfer Create(ImportedSeriesItem item)
    {
        var data = new DataTransfer();
        data.Add(DataTransferItem.Create(Format, item));
        return data;
    }

    /// <summary>The dragged series, or null when the data is not a series drag (for example an Explorer file drop).</summary>
    public static ImportedSeriesItem? TryGet(IDataTransfer data) => data.TryGetValue(Format);
}
