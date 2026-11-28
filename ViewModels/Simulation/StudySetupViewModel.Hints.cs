namespace Olympus_2.ViewModels.Simulation;

/// <summary>
/// Set-up › Physics hints, one wording for every place that explains a switch (A28-01): the Physics section, the Pipeline's Primary,
/// Scatter and Noise parts, the Ribbon's scatter box and the simulated unit's physics defaults. Bound with <c>{x:Static}</c>.
/// </summary>
public sealed partial class StudySetupViewModel
{
    public const string QualityHint = "Preview is fast and approximate (no scatter, one slice); Realistic is full physics.";

    public const string ScatterHint =
        "Monte Carlo is the most faithful and the slowest; Kernel is a fast approximate model; Off leaves scatter out. Realistic only.";

    public const string ScatterCorrectionHint = "Subtracts the estimated scatter before reconstruction, as a scanner does; off leaves the cupping in.";

    public const string BoneCorrectionHint = "Off shows bone reading low and streaks between dense objects.";

    public const string NoiseHint = "Off gives noise-free images, to see other effects alone.";

    public const string GridHint = "A grid in front of the detector removes most scatter and a little primary (approximate model).";
}
