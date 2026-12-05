using Avalonia;
using Avalonia.Controls;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

public partial class ResourceView : UserControl
{
    public ResourceView()
    {
        InitializeComponent();
    }

    /// <summary>The page view model outlives a sign-out: read the lists again when another account opens the page.</summary>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        (DataContext as ResourceViewModel)?.ReloadIfAccountChanged();
    }
}
