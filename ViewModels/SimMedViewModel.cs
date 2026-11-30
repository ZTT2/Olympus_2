using Olympus_2.Data;

namespace Olympus_2.ViewModels;

/// <summary>
/// The Sim Med page (sidebar Education and training › Sim Med; physicists and administrators): medical simulation. A placeholder page
/// with an empty state until its content is designed.
/// </summary>
public sealed partial class SimMedViewModel : PageViewModel
{
    public const string Lead = "Medical simulation for education and training.";

    public SimMedViewModel() => PageName = ApplicationPageNames.SimMed;
}
