using Avalonia.Controls;
using Olympus_2.ViewModels.Simulation;

namespace Olympus_2.Views.Simulation.Panels;

/// <summary>
/// The whole Set-up of a study: the read-only note, the six sections, the estimate and Preview Image (steps 6.5a-6.5b). A recipe part or
/// a ribbon button asks for a section (<see cref="StudyScreenViewModel.RequestedSetupSection"/>): the panel scrolls it into view (the
/// sections are always open, so there is nothing to expand; <see cref="SetupSectionScroller"/>).
/// </summary>
public partial class SetupPanel : UserControl
{
    private readonly SetupSectionScroller _sections;

    public SetupPanel()
    {
        InitializeComponent();
        _sections = new SetupSectionScroller(this);
    }

    /// <summary>Scrolls the section a recipe part names into view; true when the section exists.</summary>
    internal bool ShowSection(string section) => _sections.ShowSection(section);
}
