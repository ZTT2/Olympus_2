using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace Olympus.Browser.Views;

/// <summary>The experimental Room View of a unit (B3.35).</summary>
public sealed partial class RoomView : UserControl
{
    public RoomView() => AvaloniaXamlLoader.Load(this);
}
