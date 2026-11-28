using System;
using System.Threading.Tasks;
using Avalonia.Input;

namespace Olympus_2.Controls;

/// <summary>
/// The one place a view starts a drag: it awaits <c>DragDrop.DoDragDropAsync</c> and then runs the view's "drag ended" cleanup, whether the
/// drag finished or threw. There is no catch here on purpose: an exception from a drag start (the views call this from an async void
/// pointer handler) reaches the crash handler, as it did before. Each view keeps its own press tracking (what it remembers on press and
/// when it clears it differs), and calls this once <see cref="DragThreshold.Exceeded"/> says the press has become a drag.
/// </summary>
public static class DragStart
{
    /// <summary>Starts a drag from a press and waits for it to end.</summary>
    /// <param name="press">The press that began the gesture.</param>
    /// <param name="data">What is dragged.</param>
    /// <param name="effects">The effects the drag allows.</param>
    /// <param name="onEnded">Runs when the drag has ended, also when it threw; null when the view has nothing to put back.</param>
    public static async Task RunAsync(PointerPressedEventArgs press, IDataTransfer data, DragDropEffects effects, Action? onEnded = null)
    {
        try
        {
            await DragDrop.DoDragDropAsync(press, data, effects);
        }
        finally
        {
            onEnded?.Invoke();
        }
    }
}
