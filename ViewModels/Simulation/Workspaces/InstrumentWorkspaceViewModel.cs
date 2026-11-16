using Olympus_2.Models.Simulation;

namespace Olympus_2.ViewModels.Simulation.Workspaces;

/// <summary>
/// The Instrument console (step 6.12d): a scanner-console arrangement. Set-up is the console column on the right (readout steppers for
/// the key technique values, bound to the study's own Set-up, then the shared sections); the image in the centre with the gantry schematic
/// and its ring stepper; the reconstructions in a filmstrip under it; Ground truth and Details in a drawer that takes the console's place.
/// It holds no state: only the steppers' step sizes (Page Up/Down step ten of these, plan §3.10).
/// </summary>
public sealed class InstrumentWorkspaceViewModel(StudyScreenViewModel study) : WorkspaceViewModel(study)
{
    public override SimulationLayout Layout => SimulationLayout.Instrument;

    /// <summary>The viewer's ribbon tabs sit above the image, the row of tool groups hidden at first (plan §3.2).</summary>
    public override bool HostsViewerRibbon => true;

    /// <inheritdoc />
    public override bool StartsViewerRibbonMinimised => true;

    /// <summary>Tube voltage step, kV (CT tube voltages are offered in 10 kV steps, e.g. 70–150 kV on current scanners).</summary>
    public const double KvStep = 10;

    /// <summary>Tube current-time step, mAs (our choice: fine enough for a noise-versus-mAs look, ten steps per Page Up).</summary>
    public const double MAsStep = 10;

    /// <summary>Rotation time step, s (our choice: between the common 0.25–1.0 s rotation times).</summary>
    public const double RotationStep = 0.05;

    /// <summary>Slice thickness step, mm (our choice: reconstructed slices are offered in about 0.5 mm steps).</summary>
    public const double SliceStep = 0.5;

    /// <summary>Scan plane (centre of the slice range) step, mm (our choice: the ACR CT phantom's modules are 40 mm apart).</summary>
    public const double ScanPlaneStep = 5;

    /// <summary>Resolution index step (whole indices, as the KernelPicker's slider).</summary>
    public const double KernelIndexStep = 1;
}
