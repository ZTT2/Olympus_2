using Olympus_2.Data;

namespace Olympus_2.ViewModels;

/// <summary>
/// The CBT page (sidebar Education and training › CBT; physicists and administrators): training courses. A placeholder page
/// with an empty state until its content is designed.
/// </summary>
public sealed partial class CbtViewModel : PageViewModel
{
    public const string Lead = "Training courses for education and training.";

    public CbtViewModel() => PageName = ApplicationPageNames.Cbt;
}
