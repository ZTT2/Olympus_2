using Avalonia;
using Avalonia.Controls;

namespace Olympus_2.Views;

/// <summary>
/// The <see cref="SiteBand"/> of the open site with its site switcher and the Site details unit counts, shared by the
/// Equipment Manager and the Client Report Viewer. It binds to the page's
/// <see cref="Olympus_2.ViewModels.EquipmentManagerViewModel"/> (the DataContext it inherits); each page supplies its own
/// site <see cref="Actions"/>. A <see cref="Decorator"/> (no template), so the band is in the visual tree before the page
/// first shows it.
/// </summary>
public partial class OpenSiteBand : Decorator
{
    /// <summary>The page's actions on the site, shown in the band's actions slot.</summary>
    public static readonly StyledProperty<object?> ActionsProperty =
        AvaloniaProperty.Register<OpenSiteBand, object?>(nameof(Actions));

    public OpenSiteBand()
    {
        InitializeComponent();
    }

    public object? Actions { get => GetValue(ActionsProperty); set => SetValue(ActionsProperty, value); }
}
