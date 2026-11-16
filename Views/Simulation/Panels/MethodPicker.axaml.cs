using Avalonia;
using Avalonia.Controls;

namespace Olympus_2.Views.Simulation.Panels;

/// <summary>The method and IR strength picker (plan step 8.7); see the markup.</summary>
public partial class MethodPicker : UserControl
{
    public MethodPicker() => InitializeComponent();

    /// <summary>
    /// True where the picker is shown on its own (a flyout or an edit tray): it draws the dashed locked outline itself while read-only.
    /// Inside a Set-up section (which draws its own outline) it stays false.
    /// </summary>
    public static readonly StyledProperty<bool> ShowsLockedOutlineProperty = AvaloniaProperty.Register<MethodPicker, bool>(nameof(ShowsLockedOutline));

    /// <inheritdoc cref="ShowsLockedOutlineProperty"/>
    public bool ShowsLockedOutline
    {
        get => GetValue(ShowsLockedOutlineProperty);
        set => SetValue(ShowsLockedOutlineProperty, value);
    }
}
