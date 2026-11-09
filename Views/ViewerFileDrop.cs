using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Olympus_2.Controls;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>Makes a control (the viewer page, or the side panel window) accept files and folders dropped on it for import.</summary>
internal static class ViewerFileDrop
{
    public static void Attach(Control target, Func<DicomViewerViewModel?> viewModel)
    {
        DragDrop.SetAllowDrop(target, true);
        target.AddHandler(DragDrop.DragOverEvent, OnDragOver);
        target.AddHandler(DragDrop.DropEvent, async (_, e) => await OnDrop(viewModel(), e));
    }

    /// <summary>A series drag is left to the pane under the pointer; file drags are copied only when they carry files.</summary>
    private static void OnDragOver(object? sender, DragEventArgs e)
    {
        if (SeriesDrag.TryGet(e.DataTransfer) is not null) return;
        e.DragEffects = e.DataTransfer.TryGetFiles() is { Length: > 0 } ? DragDropEffects.Copy : DragDropEffects.None;
    }

    /// <summary>Files or folders dropped anywhere on the target are imported; a series drop is handled by its pane.</summary>
    private static async Task OnDrop(DicomViewerViewModel? vm, DragEventArgs e)
    {
        if (vm is null || SeriesDrag.TryGet(e.DataTransfer) is not null) return;
        if (e.DataTransfer.TryGetFiles() is not { Length: > 0 } items) return;
        e.Handled = true;
        await vm.ImportDroppedAsync(items.Select(i => i.TryGetLocalPath()).OfType<string>());
    }
}
