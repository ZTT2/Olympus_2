using Avalonia.Input;

namespace Olympus_2.Controls;

/// <summary>
/// What is being dragged onto the block canvas: either a palette entry (a block type, or "preset:" plus a preset key, see
/// <c>BlockPresets</c>) to insert, or the id of a block already on the canvas to move.
/// </summary>
public sealed record BlockDragItem(string? PaletteEntry, string? BlockId);

/// <summary>The in-process drag format shared by the block palette (source) and the block canvas (source and target).</summary>
public static class BlockDrag
{
    /// <summary>The in-process drag format carrying a <see cref="BlockDragItem"/>.</summary>
    public static readonly DataFormat<BlockDragItem> Format =
        DataFormat.CreateInProcessFormat<BlockDragItem>("olympus.report-block");

    /// <summary>Wraps an item for <c>DragDrop.DoDragDropAsync</c>.</summary>
    public static DataTransfer Create(BlockDragItem item)
    {
        var data = new DataTransfer();
        data.Add(DataTransferItem.Create(Format, item));
        return data;
    }

    /// <summary>The dragged item, or null when the data is not a block drag (for example an Explorer file drop).</summary>
    public static BlockDragItem? TryGet(IDataTransfer data) => data.TryGetValue(Format);
}
