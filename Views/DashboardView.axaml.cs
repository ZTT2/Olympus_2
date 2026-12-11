using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>
/// The Dashboard's keys (DSH-19): F5 reads the page again, the arrow keys move across the tiles, the site rows and the chart
/// cards, Enter opens what has the focus (every tile, row and mark is a button), Space on a chart card opens it full width and
/// Esc comes back. While the page is on screen it reads again every <see cref="DashboardViewModel.RefreshEvery"/> (DSH-28).
/// </summary>
public partial class DashboardView : UserControl
{
    private DispatcherTimer? _refreshTimer;

    private DispatcherTimer? _carouselTimer;

    public DashboardView()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
        // The chart carousel waits while the pointer or the keyboard focus is on it (WCAG 2.2.2).
        ChartCarouselPanel.PointerEntered += (_, _) => HoldCarousel();
        ChartCarouselPanel.PointerExited += (_, _) => HoldCarousel();
        ChartCarouselPanel.GotFocus += (_, _) => HoldCarousel();
        ChartCarouselPanel.LostFocus += (_, _) => HoldCarousel();
    }

    private void HoldCarousel()
    {
        if (DataContext is not DashboardViewModel dashboard) return;
        var focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() as Visual;
        dashboard.Carousel.IsHeld = ChartCarouselPanel.IsPointerOver || (focused is not null && ChartCarouselPanel.IsVisualAncestorOf(focused));
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _refreshTimer ??= new DispatcherTimer { Interval = DashboardViewModel.RefreshEvery };
        _refreshTimer.Tick -= OnRefreshTick;
        _refreshTimer.Tick += OnRefreshTick;
        _refreshTimer.Start();
        _carouselTimer ??= new DispatcherTimer { Interval = ChartCardCarousel.Interval };
        _carouselTimer.Tick -= OnCarouselTick;
        _carouselTimer.Tick += OnCarouselTick;
        _carouselTimer.Start();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _refreshTimer?.Stop();
        _carouselTimer?.Stop();
        base.OnDetachedFromVisualTree(e);
    }

    private void OnCarouselTick(object? sender, EventArgs e)
    {
        if (DataContext is DashboardViewModel { ShowsCarousel: true } dashboard && ChartCarouselPanel.IsEffectivelyVisible) dashboard.Carousel.Tick();
    }

    private void OnRefreshTick(object? sender, EventArgs e)
    {
        if (DataContext is DashboardViewModel dashboard && !dashboard.Loading.IsLoading) dashboard.RefreshCommand.Execute(null);
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not DashboardViewModel dashboard || e.KeyModifiers != KeyModifiers.None) return;
        switch (e.Key)
        {
            case Key.F5:
                dashboard.RefreshCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.Escape:
                e.Handled = dashboard.Back();
                break;
            case Key.Space when FocusedCard(e.Source) is { } card:
                dashboard.OpenDetailCommand.Execute(card);
                e.Handled = true;
                break;
            // Left and Right on the carousel (not in its chart picker) show the previous or next chart.
            case Key.Left or Key.Right when e.Source is Visual inCarousel && ChartCarouselPanel.IsVisualAncestorOf(inCarousel)
                                            && inCarousel.FindAncestorOfType<ComboBox>(includeSelf: true) is null:
                (e.Key == Key.Left ? dashboard.Carousel.PreviousCommand : dashboard.Carousel.NextCommand).Execute(null);
                e.Handled = true;
                break;
            case Key.Left or Key.Right or Key.Up or Key.Down:
                e.Handled = MoveFocus(e.Source as Visual, e.Key);
                break;
        }
    }

    /// <summary>The chart card the focused element sits in (its title or one of its marks).</summary>
    private static ChartCard? FocusedCard(object? source) =>
        (source as Visual)?.GetSelfAndVisualAncestors().OfType<Control>().Select(c => c.DataContext).OfType<ChartCard>().FirstOrDefault();

    /// <summary>Moves the focus to the neighbouring tile, site row or chart card; false when the focus is in none of them.</summary>
    private bool MoveFocus(Visual? from, Key key)
    {
        if (from is null) return false;
        foreach (var (list, columns) in new[] { (TileList, 4), (SiteList, 1), (ChartGrid, 3) })
        {
            if (list is null || !list.IsVisible) continue;
            var containers = list.GetRealizedContainers().ToList();
            var at = containers.FindIndex(c => c == from || c.IsVisualAncestorOf(from));
            if (at < 0) continue;
            if (Target(at, containers.Count, columns, key) is not { } to) return false;   // at the edge: the page scrolls as usual
            var next = containers[to].GetSelfAndVisualDescendants().OfType<InputElement>().FirstOrDefault(c => c.Focusable && c.IsEffectivelyEnabled);
            next?.Focus(NavigationMethod.Directional);
            return true;
        }
        return false;
    }

    /// <summary>
    /// The index the arrow <paramref name="key"/> moves to from <paramref name="index"/> in a grid of <paramref name="count"/>
    /// items, <paramref name="columns"/> to a row (left and right step one, up and down a row); null at the edge.
    /// </summary>
    public static int? Target(int index, int count, int columns, Key key)
    {
        var to = key switch
        {
            Key.Left => columns > 1 ? index - 1 : -1,
            Key.Right => columns > 1 ? index + 1 : -1,
            Key.Up => index - columns,
            Key.Down => index + columns,
            _ => -1
        };
        return to >= 0 && to < count ? to : null;
    }
}
