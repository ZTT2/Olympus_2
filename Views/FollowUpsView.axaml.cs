using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Olympus_2.Views;

public partial class FollowUpsView : UserControl
{
    public FollowUpsView()
    {
        InitializeComponent();
        // Assign's menu closes once a name is picked or Assign is pressed (a flyout stays open by itself).
        AssignMenu.AddHandler(Button.ClickEvent, (_, _) => AssignButton.Flyout?.Hide(), RoutingStrategies.Bubble);
    }
}
