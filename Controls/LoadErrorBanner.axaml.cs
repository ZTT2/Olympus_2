using Avalonia.Controls;

namespace Olympus_2.Controls;

/// <summary>Shows a page's failed load (<see cref="ViewModels.LoadState.Error"/>) with a Retry button; hidden otherwise.</summary>
public partial class LoadErrorBanner : UserControl
{
    public LoadErrorBanner()
    {
        InitializeComponent();
    }
}
