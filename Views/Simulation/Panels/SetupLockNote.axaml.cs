using System;
using Avalonia.Controls;

namespace Olympus_2.Views.Simulation.Panels;

/// <summary>
/// Set-up's read-only note (the Callout with the lock, <see cref="ViewModels.Simulation.StudyScreenViewModel.SetupLockText"/> and
/// Duplicate to Change…), shown outside Draft (A28-01: one copy for the four workspaces). Its DataContext is the study. A Border styled
/// as one (Border.Callout), so a host's layout is the same as with the inline copy; its names (LockText, DuplicateToChangeButton) are in
/// its own name scope: find them with a visual-tree search.
/// </summary>
public partial class SetupLockNote : Border
{
    public SetupLockNote() => InitializeComponent();

    protected override Type StyleKeyOverride => typeof(Border);
}
