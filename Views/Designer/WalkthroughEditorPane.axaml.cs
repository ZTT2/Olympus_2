using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.Services;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>
/// The walkthrough editor of the test designer: purpose, equipment, step cards with step images, notes and manufacturer notes. A step
/// card is reordered by dragging it (a line shows where it lands), by Alt+Up and Alt+Down, or with its Move buttons; Ctrl+V pastes a
/// picture onto the selected step; a picture file dropped on a card sets its picture and one dropped between cards adds a step. The
/// view loads the bitmaps from the bytes the view model reads, and shows a toast when a picture is refused.
/// </summary>
public partial class WalkthroughEditorPane : UserControl
{
    private static readonly DataFormat<string> StepFormat = DataFormat.CreateInProcessFormat<string>("olympus.walkthrough-step");
    private static readonly string[] ImageExtensions = { ".png", ".jpg", ".jpeg", ".bmp", ".webp" };
    private const string DropZoneClass = "StepDropZone";

    /// <summary>Turns a step card (first value) and its stored image path (second value, which tells the card when to look again) into the picture the card draws; null when there is none or it cannot be read.</summary>
    public static readonly IMultiValueConverter StepBitmap = new StepBitmapConverter();

    private WalkthroughEditorViewModel? _editor;
    private PointerPressedEventArgs? _press;
    private Point _pressAt;
    private WalkthroughStepViewModel? _pressStep;
    private Control? _dropLine;

    /// <summary>Creates the pane.</summary>
    public WalkthroughEditorPane()
    {
        InitializeComponent();
        DragDrop.SetAllowDrop(this, true);
        AddHandler(KeyDownEvent, OnPaneKeyDown, RoutingStrategies.Tunnel);
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DragLeaveEvent, OnDragLeave);
        AddHandler(DragDrop.DropEvent, OnDrop);
        StepList.AddHandler(PointerPressedEvent, OnStepPointerPressed, RoutingStrategies.Tunnel);
        StepList.AddHandler(PointerMovedEvent, OnStepPointerMoved, RoutingStrategies.Tunnel, handledEventsToo: true);
        StepList.AddHandler(PointerReleasedEvent, OnPointerEnded, RoutingStrategies.Tunnel, handledEventsToo: true);
        StepList.AddHandler(PointerCaptureLostEvent, OnPointerEnded, RoutingStrategies.Direct);
        Attach(DataContext as WalkthroughEditorViewModel);
    }

    /// <inheritdoc />
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        Attach(DataContext as WalkthroughEditorViewModel);
    }

    private void Attach(WalkthroughEditorViewModel? editor)
    {
        if (ReferenceEquals(editor, _editor)) return;
        if (_editor != null) _editor.ImageRejected -= OnImageRejected;
        _editor = editor;
        if (_editor != null) _editor.ImageRejected += OnImageRejected;
    }

    /// <summary>A picture was refused (not a readable image, or over 20 MB): the main window shows the message as a toast.</summary>
    private static void OnImageRejected(string message) => UserNotices.Warn("Picture not added", message);

    // ------------------------------------------------------------------ adding pictures

    /// <summary>True when a file name has the extension of a picture the step image store accepts (PNG, JPEG, BMP or WebP).</summary>
    public static bool IsImageFileName(string? name) =>
        !string.IsNullOrWhiteSpace(name) && ImageExtensions.Contains(Path.GetExtension(name), StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Adds a step at a position and gives it a picture (a picture file dropped between cards). The picture is stored first, so a
    /// refused picture changes nothing and no step flashes up; returns the new step, or null in that case.
    /// </summary>
    /// <param name="index">The position the new step takes, counting from 0.</param>
    /// <param name="sourceBytes">The bytes of the picture file.</param>
    public Task<WalkthroughStepViewModel?> AddStepWithPictureAsync(int index, byte[] sourceBytes) =>
        _editor is { } editor ? editor.AddStepWithPictureAsync(index, sourceBytes) : Task.FromResult<WalkthroughStepViewModel?>(null);

    private async void OnPickPictureClick(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is not WalkthroughStepViewModel step) return;
        if (await PickImageBytesAsync() is { } bytes) await step.SetImageFromBytesAsync(bytes);
    }

    private void OnRemovePictureClick(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is WalkthroughStepViewModel step) step.RemoveImage();
    }

    /// <summary>Shows the file picker and returns the bytes of the chosen picture file, or null when none was chosen or it cannot be read.</summary>
    private async Task<byte[]?> PickImageBytesAsync()
    {
        if (TopLevel.GetTopLevel(this) is not { } topLevel) return null;
        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Add Picture",
            FileTypeFilter = new[] { FilePickerFileTypes.ImageAll },
            AllowMultiple = false
        });
        return files.FirstOrDefault() is { } file ? await ReadBytesAsync(file) : null;
    }

    /// <summary>
    /// Reads a picture file. A file over the size limit comes back empty, so the image store refuses it and the usual toast shows
    /// without a huge file being read into memory; null when the file cannot be read.
    /// </summary>
    private static async Task<byte[]?> ReadBytesAsync(IStorageItem item)
    {
        if (item is not IStorageFile file) return null;
        try
        {
            var properties = await file.GetBasicPropertiesAsync();
            if (properties.Size is { } size && size > ContentImageStore.MaxSourceBytes) return Array.Empty<byte>();
            await using var stream = await file.OpenReadAsync();
            using var copy = new MemoryStream();
            await stream.CopyToAsync(copy);
            return copy.ToArray();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or NotSupportedException)
        {
            LogService.Error("Could not read a picture file for a walkthrough step", e);
            return null;
        }
    }

    /// <summary>
    /// Pastes a picture from the clipboard onto a step: a copied bitmap, or a copied image file. Anything else does nothing. When the key was
    /// pressed in a text box that the clipboard has text for, the text goes into the box and no picture is pasted.
    /// </summary>
    private async Task PastePictureAsync(WalkthroughStepViewModel step, bool inTextBox)
    {
        if (TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard) return;
        try
        {
            if (inTextBox && !string.IsNullOrEmpty(await clipboard.TryGetTextAsync())) return;
            byte[]? bytes = null;
            var files = await clipboard.TryGetFilesAsync();
            if (files?.FirstOrDefault(f => IsImageFileName(f.Name)) is { } imageFile)
                bytes = await ReadBytesAsync(imageFile);
            else if (files is not { Length: > 0 })
            {
                using var bitmap = await clipboard.TryGetBitmapAsync();
                if (bitmap != null)
                {
                    bytes = Olympus_2.Services.ExportService.ToPng(bitmap);
                }
            }
            if (bytes != null) await step.SetImageFromBytesAsync(bytes);
        }
        catch (Exception e) when (e is COMException or IOException or InvalidOperationException or UnauthorizedAccessException or NotSupportedException)
        {
            LogService.Error("Could not paste a picture onto a walkthrough step", e);   // a clipboard that cannot be read must not break the page
        }
    }

    // ------------------------------------------------------------------ keys

    private void OnPaneKeyDown(object? sender, KeyEventArgs e)
    {
        if (_editor is not { } editor || !IsInStepList(e.Source)) return;
        var step = StepOf(e.Source) ?? editor.SelectedStep;

        if (e.KeyModifiers == KeyModifiers.Alt && e.Key is Key.Up or Key.Down)
        {
            e.Handled = true;
            if (step is null) return;
            if (e.Key == Key.Up) editor.MoveStepUp(step);
            else editor.MoveStepDown(step);
            FocusCardLater(step);
        }
        else if (e.KeyModifiers == KeyModifiers.Control && e.Key == Key.V && step is not null)
        {
            // Not handled: a text box still pastes its own text. The picture is pasted only when the clipboard has one.
            _ = PastePictureAsync(step, (e.Source as Visual)?.FindAncestorOfType<TextBox>(includeSelf: true) is not null);
        }
    }

    /// <summary>Gives the focus back to a step's card once the list has laid out its new order (a move rebuilds the card).</summary>
    private void FocusCardLater(WalkthroughStepViewModel step) =>
        Dispatcher.UIThread.Post(() =>
        {
            if (_editor is { } editor && editor.Steps.IndexOf(step) is var index and >= 0) StepList.ContainerFromIndex(index)?.Focus();
        }, DispatcherPriority.Loaded);

    private bool IsInStepList(object? source) => source is Visual visual && (ReferenceEquals(visual, StepList) || StepList.IsVisualAncestorOf(visual));

    private static WalkthroughStepViewModel? StepOf(object? source) =>
        (source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true)?.DataContext as WalkthroughStepViewModel;

    // ------------------------------------------------------------------ drag to reorder

    private void OnStepPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        ClearPress();
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || e.Source is not Visual source) return;
        // Text boxes, buttons and the pictures keep their own clicks and drags; a card is dragged by its number or its empty parts.
        if (source.FindAncestorOfType<TextBox>(includeSelf: true) != null || source.FindAncestorOfType<Button>(includeSelf: true) != null
            || source.FindAncestorOfType<Image>(includeSelf: true) != null || DropZoneOf(source) != null) return;
        if (StepOf(source) is not { } step) return;
        _press = e;
        _pressAt = e.GetPosition(this);
        _pressStep = step;
    }

    private async void OnStepPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_press is not { } press || _pressStep is not { } step || _editor is not { } editor) return;
        if (!DragThreshold.Exceeded(_pressAt, e.GetPosition(this))) return;
        ClearPress();
        var index = editor.Steps.IndexOf(step);
        if (index < 0) return;
        var data = new DataTransfer();
        data.Add(DataTransferItem.Create(StepFormat, index.ToString(CultureInfo.InvariantCulture)));
        try
        {
            await DragDrop.DoDragDropAsync(press, data, DragDropEffects.Move);
        }
        finally
        {
            HideDropLine();
        }
    }

    private void OnPointerEnded(object? sender, RoutedEventArgs e) => ClearPress();

    private void ClearPress()
    {
        _press = null;
        _pressStep = null;
    }

    // ------------------------------------------------------------------ drop

    private static Border? DropZoneOf(Visual? start) =>
        start?.GetSelfAndVisualAncestors().OfType<Border>().FirstOrDefault(b => b.Classes.Contains(DropZoneClass));

    /// <summary>
    /// Where a drop at the pointer lands, as a position among the steps (0 before the first, the step count after the last): over a
    /// drop zone, at that zone; over a card, before it in its upper half and after it in its lower half. Null when the pointer is not over the list.
    /// </summary>
    private int? InsertionPosition(DragEventArgs e)
    {
        if (_editor is not { } editor) return null;
        var source = e.Source as Visual;
        if (DropZoneOf(source) is { } zone)
            return zone.DataContext is WalkthroughStepViewModel zoneStep ? Math.Max(0, editor.Steps.IndexOf(zoneStep)) : editor.Steps.Count;
        if (source?.FindAncestorOfType<ListBoxItem>(includeSelf: true) is { DataContext: WalkthroughStepViewModel step } item)
        {
            var index = editor.Steps.IndexOf(step);
            return e.GetPosition(item).Y < item.Bounds.Height / 2 ? index : index + 1;
        }
        return null;
    }

    /// <summary>The picture files in a drag; empty when it carries none.</summary>
    private static IReadOnlyList<IStorageItem> ImageFilesOf(DragEventArgs e) =>
        e.DataTransfer.TryGetFiles()?.Where(f => IsImageFileName(f.Name)).ToList() ?? new List<IStorageItem>();

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        if (_editor is null) return;
        if (e.DataTransfer.TryGetValue(StepFormat) != null)
        {
            if (InsertionPosition(e) is not { } position)
            {
                HideDropLine();
                e.DragEffects = DragDropEffects.None;
                return;
            }
            e.DragEffects = DragDropEffects.Move;
            e.Handled = true;
            ShowDropLine(position);
        }
        else if (ImageFilesOf(e).Count > 0)
        {
            // Over a drop zone a new step is made (a line shows where); over a card the card's picture is replaced.
            if (DropZoneOf(e.Source as Visual) != null && InsertionPosition(e) is { } position) ShowDropLine(position);
            else HideDropLine();
            e.DragEffects = DragDropEffects.Copy;
            e.Handled = true;
        }
        else
        {
            HideDropLine();
            e.DragEffects = DragDropEffects.None;
        }
    }

    private void OnDragLeave(object? sender, DragEventArgs e) => HideDropLine();

    private async void OnDrop(object? sender, DragEventArgs e)
    {
        HideDropLine();
        if (_editor is not { } editor) return;

        if (e.DataTransfer.TryGetValue(StepFormat) is { } raw)
        {
            if (!int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var from) || InsertionPosition(e) is not { } position) return;
            e.Handled = true;
            editor.MoveStep(from, position > from ? position - 1 : position);   // the position counts the dragged step still in place
            return;
        }

        var files = ImageFilesOf(e);
        if (files.Count == 0) return;
        e.Handled = true;
        var onZone = DropZoneOf(e.Source as Visual) != null;
        var position2 = InsertionPosition(e) ?? editor.Steps.Count;
        var card = onZone ? null : StepOf(e.Source);

        var added = 0;
        foreach (var file in files)
        {
            var bytes = await ReadBytesAsync(file);
            if (bytes is null)
            {
                OnImageRejected(WalkthroughStepViewModel.ImageRejectedMessage);
                continue;
            }
            if (card is not null && added == 0)
            {
                await card.SetImageFromBytesAsync(bytes);
                position2 = Math.Max(0, editor.Steps.IndexOf(card)) + 1;   // more pictures dropped on a card follow it as new steps
            }
            else if (await AddStepWithPictureAsync(Math.Min(position2, editor.Steps.Count), bytes) is not null) position2++;
            added++;
        }
    }

    private void ShowDropLine(int position)
    {
        HideDropLine();
        if (_editor is not { } editor) return;
        Border? zone = position < editor.Steps.Count
            ? StepList.ContainerFromIndex(position)?.GetVisualDescendants().OfType<Border>().FirstOrDefault(b => b.Classes.Contains(DropZoneClass))
            : EndDropZone;
        if (zone?.Child is Control line)
        {
            line.IsVisible = true;
            _dropLine = line;
        }
    }

    private void HideDropLine()
    {
        if (_dropLine != null) _dropLine.IsVisible = false;
        _dropLine = null;
    }

    // ------------------------------------------------------------------ pictures on the cards

    /// <summary>
    /// Builds the bitmap of a step card on the UI thread from the picture bytes the step view model read on the pool, keeps it while
    /// those bytes stay the same, and disposes a replaced bitmap once the card has switched to the new one.
    /// </summary>
    private sealed class StepBitmapConverter : IMultiValueConverter
    {
        private sealed record Shown(byte[] Bytes, Bitmap Picture);

        private readonly ConditionalWeakTable<WalkthroughStepViewModel, Shown> _shown = new();

        public object? Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture)
        {
            if (values.Count == 0 || values[0] is not WalkthroughStepViewModel step) return null;
            var bytes = step.ImageBytes;
            if (bytes is null)
            {
                Retire(step);
                return null;
            }
            if (_shown.TryGetValue(step, out var shown) && ReferenceEquals(shown.Bytes, bytes)) return shown.Picture;

            var picture = PictureOf(bytes);
            Retire(step);
            if (picture != null) _shown.Add(step, new Shown(bytes, picture));
            return picture;
        }

        /// <summary>Forgets a card's bitmap and disposes it after the card has stopped drawing it.</summary>
        private void Retire(WalkthroughStepViewModel step)
        {
            if (!_shown.TryGetValue(step, out var old)) return;
            _shown.Remove(step);
            Dispatcher.UIThread.Post(old.Picture.Dispose, DispatcherPriority.Background);
        }

        private static Bitmap? PictureOf(byte[]? bytes)
        {
            if (bytes is null) return null;
            try
            {
                return new Bitmap(new MemoryStream(bytes));
            }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException or NotSupportedException)
            {
                return null;   // not a picture Avalonia can decode: the card shows no picture
            }
        }
    }
}
