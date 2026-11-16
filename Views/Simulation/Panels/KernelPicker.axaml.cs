using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace Olympus_2.Views.Simulation.Panels;

/// <summary>The KernelPicker (step 6.7a); see the markup. The index slider also steps with Page Up/Down and jumps with Home/End.</summary>
public partial class KernelPicker : UserControl
{
    /// <summary>Path markup (the view model's curves and hatch) to a geometry; empty markup draws nothing.</summary>
    public static FuncValueConverter<string?, Geometry?> PathData { get; } = new(s => string.IsNullOrEmpty(s) ? null : StreamGeometry.Parse(s));

    public KernelPicker()
    {
        InitializeComponent();
        IndexSlider.AddHandler(KeyDownEvent, OnIndexKey, RoutingStrategies.Bubble);
        // The sub-type list shows every item (it never scrolls itself): a selection the set-up loads would otherwise ask the Set-up
        // panel's scroll viewer to scroll the list into view, so a Draft opened with the Set-up scrolled away from its top (the 6.10c
        // hit-test: Preview Image off screen). The keyboard's own moves in the list still bring it into view.
        SubTypeList.AddHandler(RequestBringIntoViewEvent, (_, e) => e.Handled |= !SubTypeList.IsKeyboardFocusWithin, RoutingStrategies.Bubble);
    }

    /// <summary>
    /// True where the picker is shown on its own (a flyout or an edit tray): it draws the dashed locked outline itself while read-only.
    /// Inside a Set-up section (which draws its own outline) it stays false.
    /// </summary>
    public static readonly StyledProperty<bool> ShowsLockedOutlineProperty = AvaloniaProperty.Register<KernelPicker, bool>(nameof(ShowsLockedOutline));

    /// <inheritdoc cref="ShowsLockedOutlineProperty"/>
    public bool ShowsLockedOutline
    {
        get => GetValue(ShowsLockedOutlineProperty);
        set => SetValue(ShowsLockedOutlineProperty, value);
    }

    /// <summary>Keys the slider itself leaves unhandled: arrows ±1, Page Up/Down ± the large change, Home and End to the ends.</summary>
    private void OnIndexKey(object? sender, KeyEventArgs e)
    {
        if (e.Handled || !IndexSlider.IsEnabled) return;
        var value = IndexSlider.Value;
        value = e.Key switch
        {
            Key.Right or Key.Up => value + IndexSlider.SmallChange,
            Key.Left or Key.Down => value - IndexSlider.SmallChange,
            Key.PageUp => value + IndexSlider.LargeChange,
            Key.PageDown => value - IndexSlider.LargeChange,
            Key.Home => IndexSlider.Minimum,
            Key.End => IndexSlider.Maximum,
            _ => double.NaN,
        };
        if (double.IsNaN(value)) return;
        IndexSlider.Value = Math.Clamp(value, IndexSlider.Minimum, IndexSlider.Maximum);
        e.Handled = true;
    }
}
