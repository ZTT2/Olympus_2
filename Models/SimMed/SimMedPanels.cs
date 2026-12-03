using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Olympus_2.Models.SimMed;

/// <summary>A part of the Sim Med console that can pop out into its own window (a touchscreen per station, D153).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<SimMedPanel>))]
public enum SimMedPanel { Run, Treat, Assess, Plan, Rail, Bay, Score, Imaging }

/// <summary>
/// Where a popped-out panel was: the screen it was on (by the top-left corner of the screen's bounds, in pixels) and
/// whether it filled it. Kept in the installation's display settings so the stations come back when Sim Med opens.
/// </summary>
public sealed record SimMedPanelPlacement(SimMedPanel Panel, int ScreenX, int ScreenY, bool FullScreen);

/// <summary>Names of the panels that pop out.</summary>
public static class SimMedPanels
{
    public static readonly IReadOnlyList<SimMedPanel> All =
        [SimMedPanel.Run, SimMedPanel.Treat, SimMedPanel.Imaging, SimMedPanel.Assess, SimMedPanel.Plan, SimMedPanel.Rail, SimMedPanel.Bay, SimMedPanel.Score];

    public static string Name(SimMedPanel panel) => panel switch
    {
        SimMedPanel.Rail => "ABCDE rail",
        SimMedPanel.Bay => "Resus bay",
        SimMedPanel.Score => "Score",
        _ => panel.ToString(),
    };
}
