using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Olympus_2.Services;

namespace Olympus_2.Controls;

/// <summary>
/// Q18: drag a row out of Olympus as a file onto an Outlook message, a Teams chat or the desktop. Set <c>FileDragOut.Source</c> on the row
/// (a view model that is an <see cref="IDragFileSource"/>); the row's DataContext is the item. The drag starts only after the pointer
/// has moved more than <see cref="DragThreshold.Pixels"/> with the left button down, so click, double-click and buttons inside the row
/// keep working. The receiver gets a read-only temporary copy (<see cref="DragOutFiles"/>).
/// </summary>
public static class FileDragOut
{
    public static readonly AttachedProperty<IDragFileSource?> SourceProperty =
        AvaloniaProperty.RegisterAttached<Control, IDragFileSource?>("Source", typeof(FileDragOut));

    public static IDragFileSource? GetSource(Control c) => c.GetValue(SourceProperty);
    public static void SetSource(Control c, IDragFileSource? value) => c.SetValue(SourceProperty, value);

    private sealed class Press(PointerPressedEventArgs args, Point start)
    {
        public PointerPressedEventArgs Args { get; } = args;
        public Point Start { get; } = start;
        public bool Started { get; set; }
    }

    private static readonly Dictionary<Control, Press> Pressed = new();

    static FileDragOut()
    {
        SourceProperty.Changed.AddClassHandler<Control>((c, e) =>
        {
            c.RemoveHandler(InputElement.PointerPressedEvent, OnPressed);
            c.RemoveHandler(InputElement.PointerMovedEvent, OnMoved);
            c.RemoveHandler(InputElement.PointerReleasedEvent, OnReleased);
            if (e.NewValue is null) return;
            // handledEventsToo: a row's own selection logic may mark the press handled.
            c.AddHandler(InputElement.PointerPressedEvent, OnPressed, handledEventsToo: true);
            c.AddHandler(InputElement.PointerMovedEvent, OnMoved, handledEventsToo: true);
            c.AddHandler(InputElement.PointerReleasedEvent, OnReleased, handledEventsToo: true);
        });
    }

    private static void OnPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Control c || e.Source is Button or TextBox) return;   // a button in the row keeps its own click
        if (!e.GetCurrentPoint(c).Properties.IsLeftButtonPressed || e.ClickCount > 1) return;
        Pressed[c] = new Press(e, e.GetPosition(c));
    }

    private static void OnReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (sender is Control c) Pressed.Remove(c);
    }

    private static async void OnMoved(object? sender, PointerEventArgs e)
    {
        if (sender is not Control c || !Pressed.TryGetValue(c, out var press) || press.Started) return;
        if (!e.GetCurrentPoint(c).Properties.IsLeftButtonPressed) { Pressed.Remove(c); return; }
        if (!DragThreshold.Exceeded(press.Start, e.GetPosition(c))) return;
        press.Started = true;
        try
        {
            if (GetSource(c) is not { } source || await source.GetDragFileAsync(c.DataContext) is not { } file) return;
            var top = TopLevel.GetTopLevel(c);
            if (top is null) return;
            DragOutFiles.Purge(TimeSpan.FromDays(1));
            var path = DragOutFiles.Write(file.FileName, file.Data);
            if (await top.StorageProvider.TryGetFileFromPathAsync(new Uri(path)) is not { } item) return;
            var data = new DataTransfer();
            data.Add(DataTransferItem.CreateFile(item));
            await DragStart.RunAsync(press.Args, data, DragDropEffects.Copy);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LogService.Warn("Could not drag the file out", ex);
        }
        finally
        {
            Pressed.Remove(c);
        }
    }
}
