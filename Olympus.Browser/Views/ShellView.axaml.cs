using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using Avalonia.Media;
using Avalonia.Threading;
using Olympus.Browser.ViewModels;
using Olympus.Look;

namespace Olympus.Browser.Views;

/// <summary>
/// The app's frame. It scales itself as the desktop app does, sets the width classes the styles use (<c>Compact</c>, <c>Narrow</c>) and passes input and a timer tick to the idle
/// sign-out.
/// </summary>
public sealed partial class ShellView : UserControl
{
    public const double NarrowWidth = 700;
    public const double CompactWidth = 1000;
    public const double ShortHeight = 520;

    /// <summary>The desktop sizes on a web page: body text is 14.4 px on a computer and 15.3 px on a phone, where a 52 px target is 44 px.</summary>
    private const double WideScale = 0.8, NarrowScale = 0.85;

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
        TopLevel.GetTopLevel(this)?.Classes.AddRange(LookResources.BalancedClasses);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _idleTimer.Stop();
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        var (narrow, compact) = (e.NewSize.Width < NarrowWidth, e.NewSize.Width < CompactWidth);
        Classes.Set("Narrow", narrow);
        Classes.Set("Compact", compact);
        Classes.Set("Short", e.NewSize.Height < ShortHeight);
        if (Resources["LargeTargets"] is IStyle largeTargets && compact != Styles.Contains(largeTargets))
        {
            if (compact) Styles.Add(largeTargets);
            else Styles.Remove(largeTargets);
        }
        var scale = narrow ? NarrowScale : WideScale;
        if (this.FindControl<LayoutTransformControl>("Scaled") is { } scaled && (scaled.LayoutTransform as ScaleTransform)?.ScaleX != scale)
            scaled.LayoutTransform = new ScaleTransform(scale, scale);
    }
}
