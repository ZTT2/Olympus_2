using System;
using System.Collections.Generic;

namespace Olympus_2.Models.Simulation;

/// <summary>The four workspaces of the simulation study screen (glossary: Workspace (simulation)); stored by name.</summary>
public enum SimulationLayout
{
    /// <summary>Ribbon console (the default).</summary>
    Ribbon,
    /// <summary>Pipeline canvas.</summary>
    Pipeline,
    /// <summary>Instrument console.</summary>
    Instrument,
    /// <summary>Teaching notebook.</summary>
    Notebook
}

/// <summary>The on-screen name and one-line description of each workspace (plan §3.0; glossary: Workspace (simulation)).</summary>
public static class SimulationLayouts
{
    /// <summary>Every workspace in menu order.</summary>
    public static IReadOnlyList<SimulationLayout> All { get; } =
        [SimulationLayout.Ribbon, SimulationLayout.Pipeline, SimulationLayout.Instrument, SimulationLayout.Notebook];

    /// <summary>The workspace's name as the Workspace menu shows it.</summary>
    public static string LabelOf(SimulationLayout layout) => layout switch
    {
        SimulationLayout.Ribbon => "Ribbon console",
        SimulationLayout.Pipeline => "Pipeline canvas",
        SimulationLayout.Instrument => "Instrument console",
        SimulationLayout.Notebook => "Teaching notebook",
        _ => throw new ArgumentOutOfRangeException(nameof(layout), layout, null),
    };

    /// <summary>What the workspace is best for, in one line (plan §3.0's table).</summary>
    public static string DescriptionOf(SimulationLayout layout) => layout switch
    {
        SimulationLayout.Ribbon => "Ribbon tabs and a side panel, like the DICOM Viewer. For everyday use.",
        SimulationLayout.Pipeline => "The acquisition as a graph of stages. See what each stage contributes.",
        SimulationLayout.Instrument => "A scanner-console arrangement with technique readouts. For thinking in scanner terms.",
        SimulationLayout.Notebook => "A scrolling document of numbered cells. For teaching and demonstrations.",
        _ => throw new ArgumentOutOfRangeException(nameof(layout), layout, null),
    };
}
