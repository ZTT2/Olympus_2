using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Olympus_2.Views;

public partial class ShieldingFloorplan3DView : UserControl
{
    public ShieldingFloorplan3DView()
    {
        InitializeComponent();
    }

    /// <summary>Reset View: fits the camera to the whole plan again (the view's own state; nothing in the view model changes).</summary>
    private void OnResetView(object? sender, RoutedEventArgs e) => SceneCanvas.ResetView();
}
