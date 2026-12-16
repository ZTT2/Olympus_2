using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Olympus.Browser.ViewModels;

namespace Olympus.Browser.Views;

public sealed partial class UnitsView : UserControl
{
    public UnitsView()
    {
        AvaloniaXamlLoader.Load(this);
        ComposingText.Follow(this.FindControl<TextBox>("SearchBox")!, word => (DataContext as UnitsViewModel)?.ComposingText = word);
    }
}
