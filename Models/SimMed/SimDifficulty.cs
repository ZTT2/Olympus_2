using System.Collections.Generic;

namespace Olympus_2.Models.SimMed;

/// <summary>
/// How hard a scenario is (SMD.12): how fast the patient gets worse and how strongly drugs act. One scenario then fits
/// first years (Gentle) and seniors (Hard). Standard is the scenario as written.
/// </summary>
public enum SimDifficulty { Gentle, Standard, Hard }

/// <summary>The factors and names of each <see cref="SimDifficulty"/>.</summary>
public static class SimDifficulties
{
    public static readonly IReadOnlyList<SimDifficulty> All = [SimDifficulty.Gentle, SimDifficulty.Standard, SimDifficulty.Hard];

    /// <summary>
    /// How fast the patient gets worse: bleeding, complications and the scenario's timed phase changes run this many times
    /// as fast as written.
    /// </summary>
    public static double Deterioration(SimDifficulty d) => d switch
    {
        SimDifficulty.Gentle => 0.7,
        SimDifficulty.Hard => 1.4,
        _ => 1.0,
    };

    /// <summary>How strongly drugs act: their effect on the vitals is multiplied by this.</summary>
    public static double DrugStrength(SimDifficulty d) => d switch
    {
        SimDifficulty.Gentle => 1.25,
        SimDifficulty.Hard => 0.8,
        _ => 1.0,
    };

    public static string Description(SimDifficulty d) => d switch
    {
        SimDifficulty.Gentle => "Gentle: the patient gets worse more slowly and drugs act more strongly. For first years.",
        SimDifficulty.Hard => "Hard: the patient gets worse faster and drugs act less strongly. For seniors.",
        _ => "Standard: the scenario as written.",
    };
}
