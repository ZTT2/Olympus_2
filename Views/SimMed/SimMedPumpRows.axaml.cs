using Avalonia.Controls;

namespace Olympus_2.Views.SimMed;

/// <summary>The pump rows, shared by Treat and the Resus bay's IV pole. Its data context is the page's <c>SimMedViewModel</c> (SMD-03).</summary>
public partial class SimMedPumpRows : UserControl
{
    public SimMedPumpRows() => InitializeComponent();
}
