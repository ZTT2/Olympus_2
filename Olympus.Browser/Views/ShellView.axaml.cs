using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Olympus.Browser.ViewModels;

namespace Olympus.Browser.Views;

/// <summary>
/// The app's frame. It sets the width classes the styles use (<c>Compact</c>, <c>Narrow</c>) and passes input and a timer tick to the idle
/// sign-out.
/// </summary>
public sealed partial class ShellView : UserControl
{
    public const double NarrowWidth = 700;
    public const double CompactWidth = 1000;

    private readonly DispatcherTimer _idleTimer = new() { Interval = TimeSpan.FromSeconds(5) };

    public ShellView()
    {
        AvaloniaXamlLoader.Load(this);
        _idleTimer.Tick += (_, _) => Shell?.CheckIdle();
        // Handled events too: a button or a text box handles its own input.
        AddHandler(PointerPressedEvent, OnInput, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerMovedEvent, OnInput, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerWheelChangedEvent, OnInput, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(KeyDownEvent, OnInput, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(TextInputEvent, OnInput, RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    private ShellViewModel? Shell => DataContext as ShellViewModel;

    private void OnInput(object? sender, RoutedEventArgs e) => Shell?.NoteInput();

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _idleTimer.Start();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _idleTimer.Stop();
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        Classes.Set("Narrow", e.NewSize.Width < NarrowWidth);
        Classes.Set("Compact", e.NewSize.Width < CompactWidth);
    }
}
