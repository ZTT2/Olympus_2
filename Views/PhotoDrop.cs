using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Olympus_2.Controls;
using Olympus_2.Services;

namespace Olympus_2.Views;

/// <summary>
/// Makes a control accept photos dropped on it (Q19). Only a drop of nothing but pictures and folders is taken; anything else (DICOM files)
/// goes on to the page's own drop.
/// </summary>
internal static class PhotoDrop
{
    public static void Attach(Control target, Func<bool> canTake, Action<IReadOnlyList<string>> take, bool takesFolders = true)
    {
        DragDrop.SetAllowDrop(target, true);

        List<string>? Photos(DragEventArgs e)
        {
            if (!canTake() || SeriesDrag.TryGet(e.DataTransfer) is not null || e.DataTransfer.TryGetFiles() is not { Length: > 0 } items) return null;
            return Accepted(items.Select(i => i.TryGetLocalPath()).OfType<string>().ToList(), takesFolders);
        }

        target.AddHandler(DragDrop.DragOverEvent, (_, e) =>
        {
            if (Photos(e) is null) return;
            e.DragEffects = DragDropEffects.Copy;
            e.Handled = true;
        });
        target.AddHandler(DragDrop.DropEvent, (_, e) =>
        {
            if (Photos(e) is not { } paths) return;
            e.Handled = true;
            take(paths);
        });
    }

    /// <summary>The paths when every one is a picture (or a folder, where those are taken), else null.</summary>
    internal static List<string>? Accepted(List<string> paths, bool takesFolders) =>
        paths.Count > 0 && paths.All(p => takesFolders && Directory.Exists(p) || IsPicture(p)) ? paths : null;

    private static bool IsPicture(string path) =>
        AttachableFileTypes.Images.Contains(Path.GetExtension(path).TrimStart('.'), StringComparer.OrdinalIgnoreCase);
}
