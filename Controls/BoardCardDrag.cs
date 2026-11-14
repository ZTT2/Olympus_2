using Avalonia.Input;
using Olympus_2.ViewModels.Boards;

namespace Olympus_2.Controls;

/// <summary>
/// The in-process drag format for a board card. It carries the <see cref="BoardCardViewModel"/> itself, so a drop
/// target (a board column, a day of the week strip) gets the same card the board holds.
/// </summary>
public static class BoardCardDrag
{
    public static readonly DataFormat<BoardCardViewModel> Format =
        DataFormat.CreateInProcessFormat<BoardCardViewModel>("olympus.board-card");

    /// <summary>Wraps a card for <c>DragDrop.DoDragDropAsync</c>.</summary>
    public static DataTransfer Create(BoardCardViewModel card)
    {
        var data = new DataTransfer();
        data.Add(DataTransferItem.Create(Format, card));
        return data;
    }

    /// <summary>The dragged card, or null when the data is not a board card (for example an Explorer file drop).</summary>
    public static BoardCardViewModel? TryGet(IDataTransfer data) => data.TryGetValue(Format);
}
