using Avalonia.Controls;
using Olympus_2.ViewModels.Simulation;

namespace Olympus_2.Views.Simulation.Panels;

/// <summary>
/// The Instrument console's Set-up column (step 6.12d): readout steppers and the shared sections, bound to the study's own Set-up. A
/// recipe part or a button that asks for a section (<see cref="StudyScreenViewModel.RequestedSetupSection"/>) scrolls it into view, as
/// in the Set-up panel (<see cref="SetupSectionScroller"/>); the blocks keep that panel's names.
/// </summary>
public partial class InstrumentConsole : UserControl
{
    private readonly SetupSectionScroller _sections;

    public InstrumentConsole()
    {
        InitializeComponent();
        _sections = new SetupSectionScroller(this);
    }

    /// <summary>Scrolls the block a recipe part names into view; true when the block exists.</summary>
    internal bool ShowSection(string section) => _sections.ShowSection(section);
}
