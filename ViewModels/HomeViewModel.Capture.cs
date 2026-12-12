using Olympus_2.Data;

namespace Olympus_2.ViewModels;

/// <summary>Quick capture in the header (SHL.01, Ctrl+Shift+Space): a task or pinned note for the site or unit on screen.</summary>
public partial class HomeViewModel
{
    private QuickCaptureViewModel? _quickCapture;

    /// <summary>The quick capture box, linked to the Site Workspace's record when one is shown.</summary>
    public QuickCaptureViewModel QuickCapture => _quickCapture ??= new QuickCaptureViewModel(
        () => CurrentView is SiteWorkspaceViewModel { ShownRecord: { } record } ? record : null,
        () => GlobalConfig.currentUser);
}
