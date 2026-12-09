using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views.SimMed;

namespace Olympus_2.Tests.SimMed;

/// <summary>SMD-03: one control per action, the same wherever it shows.</summary>
public class SimMedSharedControlsTests
{
    private static int Count<T>(Control content) where T : Control
    {
        var time = new DateTime(2026, 12, 2, 12, 0, 0);
        using var vm = new SimMedViewModel(() => time += TimeSpan.FromSeconds(0.25));
        content.DataContext = vm;
        var window = new Window { Width = 1536, Height = 864, Content = content };
        try
        {
            window.Show();
            HeadlessSettle.Window(window);
            return content.GetVisualDescendants().OfType<T>().Count();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Decisions_use_the_one_chip_control_in_Run_Assess_and_the_rail()
    {
        Assert.Equal(1, Count<SimMedDecisionChips>(new SimMedRunView()));
        Assert.Equal(1, Count<SimMedDecisionChips>(new SimMedAssessView()));
        Assert.Equal(1, Count<SimMedDecisionChips>(new SimMedRail()));
    }

    [AvaloniaFact]
    public void Imaging_orders_use_the_one_control_in_Treat_Imaging_and_the_bay()
    {
        Assert.Equal(1, Count<SimMedImagingOrders>(new SimMedTreatView()));
        Assert.Equal(1, Count<SimMedImagingOrders>(new SimMedImagingView()));
        Assert.Equal(1, Count<SimMedImagingOrders>(new SimMedBaySheet()));
    }

    [AvaloniaFact]
    public void Pumps_use_the_one_row_control_in_Treat_and_the_bay()
    {
        Assert.Equal(1, Count<SimMedPumpRows>(new SimMedTreatView()));
        Assert.Equal(1, Count<SimMedPumpRows>(new SimMedBaySheet()));
    }
}
