using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Olympus_2.Views;

public partial class ShieldingVerificationEditorView : UserControl
{
    public ShieldingVerificationEditorView()
    {
        InitializeComponent();
    }

    // Ctrl+S (draft or amendment) and Esc (Close) are DialogKeys on the view's root, bound in XAML.

    private void OnZoomToFit(object? sender, RoutedEventArgs e) => Canvas.ZoomToFit();
}
