using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace Olympus.Browser.Spike;

public sealed partial class MainView : UserControl
{
    public MainView() => AvaloniaXamlLoader.Load(this);
}
