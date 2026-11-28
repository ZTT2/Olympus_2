using System;
using Avalonia.Controls;

namespace Olympus_2.Views.Simulation.Panels;

/// <summary>
/// Set-up's Preview Image button and Auto Preview box, shown in Draft only (A28-01: one copy for the Ribbon's Set-up panel, the Instrument
/// console, the Notebook's §2 cell and the Pipeline's canvas toolbar). Its DataContext is the study (<see cref="ViewModels.Simulation.StudyScreenViewModel"/>).
/// A StackPanel styled as one, so a host's layout is the same as with the inline copy; its names (PreviewImageButton, AutoPreviewBox)
/// are in its own name scope: find them with a visual-tree search.
/// </summary>
public partial class SetupPreviewControls : StackPanel
{
    public SetupPreviewControls() => InitializeComponent();

    protected override Type StyleKeyOverride => typeof(StackPanel);
}
