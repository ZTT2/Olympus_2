using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace Olympus.Browser.Views;

public sealed partial class SignInView : UserControl
{
    public SignInView() => AvaloniaXamlLoader.Load(this);
}
