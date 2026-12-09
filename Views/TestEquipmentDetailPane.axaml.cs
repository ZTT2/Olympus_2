using Avalonia.Controls;
using Avalonia.Input;

namespace Olympus_2.Views;

/// <summary>Test Equipment's detail pane: the selected instrument, its action bar and its tabs.</summary>
public partial class TestEquipmentDetailPane : UserControl
{
    public TestEquipmentDetailPane()
    {
        InitializeComponent();
    }

    /// <summary>Moves the keyboard focus into the pane: the action bar's primary when it shows, else the tabs.</summary>
    public void FocusFirst()
    {
        if (NextStepButton.IsEffectivelyVisible && NextStepButton.Focus(NavigationMethod.Tab)) return;
        DetailTabs.Focus(NavigationMethod.Tab);
    }
}
