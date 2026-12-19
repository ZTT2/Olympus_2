using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>The Find Fault button and its dropdown (<see cref="FaultFinderViewModel"/>): the finder runs when the dropdown opens.</summary>
public partial class FaultFinderPicker : UserControl
{
    public FaultFinderPicker()
    {
        InitializeComponent();
        if (FinderButton.Flyout is PopupFlyoutBase flyout)
            flyout.Opening += (_, _) => (DataContext as FaultFinderViewModel)?.Refresh();
    }

    /// <summary>Opens the dropdown (for tests).</summary>
    internal void Open() => FinderButton.Flyout?.ShowAt(FinderButton);
}
