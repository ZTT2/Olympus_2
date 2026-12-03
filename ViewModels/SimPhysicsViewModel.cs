using Olympus_2.Data;

namespace Olympus_2.ViewModels;

/// <summary>
/// The Sim Physics page (sidebar Education and training › Sim Physics; physicists and administrators): simulated machine faults and
/// the image artifacts they cause, for training physicists (backlog ADD-017). A placeholder page with an empty state until it is built.
/// </summary>
public sealed partial class SimPhysicsViewModel : PageViewModel
{
    public const string Lead = "Simulated machine faults and the image artifacts they cause, for training physicists.";

    public SimPhysicsViewModel() => PageName = ApplicationPageNames.SimPhysics;
}
