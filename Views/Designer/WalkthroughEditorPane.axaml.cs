using System.Threading.Tasks;
using Avalonia.Controls;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>
/// The Walkthrough tab of the Edit Test screen: the Overview sub-tab (purpose, equipment, notes, manufacturer notes) and the Steps
/// sub-tab (<see cref="WalkthroughStepsPanel"/>, which owns drag to reorder, Alt+Up and Alt+Down, pictures and the drop of picture files).
/// </summary>
public partial class WalkthroughEditorPane : UserControl
{
    /// <summary>Creates the pane.</summary>
    public WalkthroughEditorPane()
    {
        InitializeComponent();
    }

    /// <summary>True when a file name has the extension of a picture the step image store accepts (PNG, JPEG, BMP or WebP).</summary>
    public static bool IsImageFileName(string? name) => WalkthroughStepsPanel.IsImageFileName(name);

    /// <summary>Adds a step at a position and gives it a picture (a picture file dropped between cards); null when the picture is refused.</summary>
    public Task<WalkthroughStepViewModel?> AddStepWithPictureAsync(int index, byte[] sourceBytes) =>
        DataContext is WalkthroughEditorViewModel editor ? editor.AddStepWithPictureAsync(index, sourceBytes) : Task.FromResult<WalkthroughStepViewModel?>(null);

}
