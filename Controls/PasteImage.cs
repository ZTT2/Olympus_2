using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Olympus_2.Services;

namespace Olympus_2.Controls;

/// <summary>
/// Q5: "paste an image here". Set <c>PasteImage.Command</c> on a text box or any container; Ctrl+V (or Shift+Insert) in it hands the
/// clipboard bitmap to the command as a <see cref="PastedImage"/> (PNG). Text on the clipboard still pastes as text: an image is taken
/// only when there is no text. The command attaches the image by the place's own attachment path.
/// </summary>
public static class PasteImage
{
    public static readonly AttachedProperty<ICommand?> CommandProperty =
        AvaloniaProperty.RegisterAttached<Control, ICommand?>("Command", typeof(PasteImage));

    public static ICommand? GetCommand(Control c) => c.GetValue(CommandProperty);
    public static void SetCommand(Control c, ICommand? value) => c.SetValue(CommandProperty, value);

    static PasteImage()
    {
        CommandProperty.Changed.AddClassHandler<Control>((c, e) =>
        {
            c.RemoveHandler(InputElement.KeyDownEvent, OnKeyDown);
            if (e.NewValue is not null) c.AddHandler(InputElement.KeyDownEvent, OnKeyDown, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        });
    }

    private static bool IsPaste(KeyEventArgs e) =>
        (e.Key == Key.V && e.KeyModifiers == KeyModifiers.Control) || (e.Key == Key.V && e.KeyModifiers == KeyModifiers.Meta)
        || (e.Key == Key.Insert && e.KeyModifiers == KeyModifiers.Shift);

    private static async void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (sender is not Control c || !IsPaste(e) || GetCommand(c) is not { } command) return;
        var box = e.Source as TextBox;
        if (box is { IsReadOnly: true }) box = null;
        var clipboard = TopLevel.GetTopLevel(c)?.Clipboard;
        if (clipboard is null) return;
        // The clipboard is asked off the key event: take the paste now and give text back to the box when that is what the clipboard holds.
        e.Handled = true;
        try
        {
            var image = await ReadImageAsync(clipboard);
            if (image is not null && command.CanExecute(image)) { command.Execute(image); return; }
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.IO.IOException or NotSupportedException)
        {
            LogService.Warn("Could not read an image from the clipboard", ex);
        }
        box?.Paste();
    }

    /// <summary>The clipboard's image as a PNG, or null when the clipboard holds text or no image.</summary>
    public static async Task<PastedImage?> ReadImageAsync(IClipboard clipboard)
    {
        if (!string.IsNullOrEmpty(await clipboard.TryGetTextAsync())) return null;
        using var bitmap = await clipboard.TryGetBitmapAsync();
        if (bitmap is null) return null;
        return ExportService.ToPng(bitmap) is { Length: > 0 } png ? new PastedImage(PastedImage.NameFor(DateTime.Now), png) : null;
    }
}
