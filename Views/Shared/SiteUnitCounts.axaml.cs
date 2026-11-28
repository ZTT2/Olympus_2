using Avalonia.Controls;

namespace Olympus_2.Views;

/// <summary>
/// The unit counts in the site band's Site details (the units at the site, the total and the count per modality group),
/// shared by the Equipment Manager and the Client Report Viewer. It binds to the page's
/// <see cref="Olympus_2.ViewModels.EquipmentManagerViewModel"/> count properties (the DataContext it inherits).
/// </summary>
public partial class SiteUnitCounts : UserControl
{
    public SiteUnitCounts()
    {
        InitializeComponent();
    }
}
