using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace Olympus_2.Controls;

/// <summary>
/// A content control that shows its <see cref="Item"/> one dispatcher turn after it is attached, at background priority.
/// The window can lay out and draw first, and input stays responsive while large content (an input page of hundreds of
/// cells) is built. Used for the input pages on the test cards of the testing dialog. Until the item is shown, a short
/// "Loading…" line keeps the place.
/// </summary>
public sealed class DeferredContentControl : ContentControl
{
    public static readonly StyledProperty<object?> ItemProperty =
        AvaloniaProperty.Register<DeferredContentControl, object?>(nameof(Item));

    private const string Placeholder = "Loading…";
    private bool _queued;

    public object? Item
    {
        get => GetValue(ItemProperty);
        set => SetValue(ItemProperty, value);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (_queued || ReferenceEquals(Content, Item) && Item is not null) return;
        _queued = true;
        if (Content is null) Content = new TextBlock { Text = Placeholder, Classes = { "Hint" } };
        Dispatcher.UIThread.Post(() =>
        {
            _queued = false;
            if (VisualRoot is not null) Content = Item;
        }, DispatcherPriority.Background);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        // A new item while shown (the card was reused): show it straight away.
        if (change.Property == ItemProperty && !_queued && Content is not null && Content is not TextBlock) Content = Item;
    }
}
