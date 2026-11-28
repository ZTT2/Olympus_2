using System;
using Avalonia.Controls;

namespace Olympus_2.Views.Simulation.Panels;

/// <summary>
/// The Set-up estimate block (ESTIMATE: Time · Raw data · Compute · Dose and <see cref="ViewModels.Simulation.StudyScreenViewModel.EstimateHint"/>),
/// one copy for the Set-up panel, the Instrument console and the Pipeline inspector (A28-01). Its DataContext is the study; the host
/// decides when it shows. A StackPanel styled as one, so a host's layout is the same as with the inline copy. Not the
/// <c>SetupEstimate</c> record (<c>SimulationEstimates</c>), which it shows.
/// </summary>
public partial class SetupEstimateView : StackPanel
{
    public SetupEstimateView() => InitializeComponent();

    protected override Type StyleKeyOverride => typeof(StackPanel);
}
