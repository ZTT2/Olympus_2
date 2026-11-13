using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace Olympus_2.Controls;

/// <summary>
/// A content control that shows its <see cref="Item"/> one dispatcher turn after it is first attached, at background
/// priority. The window can lay out and draw first, and input stays responsive while large content (an input page of
/// hundreds of cells) is built. Used for the input pages on the test cards of the testing dialog. Until then a short
/// "Loading…" line keeps the place; after that, a new or late <see cref="Item"/> shows at once.
/// </summary>
public sealed class DeferredContentControl : ContentControl
{
    public static readonly StyledProperty<object?> ItemProperty =
        AvaloniaProperty.Register<DeferredContentControl, object?>(nameof(Item));

    private const string Placeholder = "Loading…";

    /// <summary>True once the deferral has passed: from then on the content follows <see cref="Item"/> directly.</summary>
    private bool _ready;
    private bool _queued;

    public object? Item
    {
        get => GetValue(ItemProperty);
        set => SetValue(ItemProperty, value);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (_ready || _queued) return;
        _queued = true;
        Content = new TextBlock { Text = Placeholder, Classes = { "Hint" } };
        Dispatcher.UIThread.Post(() =>
        {
            _queued = false;
            _ready = true;
            Content = Item;
        }, DispatcherPriority.Background);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ItemProperty && _ready) Content = Item;
    }
}
