using Avalonia.Controls;
using Avalonia.Input;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>
/// One test's entry on the testing dialog's Testing Walkthrough tab: its number, name, purpose, equipment, steps, notes, calculation, criteria and reference.
/// </summary>
public partial class WalkthroughEntryView : UserControl
{
    public WalkthroughEntryView()
    {
        InitializeComponent();
    }

    /// <summary>Clicking a step image opens it full size in the document viewer.</summary>
    private void OnStepImageTapped(object? sender, TappedEventArgs e)
    {
        if (sender is Control { DataContext: WalkthroughStepDisplay step })
        {
            step.OpenImageCommand.Execute(null);
            e.Handled = true;
        }
    }
}