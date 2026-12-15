using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.Input;

namespace Olympus_2.Views;

/// <summary>
/// What the page views share: whether a ShadUI dialog is showing (and whether an event came from inside one), running a command
/// from a shortcut, the designer pages' shared shortcuts, and the file and folder dialogs the views hand to their view models. The one place that reads ShadUI's visuals, so a
/// ShadUI template change is fixed here and not in each page.
/// </summary>
internal static class PageViewHelpers
{
    /// <summary>
    /// True while <paramref name="host"/> shows a dialog. ShadUI exposes no public flag, so this reads the host's visuals: an open
    /// dialog turns its overlay on, a second visible border that spans the whole host (the host's own first border always does).
    /// </summary>
    public static bool IsDialogOpen(this ShadUI.DialogHost host) =>
        host.GetVisualDescendants().OfType<Border>()
            .Count(b => b.IsEffectivelyVisible && b.Bounds.Width >= host.Bounds.Width - 1 && host.Bounds.Width > 0) > 1;

    /// <summary>
    /// True when a <see cref="ShadUI.DialogHost"/> lies between <paramref name="source"/> and <paramref name="boundary"/> (the
    /// source itself counts). A host at or beyond the boundary does not count, so a view that sits inside a host around the whole
    /// of it is not "in a dialog"; with no boundary every ancestor counts.
    /// </summary>
    public static bool IsInsideHostedDialog(object? source, Visual? boundary = null)
    {
        for (var v = source as Visual; v is not null && !ReferenceEquals(v, boundary); v = v.GetVisualParent())
            if (v is ShadUI.DialogHost) return true;
        return false;
    }

    /// <summary>True when the page's own dialog host shows a dialog, or the event came from inside any dialog host: the dialog owns the keyboard then.</summary>
    public static bool IsDialogActive(this ShadUI.DialogHost host, object? source) => host.IsDialogOpen() || IsInsideHostedDialog(source);

    /// <summary>Runs the command when it can execute; returns whether it ran.</summary>
    public static bool TryRun(this IRelayCommand command)
    {
        if (!command.CanExecute(null)) return false;
        command.Execute(null);
        return true;
    }

    /// <summary>
    /// The shortcuts both designer pages (Test Suites, Report Templates) share: Ctrl+S saves, Ctrl+P publishes, Ctrl+Z undoes, Ctrl+Y and
    /// Ctrl+Shift+Z redo. Save and Publish mark the key handled when their command ran; Undo and Redo always do (they belong to the
    /// whole-draft undo, even inside a text box). Returns false for any other key, which the page may still map. The page checks first
    /// that no dialog owns the keyboard.
    /// </summary>
    public static bool HandleDesignerShortcut(KeyEventArgs e, IRelayCommand save, IRelayCommand publish, IRelayCommand undo, IRelayCommand redo)
    {
        if (e.KeyModifiers == KeyModifiers.Control)
        {
            switch (e.Key)
            {
                case Key.S: e.Handled = save.TryRun(); return true;
                case Key.P: e.Handled = publish.TryRun(); return true;
                case Key.Z: undo.TryRun(); e.Handled = true; return true;
                case Key.Y: redo.TryRun(); e.Handled = true; return true;
            }
        }
        else if (e.KeyModifiers == (KeyModifiers.Control | KeyModifiers.Shift) && e.Key == Key.Z)
        {
            redo.TryRun();
            e.Handled = true;
            return true;
        }

        return false;
    }

    /// <summary>Shows a Save dialog over <paramref name="owner"/>'s window; the chosen local path, or null when cancelled or there is no window.</summary>
    public static async Task<string?> SaveFileAsync(Visual owner, string title, string suggestedName, string extension, params FilePickerFileType[] types)
    {
        // Q17: with Settings › Exports on, a CSV or ZIP is filed by the pattern (no dialog); the caller writes the file at the returned path.
        if (Services.ExportFiling.PlanFor(suggestedName, null) is { } filed)
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(() => Services.ExportFiling.Announce(filed), Avalonia.Threading.DispatcherPriority.Background);
            return filed;
        }
        if (TopLevel.GetTopLevel(owner)?.StorageProvider is not { } storage) return null;
        var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = title,
            SuggestedFileName = suggestedName,
            DefaultExtension = extension,
            FileTypeChoices = types
        });
        return file?.TryGetLocalPath();
    }

    /// <summary>Shows an Open dialog (one file) over <paramref name="owner"/>'s window; the chosen local path, or null when cancelled or there is no window.</summary>
    public static async Task<string?> OpenFileAsync(Visual owner, string title, params FilePickerFileType[] types)
    {
        if (TopLevel.GetTopLevel(owner)?.StorageProvider is not { } storage) return null;
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            FileTypeFilter = types
        });
        return files.FirstOrDefault()?.TryGetLocalPath();
    }

    /// <summary>Shows a folder dialog (one folder) over <paramref name="owner"/>'s window; the chosen local path, or null when cancelled or there is no window.</summary>
    public static async Task<string?> OpenFolderAsync(Visual owner, string title)
    {
        if (TopLevel.GetTopLevel(owner)?.StorageProvider is not { } storage) return null;
        var folders = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = title,
            AllowMultiple = false
        });
        return folders.FirstOrDefault()?.TryGetLocalPath();
    }
}
