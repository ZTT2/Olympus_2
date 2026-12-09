using Avalonia.Controls;

namespace Olympus_2.Views.SimMed;

/// <summary>The imaging order box and rows, shared by Treat, Imaging and the Resus bay. Its data context is the page's <c>SimMedViewModel</c> (SMD-03).</summary>
public partial class SimMedImagingOrders : UserControl
{
    public SimMedImagingOrders() => InitializeComponent();
}
